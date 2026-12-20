using System.Runtime.InteropServices;
using Keen.VRage.Core.EngineComponents;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Platform;
using Keen.VRage.Core.Systems;
using Keen.VRage.DCS.Annotations;
using Keen.VRage.Input;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Reflection.DependencyInjections;
using Keen.VRage.UI.EngineComponents;
using OpenVRAPI;
using HaxVR.Client.Patches;
using HaxVR.Simulation;
using Valve.VR;

namespace HaxVR.Client.Core.Render;

/// <summary>Drive SE2's own menu input while the flat screen is visible.</summary>
public partial class TheaterInputComponent : EngineComponent
{
    [Before(typeof(FrameUpdateSystem.VRageInputJob))]
    private class PointerUpdate : JobGroup;

    [Service] private readonly IPlatformWindows _platform;
    [Component] private readonly GameInputProcessorComponent _input;
    [Component] private readonly UIEngineComponent _ui;
    [Component] private readonly VRRenderEngineComponent _renderer;
    [Component] private readonly OpenVREngineComponent _vr;

    private readonly VRActiveActionSet_t[] _sets = new VRActiveActionSet_t[1];
    private ulong _rightPose, _leftPose, _rightClick, _leftClick, _leftGrip, _rightGrip;
    private bool _active, _left, _held, _pointing, _loggedPointer;
    private readonly PilotPad _pad = new();
    private readonly LiveSettings _settings=new();
    private readonly GripHelp _help=new();
    internal static volatile bool MenuVisible=true;
    private bool _walk, _usingStick;
    private Vector2 _padPoint;
    private Vector2? _stickAnchor;
    private readonly MenuReticle _reticle=new();
    private bool _moving,_bindingWarning,_clickLogged;
    private long _lastMove;
    private readonly FlightDeck _deck = new();
    private readonly MenuButton _menuLeft=new(),_menuRight=new(),_menuA=new();
    private static readonly Guid ChangeViewAction=new("d5f6bd15-9693-413c-a05a-d3a641dd2afd");

    private static void OnAction(ActionMapping mapping,ControlActivation state)
    {
        if (state==ControlActivation.Start && mapping.Action.Guid==ChangeViewAction)
            SeatCameraEntry.ManualView();
    }

    [Init]
    protected new void Init()
    {
        base.Init();
        _input.ActionDispatched+=OnAction;
        if (!_vr.Ready || OpenVR.Input == null)
            return;

        string path = Path.Combine(Path.GetDirectoryName(typeof(TheaterInputComponent).Assembly.Location)!, "actions.json");
        var input = OpenVR.Input;
        _active = input.SetActionManifestPath(path) == EVRInputError.None &&
            input.GetActionSetHandle("/actions/default", ref _sets[0].ulActionSet) == EVRInputError.None &&
            input.GetActionHandle("/actions/default/in/PointerRight", ref _rightPose) == EVRInputError.None &&
            input.GetActionHandle("/actions/default/in/PointerLeft", ref _leftPose) == EVRInputError.None &&
            input.GetActionHandle("/actions/default/in/InteractPrimary", ref _rightClick) == EVRInputError.None &&
            input.GetActionHandle("/actions/default/in/InteractSecondary", ref _leftClick) == EVRInputError.None;

        if (_active) input.GetActionHandle("/actions/default/in/GrabLeft",ref _leftGrip);
        if (_active) input.GetActionHandle("/actions/default/in/GrabRight",ref _rightGrip);
        if (_active) _pad.Init(_input);
        if (_active) _deck.Init(_input,_leftPose,_rightPose,_leftClick,_rightClick);
        Logging.Info(_active ? "Flat menu controller bindings initialized." : "SteamVR menu bindings unavailable.");
    }

    [Destructor]
    protected void Destroy()
    {
        _input.ActionDispatched-=OnAction;
        _help.Dispose(); _settings.Dispose(); _pad.Release(); _deck.Release(); ReleasePointer(); _reticle.Dispose();
    }

    [DoNotPause]
    [PointerUpdate]
    private void Tick()
    {
        if (!_vr.Ready) { CockpitLayout.LevelHover=0; return; }
        MenuVisible=_platform.Window.ShowCursor;
        StereoQuality.UpdateOutput();
        if (!_active) { CockpitLayout.LevelHover=0; return; }
        var panel = _renderer.Panel;
        if (OpenVR.System == null ||
            OpenVR.Overlay.IsDashboardVisible() || !OpenVR.System.IsInputAvailable() ||
            OpenVR.Input.UpdateActionState(_sets, (uint)Marshal.SizeOf<VRActiveActionSet_t>()) != EVRInputError.None)
        {
            _help.Hide();
            _pad.Release();
            _deck.Release();
            ReleasePointer();
            return;
        }

        _pad.Sample(Pressed(_leftClick));
        if (_settings.Tick(_pad,_renderer.Forward,_renderer.View.Seated))
        {
            _help.Hide();
            _deck.Release();
            _pad.Release();
            ReleasePointer();
            return;
        }
        var viewMode=_renderer.View;
        if (_pad.VrClick && !MenuVisible && viewMode.Occupant!=null)
        {
            _help.Hide();
            CockpitLayout.LevelHover=0;
            _deck.Release();
            _pad.Release();
            ReleasePointer();
            _renderer.ToggleVR();
            return;
        }
        if (viewMode.OnFoot && (panel is { Cockpit: false } || viewMode.Stereo) && !_platform.Window.ShowCursor && _renderer.Cockpit == null && CockpitActivation.Active == null)
        {
            ReleasePointer();
            if (!_walk) { _deck.Release(); _pad.Release(); _walk=true; }
            bool gripLeft=_leftGrip!=0 && Pressed(_leftGrip);
            bool gripRight=_rightGrip!=0 && Pressed(_rightGrip);
            int level=0;
            // Walking has no PilotHand. Its controller poses are in tracking space.
            if (viewMode.Stereo && ViewPanel.Active && ToolbarMirror.Tracking is { } view)
            {
                bool Over(ulong handle)
                {
                    InputPoseActionData_t data=default;
                    return OpenVR.Input.GetPoseActionDataRelativeToNow(handle,ETrackingUniverseOrigin.TrackingUniverseStanding,
                        0,ref data,(uint)Marshal.SizeOf<InputPoseActionData_t>(),0)==EVRInputError.None &&
                        data.bActive && data.pose.bPoseIsValid &&
                        ToolbarMirror.Project(data.pose.mDeviceToAbsoluteTracking.ToMatrix(),view.Inverse,out var cell) &&
                        LowerHud.Level(cell.X,cell.Y,false)==LowerHud.Suit;
                }
                if (Over(_rightPose) || Over(_leftPose)) level=LowerHud.Suit;
            }
            CockpitLayout.LevelHover=level;
            var mode=_pad.Walk(Pressed(_rightClick),gripLeft,gripRight);
            _help.Tick(panel,mode,gripLeft,gripRight,_pad.Layer);
            return;
        }
        if (_walk) { CockpitLayout.LevelHover=0; _help.Hide(); _pad.Release(); _walk=false; }

        var cockpit=_renderer.Cockpit;
        if (viewMode.Seated && !MenuVisible && (CockpitLayout.Passenger || CockpitActivation.Active!=null) &&
            (viewMode.Stereo ? cockpit!=null && panel is not { Cockpit: false } : cockpit==null))
        {
            ReleasePointer();
            _deck.Tick(cockpit,CockpitActivation.Active,_pad,cockpit==null && Pressed(_rightClick));
            return;
        }
        _deck.Release();
        if (panel == null || !_platform.Window.ShowCursor)
        {
            _pad.Release();
            ReleasePointer();
            return;
        }

        _pad.MenuKeys(_ui.InputManager.VerticalWheel,_held);
        bool rightEdge=_menuRight.Pressed(Pressed(_rightClick));
        bool leftGrip=_leftGrip!=0 && Pressed(_leftGrip);
        bool leftEdge=_menuLeft.Pressed(Pressed(_leftClick),leftGrip);
        bool aPress=_menuA.Pressed(_pad.MenuClick);
        bool right=_menuRight.Held,left=_menuLeft.Held,a=_menuA.Held;
        if (!_held) _left=leftEdge || (leftGrip && !rightEdge);

        var position = Hit(panel, _left ? _leftPose : _rightPose,out var contact);
        if (position == null && !_held && !left && !right && leftGrip)
        {
            position = Hit(panel, _left ? _rightPose : _leftPose,out contact);
            if (position != null)
                _left = !_left;
        }

        long now = Environment.TickCount64;
        float dt = Math.Clamp((now-_lastMove)*.001f, .001f, .05f);
        _lastMove=now;
        var stick=_pad.Move;
        if (rightEdge || leftEdge) _usingStick=false;
        if (stick.LengthSquared()>.04f && !left && !right)
        {
            if (!_usingStick) _padPoint = position ?? new Vector2(panel.Size.X*.5f,panel.Size.Y*.5f);
            _usingStick=true;
            _stickAnchor=position;
            _padPoint.X=Math.Clamp(_padPoint.X+stick.X*panel.Size.Y*dt,0,panel.Size.X-1);
            _padPoint.Y=Math.Clamp(_padPoint.Y-stick.Y*panel.Size.Y*dt,0,panel.Size.Y-1);
        }
        else if (_usingStick && !_held && !a && position is { } hit &&
                 (_stickAnchor==null || (hit-_stickAnchor.Value).LengthSquared()>panel.Size.X*panel.Size.X*.000625f))
            _usingStick=false;
        if (_usingStick)
        {
            _padPoint.X=Math.Clamp(_padPoint.X,0,panel.Size.X-1);
            _padPoint.Y=Math.Clamp(_padPoint.Y,0,panel.Size.Y-1);
            position=_padPoint;
        }

        if (position is not { } point)
        {
            ReleasePointer(inMenu:true);
            return;
        }

        if (!_loggedPointer)
        {
            _loggedPointer = true;
            Logging.Info("SteamVR menu pointer reached the flat screen.");
        }

        bool moveBound=SimulatedBinding.Available(_input,_ui.InputManager.CursorMove);
        bool clickBound=SimulatedBinding.Available(_input,_ui.InputManager.CursorButton1);
        if ((!moveBound || !clickBound) && !_bindingWarning)
        {
            Logging.Info($"Menu cursor mappings: movement {moveBound}, click {clickBound}.");
            _bindingWarning=true;
        }
        _pointing=true;
        // SE2 consumes viewport pixels and applies its own UI scale. In stereo
        // the square HUD and the desktop mirror can have different aspect ratios.
        GameFormPatch.CursorPosition=point;
        _renderer.SetCursor(point);
        if (moveBound) _input.Hold(_ui.InputManager.CursorMove,point);
        else if (_moving) _input.Release(_ui.InputManager.CursorMove);
        _moving=moveBound;
        bool down = clickBound && (_held ? (a || (_left ? left : right)) : (aPress || (_left ? leftEdge : rightEdge)));
        _reticle.Show(panel,point,down,_usingStick?null:contact);
        if (down != _held)
        {
            _held = down;
            if (down)
            {
                _input.Hold(_ui.InputManager.CursorButton1);
                if (!_clickLogged)
                {
                    Logging.Info($"Sent menu click at {point} in viewport {panel.Size}, desktop {_platform.Window.ClientSize}.");
                    _clickLogged=true;
                }
            }
            else
                _input.Release(_ui.InputManager.CursorButton1);
        }
    }

    private void ReleasePointer(bool inMenu=false)
    {
        if (!inMenu) { _pad.ResetMenu(); _menuLeft.Reset(); _menuRight.Reset(); _menuA.Reset(); _clickLogged=false; }
        _usingStick=false;
        if (!_pointing)
            return;

        if (_held)
            _input.Release(_ui.InputManager.CursorButton1);

        if (_moving) _input.Release(_ui.InputManager.CursorMove);
        _moving=false;
        _reticle.Hide();
        GameFormPatch.CursorPosition = null;
        _renderer.SetCursor(null);
        _held = false;
        _pointing = false;
    }

    internal static bool Pressed(ulong handle)
    {
        InputDigitalActionData_t action = default;
        return OpenVR.Input.GetDigitalActionData(handle, ref action, (uint)Marshal.SizeOf<InputDigitalActionData_t>(),
            OpenVR.k_ulInvalidInputValueHandle) == EVRInputError.None && action.bActive && action.bState;
    }

    private static Vector2? Hit(TheaterPanel panel, ulong handle,out MenuContact? contact)
    {
        contact=null;
        InputPoseActionData_t data = default;
        if (OpenVR.Input.GetPoseActionDataRelativeToNow(handle, ETrackingUniverseOrigin.TrackingUniverseStanding,
            0, ref data, (uint)Marshal.SizeOf<InputPoseActionData_t>(), OpenVR.k_ulInvalidInputValueHandle)
            != EVRInputError.None || !data.bActive || !data.pose.bPoseIsValid)
            return null;

        var ray = data.pose.mDeviceToAbsoluteTracking.ToRay();
        if (panel.Curve is { } curve)
        {
            var point=curve.Intersect(ray,panel.Transform,panel.Size,panel.Meters,out var end,out var normal);
            if (point!=null) contact=new MenuContact(ray.Position,end,normal);
            return point;
        }
        var plane = panel.Transform;
        float facing = Vector3.Dot(ray.Direction, plane.Backward);
        if (facing >= -0.001f)
            return null;

        float distance = Vector3.Dot(plane.Translation - ray.Position, plane.Backward) / facing;
        if (distance <= 0)
            return null;

        var endpoint=ray.Position+ray.Direction*distance;
        contact=new MenuContact(ray.Position,endpoint,plane.Backward);
        var offset=endpoint-plane.Translation;
        var size = panel.Size;
        float scale = size.X / panel.Meters;
        float x = size.X * 0.5f + Vector3.Dot(offset, plane.Right) * scale;
        float y = size.Y * 0.5f - Vector3.Dot(offset, plane.Up) * scale;
        return x >= 0 && y >= 0 && x < size.X && y < size.Y ? new Vector2(x, y) : null;
    }
}

internal sealed record TheaterPanel(Matrix Transform, Vector2I Size, float Meters, bool Cockpit, VROverlay? Curve,float Curvature);
