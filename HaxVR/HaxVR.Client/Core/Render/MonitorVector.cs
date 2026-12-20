using Keen.VRage.Library.Mathematics;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

// Keep up to four small sprites. Movement changes only the overlay transform.
internal sealed class MonitorVector : IDisposable
{
    private readonly VROverlay?[] _sprites=new VROverlay?[4];
    private VROverlay? _visible;
    private bool _failed;

    internal void Hide()
    {
        _visible?.Hide();
        _visible=null;
    }

    internal void Present(Cabin cabin,Matrix panel,MatrixD view)
    {
        if (_failed) return;
        try
        {
            if (!CockpitLayout.HudEnabled || MonitorVelocity.Current is not { } sample ||
                Environment.TickCount64-sample.Time>500) { Hide(); return; }
            var v=(Vector3)Vector3D.TransformNormal((Vector3D)sample.Velocity,view);
            if (FlightCue.Monitor(v,cabin.DisplayAspect) is not { } cue) { Hide(); return; }
            int index=(cue.Arrow?2:0)+(sample.Reverse?1:0);
            var icon=_sprites[index];
            if (icon==null)
            {
                _sprites[index]=icon=new VROverlay("haxvr.mfd.velocity."+index,"SE2 camera velocity");
                icon.BringForward(180);
                if (!icon.PanelPixels(Sprite(cue.Arrow,sample.Reverse),96,96))
                { _failed=true; Hide(); return; }
            }
            if (_visible!=icon) Hide();
            var xy=cue.Position;
            float angle=cue.Arrow?MathF.Atan2(xy.Y,xy.X):0;
            var pose=Matrix.CreateRotationZ(angle)*panel;
            pose.Translation=panel.Translation+panel.Backward*.001f+
                (panel.Right*xy.X+panel.Up*xy.Y)*cabin.DisplayHeight;
            if (icon.SetWidth(cabin.DisplayHeight*.16f) && icon.SetTransform(pose) && icon.Show())
                _visible=icon;
            else Hide();
        }
        catch(Exception ex) { _failed=true; Hide(); Logging.Exception(ex); }
    }

    private static uint[] Sprite(bool arrow,bool reverse)
    {
        var pixels=new uint[96*96];
        uint color=reverse?0xff2b98f5:0xff75f054;
        for(int y=-48;y<48;y++)
        for(int x=-48;x<48;x++)
        {
            float d=arrow?Math.Max(Math.Abs(x+Math.Abs(y)*1.6f-26)*.53f,Math.Abs(y)-26):
                Math.Min(Math.Abs(MathF.Sqrt(x*x+y*y)-18),
                    Math.Min(Math.Max(Math.Abs(y),Math.Abs(Math.Abs(x)-30)-11),
                        Math.Max(Math.Abs(x),Math.Abs(y+28)-10)));
            pixels[(y+48)*96+x+48]=d<=2.8f?color:d<=5?0xff000000:0;
        }
        return pixels;
    }

    public void Dispose()
    {
        foreach(var sprite in _sprites) sprite?.Dispose();
    }
}
