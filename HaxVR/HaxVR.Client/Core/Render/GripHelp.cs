using Keen.VRage.Library.Mathematics;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

// One non-interactive SteamVR overlay, anchored beside the reticle on the
// current flat display or walking HUD. Only upload new pixels when the page changes.
internal sealed class GripHelp : IDisposable
{
    private readonly GripReminder _reminder=new();
    private VROverlay? _panel;
    private uint[]? _pixels,_strip;
    private GripReminder.Page _shown;
    private TheaterPanel? _anchor;
    private bool _right,_failed;
    private float _alpha=-1;

    internal void Hide()
    {
        _reminder.Reset();
        Conceal();
    }

    private void Conceal()
    {
        if (_shown!=GripReminder.Page.Hidden) _panel?.Hide();
        _shown=GripReminder.Page.Hidden;
        _anchor=null;
    }

    internal void Tick(TheaterPanel? anchor,BuildInput.Mode mode,bool left,bool right,bool layer)
    {
        if (_failed) return;
        try
        {
            var view=_reminder.Sample(mode,left,right,layer,Environment.TickCount64);
            if (view.Card==GripReminder.Page.Hidden || anchor==null || MarkerScope.Seated)
            {
                Conceal();
                return;
            }
            if (_panel==null)
            {
                _panel=new VROverlay("haxvr.controls.hint","SE2 Controls");
                _panel.BringForward(350);
            }
            bool curved=anchor.Curve!=null;
            bool changed=_anchor!=anchor || _right!=view.Right;
            float width=anchor.Meters;
            float height=width*anchor.Size.Y/Math.Max(1,anchor.Size.X);
            float card=GripReminder.CardWidth(width,height,anchor.Cockpit);
            if (changed)
            {
                // A transparent strip shares the screen's entire arc. This works even
                // when SteamVR cannot return coordinates for a curved overlay.
                var pose=anchor.Transform;
                if (!curved) pose.Translation+=pose.Right*(width*(view.Right ? .293f : -.293f));
                pose.Translation+=pose.Up*(height*.065f)+pose.Backward*.025f;
                if (!_panel.SetWidth(curved?width:card) || !_panel.Curve(anchor.Curvature) ||
                    !_panel.SetTransform(pose)) { Conceal(); return; }
                _anchor=anchor;
                _right=view.Right;
            }
            if (_shown!=view.Card || changed)
            {
                _pixels??=new uint[GripReminder.Width*GripReminder.Height*4];
                GripReminder.Draw(view.Card,_pixels);
                bool uploaded;
                if (curved)
                {
                    _strip??=new uint[GripReminder.Span*GripReminder.Height];
                    GripReminder.PlaceCard(_pixels,_strip,view.Right,card/width);
                    uploaded=_panel.PanelPixels(_strip,GripReminder.Span,GripReminder.Height);
                }
                else uploaded=_panel.PanelPixels(_pixels,GripReminder.Width*2,GripReminder.Height*2);
                if (!uploaded) { Conceal(); return; }
            }
            if (_alpha!=view.Alpha && _panel.Opacity(view.Alpha)) _alpha=view.Alpha;
            if (_panel.Show()) _shown=view.Card;
        }
        catch(Exception ex)
        {
            _failed=true;
            Conceal();
            Logging.Exception(ex);
        }
    }

    public void Dispose() { Hide(); _panel?.Dispose(); }
}

internal sealed class GripReminder
{
    internal static float CardWidth(float width,float height,bool stereo)=>
        stereo ? Math.Min(width*.345f,height*.85f) : Math.Min(width*.20f,height*.48f);

    internal const int Span=Width*5;
    internal static void PlaceCard(uint[] pixels,uint[] strip,bool right,float fraction)
    {
        Array.Clear(strip);
        int w=Math.Clamp((int)MathF.Round(fraction*Span),1,Width);
        int h=Math.Max(1,Height*w/Width);
        int left=(int)(Span*(right ? .793f : .207f))-w/2;
        for(int y=0;y<h;y++)
        {
            int src=(y*Height/h)*4*Width;
            int dst=((Height-h)/2+y)*Span+left;
            for(int x=0;x<w;x++) strip[dst+x]=pixels[src+x*2*Width/w];
        }
    }

    internal enum Page { Hidden, Normal, Build, SelectBlock, Paint, Clipboard, Layer }
    internal readonly record struct View(Page Card,bool Right,float Alpha);
    private bool _held,_right;
    private long _released=-1;

    internal void Reset() { _held=false; _released=-1; }

    internal View Sample(BuildInput.Mode mode,bool left,bool right,bool layer,long now)
    {
        if (left || right)
        {
            _held=true;
            _right=right;
            var page=layer?Page.Layer:right?Page.Clipboard:mode switch {
                BuildInput.Mode.Blocks=>Page.Build,BuildInput.Mode.Paint=>Page.Paint,_=>Page.SelectBlock
            };
            return new(page,right,1);
        }
        if (_held) { _held=false; _released=now; }
        long elapsed=now-_released;
        if (_released<0 || elapsed>=1000) return default;
        float t=Math.Clamp((elapsed-500)/500f,0,1);
        return new(Page.Normal,_right,1-t*t*(3-2*t));
    }

    internal const int Width=752,Height=464;
    internal static readonly string[][] Cards=[
        [],
        ["ON FOOT","A / X","RISE / DESCEND","B / Y","USE / TERMINAL","RT / LT+RT","USE / SECONDARY","DPAD L/R","TOOL","DPAD UP/DOWN","TOOLBAR","LT+A / LT+Y","JETPACK / EDITOR","STICK CLICKS","SPRINT / CAMERA","VIEW / MENU","INVENTORY / PAUSE"],
        ["LEFT GRIP   BUILD","DPAD UP/DOWN","PITCH","DPAD L/R","YAW","LB / RB","ROLL BLOCK","STICK UP/DOWN","FARTHER / CLOSER","STICK L/R","VARIANT","HOLD A","COLORS","X / Y","SYMMETRY / SETUP","RT / LT+RT","PLACE / REMOVE"],
        ["LEFT GRIP   BUILD","FIRST","SELECT A BLOCK","DPAD L/R","CHANGE TOOL","DPAD UP/DOWN","CHANGE TOOLBAR","LT+Y","TOOLBAR EDITOR","PAINT TOOL","GRIP FOR COLORS"],
        ["LEFT GRIP   PAINT","DPAD L/R","CYCLE COLOR","A","PAINT MENU","RT","PAINT","LT+RT","SAMPLE COLOR"],
        ["RIGHT GRIP   BLUEPRINTS","X","COPY GRID","A","PASTE PREVIEW","Y","BLUEPRINT LIBRARY","B","CANCEL PREVIEW","R STICK CLICK","CAPTURE BLUEPRINT","RT","CONFIRM","LEFT GRIP","ADJUST PREVIEW"],
        ["LEFT TRIGGER","RT","SECONDARY","A","JETPACK","Y","TOOLBAR EDITOR","X","EMPTY HANDS","DPAD L/R","LIGHTS / DAMPENERS","L STICK CLICK","VR SETTINGS","R STICK CLICK","TOGGLE HUD","VIEW","TOGGLE VR"]
    ];

    internal static void Draw(Page page,uint[] pixels)
    {
        const uint cyan=0xfff8f3e8,accent=0xfff8d755,background=0xed21160c;
        var lines=Cards[(int)page];
        Array.Clear(pixels);
        if (lines.Length==0) return;
        int rows=(lines.Length-1)/2;
        int top=(8-rows)*23;
        void Rect(int x,int y,int w,int h,uint ink)
        {
            for(int r=0;r<2*h;r++) Array.Fill(pixels,ink,(2*y+r)*Width*2+2*x,2*w);
        }
        void Text(string label,int x,int y,int scale,uint ink)
            => SmoothFont.Draw(pixels,Width*2,label,x*2,y*2,scale*2,ink);
        Rect(0,top,Width,82+46*rows,background);
        Rect(0,top,Width,5,accent);
        Text(lines[0],26,top+22,6,cyan);
        for(int i=0;i<rows;i++)
        {
            int y=top+68+46*i;
            Rect(18,y,Width-36,2,0xff473526);
            Text(lines[1+2*i],26,y+11,5,accent);
            Text(lines[2+2*i],318,y+11,5,cyan);
        }
    }
}
