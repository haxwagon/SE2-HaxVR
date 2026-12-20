using HarmonyLib;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Utils;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.FrameData;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace HaxVR.Client.Core.Render;

// Bind the world anchors to the same pooled command buffer as their native
// labels. Never pair the renderer with the simulation's latest frame by time.
internal readonly record struct Anchor(Vector3D World,bool Grid,ResourceHandle Icon,ResourceHandle Arrow);
internal sealed class MarkerAnchors
{
    internal static readonly ConditionalWeakTable<RenderDrawCommandBuffer,MarkerAnchors> Table=new();
    [ThreadStatic] internal static MarkerAnchors? Writing;
    internal readonly List<Anchor> Items=new();

    internal static void Start(ImmediateDrawBatch batch)
    {
        Writing=Table.GetOrCreateValue(batch.CommandBuffer);
        Writing.Items.Clear();
    }
}

[HarmonyPatch(typeof(GPSMarkerHelpers),nameof(GPSMarkerHelpers.DisplayMarker))]
internal static class NavigationAnchor
{
    [HarmonyPrefix]
    private static void Prefix(GPSMarkerHelpers.MarkerDrawSettings settings,ImmediateDrawBatch drawBatch,
        ref MarkerBunch bunch)
    {
        if (MarkerScope.Drawing==null || !MarkerClamp.Gps || bunch.Markers.Count==0 ||
            !MarkerAnchors.Table.TryGetValue(drawBatch.CommandBuffer,out var data)) return;
        ResourceHandle icon=bunch.Markers.Count>1 ? settings.BunchIcon : bunch.Markers[0].Marker.Icon;
        data.Items.Add(new(bunch.AvgWorldPosition,false,icon,settings.ArrowIcon));
    }
}

// Grid labels do not carry an arrow sprite. Share the native navigation
// arrow even in a world with no personal GPS entries.
[HarmonyPatch(typeof(GPSMarkerRenderSessionComponent),"DrawHUDMarkers")]
internal static class NavigationArrow
{
    internal sealed record Sprite(ResourceHandle Icon);
    internal static volatile Sprite? Current;
    private static GPSMarkersSessionComponentDefinition? _source;

    [HarmonyPrefix]
    private static void Prefix(GPSMarkersSessionComponentDefinition ____definition)
    {
        if (____definition==null || ReferenceEquals(_source,____definition)) return;
        _source=____definition;
        Current=new(____definition.ArrowIcon);
    }
}

internal sealed class EyeLabels
{
    internal const string Replayer="Keen.VRage.Render12.UIStage.BatchBase.UIDrawCommandReplayer:";
    [ThreadStatic] internal static EyeLabels? Active;
    private readonly MarkerWindow _window;
    private readonly MatrixD _worldToHead;
    private readonly bool _right;
    private readonly Vector2I _size;
    private List<Anchor>? _anchors;
    private int _next;
    private Vector2 _source,_target;
    private float _scale;
    internal bool DrawText;

    internal EyeLabels(MarkerWindow window,MatrixD worldToHead,bool right,Vector2I size)
    {
        _window=window;
        _worldToHead=worldToHead;
        _right=right;
        _size=size;
    }

    internal void Begin(RenderDrawCommandBuffer buffer)
    {
        _anchors=MarkerAnchors.Table.TryGetValue(buffer,out var group)?group.Items:null;
        _next=0;
        DrawText=false;
    }

    internal bool Image(ref ResourceHandle image,ref BoundingBox2 box,ref Vector2 pivot,ref float rotation)
    {
        DrawText=false;
        if (_anchors==null || _next>=_anchors.Count) return false;
        var anchor=_anchors[_next++];
        var head=Vector3D.Transform(anchor.World,_worldToHead);
        var placement=_window.ForEye(new((float)head.X,(float)head.Y,(float)head.Z),_right);
        if (!placement.Visible) return false;
        if (placement.Arrow)
        {
            if (anchor.Grid)
            {
                if (NavigationArrow.Current is not { } sprite) return false;
                image=sprite.Icon;
            }
            else image=anchor.Arrow;
        }
        else if (!anchor.Grid) image=anchor.Icon;
        _source=box.Center;
        _target=new(placement.UV.X*_size.X,placement.UV.Y*_size.Y);
        float half=_size.Y*placement.Radius*(anchor.Grid && !placement.Arrow?1.35f:1);
        _scale=2*half/Math.Max(1,box.Max.Y-box.Min.Y);
        box=new BoundingBox2(_target-half,_target+half);
        pivot=_target;
        rotation=placement.Rotation;
        DrawText=!anchor.Grid && !placement.Arrow;
        return true;
    }

    internal void Text(ref Vector2 position,ref float scale)
    {
        position=_target+(position-_source)*_scale;
        scale*=_scale;
    }
}

// The cached draw list would reuse the left-eye positions for the right eye.
[HarmonyPatch]
internal static class NavigationReplay
{
    private static MethodBase TargetMethod()=>AccessTools.Method(EyeLabels.Replayer+"Replay");
    [HarmonyPrefix]
    private static void Prefix(RenderDrawCommandBuffer drawCommands)=>EyeLabels.Active?.Begin(drawCommands);
    [HarmonyPostfix]
    private static void Postfix(ref bool isCacheable)
    {
        if (EyeLabels.Active!=null) isCacheable=false;
    }
}

[HarmonyPatch]
internal static class NavigationImage
{
    private static MethodBase TargetMethod()=>AccessTools.Method(EyeLabels.Replayer+"DrawImageExt");
    [HarmonyPrefix]
    private static bool Prefix(ref ResourceHandle image,ref BoundingBox2 destination,ref Vector2 rotationPivot,
        ref float rotation,ref bool ignoreBounds,out BoundingBox2 __state)
    {
        __state=destination;
        if (EyeLabels.Active is not { } eye) return true;
        ignoreBounds=true;
        return eye.Image(ref image,ref destination,ref rotationPivot,ref rotation);
    }

    // The native destination is passed by readonly reference. Leave the
    // original input intact for the other eye and the next submission.
    [HarmonyFinalizer]
    private static void Finalizer(ref BoundingBox2 destination,BoundingBox2 __state)
    {
        if (EyeLabels.Active!=null) destination=__state;
    }
}

[HarmonyPatch]
internal static class NavigationText
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(EyeLabels.Replayer+"DrawString");
        yield return AccessTools.Method(EyeLabels.Replayer+"DrawSubstring");
    }

    [HarmonyPrefix]
    private static bool Prefix(ref Vector2 screenCoord,ref float screenScale,ref bool ignoreBounds)
    {
        if (EyeLabels.Active is not { } eye) return true;
        if (!eye.DrawText) return false;
        ignoreBounds=true;
        eye.Text(ref screenCoord,ref screenScale);
        return true;
    }
}
