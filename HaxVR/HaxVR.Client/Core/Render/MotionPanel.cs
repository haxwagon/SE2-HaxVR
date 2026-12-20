using HarmonyLib;
using Keen.VRage.DCS.Accessors;
using Keen.VRage.DCS.Components;
using Keen.VRage.Physics.Data;
using Keen.VRage.Library.Mathematics;
using HaxVR.Client.Wrappers;
using Valve.VR;
using Vortice.Direct3D12;
using Keen.Game2.Client.UI.HUD.Character;
using Keen.Game2.Client.UI.HUD.Movement;
using Keen.Game2.Client.UI.HUD.Flight;
using HaxVR.Simulation;
using System.Runtime.CompilerServices;

namespace HaxVR.Client.Core.Render;

internal sealed record MotionInfo(bool Seated,long Time,string[] Lines)
{
    internal static volatile MotionInfo? Current;

    internal static double? Seconds(int height,float up,float gravity)
    {
        if (height<=0 || !(gravity>0) || !float.IsFinite(gravity) || !float.IsFinite(up)) return null;
        double impact=Math.Sqrt((double)up*up+2d*gravity*height);
        return up<0 ? 2d*height/(impact-up) : (impact+up)/gravity;
    }

    internal static string[] Format(float metresPerSecond,int? altitude,float gravity,float? up)
    {
        var lines=new List<string>(4);
        static string Value(double n,string format)=>n.ToString(format,System.Globalization.CultureInfo.InvariantCulture);
        float speed=metresPerSecond*3.6f;
        if (float.IsFinite(speed) && speed>=.1f)
            lines.Add(Value(speed,speed<10?"0.0":"0")+" KM/H");
        if (altitude is int m && m!=0) lines.Add($"{m} M");
        if (float.IsFinite(gravity) && gravity>0)
        {
            float g=gravity/9.80665f;
            lines.Add((g<.005f?"<0.01":Value(g,"0.00"))+" G");
            if (altitude is int h && up is float v && Seconds(h,v,gravity) is double t)
                lines.Add(Value(t,"0.0")+" S");
        }
        return lines.ToArray();
    }

    internal static void Sample(FlightHUDViewModel flight,bool seated)
    {
        long now=Environment.TickCount64;
        if ((!ViewPanel.Active && !ViewPanel.Mounted) || seated!=MarkerScope.Seated ||
            (Current is { } old && old.Seated==seated && now-old.Time<100)) return;
        var movement=flight.MovementHUDScreenViewModel;
        if (movement==null) return;
        float gravity=flight.Gravity.Length();
        int? altitude=!flight.IsInSpace && flight.MaxAltitude>0 ? flight.Altitude:null;
        float? up=null;
        if (gravity>0 && altitude>0 && !_velocityFailed)
        {
            try
            {
                if (Target?.GetValue(movement) is Entity target && target.Data.TryGet<RigidBodyData>(out var body))
                    up=-Vector3.Dot(body.LinearVelocity,flight.Gravity)/gravity;
            }
            catch(Exception ex) { _velocityFailed=true; Logging.Exception(ex); }
        }
        Current=new(seated,now,Format(movement.Speed,altitude,gravity,up));
    }

    private static bool _velocityFailed;
    private static readonly System.Reflection.PropertyInfo? Target=AccessTools.Property(typeof(MovementHUDScreenViewModel),"TargetEntity");
}

[HarmonyPatch]
internal static class CharacterFlight
{
    private static System.Reflection.MethodBase TargetMethod()=>
        AccessTools.GetDeclaredConstructors(typeof(CharacterHUDScreenViewModel))
            .Single(c=>!c.IsStatic && c.GetParameters().Length==3);

    internal static readonly ConditionalWeakTable<FlightHUDViewModel,object> Instances=new();
    [HarmonyPostfix]
    private static void Postfix(CharacterHUDScreenViewModel __instance)
    {
        if (__instance.FlightHUDViewModel is { } flight) Instances.GetOrCreateValue(flight);
    }
}

[HarmonyPatch(typeof(FlightHUDViewModel),"Update")]
internal static class MovementSample
{
    [HarmonyPostfix]
    private static void Postfix(FlightHUDViewModel __instance)
    {
        if (WalkingHud.Active && CharacterFlight.Instances.TryGetValue(__instance,out _))
            MotionInfo.Sample(__instance,false);
    }
}

// Fixed-size D3D12 textures avoid SteamVR's outstanding raw-image allocation
// limit. Only update changed text and never rewrite a pending upload.
internal sealed class MotionPanel : IDisposable
{
    private const int Width=ToolbarArt.Width,Height=ToolbarArt.Height;
    private readonly uint[] _pixels=new uint[Width*Height];
    private readonly MyTexture?[] _frames=new MyTexture?[2];
    private VROverlay? _panel;
    private ID3D12Resource? _upload;
    private ID3D12Fence? _fence;
    private ulong _submitted;
    private int _front=-1,_pending=-1;
    private ToolbarArt? _shown,_queued;
    private bool _failed,_requested,_mounted;
    private Matrix _pose;
    internal bool Visible { get; private set; }
    private static readonly System.Reflection.MethodInfo Copy=AccessTools.Method(
        "Keen.VRage.Render12.Core.CommandLists.CopyCommandList:CopyTextureRegionD3D");

    internal void Hide()
    {
        _panel?.Hide();
        Visible=_requested=false;
    }

    internal void Prepare(MyCommandList commands,bool captured)
    {
        _requested=captured;
        if (_failed || !captured || _pending>=0 || (_fence!=null && _fence.CompletedValue<_submitted)) return;
        try
        {
            bool seated=MarkerScope.Seated;
            int hover=seated?CockpitLayout.ToolbarHover:-1;
            var info=MotionInfo.Current;
            var lines=CockpitLayout.HudEnabled && info!=null && info.Seated==seated &&
                Environment.TickCount64-info.Time<=600?info.Lines:Array.Empty<string>();
            var tiles=TileInfo.Current;
            bool paired=seated && !CockpitLayout.Passenger;
            int level=CockpitLayout.LevelHover;
            bool levels=CockpitLayout.HudEnabled;
            if (_shown!=null && _shown.Same(tiles,hover,paired,lines,level,levels)) return;
            var art=new ToolbarArt(tiles,hover,paired,lines,level,levels);
            int back=_front==0?1:0;
            var frame=_frames[back]??=TheaterScreen.Allocate("MotionHUD"+back,new(Width,Height));
            if (_upload==null)
            {
                using var device=frame.D3DResource.GetDevice<ID3D12Device>();
                _upload=device.CreateCommittedResource(HeapType.Upload,
                    ResourceDescription.Buffer(Width*Height*4),ResourceStates.GenericRead);
                _fence=device.CreateFence(0,FenceFlags.None);
            }
            art.Draw(_pixels);
            _upload.SetData<uint>(_pixels,0);
            var footprint=new PlacedSubresourceFootPrint {
                Footprint=new SubresourceFootPrint { Format=frame.D3DResource.Description.Format,
                    Width=Width,Height=Height,Depth=1,RowPitch=Width*4 } };
            commands.TransitionTo(frame,ResourceStates.CopyDest);
            Copy.Invoke(commands.Instance,[frame.D3DResource,0,0,0,0,_upload,footprint,null]);
            commands.TransitionTo(frame,ResourceStates.PixelShaderResource);
            _pending=back;
            _queued=art;
        }
        catch(Exception ex) { _failed=true; Hide(); Logging.Exception(ex); }
    }

    internal unsafe void Present(ID3D12CommandQueue queue,Matrix origin)
    {
        if (_failed) return;
        try
        {
            if (_pending>=0)
            {
                queue.Signal(_fence!,++_submitted).CheckError();
                int index=_pending;
                _pending=-1;
                if (_panel==null)
                {
                    _panel=new VROverlay("haxvr.view.motion","SE2 Movement");
                    _panel.BringForward(220);
                    if (!_panel.Opacity(LowerHud.Opacity))
                    { _failed=true; return; }
                }
                var data=new D3D12TextureData_t { m_pCommandQueue=queue.NativePointer,
                    m_pResource=_frames[index]!.D3DResource.NativePointer };
                var texture=new Texture_t { handle=(IntPtr)(&data),eType=ETextureType.DirectX12,
                    eColorSpace=EColorSpace.Auto };
                if (_panel.SetTexture(ref texture))
                {
                    _front=index;
                    _shown=_queued;
                }
                else { Hide(); return; }
            }
            bool mounted=ViewPanel.Mounted;
            if (!_requested || _front<0 || (!ViewPanel.Active && !mounted)) { Hide(); return; }
            var pose=ViewPanel.Pose(origin,mounted,0,Height/(2f*ToolbarArt.Cell)-.5f);
            if ((!Visible || _mounted!=mounted) && !_panel!.SetWidth(12*LowerHud.Spacing(mounted)))
            { Hide(); return; }
            if ((!Visible || _mounted!=mounted || _pose!=pose) && !ViewPanel.Position(_panel!,pose,mounted))
            { Hide(); return; }
            _pose=pose;
            _mounted=mounted;
            Visible=_panel!.Show();
        }
        catch(Exception ex) { _failed=true; Hide(); Logging.Exception(ex); }
    }

    public void Dispose()
    {
        _panel?.Dispose();
        if (_pending>=0 || (_fence!=null && _fence.CompletedValue<_submitted))
            MyCoreSystems.FlushAllQueuesAndWaitCpu();
        _fence?.Dispose();
        _upload?.Dispose();
        foreach(var frame in _frames) frame?.Dispose();
    }
}
