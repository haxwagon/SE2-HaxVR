using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using HarmonyLib;
using Keen.Game2.Client.UI.HUD.Character;
using Keen.Game2.Client.UI.HUD.Controls;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

// Adjust only the character screen on the Avalonia UI thread. Keep the game's
// view models, icons, animated fills, warning classes and left/right layout.
[HarmonyPatch(typeof(CharacterHUDScreen),MethodType.Constructor)]
internal static class WalkingHud
{
    internal static volatile bool Active;
    internal static volatile HudRegion? Levels;
    internal static bool Visible=>Active && CockpitLayout.HudEnabled &&
        !TheaterInputComponent.MenuVisible && !LiveSettings.Open;

    [HarmonyPostfix]
    private static void Postfix(CharacterHUDScreen __instance)
    {
        if (__instance.Content is not Control content) return;
        var original=content.Margin;
        bool applied=false,reported=false;
        var revealed=new HashSet<Visual>();
        void Reveal(Visual visual)
        {
            if (visual.IsVisible) return;
            revealed.Add(visual);
            visual.SetCurrentValue(Visual.IsVisibleProperty,true);
        }
        void Restore()
        {
            if (applied) { content.Margin=original; Levels=null; }
            foreach(var visual in revealed) visual.SetCurrentValue(Visual.IsVisibleProperty,false);
            revealed.Clear();
            applied=false;
        }
        Control? toggles=null;
        int samples=0;
        long next=0;
        (HUDResourceBar Bar,ProgressBar Fill)[] bars=[];
        __instance.LayoutUpdated+=Update;
        __instance.DetachedFromVisualTree+=(_,_)=>{ Restore(); toggles=null; bars=[]; reported=false; samples=0; next=0; };
        void Update(object? sender,EventArgs args)
        {
            try
            {
                if (!Visible)
                {
                    if (applied) Restore();
                    next=0;
                    return;
                }
                long now=Environment.TickCount64;
                if (now<next) return;
                next=now+150;
                var bounds=__instance.Bounds;
                if (bounds.Width<1 || bounds.Height<1) return;
                if (!applied) Logging.Info($"Character HUD before VR layout: root {__instance.IsEffectivelyVisible}, content {content.IsVisible}, opacity {content.Opacity}, bounds {bounds}.");
                applied=true;
                // A square eye image places the corners far below normal
                // peripheral vision. Keep the desktop margins in flat play.
                var inset=StereoQuality.Stereo ? new Thickness(
                    original.Left+bounds.Width*.065,original.Top,
                    original.Right+bounds.Width*.065,original.Bottom+bounds.Height*.115) : original;
                if (content.Margin!=inset) content.Margin=inset;
                Reveal(content);
                if (bars.Length==0 || !bars[0].Bar.IsAttachedToVisualTree())
                {
                    bars=content.GetVisualDescendants().OfType<HUDResourceBar>()
                        .SelectMany(bar=>bar.GetVisualDescendants().OfType<ProgressBar>()
                            .Where(p=>p.Name=="PART_ProgressBar").Select(p=>(bar,p))).ToArray();
                }
                if (!reported && (++samples==10 || bars.Length>0))
                {
                    Logging.Info($"Native walk HUD before fill check: {bars.Length} bars, {bars.Count(x=>x.Fill.IsEffectivelyVisible)} visible.");
                    foreach (var (bar,fill) in bars)
                        Logging.Info($"Native bar {bar.GetType().Name}: {bar.Percentage:F1}%, fill {fill.Value:F1}/{fill.Maximum}, visible {fill.IsEffectivelyVisible}, opacity {fill.Opacity}, region {ToolbarBounds.Measure(fill,fill)?.ToString()??"hidden or out of bounds"}.");
                }
                foreach (var (bar,fill) in bars)
                {
                    Reveal(bar);
                    Reveal(fill);
                    if (!bar.IsEffectivelyVisible)
                        foreach(var ancestor in bar.GetVisualAncestors().TakeWhile(a=>a!=content))
                            if (!ancestor.IsVisible && ancestor.GetType().Name is "CharacterHUDStatus" or "CharacterHUDToggles")
                                Reveal(ancestor);
                    // Keep the native template binding. Reconcile a stale
                    // initial fill from its own 0-100 Percentage property.
                    if (bar.DataContext is not HUDResourceViewModel vm || vm.MaxValue<=0 ||
                        !float.IsFinite(vm.Percentage)) continue;
                    double value=fill.Minimum+(fill.Maximum-fill.Minimum)*Math.Clamp(vm.Percentage/100d,0,1);
                    if (Math.Abs(fill.Value-value)>.01) fill.SetCurrentValue(RangeBase.ValueProperty,value);
                }
                HudRegion? levels=null;
                foreach(var (bar,_) in bars)
                    if (ToolbarBounds.Measure(bar,bar) is { } region)
                        levels=levels?.Union(region)??region;
                if (levels!=null && bars.Length!=0)
                {
                    var status=bars[0].Bar.GetVisualAncestors().OfType<Control>()
                        .FirstOrDefault(v=>v.GetType().Name=="CharacterHUDStatus");
                    if (ToolbarBounds.Measure(status,status) is { } box && box.R-box.L<.35f && box.B-box.T<.3f)
                        levels=levels.Union(box);
                }
                // Keep the game's own dampeners, lights and jetpack indicators
                // with the resource bars, including their live on/off colours.
                if (toggles==null || !toggles.IsAttachedToVisualTree())
                    toggles=content.GetVisualDescendants().OfType<Control>()
                        .FirstOrDefault(c=>c.GetType().Name=="CharacterHUDToggles");
                if (levels!=null && ToolbarBounds.Measure(toggles,toggles) is { } switches)
                {
                    var combined=levels.Union(switches);
                    if (combined.R-combined.L<.35f && combined.B-combined.T<.28f) levels=combined;
                }
                Levels=levels;
                if (!reported && bars.Length!=0)
                {
                    Logging.Info($"Walking HUD: {bars.Length} native resource bars, {bars.Count(x=>x.Fill.IsEffectivelyVisible)} visible, bounds {bounds}.");
                    reported=true;
                }
            }
            catch(Exception ex)
            {
                __instance.LayoutUpdated-=Update;
                Restore();
                Logging.Exception(ex);
            }
        }
    }
}
