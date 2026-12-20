using Keen.VRage.Library.Mathematics;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

internal sealed record SuitInfo(int Health,int Energy,int Oxygen,int Hydrogen)
{
    internal static volatile SuitInfo? Current;

    internal static int Percent(float value) => float.IsFinite(value)
        ? (int)MathF.Round(Math.Clamp(value,0,1)*100) : -1;
}

// The same narrow instrument sits just above the active display in each cabin.
// On foot the game supplies the original character HUD.
internal sealed class SuitPanel : IDisposable
{
    private const int Width=1280;
    private const uint White=0xfffaf7ef,Cyan=0xfff9dd59,Low=0xff5195ff,Dark=0xf523160e;
    private VROverlay? _panel;
    private Matrix _pose;
    private float _width;
    private SuitInfo? _last;
    private uint[]? _pixels,_stacked;
    private bool _failed,_relative,_pinned;

    internal void Present(TheaterPanel? panel,Matrix origin)
    {
        if (_failed) return;
        var stats=SuitInfo.Current;
        bool seated=MarkerScope.Seated;
        if (stats==null || !seated || ViewPanel.NativeSuitVisible || TheaterInputComponent.MenuVisible ||
            LiveSettings.Open || !CockpitLayout.HudEnabled)
        {
            _panel?.Hide();
            return;
        }
        try
        {
            Matrix pose;
            float width;
            bool external=ViewPanel.External;
            if (external)
            {
                bool pair=!CockpitLayout.Passenger;
                pose=ViewPanel.Pose(origin,false,LowerHud.BarCenter(pair,false),LowerHud.RowY);
                width=LowerHud.BarWidth(pair)*LowerHud.FreePitch;
            }
            else if (!CockpitLayout.ThirdPerson && !CockpitLayout.Passenger)
            {
                var cabin=Cabin.For(CockpitLayout.Seat);
                var normal=cabin.DisplayNormal;
                width=Math.Clamp(cabin.DisplayWidth,.27f,.44f);
                var center=cabin.DisplayCenter+normal*.010f-CockpitLayout.Offset
                    +cabin.DisplayUp*(cabin.DisplayHeight*.5f+width*.048f+.009f);
                pose=Matrix.CreateWorld(center,-normal,cabin.DisplayUp)*origin;
            }
            else
            {
                if (panel==null) { _panel?.Hide(); return; }
                width=panel.Meters*.54f;
                float height=panel.Meters*panel.Size.Y/Math.Max(1,panel.Size.X);
                pose=panel.Transform;
                pose.Translation+=pose.Down*Math.Min(panel.Meters*.235f,height*.305f)
                    +pose.Backward*(panel.Curve==null?.012f:panel.Meters*.045f);
            }
            if (_panel==null)
            {
                _panel=new VROverlay("haxvr.suit","SE2 Suit");
                _panel.BringForward(230);
            }
            if (pose!=_pose || width!=_width || _relative!=external || _pinned!=ViewPanel.Pinned)
            {
                if (!_panel.SetWidth(width) || !_panel.Opacity(external ? LowerHud.Opacity : 1f) ||
                    !_panel.TexelAspect(external?width*208/(640*LowerHud.RowHeight*LowerHud.FreePitch):1) ||
                    !ViewPanel.Position(_panel,pose,!external))
                { _panel.Hide(); return; }
                if (_relative!=external) _last=null;
                _relative=external;
                _pinned=ViewPanel.Pinned;
                _pose=pose; _width=width;
            }
            if (_last!=stats)
            {
                _pixels??=new uint[Width*104];
                Draw(_pixels,stats);
                if (external)
                {
                    _stacked??=new uint[Width*104];
                    StackGauges(_pixels,_stacked);
                    if (!_panel.PanelPixels(_stacked,640,208)) { _panel.Hide(); return; }
                }
                else if (!_panel.PanelPixels(_pixels,Width,104)) { _panel.Hide(); return; }
                _last=stats;
            }
            _panel.Show();
        }
        catch(Exception ex) { _panel?.Hide(); _failed=true; Logging.Exception(ex); }
    }

    internal static void Draw(uint[] pixels,SuitInfo stats)
    {
        Array.Fill(pixels,Dark);
        void Gauge(int x,string label,int value)
        {
            uint color=value is >=0 and <=20 ? Low : Cyan;
            SmoothFont.Draw(pixels,Width,label,x,17,9,White);
            SmoothFont.Draw(pixels,Width,value<0?"--":value+"%",x+143,17,9,color);
            for(int y=74;y<86;y++)
            {
                Array.Fill(pixels,0xff594734u,y*Width+x,278);
                if (value>0) Array.Fill(pixels,color,y*Width+x,value*278/100);
            }
        }
        Gauge(20,"HP",stats.Health);
        Gauge(340,"BAT",stats.Energy);
        Gauge(660,"O2",stats.Oxygen);
        Gauge(980,"H2",stats.Hydrogen);
    }

    internal static void StackGauges(uint[] row,uint[] stacked)
    {
        for(int y=0;y<104;y++)
        {
            Array.Copy(row,y*Width,stacked,y*640,640);
            Array.Copy(row,y*Width+640,stacked,(y+104)*640,640);
        }
    }

    public void Dispose()=>_panel?.Dispose();
}
