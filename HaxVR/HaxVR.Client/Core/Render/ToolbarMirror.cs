using System.Reflection;
using Avalonia;
using Matrix = Keen.VRage.Library.Mathematics.Matrix;
using Point = Avalonia.Point;
using Avalonia.Controls;
using Avalonia.VisualTree;
using HarmonyLib;
using Keen.VRage.Library.Mathematics;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

// Observe SE2's actual UI layout. Only normalized UV coordinates cross threads.
[HarmonyPatch]
internal static class ToolbarBounds
{
    internal sealed record Snapshot(HudRegion Tiles,HudRegion? Panel);
    internal static volatile Snapshot? Current;
    private static readonly Type View=AccessTools.TypeByName("Keen.Game2.Client.UI.HUD.Toolbar.ToolbarScreen");
    private static MethodBase TargetMethod()=>AccessTools.Constructor(View);
    private static bool _logged;

    internal static HudRegion? Measure(Control? first,Control? last)
    {
        if (first==null || last==null || !first.IsEffectivelyVisible || !last.IsEffectivelyVisible ||
            first.GetVisualRoot() is not Visual root || root.Bounds.Width<=0 || root.Bounds.Height<=0 ||
            first.TranslatePoint(default,root) is not Point a ||
            last.TranslatePoint(new Point(last.Bounds.Width,last.Bounds.Height),root) is not Point b ||
            a.X<0 || a.Y<0 || b.X<=a.X || b.Y<=a.Y || b.X>root.Bounds.Width || b.Y>root.Bounds.Height)
            return null;
        return new((float)(a.X/root.Bounds.Width),(float)(a.Y/root.Bounds.Height),
            (float)(b.X/root.Bounds.Width),(float)(b.Y/root.Bounds.Height));
    }

    [HarmonyPostfix]
    private static void Postfix(object __instance)
    {
        if (AccessTools.Field(View,"ToolbarTiles")?.GetValue(__instance) is not ListBox list) return;
        var panel=AccessTools.Field(View,"PART_ToolbarPanel")?.GetValue(__instance) as Control;
        var margin=panel?.Margin??default;
        list.LayoutUpdated+=Update;
        list.DetachedFromVisualTree+=(_,_)=>Current=null;
        void Update(object? sender,EventArgs args)
        {
            try
            {
                if (panel!=null && list.GetVisualRoot() is Visual root)
                {
                    double dy=StereoQuality.Stereo && (ViewPanel.Active || ViewPanel.Mounted)?root.Bounds.Height*.115:0;
                    var adjusted=new Thickness(margin.Left,margin.Top,margin.Right,margin.Bottom+dy);
                    if (panel.Margin!=adjusted) panel.Margin=adjusted;
                }
                var tiles=Measure(list.ContainerFromIndex(0),list.ContainerFromIndex(8));
                Current=tiles==null ? null : new(tiles,Measure(panel,panel));
                if (!_logged && tiles!=null) { Logging.Info($"Live toolbar region {Current}."); _logged=true; }
            }
            catch(Exception ex)
            {
                list.LayoutUpdated-=Update;
                if (panel!=null) panel.Margin=margin;
                Current=null;
                Logging.Exception(ex);
            }
        }
    }
}

// Measure only status controls. Their parents also contain gravity, mass and names.
[HarmonyPatch(typeof(Keen.Game2.Client.UI.HUD.Cockpit.CockpitHUDScreen),MethodType.Constructor)]
internal static class ToggleBounds
{
    internal sealed record Groups(HudRegion? Suit,HudRegion? Ship,HudRegion? Switches);
    internal static volatile Groups? Current;

    [HarmonyPostfix]
    private static void Postfix(object __instance)
    {
        if (AccessTools.Field(__instance.GetType(),"BottomLeft")?.GetValue(__instance) is not StackPanel left ||
            AccessTools.Field(__instance.GetType(),"BottomRight")?.GetValue(__instance) is not StackPanel right) return;
        Control? suit=null,ship=null,toggles=null;
        long next=0;
        left.LayoutUpdated+=Update;
        left.DetachedFromVisualTree+=(_,_)=>{ Current=null; next=0; suit=ship=toggles=null; };
        void Update(object? sender,EventArgs args)
        {
            if (!MarkerScope.Seated || Environment.TickCount64<next) return;
            next=Environment.TickCount64+100;
            try
            {
                static Control? Find(Control root,string name)=>root.GetVisualDescendants()
                    .OfType<Control>().FirstOrDefault(c=>c.GetType().Name==name);
                suit??=Find(left,"CharacterHUDStatus");
                ship??=Find(right,"CockpitHUDStatus");
                toggles??=Find(right,"CockpitHUDToggles");
                var groups=new Groups(ToolbarBounds.Measure(suit,suit),ToolbarBounds.Measure(ship,ship),
                    ToolbarBounds.Measure(toggles,toggles));
                if (groups!=Current) Logging.Info($"Seated HUD regions {groups}.");
                Current=groups;
            }
            catch(Exception ex) { left.LayoutUpdated-=Update; Current=null; Logging.Exception(ex); }
        }
    }
}

internal static class ToolbarMirror
{
    internal static volatile bool Visible;
    internal static volatile bool External;
    internal sealed record Frame(Matrix Inverse);
    internal static volatile Frame? Tracking;

    // Walking rays are in SteamVR space. Pilot hands already use the recentered seat frame.
    internal static Matrix PointerFrame(bool walking,bool pinned,Matrix inverseOrigin,Matrix head,Matrix localHead)
    {
        if (pinned) return walking?inverseOrigin:Matrix.Identity;
        return Matrix.Invert(walking?head:localHead);
    }

    internal static int Point(PilotHand hand) =>
        External && ViewPanel.External && ViewPanel.Active && Tracking is { } view &&
        Project(hand.Pose,view.Inverse,out var cell)?LowerHud.Hit(cell.X,cell.Y):-1;

    internal static int Level(PilotHand hand) =>
        External && ViewPanel.External && ViewPanel.Active && Tracking is { } view &&
        Project(hand.Pose,view.Inverse,out var cell)?LowerHud.Level(cell.X,cell.Y,!CockpitLayout.Passenger):0;

    internal static bool Project(Matrix pose,Matrix inverse,out Vector2 cell)
    {
        cell=default;
        var p=Vector3.Transform(pose.Translation,inverse);
        var d=Vector3.TransformNormal(pose.Forward,inverse);
        if (d.Z>=-.001f || p.Z<=-1) return false;
        var hit=p+d*((-1-p.Z)/d.Z);
        cell=new(hit.X/LowerHud.FreePitch,(hit.Y-LowerHud.Bottom)/LowerHud.FreePitch-.5f);
        return true;
    }
}
