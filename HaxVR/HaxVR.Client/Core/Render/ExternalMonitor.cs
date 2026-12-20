using Keen.VRage.Library.Mathematics;
using HaxVR.Client.Patches;
using HaxVR.Client.Wrappers;
using HaxVR.Simulation;
using Valve.VR;
using Vortice.Direct3D12;

namespace HaxVR.Client.Core.Render;

internal sealed record MonitorVelocity(Vector3 Velocity,bool Reverse,long Time)
{
    internal static volatile MonitorVelocity? Current;

    internal static void Publish(Vector3 velocity,bool reverse)
    {
        long now=Environment.TickCount64;
        if (Current==null || now-Current.Time>=33) Current=new(velocity,reverse,now);
    }
}

public partial class VRRenderEngineComponent
{
    // Render a low-rate observer from the neutral cockpit basis. No change to player
    // possession, the game camera mode, the configured LCD, or the pilot's eye poses.
    private readonly VREyeContext _monitorContext=new();
    private readonly VREyeUpscaler _monitorFsr=new(),_monitorDlss=new();
    private VROverlay? _monitor;
    private readonly MonitorVector _vector=new();
    private MatrixD _monitorView;
    private MyRenderView? _monitorHistory;
    private readonly MyTexture?[] _monitorTargets=new MyTexture?[2];
    private int _monitorIndex;
    private long _nextMonitor;
    private bool _newMonitor,_reportedMonitor;
    private bool MonitorEnabled=>_stereo && !LiveSettings.Open && !_walking && !CockpitLayout.ThirdPerson &&
        !CockpitLayout.Passenger && CockpitLayout.CameraOverride && FlightDeck.Current!=null;
    private void RegisterViewResource(object resource)
    {
        if (_eyeContext.Creating || _monitorContext.Creating) return;
        _eyeContext.Register(resource);
        _monitorContext.Register(resource);
    }
    private void FreeMonitor()
    {
        _monitor?.Hide();
        _vector.Hide();
        _newMonitor=false;
        _monitorHistory=null;
        _monitorFsr.Release();
        _monitorDlss.Release();
        _monitorContext.Release();
        for (int i=0;i<2;i++)
        {
            _monitorTargets[i]?.Dispose();
            _monitorTargets[i]=null;
        }
    }
    private void DrawMonitor(MySceneDrawSystem scene,MyTexture target)
    {
        if (!MonitorEnabled) { _monitor?.Hide(); _reportedMonitor=false; _monitorHistory=null; _newMonitor=false; return; }
        long now=Environment.TickCount64;
        if (now<_nextMonitor && _monitorHistory!=null) return;
        _nextMonitor=now+1000/CockpitOptions.Current.CameraRate;
        var settings=MyCoreSystems.Settings;
        bool paused=MyCoreSystems.AnimationIsPaused;
        bool ended=false,context=false,fsr=false,dlss=false;
        try
        {
            int index=1-_monitorIndex;
            var output=_monitorTargets[index];
            var size=target.Resolution;
            if (output==null || output.Resolution!=size)
            {
                output?.Dispose();
                output=_monitorTargets[index]=TheaterScreen.Allocate($"MFD{index}",size);
                _monitorHistory=null;
            }
            MatrixD basis=_centerView.InvViewD;
            Vector3D pos=basis.Translation+basis.Backward*16+basis.Up*6;
            var camera=MatrixD.CreateWorld(pos,Vector3D.Normalize(basis.Translation-pos),basis.Up);
            float near=_centerView.NearClipping;
            // The camera frustum and the physical panel must have the same aspect.
            float aspect=Cabin.For(CockpitLayout.Seat).DisplayAspect;
            var projection=new Matrix(1.65f/aspect,0,0,0,0,1.65f,0,0,0,0,0,-1,0,0,near,0);
            var view=_centerView.CreateCopy();
            view.CopyTemporalState(_monitorHistory);
            view.LastCameraPosition=_monitorHistory?.InvViewD.Translation ?? pos;
            view.SetCameraParameters(camera,projection,near,_centerView.FarClipping,_centerView.VeryFarClipping,_monitorHistory!=null);

            MyCoreSystems.FlushQueues();
            MyCoreSystems.EndDraw();
            ended=true;
            settings.RenderView=view;
            settings.PreviousRenderView=_monitorHistory??view;
            MyIRCacheResources.InvalidateView();
            RightEyeSkipWorkPatch.IsRightEye=true;
            context=true;
            _monitorContext.BeginRightEye();
            _monitorFsr.BeginRightEye(scene.Fsr); fsr=true;
            _monitorDlss.BeginRightEye(scene.Dlss); dlss=true;
            MyCoreSystems.AnimationIsPaused=true;
            MyCoreSystems.BeginDraw();
            ended=false;
            scene.Draw(output.Instance);
            _monitorHistory=settings.RenderView;
            _monitorHistory.OnFrameEnd();
            using var commands=MyCoreSystems.CreateDirectCommandList("CockpitCamera");
            commands.TransitionTo(output,ResourceStates.PixelShaderResource);
            _monitorView=MatrixD.Invert(camera);
            _monitorIndex=index;
            _newMonitor=true;
        }
        catch(Exception e)
        {
            _monitorHistory=null;
            _newMonitor=false;
            _reportedMonitor=false;
            Logging.Error($"External camera stopped for {CockpitLayout.Seat}. Press its button again to retry.");
            CockpitLayout.CameraOverride=false;
            _monitor?.Hide();
            Logging.Exception(e);
        }
        finally
        {
            try
            {
                if (dlss) _monitorDlss.EndRightEye(scene.Dlss);
                if (fsr) _monitorFsr.EndRightEye(scene.Fsr);
                if (context) _monitorContext.EndRightEye();
            }
            finally
            {
                RightEyeSkipWorkPatch.IsRightEye=false;
                MyCoreSystems.AnimationIsPaused=paused;
                settings.RenderView=_centerView;
                settings.PreviousRenderView=_centerPreviousView;
                if (ended) MyCoreSystems.BeginDraw();
            }
        }
    }

    private unsafe void PresentMonitor(ID3D12CommandQueue queue)
    {
        if (!MonitorEnabled) { _monitor?.Hide(); _vector.Hide(); return; }
        if (!CockpitLayout.HudEnabled) _vector.Hide();
        if (!_newMonitor || _monitorTargets[_monitorIndex] is not { } output) return;
        _newMonitor=false;
        _monitor??=new VROverlay("haxvr.cabin.mfd","SE2 External Camera");
        _monitor.SetFlag(VROverlayFlags.IgnoreTextureAlpha,true);
        var data=new D3D12TextureData_t { m_pResource=output.D3DResource.NativePointer,m_pCommandQueue=queue.NativePointer };
        var texture=new Texture_t { eType=ETextureType.DirectX12,eColorSpace=EColorSpace.Auto,handle=(IntPtr)(&data) };
        var cabin=Cabin.For(CockpitLayout.Seat);
        var point=cabin.DisplayCenter-CockpitLayout.Offset;
        var transform=Matrix.CreateWorld(point,-cabin.DisplayNormal,cabin.DisplayUp)*_cockpitOrigin;
        float texelAspect=cabin.DisplayAspect*output.Resolution.Y/output.Resolution.X;
        if (_monitor.SetWidth(cabin.DisplayWidth) && _monitor.TexelAspect(texelAspect) &&
            _monitor.SetTransform(transform) && _monitor.SetTexture(ref texture))
        {
            if (_monitor.Show()) _vector.Present(cabin,transform,_monitorView);
            else _vector.Hide();
            if (!_reportedMonitor)
            {
                Logging.Info($"External camera delivered to {cabin.Name} at {output.Resolution}, limit {CockpitOptions.Current.CameraRate} fps.");
                _reportedMonitor=true;
            }
        }
        else _vector.Hide();
    }
}
