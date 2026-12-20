using System.Runtime.InteropServices;
using HarmonyLib;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.VRage.Input;
using Keen.VRage.Library.Mathematics;
using OpenVRAPI;
using HaxVR.Simulation;
using Valve.VR;

namespace HaxVR.Client.Core.Render;

[HarmonyPatch(typeof(CockpitInputHandlerComponent), nameof(CockpitInputHandlerComponent.Activate))]
internal static class CockpitActivation
{
    internal static volatile CockpitInputHandlerDefinition? Active;
    internal static volatile CockpitInputHandlerComponent? Handler;
    [HarmonyPostfix]
    private static void Postfix(CockpitInputHandlerComponent __instance,CockpitInputHandlerDefinition ____definition)
    {
        Handler=__instance;
        Active=____definition;
    }
}

[HarmonyPatch(typeof(CockpitInputHandlerComponent),"ToggleParkingBrakes")]
internal static class CockpitParkDispatch
{
    [HarmonyPrefix]
    private static void Prefix(CockpitInputHandlerComponent __instance)
    {
        if (ReferenceEquals(__instance,CockpitActivation.Handler)) ParkingShortcut.Confirm();
    }
}

[HarmonyPatch(typeof(CockpitInputHandlerComponent), nameof(CockpitInputHandlerComponent.Deactivate))]
internal static class CockpitDeactivation
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        CockpitActivation.Active=null;
        CockpitActivation.Handler=null;
        ParkingShortcut.Bind(null);
    }
}

internal sealed class PilotHand(int side)
{
    internal readonly int Side = side;
    internal ulong Pointer, Grab, Trigger, Skeleton, Device;
    internal bool Valid, Held, Down, HasTip, Native, TriggerDown, TriggerEdge;
    internal Vector3 RigTip;
    internal Vector3 AimTip,PreviousAim;
    internal Vector3 PointDirection=>Pose.Forward;
    internal Vector3 Contact=>Pose.Translation+Pose.Forward*GripContact.Forward;
    private readonly GripGesture _gesture=new();
    private readonly FingerPress _press=new();
    internal Matrix Pose;
    internal Vector3 Origin, Stick, Tip, Previous;
    internal float Bank, NeutralBank;
    internal readonly float[] Curl = new float[5];
    internal Vector3 Rest => CockpitLayout.Location(Side<0?6:7);
    internal void Reset()
    {
        _press.Reset();
        Valid = Held = Down = HasTip = Native = TriggerDown = TriggerEdge = false;
        _gesture.Reset();
        Stick = Vector3.Zero;
        Bank = 0;
    }

    internal void Bind(string hand, ulong pointer, ulong trigger)
    {
        Pointer = pointer;
        Trigger = trigger;
        OpenVR.Input.GetActionHandle("/actions/default/in/Grab" + hand, ref Grab);
        OpenVR.Input.GetActionHandle("/actions/default/in/Skeleton" + hand + "Hand", ref Skeleton);
        OpenVR.Input.GetInputSourceHandle("/user/hand/" + hand.ToLowerInvariant(), ref Device);
    }

    internal void Buzz(ulong haptic)
    {
        if (haptic != 0 && Device != 0)
            OpenVR.Input.TriggerHapticVibrationAction(haptic, 0, .035f, 115f, .48f, Device);
    }

    internal void Update(Matrix inverse, ulong haptic, bool editing, bool highlighted)
    {
        InputPoseActionData_t data = default;
        InputDigitalActionData_t grab = default;
        if (OpenVR.Input.GetPoseActionDataRelativeToNow(Pointer, ETrackingUniverseOrigin.TrackingUniverseStanding, 0,
            ref data, (uint)Marshal.SizeOf<InputPoseActionData_t>(), 0) != EVRInputError.None || !data.bActive ||
            !data.pose.bPoseIsValid || data.pose.eTrackingResult != ETrackingResult.Running_OK)
        {
            Reset();
            return;
        }

        if (Grab == 0 || OpenVR.Input.GetDigitalActionData(Grab, ref grab,
            (uint)Marshal.SizeOf<InputDigitalActionData_t>(), 0) != EVRInputError.None || !grab.bActive)
        {
            _gesture.Reset();
            grab = default;
        }
        Valid = true;
        Pose = data.pose.mDeviceToAbsoluteTracking.ToMatrix() * inverse;
        Pose.Translation += Pose.Backward * .035f;
        var p = Pose.Translation;
        var cfg = CockpitOptions.Current;
        float bank = MathF.Atan2(-Pose.Right.Y, Pose.Up.Y);
        bool was = Held;
        Held=_gesture.Update(!editing,grab.bState,!CockpitLayout.Passenger && GripContact.Near((Rest-Contact).LengthSquared()),cfg.Grip,Environment.TickCount64);
        if (Held && !was)
        {
            Origin=p;
            NeutralBank=bank;
        }
        Down=grab.bState;
        var delta = p - Origin;
        if (Held && delta.Length() > .32f) { Held = false; _gesture.Reset(); }
        if (Held != was)
        {
            Buzz(haptic);
            Logging.Info($"Hand {Side} grip {Held}");
        }
        float travel=Side<0?cfg.LeftTravel:cfg.RightTravel;
        Stick = Held ? Vector3.Clamp(delta, new Vector3(-travel), new Vector3(travel)) : Vector3.Zero;
        Bank = Held ? Math.Clamp(MathF.IEEERemainder(bank - NeutralBank, 2*MathF.PI), -cfg.RollTravel, cfg.RollTravel) : 0;
        if (Held) Pose.Translation = Rest - Pose.Forward*GripContact.Forward + Vector3.Right*(Side*.029f) + Stick*.08f;
        VRSkeletalSummaryData_t summary = default;
        InputSkeletalActionData_t active = default;
        bool tracked = Skeleton != 0 && OpenVR.Input.GetSkeletalActionData(Skeleton, ref active,
            (uint)Marshal.SizeOf<InputSkeletalActionData_t>()) == EVRInputError.None && active.bActive &&
            OpenVR.Input.GetSkeletalSummaryData(Skeleton, EVRSummaryType.FromDevice, ref summary) == EVRInputError.None;
        bool trigger = TheaterInputComponent.Pressed(Trigger);
        TriggerEdge=trigger && !TriggerDown && HasTip;
        TriggerDown=trigger;
        bool pointing=Down && !Held && !was;
        float tap=_press.Sample(pointing,highlighted,TriggerEdge,trigger,Environment.TickCount64);
        for (int i = 0; i < 5; i++)
        {
            float value = i switch { 0 => summary.flFingerCurl0, 1 => summary.flFingerCurl1, 2 => summary.flFingerCurl2,
                3 => summary.flFingerCurl3, _ => summary.flFingerCurl4 };
            if (!tracked || !float.IsFinite(value)) value = i switch { 0 => .35f, 1 => .02f, _ => .54f };
            if (i==1 && pointing && (_press.Pressing || !trigger)) value=tap;
            else if (i==1 && trigger) value=.86f;
            if (Held || (Down && i != 1)) value = i == 0 ? 1f : i == 1 && !trigger ? .56f : .90f;
            Curl[i] += .46f * (Math.Clamp(value,0,1) - Curl[i]);
        }
        PreviousAim=AimTip;
        AimTip=Pose.Translation+Pose.Forward*.122f+Pose.Up*.032f+Pose.Right*(.013f*Side);
        if (!HasTip || was || Held) PreviousAim=AimTip;
        Previous = Tip;
        Tip = Native ? RigTip : PilotModel.Finger(this,1,null);
        if (!HasTip || was || Held) Previous = Tip;
        HasTip = true;
    }
}

internal sealed class FlightDeck
{
    private readonly PilotHand _left = new(-1), _right = new(1);
    private ulong _haptic;
    private readonly HashSet<InputActionDefinition> _held = new();
    private CockpitFrame? _frame;
    private CockpitInputHandlerDefinition? _definition;
    internal PilotHand Left=>_left;
    internal PilotHand Right=>_right;
    private readonly CockpitLayout _layout=new();
    private readonly LayerClick _exit=new();
    private readonly FaceButtons _lift=new();
    internal readonly ThrottleBrake Brake=new();
    internal bool SwitchesActive=>!_layout.Editing && !CockpitLayout.Passenger && !CockpitLayout.ThirdPerson;
    private InputActionDefinition? _pulse;
    private bool _started;
    private bool _reported;
    internal static FlightDeck? Current;
    private GameInputProcessorComponent _input = null!;

    internal void Init(GameInputProcessorComponent input, ulong lp, ulong rp, ulong lt, ulong rt)
    {
        _input = input;
        _left.Bind("Left",lp,lt);
        _right.Bind("Right",rp,rt);
        OpenVR.Input.GetActionHandle("/actions/default/out/Haptic",ref _haptic);
    }

    internal void Release()
    {
        if (Current == this) Current = null;
        foreach (var key in _held) _input.Release(key);
        _held.Clear();
        _left.Reset();
        _right.Reset();
        _layout.Reset();
        _exit.Reset();
        _lift.Reset();
        Brake.Reset();
        _started=false;
        _pulse=null;
        _frame = null;
        _definition = null;
    }

    private void Axis(InputActionDefinition? key, float amount, bool progressive=false,bool braking=false)
    {
        if (key == null || !SimulatedBinding.Available(_input,key)) return;
        float scale = braking?Math.Clamp(amount,0,1):FlightAxes.Scale(amount,progressive);
        if (scale > 0)
        {
            _input.Hold(key,scale);
            _held.Add(key);
        }
        else if (_held.Remove(key)) _input.Release(key);
    }

    internal void Tick(CockpitFrame? frame, CockpitInputHandlerDefinition? d, PilotPad pad,bool flatTrigger)
    {
        if (_frame != frame || _definition != d) Release();
        _frame = frame;
        _definition = d;
        if (frame!=null)
        {
            if (!_started) { _layout.Reset(); _started=true; }
            _layout.Load();
            _left.Update(frame.Inverse,_haptic,_layout.Editing,_layout.Highlighted(_left));
            _right.Update(frame.Inverse,_haptic,_layout.Editing,_layout.Highlighted(_right));
            _layout.Learn(pad,_left,_right,_haptic);
        }
        if (!_reported && (_left.Valid || _right.Valid))
        {
            Logging.Info($"Cockpit controls active. Grip mode {CockpitOptions.Current.Grip}.");
            _reported = true;
        }
        var options=CockpitOptions.Current;
        var move = _left.Stick / options.LeftTravel;
        var look = _right.Stick / options.RightTravel;
        float roll=_right.Bank/options.RollTravel;
        if (!_layout.Editing)
        {
            if (!_left.Held) { move.X=pad.Move.X; move.Z=-pad.Move.Y; }
            if (!_right.Held) { look.X=pad.Look.X; look.Z=pad.Pitch; }
            roll=FlightAxes.Roll(roll,pad.LB,pad.RB);
            var lift=_lift.Sample(pad.A,false,pad.X,pad.Layer);
            move.Y=FlightAxes.Lift(move.Y,_left.Held,lift.PlainA,lift.HoldX && pad.Descend);
        }
        else _lift.Reset();
        if (!CockpitLayout.Passenger && d!=null)
        {
            move=Brake.Apply(move,_left.Held && !_layout.Editing,_left.TriggerDown,Environment.TickCount64);
            bool curve=_left.Held && options.ProgressiveThrottle;
            Axis(d.MoveForward,-move.Z,curve,Brake.Active); Axis(d.MoveBack,move.Z,curve,Brake.Active);
            Axis(d.MoveLeft,-move.X,curve,Brake.Active); Axis(d.MoveRight,move.X,curve,Brake.Active);
            Axis(d.MoveUp,move.Y,curve,Brake.Active); Axis(d.MoveDown,-move.Y,curve,Brake.Active);
            Axis(d.LookRight,look.X); Axis(d.LookLeft,-look.X);
            Axis(d.LookDown,-look.Z); Axis(d.LookUp,look.Z);
            Axis(d.RollRight,roll); Axis(d.RollLeft,-roll);
        }
        else Brake.Reset();
        if (_pulse!=null && _held.Remove(_pulse)) _input.Release(_pulse);
        _pulse=frame==null ? null : _layout.Step(_left,_right,d,_haptic);
        bool exit=_exit.Sample(pad.Layer,pad.B);
        if (!_layout.Editing && !_layout.CalibrationExit && exit)
            _pulse??=CockpitLayout.ExitAction(d);
        if (_pulse!=null)
        {
            if (!SimulatedBinding.Available(_input,_pulse))
                Logging.Info($"Ignored unbound cabin action {_pulse}.");
            else
            {
                if (_layout.PageDirection!=0) _input.Hold(_pulse,_layout.PageDirection);
                else _input.Hold(_pulse,true);
                _held.Add(_pulse);
            }
        }
        if (_layout.Editing || _layout.CalibrationExit) pad.Release();
        else if (CockpitLayout.Passenger) pad.Ride();
        else pad.Fly(_left,_right,Brake.Active,frame==null,flatTrigger);
        Current = frame==null ? null : this;
    }

    internal void Draw(PilotModel model)
    {
        _layout.Draw(model,_left,_right);
        model.Control(_left);
        model.Control(_right);
    }
}
