using HarmonyLib;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.MechanicalBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

// Let the ordinary parking action pass through SE2's control and ownership
// validation. Only the local pilot shortcut can opt into the idle fallback.
[HarmonyPatch(typeof(CubeGridComponent),"ToggleParkingBrakesInternal")]
internal static class ParkingShortcut
{
    private sealed record Request(CubeGridComponent Grid,long Until);
    private static volatile CubeGridComponent? _pilot;
    private static Request? _armed,_pending;
    private static volatile string? _notice;
    private static long _until;
    internal static string? Notice=>Environment.TickCount64<Interlocked.Read(ref _until)?_notice:null;

    internal static void Bind(CubeGridComponent? grid)
    {
        if (ReferenceEquals(grid,_pilot)) return;
        _pilot=grid;
        Cancel();
        Interlocked.Exchange(ref _pending,null);
        _notice=null;
    }

    internal static void Arm()
    {
        if (_pilot is { } grid)
            Interlocked.Exchange(ref _armed,new Request(grid,Environment.TickCount64+500));
    }

    internal static void Cancel()=>Interlocked.Exchange(ref _armed,null);

    // Match the actual active cockpit callback, not just the simulated key.
    internal static void Confirm()
    {
        var request=Interlocked.Exchange(ref _armed,null);
        if (request!=null && ReferenceEquals(_pilot,request.Grid) && Environment.TickCount64<=request.Until)
            Interlocked.Exchange(ref _pending,request);
    }

    private static void Report(string text)
    {
        _notice=text;
        Interlocked.Exchange(ref _until,Environment.TickCount64+1800);
        Logging.Info($"Controller park: {text}.");
    }

    [HarmonyPrefix]
    internal static bool Prefix(CubeGridComponent __instance)
    {
        var request=Volatile.Read(ref _pending);
        if (request==null || !ReferenceEquals(request.Grid,__instance) || !ReferenceEquals(_pilot,__instance) ||
            !ReferenceEquals(Interlocked.CompareExchange(ref _pending,null,request),request) ||
            Environment.TickCount64>request.Until) return true;
        try
        {
            // The native aggregate prioritizes a parked foot over a ready one.
            if (__instance.ParkingState==GridParkingState.IsParked) { Report("UNPARK"); return true; }
            if (__instance.ParkingState==GridParkingState.CanPark) { Report("PARK"); return true; }
            if (__instance.ParkingState!=GridParkingState.Idle) return true;

            var gear=new List<MagneticBlockComponent>();
            bool enable=false;
            foreach (var brake in __instance.ParkingBrakes)
            {
                if (!brake.IsParkingControlEnabled) continue;
                // A detector can change just before the aggregate updates.
                if (brake.IsParked || brake.CanPark) return true;
                if (brake is not MagneticBlockComponent foot) continue;
                gear.Add(foot);
                enable|=!foot.AutoLock;
            }
            if (gear.Count==0) { Report("NO AUTO LOCK GEAR"); return true; }
            // Same property as the in-game landing gear terminal. Do not modify
            // wheels, other grids, or gear excluded from parking control.
            foreach (var foot in gear) foot.AutoLock=enable;
            Report(enable?"AUTO LOCK ON":"AUTO LOCK OFF");
            return false;
        }
        catch(Exception ex)
        {
            Logging.Exception(ex);
            Report("CHECK LANDING GEAR");
            return true;
        }
    }
}
