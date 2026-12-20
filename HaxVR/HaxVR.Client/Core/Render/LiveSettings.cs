using System.Runtime.InteropServices;
using Keen.VRage.Library.Mathematics;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

internal sealed class LiveSettings : IDisposable
{
    private VROverlay? _panel;
    private CockpitOptions? _before;
    private readonly uint[] _pixels=new uint[W*H*4];
    private const int W=848,H=620;
    private const uint White=0xfff8f3e8, Aqua=0xffe9ce43, Gray=0xffc9b7a5, Dark=0xff21160c, Focus=0xff544123;
    internal static volatile bool Open;
    private int _page,_row,_seat,_guide;
    private bool _f8,_save,_cancel,_dirty;
    private long _repeat;
    private int _direction;
    private bool _waitRelease,_startup;
    private string _notice="";
    private static readonly string[] Pages=["STEREO VR","FLAT SCREEN","SEAT AND HUD","CONTROLS","BUTTON GUIDE"];
    private static readonly string[][] Labels=[
        ["HEADSET PICTURE","MINIMUM DETAIL","VR ON FOOT","VR WHEN SEATED","ENGINEER ARMS","SHOW HANDS","CAMERA REFRESH"],
        ["WIDTH","DISTANCE","VERTICAL OFFSET","CURVATURE","PICTURE QUALITY"],
        ["SEAT TYPE","EYE HEIGHT","RIGHT OFFSET","FORWARD OFFSET","HUD WIDTH","HUD DISTANCE","HUD HEIGHT","FREE TOOLBAR"],
        ["GRIP MODE","BUTTON CLICK","XBOX GAMEPAD","RIGHT STICK","LEFT THROTTLE","THROTTLE CURVE","FALLBACK REACH","FALLBACK DROP","INVERT VERTICAL LOOK"],
        ["SHOW CONTROLS FOR"]
    ];
    private static readonly string[] SeatLabels=["FIGHTER","COCKPIT","FLIGHT SEAT","CONTROL SEAT","PASSENGER"];
    private static readonly string[] Topics=["MENUS","ON FOOT","PASSENGER","FLIGHT","GRIPPING","PANELS","TOOLBARS","BUILDING","PAINT","BLUEPRINTS","INVENTORY","GRIP HELP","LEFT TRIGGER"];
    private static readonly string[][] Help=[
        ["RIGHT TRIGGER CLICK   LEFT GRIP AND TRIGGER","LEFT STICK MOVES CURSOR   A CLICKS","B GOES BACK   MENU PAUSES","LT + VIEW   TEMPORARY VR TOGGLE IN GAME","LT + LEFT STICK CLICK OR F8 FOR VR SETTINGS","IN SETTINGS USE DPAD THEN A SAVE / B UNDO"],
        ["STICKS MOVE/LOOK   CLICK SPRINT/VIEW   LB/RB ROLL","B USE / ENTER   Y TERMINAL   LT+Y TOOLBAR EDITOR","A JUMP / RISE   X DOWN / CROUCH   LT+A JETPACK","LT+LEFT LIGHTS   LT+RIGHT DAMPENERS","RT USE / PLACE   LT+RT REMOVE","DPAD L/R TOOL   UP/DOWN TOOLBAR"],
        ["LT+B TO LEAVE THE SEAT","OR HOLD GRIP AND POINT TO EXIT","PRESS TRIGGER WHEN EXIT LIGHTS UP","MENU PAUSE    VIEW INVENTORY","ADJUST THIS SEAT ON SEAT AND HUD"],
        ["LT+B EXIT   Y TERMINAL   LT+Y TOOLBAR EDITOR","LT+UP FIGHTER NV   LT+DOWN PARK","LB / RB ROLL   RIGHT STICK CLICK VIEW","LEFT STICK HOLD BOOST   ANY GRIP","THROTTLE FREE   A RISE   X DESCEND","LT+LEFT LIGHTS   LT+RIGHT DAMPENERS"],
        ["RIGHT STICK STEERS   TWIST TO ROLL","THROTTLE FREE   A RISE   X DESCEND","RT PRIMARY   HOLD LT AND PRESS RT SECONDARY","THROTTLE GRABBED   HOLD LT TO BRAKE ALL AXES","LT+UP FIGHTER NV   LT+DOWN PARK   Y TERMINAL","TAP GRIP TO TOGGLE   HOLD FOR TEMPORARY GRAB"],
        ["HOLD GRIP AWAY FROM THE STICKS TO POINT","HIGHLIGHT A BUTTON THEN TAP TRIGGER","HUD BUTTON OR LT + RIGHT STICK CLICK","CAMERA SWITCHES THE EXTERNAL FEED","FREE HANDS AND BOTH BUMPERS PLUS B TO MAP","A SAVES A CONTACT   B FINISHES"],
        ["DPAD LEFT / RIGHT CHANGES TOOL","DPAD UP PREVIOUS / DOWN NEXT TOOLBAR","LT+X EMPTY HANDS   LT+Y TOOLBAR EDITOR","LT+LEFT LIGHTS   LT+RIGHT DAMPENERS","FLIGHT   LT+UP FIGHTER NV   LT+DOWN PARK","OUT OF RANGE   PARK TOGGLES AUTO LOCK"],
        ["HOLD LEFT GRIP WITH A BLOCK SELECTED","DPAD UP/DOWN PITCH   LEFT/RIGHT YAW","LB / RB ROLL THE BLOCK","RIGHT STICK UP FARTHER   DOWN CLOSER","FLICK RIGHT STICK LEFT/RIGHT FOR VARIANT","X SYMMETRY   Y SET PLANE   HOLD A COLORS"],
        ["BLOCK PREVIEW   LEFT GRIP + HOLD A FOR COLORS","RT PLACE   LT+RT REMOVE","EXISTING BLOCKS   EQUIP THE PAINT TOOL","RT PAINT   LT+RT SAMPLE COLOR","LEFT GRIP + A FOR THE PAINT MENU","LEFT GRIP + DPAD LEFT/RIGHT CYCLES COLORS"],
        ["HOLD RIGHT GRIP ON FOOT","X COPY GRID   A PASTE PREVIEW","Y BLUEPRINTS   B CANCEL PREVIEW","RIGHT STICK CLICK   CAPTURE BLUEPRINT","LEFT GRIP ADJUSTS PREVIEW   RT CONFIRMS","RELEASE BUTTONS BEFORE SWITCHING GRIPS"],
        ["VIEW INVENTORY   LB / RB CHANGE TABS","LT + LB / RB FOR SUBTABS","RIGHT STICK UP / DOWN SCROLLS","RT CLICK OR DRAG   A ALSO CLICKS","HOLD X FOR 10   Y FOR 100   BOTH FOR 1000","B BACK"],
        ["HOLD A GRIP ON FOOT FOR CONTROLS","LEFT GRIP   BUILD OR PAINT","RIGHT GRIP   COPY OR BLUEPRINTS","RELEASE BOTH FOR THE NORMAL BUTTON GUIDE","TAP A GRIP TO BRING THE GUIDE BACK"],
        ["HOLD LT   X EMPTY HANDS   R STICK CLICK HUD","LEFT STICK CLICK SETTINGS   VIEW TOGGLE VR","DPAD LEFT LIGHTS   RIGHT DAMPENERS","RT SECONDARY   A JETPACK ON FOOT","B EXIT SEAT   Y TOOLBAR EDITOR","FLIGHT   DPAD UP FIGHTER NV   DOWN PARK"]
    ];
    private static readonly int[] Rates=[2,4,8];
    private static readonly int[] Eye=[0,1600,1920,2160,2304,2560,2880];
    private static readonly int[] Pixels=[0,1280,1600,1920,2560,3200,3440,3840,4096];
    private static readonly int[] Floors=[0,60,70,80,85,90,95,100];
    private static readonly string[] Modes=["TapHold","Hold","Toggle","Off"];

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);

    private VRRenderEngineComponent.Origin? _placedAt;
    private float _placedDistance;
    internal bool Tick(PilotPad pad,VRRenderEngineComponent.Origin? origin,bool seated)
    {
        try
        {
            if (!_startup)
            {
                _startup=true;
                Logging.Info("VR Settings ready. Press F8 or LT + left stick click.");
            }
            if (_before!=null && origin!=null && (_placedAt!=origin || _placedDistance!=CockpitOptions.Current.ScreenDistance))
                Place(origin);
            return Input(pad,origin,seated);
        }
        catch(Exception ex)
        {
            Logging.Exception(ex);
            if (_before!=null) CockpitOptions.Current=_before;
            _before=null;
            Open=false;
            _panel?.Hide();
            return false;
        }
    }

    private bool Place(VRRenderEngineComponent.Origin origin)
    {
        var pose=origin.Pose;
        float distance=Math.Min(.73f,CockpitOptions.Current.ScreenDistance*.8f);
        pose.Translation+=pose.Forward*distance;
        if (!_panel!.SetWidth(distance*.88f) || !_panel.SetTransform(pose)) return false;
        _placedAt=origin;
        _placedDistance=CockpitOptions.Current.ScreenDistance;
        return true;
    }

    private bool Input(PilotPad pad,VRRenderEngineComponent.Origin? origin,bool seated)
    {
        long now=Environment.TickCount64;
        GetWindowThreadProcessId(GetForegroundWindow(),out uint pid);
        bool Key(int key)=>pid==Environment.ProcessId && GetAsyncKeyState(key)<0;
        bool f=Key(119), open=(f && !_f8) || pad.SettingsClick;
        _f8=f;
        bool save=pad.A || Key(13), cancel=pad.B || Key(8);
        bool accept=save && !_save, back=cancel && !_cancel;
        _save=save; _cancel=cancel;
        if (_waitRelease)
        {
            _waitRelease=save || cancel || pad.LS || f || pad.Move.LengthSquared()>.09f;
            return true;
        }
        if (_before==null)
        {
            if (!open || origin==null) return false;
            _panel??=new VROverlay("haxvr.settings","HaxVR Settings");
            _panel.BringForward();
            if (!Place(origin)) return false;
            _before=CockpitOptions.Current;
            Open=true;
            _seat=seated?CockpitOptions.SeatIndex(CockpitLayout.Seat):0;
            _guide=seated?(CockpitLayout.Passenger?2:3):1;
            _notice="";
            _direction=0;
            _dirty=true;
            Logging.Info("Opened in-game VR settings.");
        }
        else if (open || accept || back)
        {
            if (back) CockpitOptions.Current=_before;
            else
            {
                try
                {
                    CockpitOptions.Current.Save();
                }
                catch(Exception e)
                {
                    _notice="SAVE FAILED   B TO CANCEL";
                    Logging.Exception(e);
                    Draw();
                    return true;
                }
            }
            _before=null;
            Open=false;
            _panel!.Hide();
            _waitRelease=true;
            Logging.Info(back?"Cancelled VR settings.":"Saved VR settings.");
            return true;
        }
        else
        {
            int d=pad.Up || pad.Move.Y>.65f || Key(38)?1:pad.Down || pad.Move.Y<-.65f || Key(40)?2:
                pad.Left || pad.Move.X<-.65f || Key(37)?3:pad.Right || pad.Move.X>.65f || Key(39)?4:0;
            if (d!=0 && (d!=_direction || now>=_repeat))
            {
                _repeat=now+(d!=_direction?420:155);
                int delta=d is 1 or 3?-1:1;
                if (d<=2) _row=Wrap(_row+delta,Labels[_page].Length+1);
                else if (_row==0) _page=Wrap(_page+delta,Pages.Length);
                else
                {
                    var c=CockpitOptions.Current.Copy();
                    Value(c,_page,_row-1,delta);
                    CockpitOptions.Current=c;
                }
                _dirty=true;
            }
            _direction=d;
        }
        if (_dirty) Draw();
        return true;
    }

    private static int Wrap(int i,int n)=>(i%n+n)%n;
    private string Value(CockpitOptions c,int page,int row,int d)
    {
        string Units(ref float v,int lo,int hi,int step=1,string unit=" CM")
        {
            int i=Math.Clamp((int)MathF.Round(v*100)+d*step,lo,hi);
            if (d!=0) v=i*.01f;
            return i+unit;
        }
        string Toggle(ref bool v) { if (d!=0) v=!v; return v?"ON":"OFF"; }
        string Pick(ref int v,int[] choices,string[] names)
        {
            if (d!=0) v=choices[Wrap(Array.IndexOf(choices,v)+d,choices.Length)];
            int index=Array.IndexOf(choices,v);
            return index<0?"CUSTOM":names[index];
        }
        if (page==3 && row==0)
        {
            if (d!=0) c.Grip=Modes[Wrap(Array.IndexOf(Modes,c.Grip)+d,Modes.Length)];
            return c.Grip=="TapHold"?"TAP / HOLD":c.Grip.ToUpperInvariant();
        }
        if (page==4)
        {
            _guide=Wrap(_guide+d,Topics.Length);
            return Topics[_guide];
        }
        if (page==2 && row==0)
        {
            _seat=Wrap(_seat+d,SeatLabels.Length);
            return SeatLabels[_seat];
        }
        ref var seat=ref c.Edit(_seat);
        if (page==2 && row==7)
        {
            if (d!=0) c.PinToolbar=!c.PinToolbar;
            return c.PinToolbar?"PIN FORWARD":"FOLLOW HEAD";
        }
        if (page==3 && row==5)
        {
            if (d!=0) c.ProgressiveThrottle=!c.ProgressiveThrottle;
            return c.ProgressiveThrottle?"PROGRESSIVE":"LINEAR";
        }
        if (page==3 && row is 3 or 4)
        {
            ref int percent=ref (row==3?ref c.RightSensitivity:ref c.LeftSensitivity);
            if (d!=0) percent=Math.Clamp(percent+d*10,50,300);
            return percent+"%";
        }
        return (page,row) switch {
            (0,0)=>Pick(ref c.EyeWidth,Eye,["MATCH GAME","FASTEST","SMOOTH","BALANCED","CLEAR","SHARP","SHARPEST"]),
            (0,1)=>Pick(ref c.EyeFloor,Floors,["GAME DECIDES","LIGHTEST","LIGHT","BALANCED","DETAILED","HIGH","VERY HIGH","MAXIMUM"]),
            (0,6)=>Pick(ref c.CameraRate,Rates,["LOW LOAD","BALANCED","SMOOTHER"]),
            (0,2)=>Toggle(ref c.WalkVR),(0,3)=>Toggle(ref c.SeatedVR),
            (0,4)=>Toggle(ref c.NativeArms),(0,5)=>Toggle(ref c.Hands),
            (1,0)=>Units(ref c.ScreenWidth,60,600,10),(1,1)=>Units(ref c.ScreenDistance,50,600,5),
            (1,2)=>Units(ref c.ScreenY,-200,200,5),(1,3)=>Units(ref c.Curvature,0,100,5,"%"),
            (1,4)=>Pick(ref c.ScreenPixels,Pixels,["MATCH GAME","FASTEST","SMOOTH","STANDARD","CLEAR","HIGH","WIDE HD","VERY HIGH","MAXIMUM"]),
            (2,1)=>Units(ref seat.Height,-50,30),(2,2)=>Units(ref seat.Right,-25,25),(2,3)=>Units(ref seat.Forward,-10,35),
            (2,4)=>Units(ref c.Width,60,250,5),(2,5)=>Units(ref c.Distance,60,200,5),(2,6)=>Units(ref c.HudY,-40,40),
            (3,1)=>Toggle(ref c.Sound),(3,2)=>Toggle(ref c.Gamepad),
            (3,6)=>Units(ref c.Reach,20,60),(3,7)=>Units(ref c.Drop,12,55),(3,8)=>Toggle(ref c.InvertLook),_=>""
        };
    }

    private void Fill(int x,int y,int w,int h,uint color)
    {
        for (int r=0;r<2*h;r++) Array.Fill(_pixels,color,2*W*(2*y+r)+2*x,w*2);
    }
    private void Text(string s,int x,int y,int scale,uint color)
        => SmoothFont.Draw(_pixels,W*2,s,x*2,y*2,scale*2,color);
    private void Draw()
    {
        Array.Fill(_pixels,Dark);
        Fill(0,0,W,6,Aqua);
        Text("SE2  /  VR SETTINGS",32,29,5,White);
        Text((_page+1)+" / "+Pages.Length,704,32,4,Aqua);
        for(int i=0;i<=Labels[_page].Length;i++)
        {
            int y=78+i*(_page==3?41:_page==0?44:_page==2?45:51);
            bool selected=i==_row;
            if (selected) { Fill(20,y-6,W-40,39,Focus); Fill(20,y-6,5,39,Aqua); }
            Text(i==0?Pages[_page]:Labels[_page][i-1],44,y+4,4,i==0?Aqua:White);
            string v=i==0?"PAGE":Value(CockpitOptions.Current,_page,i-1,0);
            Text(v,652-v.Length*8,y+4,4,selected?White:Gray);
            if (selected) { Text("<",522,y+4,4,Aqua); Text(">",780,y+4,4,Aqua); }
        }
        if (_page==0)
        {
            Text(StereoQuality.Actual,38,424,3,Aqua);
            Text(StereoQuality.Recommended,38,451,3,Gray);
        }
        if (_page==4)
        {
            var lines=Help[_guide];
            for(int i=0;i<lines.Length;i++) Text(lines[i],42,201+i*43,4,i==0?Aqua:White);
        }
        var c=CockpitOptions.Current;
        string hint=(_page,_row) switch {
            (0,1)=>c.EyeWidth==0?"KEEP WIDESCREEN FOR SWITCHING AND RECORDING":$"RESIZES GAME WINDOW TO {c.EyeWidth} X {c.EyeWidth} IN VR",
            (0,2)=>c.EyeFloor==0?"LET SE2 CHOOSE DETAIL TO KEEP MOTION SMOOTH":$"AT LEAST {c.EyeFloor}% DETAIL   LOWER FOR SMOOTHER VR",
            (0,3) or (0,4)=>"LT + VIEW SWITCHES VR UNTIL YOU SIT OR STAND",
            (0,7)=>$"EXTERNAL CAMERA ONLY   {c.CameraRate} UPDATES PER SECOND",
            (0,_)=>"MATCH GAME KEEPS THE WINDOW SIZE IN VR",
            (1,5)=>c.ScreenPixels==0?"MATCH THE GAME WINDOW WITHOUT RESIZING":$"{c.ScreenPixels} PX WIDE   LIMITED BY THE GAME IMAGE",
            (1,_)=>"PREVIEW THE FLAT SCREEN AS YOU ADJUST IT",
            (2,<=4)=>"POSITION SAVED ONLY FOR "+SeatLabels[_seat],
            (2,8)=>"ON FOOT AND EXTERNAL VIEW   BOTTOM TOOLBAR",
            (2,_)=>"HUD SIZE AND PLACEMENT APPLY TO ALL SEATS",
            (3,4) or (3,5)=>$"FULL INPUT AT {MathF.Round((_row==4?c.RightTravel:c.LeftTravel)*1000)} MM   HIGHER NEEDS LESS MOTION",
            (3,6)=>c.ProgressiveThrottle?"GENTLE NEAR CENTER   FULL POWER AT THE END":"EVEN RESPONSE AFTER THE DEAD ZONE",
            (3,9)=>c.InvertLook?"THUMBSTICK UP LOOKS DOWN ON FOOT AND IN FLIGHT":"THUMBSTICK UP LOOKS UP ON FOOT AND IN FLIGHT",
            (4,_)=>"SELECT SHOW CONTROLS FOR TO BROWSE",
            _=>"GRIP TO POINT   SAME HAND TRIGGER TO CLICK"
        };
        Text(_notice!=""?_notice:hint,38,490,4,Gray);
        Fill(30,535,W-60,2,Focus);
        Text("STICK OR ARROWS     A / ENTER SAVE     B / BACKSPACE UNDO",40,565,3,White);
        if (!_panel!.PanelPixels(_pixels,W*2,H*2)) throw new InvalidOperationException("Unable to draw VR settings");
        _panel.Show();
        _dirty=false;
    }
    public void Dispose() { Open=false; _panel?.Dispose(); }
}
