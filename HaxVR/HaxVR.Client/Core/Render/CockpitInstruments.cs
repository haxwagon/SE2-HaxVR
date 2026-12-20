using Keen.VRage.Library.Mathematics;
using System.Reflection;
using HarmonyLib;
using Keen.Game2.Client.UI.HUD.Cockpit;
using Keen.Game2.Client.UI.HUD.Toolbar;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

// Snapshot on the game UI thread. No view models or entity access on the renderer.
internal sealed record FlightInfo(Vector3 Gravity,int? Altitude,long Time,
    bool Dampeners,bool Parking,bool Night,bool Power)
{
    internal static readonly FlightInfo Empty=new(Vector3.Zero,null,0,false,false,false,false);
    internal static volatile FlightInfo Current=Empty;
}

[HarmonyPatch(typeof(CockpitHUDScreenViewModel),"Update")]
internal static class FlightInfoPatch
{
    private static long _next;
    private static bool _failed;
    [HarmonyPostfix]
    private static void Postfix(CockpitHUDScreenViewModel __instance)
    {
        if (_failed || !MarkerScope.Seated || Environment.TickCount64<_next) return;
        _next=Environment.TickCount64+60;
        try
        {
            var h=__instance;
            var flight=h.FlightHUDViewModel;
            if (flight==null) return;
            MotionInfo.Sample(flight,true);
            FlightInfo.Current=new(flight.IsInGravity?flight.Gravity:Vector3.Zero,
                flight.IsInGravity && !flight.IsInSpace && flight.MaxAltitude>0 ? flight.Altitude:null,
                Environment.TickCount64,h.DampenerEnabled,h.ParkingBrakeEnabled,h.NightVisionEnabled,h.GridPowerEnabled);
        }
        catch(Exception ex) { _failed=true; Logging.Exception(ex); }
    }
}

internal sealed record TileInfo(string[] Names,int Selected,int Page)
{
    internal static volatile TileInfo Current=new(new string[9],-1,0);
    internal string Caption(int hover=-1)
    {
        if (Page<1) return "";
        if (hover is 9 or 10) return hover==9?"PREVIOUS TOOLBAR":"NEXT TOOLBAR";
        int slot=hover is >=11 and <=19?hover-11:Selected;
        if (hover==28 || slot<0 || slot>=Names.Length) return $"{Page}/0";
        string title=string.IsNullOrWhiteSpace(Names[slot])?"EMPTY SLOT":Names[slot];
        return $"{Page}/{slot+1}/{title}";
    }
}

[HarmonyPatch]
internal static class TileInfoPatch
{
    private static readonly Type Host=typeof(ToolbarScreenViewModel);
    private static readonly FieldInfo Input=AccessTools.Field(Host,"_inputDefinition");
    private static readonly FieldInfo Page=AccessTools.Field(Host,"_curToolbarIndex");
    private static bool _failed;
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(Host,"RefreshToolbar");
        yield return AccessTools.Method(Host,"HandleToolbarSelectionChanged");
        yield return AccessTools.PropertySetter(Host,"Visible");
    }

    [HarmonyPostfix]
    private static void Postfix(ToolbarScreenViewModel __instance)
    {
        if (_failed) return;
        try
        {
            // Toolbar editors and previews also construct this view model.
            if (Input.GetValue(__instance)==null) return;
            var items=__instance.ToolbarTileViewModels;
            int page=(int)(Page.GetValue(__instance)??-1)+1;
            if (page<=0 || items==null || items.Count==0) return;
            int selected=__instance.Selection?.SelectedItem?.Tile is Keen.Game2.Simulation.GameSystems.Toolbars.DeselectTile
                ? -1 : __instance.Selection?.SelectedIndex ?? -1;
            int n=Math.Min(9,items.Count);
            string[] names=new string[9];
            for(int i=0;i<n;i++)
                names[i]=(items[i]?.Name??"").ToUpperInvariant().Trim();
            TileInfo.Current=new TileInfo(names,selected>=0 && selected<n?selected:-1,page);
        }
        catch(Exception ex) { _failed=true; Logging.Exception(ex); }
    }
}
