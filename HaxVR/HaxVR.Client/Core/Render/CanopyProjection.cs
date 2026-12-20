using System.Reflection;
using HarmonyLib;
using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.VRage.Library.Mathematics;
using OpenVRAPI;
using Valve.VR;
using Numerics=System.Numerics;

namespace HaxVR.Client.Core.Render;

internal sealed record MarkerView(MarkerWindow Window,Matrix InverseHead)
{
    internal static volatile MarkerView? Current;

    internal static unsafe EyeWindow Read(EVREye eye)
    {
        float l=0,r=0,b=0,t=0;
        OpenVR.System.GetProjectionRaw(eye,ref l,ref r,ref b,ref t);
        if (!(l<0 && r>0 && b<0 && t>0)) throw new InvalidOperationException("Invalid SteamVR eye projection");
        var m=Matrix.Invert(OpenVR.System.GetEyeToHeadTransform(eye).ToMatrix());
        var inverse=new Numerics.Matrix4x4(m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,
            m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44);
        var mesh=OpenVR.System.GetHiddenAreaMesh(eye,EHiddenAreaMeshType.k_eHiddenAreaMesh_Standard);
        Numerics.Vector2[] hidden=mesh.pVertexData!=IntPtr.Zero && mesh.unTriangleCount is >0 and <65536
            ? new ReadOnlySpan<Numerics.Vector2>((void*)mesh.pVertexData,(int)mesh.unTriangleCount*3).ToArray() : [];
        return new(inverse,l,r,b,t,hidden);
    }

    internal Vector3 Project(CameraComponent camera,Vector3D position)
    {
        // Recover the point in the game's neutral camera coordinates even
        // behind it or exactly perpendicular to its forward axis.
        var v=camera.ViewProjectionMatrix;
        var p=camera.ProjectionMatrix;
        var neutral=new Vector3(
            (float)((position.X*v.M11+position.Y*v.M21+position.Z*v.M31+v.M41)/p.M11),
            (float)((position.X*v.M12+position.Y*v.M22+position.Z*v.M32+v.M42)/p.M22),
            (float)-(position.X*v.M14+position.Y*v.M24+position.Z*v.M34+v.M44));
        var head=Vector3.Transform(neutral,InverseHead);
        var hit=Window.Project(new(head.X,head.Y,head.Z),camera.AspectRatio);
        return new Vector3(hit.Position.X,hit.Position.Y,hit.Outside?-1:1);
    }
}

[HarmonyPatch]
internal static class MarkerScope
{
    internal static volatile bool Seated;
    [ThreadStatic] internal static MarkerView? Drawing;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method("Keen.Game2.Client.GameSystems.GPS.GPSMarkerRenderSessionComponent:DrawHUDMarkers");
        yield return AccessTools.Method("Keen.Game2.Client.WorldObjects.CubeGrids.TargetingGridClientComponent:DrawHUDMarkers");
    }

    [HarmonyPrefix]
    private static void Prefix(MethodBase __originalMethod,out (MarkerView?,bool) __state)
    {
        __state=(Drawing,MarkerClamp.Gps);
        MarkerAnchors.Writing=null;
        Drawing=MarkerView.Current;
        MarkerClamp.Gps=__originalMethod.DeclaringType?.Name=="GPSMarkerRenderSessionComponent";
    }

    [HarmonyFinalizer]
    private static void Finalizer((MarkerView?,bool) __state)
    {
        MarkerAnchors.Writing=null;
        (Drawing,MarkerClamp.Gps)=__state;
    }
}

[HarmonyPatch(typeof(CameraComponent),nameof(CameraComponent.WorldToProjected))]
internal static class CanopyProjection
{
    [HarmonyPostfix]
    private static void Postfix(CameraComponent __instance,in Vector3D worldPosition,ref Vector3 __result)
    {
        if (MarkerScope.Drawing is not { } view || __instance.AspectRatio<=0) return;
        __result=view.Project(__instance,worldPosition);
        if (!MarkerClamp.Gps)
        {
            // Defer culling until the current render pose is available.
            MarkerAnchors.Writing?.Items.Add(new(worldPosition,true,default,default));
            __result=new Vector3(0,0,1);
        }
    }
}

[HarmonyPatch]
internal static class MarkerClamp
{
    [ThreadStatic] internal static bool Gps;
    private static MethodBase TargetMethod()=>AccessTools.Method(
        "Keen.Game2.Client.GameSystems.GPS.GPSMarkerRenderSessionComponent:GetClampedByEllipse");

    [HarmonyPrefix]
    private static bool Prefix(Vector3 projected,Vector2 screenPosition,ref bool outsideScreen,ref Vector2 __result)
    {
        if (MarkerScope.Drawing==null) return true;
        outsideScreen=projected.Z<0;
        __result=screenPosition;
        return false;
    }
}

// SE2 discards rear grid labels before it even projects them. In VR defer
// that display-only decision to the eye test above. Do not alter acquisition.
[HarmonyPatch]
internal static class GridLabelVisibility
{
    private static MethodBase TargetMethod()=>AccessTools.Method(
        "Keen.Game2.Client.WorldObjects.CubeGrids.TargetingGridClientComponent:DrawHUDMarkers");

    private static double Facing(in Vector3D delta,Vector3 forward)=>
        MarkerScope.Drawing==null ? Vector3D.Dot(in delta,forward) : 1d;

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach(var code in instructions)
        {
            if (code.operand is MethodInfo method && method.DeclaringType==typeof(Vector3D) &&
                method.Name=="Dot" && method.GetParameters() is [{ParameterType:var a},{ParameterType:var b}]
                && a==typeof(Vector3D).MakeByRefType() && b==typeof(Vector3))
                code.operand=AccessTools.Method(typeof(GridLabelVisibility),nameof(Facing));
            yield return code;
        }
    }
}
