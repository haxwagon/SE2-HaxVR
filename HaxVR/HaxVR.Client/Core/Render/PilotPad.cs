using System.Runtime.InteropServices;
using Keen.VRage.Core.Input;
using Keen.VRage.Input;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Mathematics;
using Valve.VR;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

/// <summary>Send simulated actions through the same game input contexts used by SE2.</summary>
internal sealed class PilotPad
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PadState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LT,RT;
        public short LX,LY,RX,RY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint slot,out PadState state);
    private bool _pollPad = OperatingSystem.IsWindows();
    private PadState _pad;
    private GameInputProcessorComponent _input = null!;
    private readonly Dictionary<string, ulong> _buttons = new();
    private readonly HashSet<InputActionDefinition> _held = new();
    private readonly HashSet<InputActionDefinition> _wanted = new();
    private readonly Dictionary<string, InputActionDefinition?> _ids = new();
    private readonly ToolInput _tools=new();
    private readonly LeftTrigger _leftTrigger=new();
    private readonly TriggerGate _stickGate=new();
    private readonly FaceButtons _faces=new();
    private readonly BuildInput _build=new();
    private readonly MenuNavigation _navigation=new();
    private readonly MenuButton _menuBack=new();
    private readonly LayerClick _settingsClick=new(),_toolbarClick=new();
    private readonly LayerClick _hudClick=new(),_emptyClick=new(),_vrClick=new();
    private bool _hudPressed,_emptyPressed;
    internal bool Descend=>_emptyClick.PlainHeld;
    private void HudShortcut()
    {
        if (_hudPressed) CockpitLayout.ToggleHud();
    }
    internal bool Layer { get; private set; }
    internal bool VrClick { get; private set; }
    internal bool SettingsClick { get; private set; }
    private ulong _move,_look;

    internal bool A,B,X,Y,LB,RB,LS,RS,Menu,View,Up,Down,Left,Right;
    internal Vector2 Move,Look;
    internal float Pitch=>CockpitOptions.Current.LookAxis(Look.Y);

    internal void Init(GameInputProcessorComponent input)
    {
        _input = input;
        foreach (string name in "PadA PadB PadX PadY PadLB PadRB PadLS PadRS PadUp PadDown PadLeft PadRight Pause Inventory MoveUp MoveDown ToggleJetpack SpeedBoost Map".Split(' '))
        {
            ulong id = 0;
            OpenVR.Input.GetActionHandle("/actions/default/in/"+name,ref id);
            _buttons[name]=id;
        }
        OpenVR.Input.GetActionHandle("/actions/default/in/Move",ref _move);
        OpenVR.Input.GetActionHandle("/actions/default/in/Look",ref _look);
    }

    private bool Press(string name,int mask) => (_pad.Buttons & mask)!=0 ||
        (_buttons[name]!=0 && TheaterInputComponent.Pressed(_buttons[name]));

    private static Vector2 Read(ulong id, short x, short y)
    {
        InputAnalogActionData_t data=default;
        var v = new Vector2(x/32768f,y/32768f);
        if (id!=0 && OpenVR.Input.GetAnalogActionData(id,ref data,(uint)Marshal.SizeOf<InputAnalogActionData_t>(),0)==EVRInputError.None && data.bActive)
        {
            var hand=new Vector2(data.x,data.y);
            if (hand.LengthSquared()>v.LengthSquared()) v=hand;
        }
        return v.LengthSquared()>.035f ? v : Vector2.Zero;
    }

    internal void Sample(bool leftTrigger)
    {
        // An undelivered action must not affect a later keyboard press.
        ParkingShortcut.Cancel();
        _pad=default;
        if (_pollPad && CockpitOptions.Current.Gamepad)
        {
            try
            {
                if (XInputGetState(0,out _pad)!=0) _pad=default;
            }
            catch (DllNotFoundException) { _pollPad=false; }
        }
        A=Press("PadA",4096); B=Press("PadB",8192);
        X=Press("PadX",16384); Y=Press("PadY",32768);
        Layer=leftTrigger || _pad.LT>110;
        LB=Press("PadLB",256); RB=Press("PadRB",512);
        LS=Press("PadLS",64); RS=Press("PadRS",128);
        SettingsClick=_settingsClick.Sample(Layer,LS);
        _hudPressed=_hudClick.Sample(Layer,RS);
        _emptyPressed=_emptyClick.Sample(Layer,X);
        Menu=Press("Pause",16);
        VrClick=_vrClick.Sample(Layer,Press("Inventory",32));
        View=_vrClick.PlainHeld;
        Up=Press("PadUp",1); Down=Press("PadDown",2);
        Left=Press("PadLeft",4); Right=Press("PadRight",8);
        Move=Read(_move,_pad.LX,_pad.LY);
        Look=Read(_look,_pad.RX,_pad.RY);
    }

    internal void Release()
    {
        foreach (var a in _held) _input.Release(a);
        _held.Clear();
        ResetMenu();
        _wanted.Clear();
        _tools.Reset();
        _leftTrigger.Reset();
        _faces.Reset();
        _build.Reset();
        _toolbarClick.Reset();
        _stickGate.Update(false,false);
        _previousTool=ToolInput.Action.None;
        _toolbar.Reset();
    }

    private void Finish()
    {
        foreach (var a in _held)
            if (!_wanted.Contains(a)) _input.Release(a);
        _held.Clear();
        _held.UnionWith(_wanted);
        _wanted.Clear();
    }

    private void Send(InputActionDefinition? action,float value=1)
    {
        if (action==null || Math.Abs(value)<=.001f || !SimulatedBinding.Available(_input,action) || !_wanted.Add(action)) return;
        if (action.ExpectedInputType==InputType.Digital)
        {
            if (!_held.Contains(action)) _input.Hold(action,true);
        }
        else if (action.ExpectedInputType==InputType.Analog)
            _input.Hold(action,value);
        else _wanted.Remove(action);
    }

    private InputActionDefinition? FindAction(string id)
    {
        if (!_ids.TryGetValue(id,out var a))
        {
            DefinitionManager.Instance.TryGetDefinition<InputActionDefinition>(new Guid(id),out a);
            _ids[id]=a;
        }
        return a;
    }

    private void Named(string id,float value,bool signed=false)
    {
        if (value!=0 && (value>0 || signed)) Send(FindAction(id),value);
    }

    private bool Active(string id)
    {
        if (FindAction(id) is not { } action) return false;
        for(int i=_input.ActiveContexts.Count-1;i>=0;i--)
        {
            var context=_input.ActiveContexts[i];
            if (context==null) continue;
            if (context.Actions.Contains(action)) return true;
            if (context.CapturesAll) break;
        }
        return false;
    }

    private void ClipboardCommand(BuildInput.Command command)
    {
        const string pasteCancel="c913f0b0-db32-4f78-89d8-72c55b30b636";
        const string captureCancel="ca496a3b-aa24-4054-9641-e0f2f16cdab1";
        const string partialCancel="1b1ac6ed-ae92-4803-a1d9-a872902696ed";
        const string savePreview="c82c407e-28a7-4717-a17b-260ed79e32cf";
        string? id=command switch
        {
            BuildInput.Command.Copy=>"611c5883-be69-4bf2-8833-6abb79991124",
            BuildInput.Command.Paste=>"2ca6011c-2d70-4ac1-9b24-c56e28c8eae8",
            BuildInput.Command.Blueprints=>"1b5b3b62-b783-4ebb-805a-8a4604bc2087",
            BuildInput.Command.Capture=>Active(savePreview)?savePreview:"55a16a1a-da37-499e-bafd-95cf4058da98",
            BuildInput.Command.Cancel=>Active(pasteCancel)?pasteCancel:Active(captureCancel)?captureCancel:
                Active(partialCancel)?partialCancel:null,
            _=>null
        };
        if (id!=null) Toggle(id,command.ToString());
    }

    private BuildInput.Mode BuildMode()
    {
        var place=FindAction("b065cbdb-e7c0-4fc5-a2b8-72278e042995");
        var paint=FindAction("39873574-65ed-4cca-881c-03a90278ca94");
        for (int i=_input.ActiveContexts.Count-1;i>=0;i--)
        {
            var context=_input.ActiveContexts[i];
            if (context==null) continue;
            if (paint!=null && context.Actions.Contains(paint)) return BuildInput.Mode.Paint;
            if (place!=null && context.Actions.Contains(place)) return BuildInput.Mode.Blocks;
            if (context.CapturesAll) break;
        }
        return BuildInput.Mode.Normal;
    }

    private void Build(BuildInput.Mode mode,BuildInput.State state)
    {
        if (mode==BuildInput.Mode.Paint)
        {
            Named("39873574-65ed-4cca-881c-03a90278ca94",state.Color,true);
            if (state.Palette) Named("74fe4c01-4fa6-4a10-95ff-6c6a8bab08bc",1);
            return;
        }
        if (mode!=BuildInput.Mode.Blocks) return;

        // Use separate unsigned actions for each rotation direction. Native
        // Ctrl+W/S, Ctrl+A/D and Ctrl+Q/E select these same definitions.
        Named("fe1757c5-9882-4c68-88ab-bce9b2a2eead",-state.Pitch);
        Named("09ca1c38-5f67-4b2f-9ff1-bd6864a231a6",state.Pitch);
        Named("c7703644-5f99-45fa-8efa-9ea3f07bd940",-state.Yaw);
        Named("0f354a10-4836-4810-a5e5-ee15a919522e",state.Yaw);
        Named("ddf51265-4f72-47cf-83e8-d57cf2d7d44e",state.Roll);
        Named("24fcc4f0-0f90-4a2d-86bb-088de21c9ec4",-state.Roll);
        Named("14165a41-5820-421b-ae8b-e74578d24807",state.Distance,true);
        Named("ac46bf53-71ae-42e1-adf9-84f53a22adf4",state.Variant);
        Named("ec28efe9-a2df-46d9-b073-b6b0a48c4dc6",-state.Variant);
        if (state.Palette) Named("f5b943d0-ea84-4748-ac3c-6bf59da48a55",1);
        if (state.Symmetry) Named("ebc841d5-a79b-430f-aa5f-b4e7d899d458",1);
        if (state.Setup) Named("1ad98f6e-8dc2-439a-8fe0-466a809e60b8",1);
    }

    private void Key(int index,bool down,GenericDeviceClass device=GenericDeviceClass.Keyboard)
    {
        if (!down) return;
        foreach (var pair in _input.Mapping)
        {
            var ids=pair.Key.Inputs;
            if (ids.Length!=1 || ids[0].GenericClass!=device || ids[0].Index!=index) continue;
            for (int i=_input.ActiveContexts.Count-1;i>=0;i--)
            {
                var context=_input.ActiveContexts[i];
                if (context==null) continue;
                if (context.Actions.Contains(pair.Value)) { Send(pair.Value); break; }
                if (context.CapturesAll) break;
            }
        }
    }

    private readonly ToolbarInput _toolbar=new();
    private ToolInput.Action _previousTool;

    private void Tools(bool enabled,bool right,bool layer)
    {
        var tool=_tools.Sample(enabled,right,layer);
        int before=_wanted.Count;
        if (tool!=ToolInput.Action.None)
            Key(tool==ToolInput.Action.Primary?2:4,true,GenericDeviceClass.Mouse);
        if (tool!=_previousTool && tool!=ToolInput.Action.None)
            Logging.Info($"Controller {tool}, active mouse actions {_wanted.Count-before}.");
        _previousTool=tool;
    }

    private bool Toggle(string id,string label)
    {
        int before=_wanted.Count;
        Named(id,1);
        Logging.Info($"Controller {label}, requested {_wanted.Count>before}.");
        return _wanted.Count>before;
    }

    private void Common(bool layer,bool flying=false,BuildInput.State build=default)
    {
        Key(27,Menu);
        HudShortcut();
        if (_emptyPressed && !build.Owns(BuildInput.Group.X) && TileInfo.Current.Selected>=0)
            Toggle("ae3a28dd-2dcf-48c5-b4f1-83fdedc39ebc","empty hands");
        var keys=_toolbar.Sample(layer,Up,Down,Left,Right,flying);
        if (build.Owns(BuildInput.Group.Pad)) keys=default;
        if (View) Named("bc29b930-0174-48ca-a3c8-1fdbc73c8b7c",1);
        if (keys.Action==ToolbarInput.Shortcut.Lights) Toggle(flying?"400f4dee-cb80-46cf-80b3-c7343dc84b9a":"35eee78d-5fa0-4f15-b3f6-8b25a4db01f9",
            flying?"ship lights":"headlights");
        if (keys.Action==ToolbarInput.Shortcut.Dampeners) Toggle("a4dc7bbc-43e9-4d3a-9ee2-85afa3816983","dampeners");
        if (keys.Action==ToolbarInput.Shortcut.NightVision && CockpitLayout.HasNightVision)
            Toggle("e13fe3b6-6919-404f-8849-f0c2b642f8b0","night vision");
        if (keys.Action==ToolbarInput.Shortcut.Park)
        {
            ParkingShortcut.Arm();
            if (!Toggle("4033d70e-1467-4c4b-85f4-40ab2ead1017","park")) ParkingShortcut.Cancel();
        }
        // SE2's G screen is the toolbar editor. OpenToolbar cycles toolbar sets.
        if (_toolbarClick.Sample(layer,Y) && !build.Owns(BuildInput.Group.Y))
            Toggle("733786ca-552b-44dd-8de7-5e9dfed10a04","toolbar editor");
        Key(75,_toolbarClick.PlainHeld && !build.Owns(BuildInput.Group.Y));
        if (keys.Page!=0)
        {
            Named("c8a4fec0-6a79-4a98-9653-f81048360668",keys.Page,true);
            Logging.Info($"Controller toolbar step {keys.Page}.");
        }
        if (keys.Tile!=0) Named("d7e89256-139e-4394-ba9f-094829416245",keys.Tile,true);
    }

    internal bool MenuClick => A || _pad.RT>110;
    internal void ResetMenu()
    {
        _navigation.Reset();
        _menuBack.Reset();
    }

    internal void MenuKeys(InputActionDefinition wheel,bool dragging)
    {
        const string ten="36dbabbd-0f8a-43b7-a008-ff4d84f392f5";
        const string hundred="79fd4b1f-188f-4f2e-b372-2a3a1703ba70";
        var nav=_navigation.Sample(LB,RB,Look.Y,X,Y,dragging,Environment.TickCount64);
        if (nav.Wheel!=0) Send(wheel,nav.Wheel);
        if (nav.Tab!=0) TerminalTabs.Move(_input,nav.Tab,Layer);
        if ((nav.Ten || nav.Hundred) && Active(ten))
        {
            if (nav.Ten) Named(ten,1);
            if (nav.Hundred) Named(hundred,1);
        }
        _toolbar.Reset();
        _tools.Reset();
        _leftTrigger.Reset();
        _faces.Reset();
        _build.Reset();
        _toolbarClick.Reset();
        Key(27,_menuBack.Pressed(B || Menu));
        Finish();
    }

    internal BuildInput.Mode Walk(bool rt,bool leftGrip,bool rightGrip)
    {
        rt |= _pad.RT>110;
        bool lt=Layer;
        var mode=lt?BuildInput.Mode.Normal:rightGrip?BuildInput.Mode.Clipboard:
            leftGrip?BuildMode():BuildInput.Mode.Normal;
        var build=_build.Sample(mode,Up,Down,Left,Right,LB,RB,A,X,Y,Look.X,Look.Y,Environment.TickCount64,B,RS);
        Build(mode,build);
        if (build.Action!=BuildInput.Command.None) ClipboardCommand(build.Action);
        Tools(build.Action==BuildInput.Command.None,rt,lt);
        var face=_faces.Sample(A,B,X,lt);
        if (face.HoldB && !build.Owns(BuildInput.Group.B)) Named("72e61d01-ce14-41e2-968c-6518a35e5235",1);
        Key(32,!build.Owns(BuildInput.Group.A) && (face.PlainA || (!A && Press("MoveUp",0))));
        if (!build.Owns(BuildInput.Group.A) && (face.LayerA || Press("ToggleJetpack",0))) Named("b2af6de8-b7da-4367-a1ef-c1226acf04ee",1);
        Key(67,!build.Owns(BuildInput.Group.X) && ((face.HoldX && Descend) || (!X && Press("MoveDown",0))));
        ChangeView(_hudClick.PlainHeld && !build.Owns(BuildInput.Group.Camera));
        Key(16,_settingsClick.PlainHeld || Press("SpeedBoost",0));
        if (!build.Owns(BuildInput.Group.Roll)) { Key(81,LB); Key(69,RB); }
        Key(77,Press("Map",0));
        Named("70e8a38b-ee2b-4fc1-8edf-6da0e27607e0", Move.Y);
        Named("5670039f-ea4c-431e-8311-6131a6d36ad7",-Move.Y);
        Named("d4529b0d-bb1e-4d0b-a61c-72d21a1e216c", Move.X);
        Named("d040c535-4952-4a8c-a993-fc5e0fc4e990",-Move.X);
        if (!build.Owns(BuildInput.Group.Look))
        {
            Named("2326e7e3-eafc-4072-b99b-c1749c278dea", Look.X);
            Named("9c78f323-ff0e-48ba-8e8c-b541d9094f42",-Look.X);
            Named("f8517b34-838c-45bb-b3ee-4631b7ddcba4", Pitch);
            Named("6b9d6675-0c44-47a6-9c44-2fbe8e52397d",-Pitch);
        }
        Common(lt,build:build);
        Finish();
        return mode;
    }

    private void ChangeView(bool down)
    {
        if (!down) return;
        SeatCameraEntry.ManualView();
        Named("d5f6bd15-9693-413c-a05a-d3a641dd2afd",1);
    }

    internal void Ride()
    {
        HudShortcut();
        Key(27,Menu);
        if (View) Named("bc29b930-0174-48ca-a3c8-1fdbc73c8b7c",1);
        Finish();
    }

    internal void Fly(PilotHand l,PilotHand r,bool braking,bool flat,bool trigger)
    {
        bool toolLayer=flat ? Layer : _leftTrigger.IsLayer(l.TriggerDown,l.Down && !l.Held) || _pad.LT>110;
        // A free right hand clicks switches. An Xbox trigger has no grip sensor.
        bool padRight=_pad.RT>110;
        bool stickRight=flat ? trigger : _stickGate.Update(r.Held,r.TriggerDown);
        Tools(true,stickRight || padRight,toolLayer);
        if (!braking && _settingsClick.PlainHeld) Named("314f02e6-f6d4-4cc5-9497-4e175b3d2f50",1);
        ChangeView(_hudClick.PlainHeld);
        // Pointing owns a finger click, but the D-pad always uses the same LT layer.
        Common(Layer,true);
        Finish();
    }
}
