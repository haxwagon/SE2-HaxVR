using HarmonyLib;
using Keen.VRage.Library.Mathematics;
using HaxVR.Client.Wrappers;
using HaxVR.Simulation;
using System.Collections;
using System.Reflection;
using Valve.VR;
using Keen.VRage.Render.Contracts;
using Vortice.Direct3D12;

namespace HaxVR.Client.Core.Render;

// Tag only the immediate buffers produced by the native marker jobs. These
// still contain SE2's own text, distances, grouping, icons and arrow styles.
[HarmonyPatch]
internal static class MarkerLayer
{
    internal const int Sort=-641230;
    private static MethodBase TargetMethod()=>AccessTools.Method(
        "Keen.VRage.Render.Contracts.UISystem:CreateImmediateBatchFor");

    [HarmonyPrefix]
    private static void Prefix(ref int sortLayer)
    {
        if (MarkerScope.Drawing!=null && sortLayer==50) sortLayer=Sort;
    }

    [HarmonyPostfix]
    private static void Postfix(int sortLayer,ImmediateDrawBatch __result)
    {
        if (sortLayer==Sort && MarkerScope.Drawing!=null) MarkerAnchors.Start(__result);
    }
}

[HarmonyPatch]
internal static class MarkerBatches
{
    [ThreadStatic] internal static bool Main;
    [ThreadStatic] internal static bool Replay;
    [ThreadStatic] internal static bool Found;
    [ThreadStatic] private static IDictionary? _only;
    private static MethodBase TargetMethod()=>AccessTools.Method(
        "Keen.VRage.Render12.SceneSystem.Components.UISystemComponent:RecordBatches");

    // Both calls execute synchronously on the render thread. Temporarily
    // isolate the one layer without copying or disposing engine-owned lists.
    internal sealed record Saved(IDictionary Dictionary,object Key,object Value);

    [HarmonyPrefix]
    private static bool Prefix(object renderTarget,object ____targetCommands,out Saved? __state)
    {
        __state=null;
        if (!Main || ____targetCommands is not IDictionary targets) return true;
        if (targets[renderTarget] is not IDictionary layers ||
            layers[MarkerLayer.Sort] is not { } list) return !Replay;
        if (Replay)
        {
            _only??=(IDictionary)Activator.CreateInstance(layers.GetType())!;
            _only[MarkerLayer.Sort]=list;
            __state=new(targets,renderTarget,layers);
            targets[renderTarget]=_only;
        }
        else
        {
            Found=true;
            __state=new(layers,MarkerLayer.Sort,list);
            layers.Remove(MarkerLayer.Sort);
        }
        return true;
    }

    [HarmonyFinalizer]
    private static void Finalizer(Saved? __state)
    {
        if (__state==null) return;
        __state.Dictionary[__state.Key]=__state.Value;
        if (Replay) _only?.Clear();
    }
}

internal sealed class MarkerPass : IDisposable
{
    private MarkerWindow? _window;
    private bool _failed,_pending,_reported;
    private static bool Visible=>StereoQuality.Stereo && CockpitLayout.HudEnabled &&
        !LiveSettings.Open && !TheaterInputComponent.MenuVisible;

    internal void Update(MatrixD head,bool refresh)
    {
        MarkerBatches.Main=false;
        _pending=false;
        if (!Visible || _failed) { MarkerView.Current=null; return; }
        try
        {
            if (refresh || _window==null)
                _window=new(MarkerView.Read(EVREye.Eye_Left),MarkerView.Read(EVREye.Eye_Right));
            MarkerView.Current=new(_window,Matrix.Invert((Matrix)head));
        }
        catch(Exception ex) { Disable(ex); }
    }

    internal void Begin()
    {
        MarkerBatches.Found=false;
        MarkerBatches.Main=MarkerView.Current!=null;
    }

    internal void Finish()
    {
        _pending=MarkerBatches.Main && MarkerBatches.Found;
        MarkerBatches.Main=false;
    }

    internal bool Pending=>_pending && Visible && !_failed;
    internal void Draw(MyCommandList commands,MyTexture left,MyTexture right,MatrixD headWorld)
    {
        if (!Pending || _window==null) return;
        _pending=false;
        try
        {
            MatrixD inverse=MatrixD.Invert(headWorld);
            // Replay only the tagged commands, after the game has rendered the
            // eye images. The HUD and the direct debug text have already drawn.
            MarkerBatches.Replay=true;
            MarkerBatches.Main=true;
            void Eye(MyTexture target,bool isRight)
            {
                EyeLabels.Active=new(_window,inverse,isRight,target.Resolution);
                try
                {
                    commands.TransitionTo(target,ResourceStates.RenderTarget);
                    MyCoreSystems.DrawUI(commands,target);
                }
                finally { commands.TransitionTo(target,ResourceStates.PixelShaderResource); }
            }
            Eye(left,false);
            Eye(right,true);
            if (!_reported)
            {
                Logging.Info($"Navigation projected into both eye images at {left.Resolution}.");
                _reported=true;
            }
        }
        catch(Exception ex) { Disable(ex); }
        finally
        {
            EyeLabels.Active=null;
            MarkerBatches.Main=false;
            MarkerBatches.Replay=false;
        }
    }

    private void Disable(Exception ex)
    {
        _failed=true;
        MarkerView.Current=null;
        Logging.Exception(ex);
    }

    public void Dispose()=>MarkerView.Current=null;
}
