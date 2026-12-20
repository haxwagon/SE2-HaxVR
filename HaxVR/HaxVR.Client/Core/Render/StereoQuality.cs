using HarmonyLib;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.EngineComponents;
using HaxVR.Simulation;
using Valve.VR;
using System.Reflection;

namespace HaxVR.Client.Core.Render;

[HarmonyPatch]
internal static class StereoQuality
{
    internal static volatile bool Stereo;
    internal static volatile string Actual="ENTER A SEAT FOR STATS";
    internal static volatile string Recommended="STEAMVR";
    private static Vector2I _max, _internal, _last;
    private static bool _reported;
    private static readonly string Engine="Keen.VRage.Render12.EngineComponents.Render12EngineComponent";

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(Engine+":GetMaxRenderResolution");
        yield return AccessTools.Method(Engine+":GetPreUpscaleResolution");
    }

    internal static Vector2I AtLeast(Vector2I current,Vector2I max,int floor)
    {
        if (floor<=0 || current.X>max.X || current.Y>max.Y || current.X<=0 || current.Y<=0) return current;
        int Limit(int n,int hi)=>Math.Max(n,(hi*Math.Min(floor,100)/100)&~3);
        return new Vector2I(Limit(current.X,max.X),Limit(current.Y,max.Y));
    }

    internal static Vector2I FlatSize(Vector2I initial,Vector2I desktop)
    {
        if (initial.Y>0 && initial.X>initial.Y*1.05f) return initial;
        return desktop.Y>0 && desktop.X>desktop.Y*1.05f ? desktop : new Vector2I(1920,1080);
    }

    internal static bool SquarePreset(Vector2I size) => size.X==size.Y &&
        size.X is 1600 or 1920 or 2160 or 2304 or 2560 or 2880;

    [HarmonyPostfix]
    private static void Postfix(MethodBase __originalMethod,ref Vector2I __result)
    {
        if (__originalMethod.Name=="GetMaxRenderResolution") { _max=__result; return; }
        if (Stereo) __result=AtLeast(__result,_max,CockpitOptions.Current.EyeFloor);
        _internal=__result;
    }

    internal static void Observe(Vector2I size)
    {
        if (_last!=size || !_reported)
        {
            _last=size; _reported=true;
            uint w=0,h=0;
            OpenVR.System.GetRecommendedRenderTargetSize(ref w,ref h);
            Recommended=$"STEAMVR {w}X{h}";
            Logging.Info($"Submitted per eye {size.X}x{size.Y}, internal {_internal}, limit {_max}, recommended {w}x{h}.");
        }
        if (Environment.TickCount64>=_next)
        {
            Actual=$"RENDER {_internal.X}X{_internal.Y}   EYE {size.X}X{size.Y}";
            _next=Environment.TickCount64+500;
        }
    }
    private static long _next;

    // SE2 shares one output target between each eye and the mirror window.
    // Change it through the main-thread display API, never by resizing a live eye texture.
    private static Vector2I _original;
    private static int _applied=-1;
    private static int _pending=-1;
    private static long _after;
    private static long _checkWindow;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    internal static void UpdateOutput()
    {
        if (LiveSettings.Open) return;
        // Cursor visibility changes frequently during stereo drawing. Resize only for a real mode change.
        int width=Stereo ? CockpitOptions.Current.EyeWidth : 0;
        long now=Environment.TickCount64;
        if (width!=_pending) { _pending=width; _after=now+300; return; }
        if (now<_after || (width==_applied && (width!=0 || now<_checkWindow))) return;
        try
        {
            // SE2 can restore display settings after our first update. Recover a
            // stale square preset once, without resizing on every menu or seat change.
            _checkWindow=now+1000;
            ApplyOutput(width);
        }
        catch(Exception ex) { _after=now+10000; Logging.Exception(ex); }
    }

    private static void ApplyOutput(int width)
    {
        var system=RenderEngineComponent.Instance.RenderContracts.GetRenderSystem();
        var settings=system.DisplaySettings;
        if (_applied==0 && width==0)
        {
            if (!SquarePreset(settings.Resolution))
            {
                if (settings.Resolution.X>settings.Resolution.Y*1.05f) _original=settings.Resolution;
                return;
            }
            _checkWindow=Environment.TickCount64+10000;
        }
        if (_original.X==0 || (_applied==0 && width>0 && settings.Resolution.X>settings.Resolution.Y*1.05f))
            _original=FlatSize(settings.Resolution,new Vector2I(GetSystemMetrics(0),GetSystemMetrics(1)));
        var target=width==0?_original:new Vector2I(width,width);
        if (settings.Resolution==target) { _applied=width; return; }
        settings.Resolution=target;
        system.SetDisplaySettings(in settings);
        system.SetFacadeDisplaySettings(in settings);
        _applied=width;
        Logging.Info($"Requested VR game target {settings.Resolution}.");
    }
}
