using Keen.VRage.Library.Definitions;
using System.Globalization;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.VRage.Input;
using Keen.VRage.Library.Mathematics;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

internal sealed class CockpitLayout
{
    internal static volatile string Seat="Passenger";
    internal static bool HasNightVision=>Seat=="FighterCockpit";
    internal static bool CanShowSwitch(int i)=>i!=6 && i!=7 && (!Passenger || i==8) && (i!=4 || HasNightVision);
    internal static bool Passenger=>Seat=="Passenger";
    internal static volatile float CenterCorrection;
    internal static Vector3 ViewOffset=>Offset+Vector3.Right*CenterCorrection;
    internal float PageDirection=>_pulse==9?1:_pulse==10?-1:0;
    private static readonly string[] Names={"EXIT","LIGHTS","DAMPENERS","PARK","NIGHT VISION","POWER","THROTTLE","STICK","EXIT RIGHT","PREV","NEXT",
        "SLOT 1","SLOT 2","SLOT 3","SLOT 4","SLOT 5","SLOT 6","SLOT 7","SLOT 8","SLOT 9",
        "UP","DOWN","FWD","BACK","HUD","MFD CAMERA","CENTER","VIEW","EMPTY HANDS"};
    private static readonly Dictionary<int,Vector3> Locations=new();
    private static string _profile="";
    private bool _prevB,_prevA,_step;
    private int _selected, _hot=-1, _pulse=-1;
    private long _next;
    internal bool Editing;

    private PilotHand? _near;
    internal bool Highlighted(PilotHand hand)=>!Editing && _hot>=0 && _near==hand;
    internal static volatile int ToolbarHover=-1;
    internal static volatile int LevelHover;
    private bool _wasExternal;
    private string _notice="";
    private long _noticeUntil, _centerAt;

    internal static int Recenter;
    internal static volatile bool ThirdPerson;
    internal static Vector3 BaseOffset
    {
        get
        {
            var p=CockpitOptions.Current.Position(Seat);
            return new(p.Right,p.Height,-p.Forward);
        }
    }
    private sealed record Position(Vector3 Trim);
    private static volatile Position _position=new(Vector3.Zero);
    internal static Vector3 Trim=>_position.Trim;
    internal static Vector3 Offset=>BaseOffset+Trim+Vector3.Up*Cabin.For(Seat).EyeLift;
    private static Cabin _cabin=Cabin.For("Default");
    private static readonly string[] Tiles={"c8a4fec0-6a79-4a98-9653-f81048360668",
        "c8a4fec0-6a79-4a98-9653-f81048360668",
        "29f5de7c-d264-4515-943d-c51234a6b4c7",
        "21a291b2-5b04-4c38-9923-1293d1f1643f",
        "3ba7e14c-73d1-4460-b338-0f36464da1a1",
        "e0c48586-05b7-4bc3-8c7c-73d9267cfadc",
        "83e36ff2-83af-46eb-82df-43f0c782a9ed",
        "827b4567-a4eb-48a9-bfc6-9843c164e7fb",
        "0bd3fbcb-f528-4fdd-8ec8-2446303ded8b",
        "bf70b74c-29cb-4f51-8332-b61b2f94b170",
        "34ab5f98-f36f-4220-8d5f-7ae1d65b0e03"};
    private static InputActionDefinition? Action(string id)
    {
        DefinitionManager.Instance.TryGetDefinition<InputActionDefinition>(new Guid(id),out var action);
        return action;
    }
    private static string PathFor(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "prototype-engineers","SeatedVR-"+Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(name))+".txt");

    private sealed record StripShift(Vector3 By);
    private static volatile StripShift _strip=new(Vector3.Zero);
    internal static Vector3 StripShiftBy=>_strip.By;
    internal static Vector3 Location(int n)
    {
        if (n is >=9 and <=19 or 28) return _cabin.Point(n)+StripShiftBy-Offset;
        return (Locations.TryGetValue(n,out var p)?p:_cabin.Point(n))-Offset;
    }
    private static void SetTrim(Vector3 trim)
    {
        trim.X=0;
        var v=Vector3.Clamp(trim,new Vector3(-.20f),new Vector3(.20f));
        _position=new Position(v);
    }
    private static void Save()
    {
        string path=PathFor(_profile);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var v=Trim;
        File.WriteAllLines(path+".tmp",Locations.Select(k=>FormattableString.Invariant($"{k.Key},{k.Value.X:R},{k.Value.Y:R},{k.Value.Z:R}"))
            .Prepend("# cockpit switches v2")
            .Append(FormattableString.Invariant($"-1,{v.X:R},{v.Y:R},{v.Z:R}")));
        File.Move(path+".tmp",path,true);
    }

    internal void Load()
    {
        string profile=Seat;
        if (_profile==profile) return;
        Locations.Clear();
        _strip=new(Vector3.Zero);
        CameraOverride=false;
        _profile=profile;
        _cabin=Cabin.For(profile);
        SetTrim(Vector3.Zero);
        try
        {
            string path=PathFor(profile);
            if (!File.Exists(path)) return;
            bool switches=false;
            foreach (string row in File.ReadLines(path))
            {
                if (row=="# cockpit switches v2") { switches=true; continue; }
                var f=row.Split(',');
                if (f.Length!=4 || !int.TryParse(f[0],out int i) || i< -1 || i>=Names.Length) continue;
                float V(int k)=>float.Parse(f[k],CultureInfo.InvariantCulture);
                var p=new Vector3(V(1),V(2),V(3));
                if (p.Length()<2)
                {
                    if(i<0) SetTrim(p);
                    else if (i is 9 or 10 or 28) continue;
                    else if (i is >=11 and <=19)
                    {
                        // A single strip of nine pictures must move as a unit.
                        if (i==15 || !Locations.ContainsKey(15))
                        {
                            _strip=new(p-_cabin.Point(i));
                            Locations[15]=_cabin.Point(15)+StripShiftBy;
                        }
                    }
                    // In v1, 24 and 25 were lateral adjustment keys.
                    else if(switches || (i!=24 && i!=25)) Locations[i]=p;
                }
            }
        }
        catch(Exception ex) { Logging.Exception(ex); }
    }

    internal void Reset()
    {
        LevelHover=0;
        CalibrationExit=Editing=_step=false;
        _prevB=_prevA=true;
        _near=null;
        _centerAt=0;
        _hot=_pulse=ToolbarHover=-1;
    }

    internal bool CalibrationExit { get; private set; }
    internal void Learn(PilotPad pad, PilotHand left, PilotHand right, ulong haptic)
    {
        if (!pad.B) CalibrationExit=false;
        if (Passenger) { Editing=false; return; }
        bool free=!right.Held && !left.Held;
        bool b=pad.B && !_prevB && free && (Editing || (pad.LB && pad.RB));
        bool a=pad.A && !_prevA && free;
        _prevB=pad.B;
        _prevA=pad.A;
        if (ThirdPerson) { Editing=false; _centerAt=0; return; }
        if (b)
        {
            CalibrationExit=Editing;
            Editing=!Editing;
            _selected=0;
            _noticeUntil=0;
            _hot=-1;

        }
        if (!Editing) return;
        int delta=pad.Look.X>.65f||pad.Right?1:pad.Look.X<-.65f||pad.Left?-1:0;
        if (!_step && delta!=0)
        {
            do _selected=(_selected+Names.Length+delta)%Names.Length;
            while (_selected==4 && !HasNightVision);
        }
        _step=delta!=0;
        var h=_selected==6?left:right;
        if (!h.Valid || !a) return;
        var position=((_selected==6 || _selected==7)?h.Contact:h.Tip)+Offset;
        if (position.Length()>=2f) return;
        if (_selected is >=9 and <=19 or 28)
        {
            _strip=new(position-_cabin.Point(_selected));
            Locations[15]=_cabin.Point(15)+StripShiftBy;
        }
        else Locations[_selected]=position;
        try
        {
            Save();
            _notice="SAVED "+Names[_selected];
            Logging.Info($"Calibrated {_profile} {Names[_selected]}.");
            h.Buzz(haptic);
        }
        catch (Exception ex) { _notice="SESSION ONLY"; Logging.Exception(ex); }
        _noticeUntil=Environment.TickCount64+850;
    }

    internal static InputActionDefinition? ExitAction(CockpitInputHandlerDefinition? d)
        => d?.Interact ?? Action("72e61d01-ce14-41e2-968c-6518a35e5235");
    internal static volatile bool CameraOverride;
    internal static volatile bool HudEnabled=true;
    internal static bool HideFreeHud(bool freeHud,bool menu)=>
        !HudEnabled && !menu && (freeHud || ThirdPerson);
    internal static void ToggleHud()
    {
        HudEnabled=!HudEnabled;
        LevelHover=0;
        ToolbarHover=-1;
        Logging.Info($"HUD enabled={HudEnabled}, external={ThirdPerson}.");
    }
    internal static volatile bool LightsOn,SwitchesVisible;
    private static Vector3 Target(int i)=>Location(i);
    private static bool IsExit(int i)=>i==0 || i==8;
    private static int Level(PilotHand hand)
    {
        if (!HudEnabled || !hand.Valid || hand.Held || !hand.Down || hand.TriggerDown || hand.Curl[1]>.28f) return 0;
        if (ThirdPerson) return ToolbarMirror.Level(hand);
        if (!ToolbarMirror.Visible || Passenger) return 0;
        var normal=_cabin.PanelNormal(15);
        var right=_cabin.StripRight;
        var delta=hand.Tip-Target(15);
        if (Math.Abs(Vector3.Dot(delta,normal))>.045f) return 0;
        return LowerHud.Level(Vector3.Dot(delta,right)/_cabin.StripPitch-.5f,
            Vector3.Dot(delta,Vector3.Cross(normal,right))/_cabin.StripPitch,true);
    }

    internal InputActionDefinition? Step(PilotHand left,PilotHand right,CockpitInputHandlerDefinition? d,ulong haptic)
    {
        _pulse=-1;
        if (_wasExternal!=ThirdPerson)
        {
            _wasExternal=ThirdPerson;
            _hot=ToolbarHover=-1;
            _near=null;
        }
        if (Editing) { LevelHover=0; _hot=ToolbarHover=-1; _near=null; return null; }
        int rightLevel=Level(right),leftLevel=Level(left);
        LevelHover=rightLevel!=0?rightLevel:leftLevel;
        long now=Environment.TickCount64;
        if (ThirdPerson)
        {
            // A free hand points at the head-relative plane. Verify the same
            // target on the trigger edge so a head turn cannot select a neighbour.
            if (!Passenger && _hot>=0 && now>=_next &&
                _near is {Valid:true,Held:false,Down:true,TriggerEdge:true} pressed &&
                ToolbarMirror.Point(pressed)==_hot)
                return Activate(_hot,pressed,d,haptic,now);
            static int Aim(PilotHand hand)=>hand.Valid && !hand.Held && hand.Down &&
                !hand.TriggerDown && hand.Curl[1]<=.28f ? ToolbarMirror.Point(hand) : -1;
            int pointed=Passenger?-1:Aim(right);
            _near=pointed>=0?right:null;
            if (!Passenger && pointed<0 && (pointed=Aim(left))>=0) _near=left;
            _hot=ToolbarHover=pointed;
            return null;
        }
        if (_centerAt!=0 && now>=_centerAt)
        {
            _centerAt=0;
            Interlocked.Exchange(ref Recenter,1);
        }
        // Use the last extended fingertip so trigger curl cannot move the click
        // onto a neighbouring switch. A trigger held on entry is never a click.
        if (_near is {Valid:true,Held:false,Down:true,TriggerEdge:true} finger &&
            _hot>=0 && now>=_next && CanShowSwitch(_hot) &&
            Vector3.Distance(Target(_hot),finger.Previous)<(IsExit(_hot)?.085f:.055f) &&
            Vector3.Distance(finger.AimTip,finger.PreviousAim)<.06f)
            return Activate(_hot,finger,d,haptic,now);
        int hot=-1;
        PilotHand? near=null;
        float best=float.MaxValue;
        void Check(PilotHand h)
        {
            if (!h.Valid || h.Held || !h.Down || h.TriggerDown || h.Curl[1]>.28f) return;
            for(int i=0;i<Names.Length;i++)
            {
                if (!CanShowSwitch(i)) continue;
                Vector3 delta=Target(i)-h.Tip;
                float distance=delta.Length();
                float along=Vector3.Dot(delta,h.PointDirection);
                float axis=(delta-h.PointDirection*along).Length();
                if (distance>(IsExit(i)?.081f:.049f) || along<-.024f) continue;
                float score=distance+.35f*axis;
                if (score>=best) continue;
                best=score; near=h; hot=i;
            }
        }
        if (leftLevel==0) Check(left);
        if (rightLevel==0) Check(right);
        _near=near;
        _hot=hot;
        ToolbarHover=hot is >=9 and <=19 or 28?hot:-1;
        return null;
    }

    private InputActionDefinition? Activate(int hot,PilotHand near,CockpitInputHandlerDefinition? d,ulong haptic,long now)
    {
        _near=null;
        _hot=ToolbarHover=-1;
        _pulse=hot;
        _next=now+170;
        near.Buzz(haptic);
        ButtonSound.Click();
        if (Passenger) return d?.Interact ?? Action("72e61d01-ce14-41e2-968c-6518a35e5235");
        Logging.Info("Cockpit switch "+Names[hot]);
        if (hot==24) { ToggleHud(); return null; }
        if (hot==25) { CameraOverride=!CameraOverride; return null; }
        if (hot==28) return TileInfo.Current.Selected>=0?Action("ae3a28dd-2dcf-48c5-b4f1-83fdedc39ebc"):null;
        if (hot>=9 && hot<20) return Action(Tiles[hot-9]);
        if (hot>=20 && hot<=23)
        {
            var direction=hot switch {20=>Vector3.Up,21=>Vector3.Down,22=>Vector3.Forward,
                _=>Vector3.Backward};
            SetTrim(Trim+direction*.02f);
            try { Save(); } catch(Exception ex) { Logging.Exception(ex); }
            return null;
        }
        if (hot==26) { _centerAt=now+1500; return null; }
        if (hot==27)
        {
            SeatCameraEntry.ManualView();
            return Action("d5f6bd15-9693-413c-a05a-d3a641dd2afd");
        }
        if (d==null) return null;
        return hot switch {0 or 8=>d.Interact,1=>d.ToggleLights,2=>d.ToggleDampeners,3=>d.ToggleParkingBrakes,
            4 when HasNightVision=>d.ToggleNightVision,5=>d.TogglePower,_=>null};
    }

    internal void Draw(PilotModel model,PilotHand left,PilotHand right)
    {
        if (ThirdPerson) return;
        if (Editing)
        {
            var h=_selected==6?left:right;
            model.Caption(new Vector3(0,-.055f,-.50f),Environment.TickCount64<_noticeUntil?_notice:"SET "+Names[_selected],true);
            model.Caption(new Vector3(0,-.08f,-.50f),"A SAVE   B DONE");
            if (h.Valid) model.Caption(((_selected==6||_selected==7)?h.Contact:h.Tip)+Vector3.Up*.025f,Names[_selected]);
            return;
        }
        if (_centerAt!=0)
            model.Caption(new Vector3(0,-.05f,-.5f),"LOOK FORWARD",true,.003f);
        var info=FlightInfo.Current;
        var tiles=TileInfo.Current;
        if (!Passenger && tiles.Page>0 && !ToolbarMirror.Visible)
        {
            model.ToolbarLabel(Target(15),_cabin,tiles.Caption(ToolbarHover),ToolbarHover>=0);
        }
        for (int n=0;n<Names.Length;n++)
        {
            if (!CanShowSwitch(n)) continue;
            bool lit=n switch {1=>LightsOn,2=>info.Dampeners,3=>info.Parking,4=>info.Night,5=>info.Power,
                >=11 and <20=>tiles.Selected==n-11,_=>false};
            if (n==28) lit=tiles.Selected<0;
            if (n==24) lit=HudEnabled;
            if (n==25) lit=CameraOverride;
            if (n is (>=9 and <=19 or 28) && ToolbarMirror.Visible) continue;
            model.Symbol(Target(n),n,n==_hot,lit,info.Power,_cabin);
        }
        if (!Passenger && ParkingShortcut.Notice is { } parking)
            model.Caption(Target(3)+Vector3.Up*.080f+Vector3.Backward*.023f,parking,true,.003f);
        if (_hot>=0 && _hot is not (>=9 and <=19 or 28))
        {
            string msg=_hot switch { 0 or 8=>"EXIT",24=>"HUD",
                25=>CameraOverride?"RESTORE DISPLAY":"EXTERNAL CAMERA",26=>"RECENTER",_=>Names[_hot]};
            model.Caption(Target(_hot)+Vector3.Up*.044f+Vector3.Backward*.023f,msg,true,.003f);
        }
    }
}
