using Keen.VRage.Library.Mathematics;
using OpenVRAPI;
using HaxVR.Simulation;
using Valve.VR;

namespace HaxVR.Client.Core.Render;

internal readonly record struct MenuContact(Vector3 Start,Vector3 End,Vector3 Normal);

// Use one tracking-space hit for all three outputs: beam, marker and UI click.
internal sealed class MenuReticle : IDisposable
{
    private VROverlay? _overlay,_beam;
    private bool _failed;
    private bool? _down,_beamDown;
    private float _width;
    internal void Hide() { _overlay?.Hide(); _beam?.Hide(); }
    public void Dispose() { _overlay?.Dispose(); _beam?.Dispose(); }

    private void Beam(MenuContact hit,Vector3 surface,bool down)
    {
        var axis=hit.End-hit.Start;
        float length=axis.Length();
        if (!float.IsFinite(length) || length<.025f || length>12) { _beam?.Hide(); return; }
        axis/=length;
        var center=(hit.Start+hit.End)*.5f;
        TrackedDevicePose_t head=default,game=default;
        var viewer=surface;
        if (OpenVR.Compositor.GetLastPoseForTrackedDeviceIndex(OpenVR.k_unTrackedDeviceIndex_Hmd,
                ref head,ref game)==EVRCompositorError.None && head.bPoseIsValid)
            viewer=head.mDeviceToAbsoluteTracking.ToMatrix().Translation-center;
        // A narrow planar strip turns about the pointing axis to face the eyes.
        var up=Vector3.Cross(viewer,axis);
        if (up.LengthSquared()<1e-7f)
            up=Vector3.Cross(MathF.Abs(axis.Y)<.95f?Vector3.Up:Vector3.Right,axis);
        up=Vector3.Normalize(up);
        var pose=Matrix.CreateWorld(center,-Vector3.Cross(axis,up),up);
        if (_beam==null)
        {
            _beam=new VROverlay("haxvr.menu.beam","SE2 Menu Pointer");
            _beam.BringForward(590);
        }
        if (_beamDown!=down)
        {
            if (!_beam.PanelPixels(BeamPixels(down),1024,5)) { _beam.Hide(); return; }
            _beamDown=down;
        }
        if (_beam.SetWidth(length) && _beam.SetTransform(pose)) _beam.Show();
        else _beam.Hide();
    }

    internal void Show(TheaterPanel panel,Vector2 point,bool down,MenuContact? contact)
    {
        if (_failed) return;
        try
        {
            if (_overlay==null)
            {
                _overlay=new VROverlay("haxvr.menu.target","SE2 Menu Target");
                _overlay.BringForward(600);
            }
            if (_down!=down)
            {
                if (!_overlay.PanelPixels(Draw(down),64,64)) { Hide(); return; }
                _down=down;
            }
            var pose=panel.Transform;
            if (contact is { } hit)
            {
                var normal=hit.Normal;
                if (normal.LengthSquared()<.01f) normal=pose.Backward;
                normal=Vector3.Normalize(normal);
                if (Vector3.Dot(normal,hit.Start-hit.End)<0) normal=-normal;
                // Seat the ring just in front of the tangent plane. Do not
                // reconstruct the depth of a curved screen from cursor UVs.
                pose=Matrix.CreateWorld(hit.End+normal*.012f,-normal,pose.Up);
                Beam(hit,normal,down);
            }
            else
            {
                _beam?.Hide();
                float x=point.X/panel.Size.X-.5f;
                float y=(panel.Size.Y*.5f-point.Y)/panel.Size.X;
                var mid=panel.Curve?.Midline(x+.5f) ?? pose.Translation+pose.Right*(x*panel.Meters);
                pose.Translation=mid+pose.Up*(y*panel.Meters)+pose.Backward*.015f;
            }
            float width=Math.Clamp(panel.Meters*.015f,.014f,.042f);
            if (_width!=width)
            {
                if (!_overlay.SetWidth(width)) { Hide(); return; }
                _width=width;
            }
            if (_overlay.SetTransform(pose)) _overlay.Show(); else Hide();
        }
        catch(Exception ex) { _failed=true; Hide(); Logging.Exception(ex); }
    }

    internal static uint[] Draw(bool down)
    {
        var pixels=new uint[64*64];
        for(int i=0;i<pixels.Length;i++)
        {
            float x=i%64-31.5f,y=i/64-31.5f;
            float d=MathF.Sqrt(x*x+y*y);
            float s=Math.Min(d-5,Math.Abs(d-(down?19:23))-3);
            uint ink=down?0x0052bcffu:0x00fff283u;
            uint alpha=(uint)(255*Math.Clamp(4.5f-s,0,1));
            pixels[i]=alpha==0?0:(alpha<<24) | (s<=0?ink:0x00110a06u);
        }
        return pixels;
    }

    internal static uint[] BeamPixels(bool down)
    {
        var pixels=new uint[1024*5];
        uint edge=down?0xa03980ffu:0xa0ffd650u;
        uint core=down?0xff92dbffu:0xfffffff0u;
        for(int i=0;i<5;i++)
            Array.Fill(pixels,i==2?core:i is 1 or 3?edge:0x580c0704u,i*1024,1024);
        return pixels;
    }
}
