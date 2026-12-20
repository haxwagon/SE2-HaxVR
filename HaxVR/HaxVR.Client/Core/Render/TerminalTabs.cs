using Avalonia.Threading;
using HarmonyLib;
using Keen.VRage.Input;
using Keen.Game2.Client.UI.TerminalScreen;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

// NextScreenIndex and PreviousScreenIndex are empty in 4.1.1.97.
// Use the same public selection properties as the terminal's own tabs.
[HarmonyPatch]
internal static class TerminalTabs
{
    private static volatile TerminalScreenViewModel? _current;

    [HarmonyPostfix, HarmonyPatch(typeof(TerminalScreenViewModel),"RegisterItemTransferInputHandlers")]
    private static void Attach(TerminalScreenViewModel __instance)=>_current=__instance;

    [HarmonyPrefix, HarmonyPatch(typeof(TerminalScreenViewModel),"OnClose")]
    private static void Detach(TerminalScreenViewModel __instance)
    {
        if (ReferenceEquals(_current,__instance)) _current=null;
    }

    internal static void Move(GameInputProcessorComponent input,int delta,bool sub)
    {
        if (_current is not { } screen || delta==0 || screen.InputContext is not { } terminal) return;
        // Don't navigate an underlying terminal through a modal dialog.
        bool found=false;
        for (int i=input.ActiveContexts.Count-1;i>=0;i--)
        {
            var context=input.ActiveContexts[i];
            if (ReferenceEquals(context,terminal)) { found=true; break; }
            if (context?.CapturesAll==true) return;
        }
        if (!found) return;
        Dispatcher.UIThread.Post(()=>
        {
            if (!ReferenceEquals(screen,_current) || !terminal.IsActive) return;
            try
            {
                if (sub)
                {
                    var tabs=screen.SubScreens.Where(t=>t.IsVisible && t.Category==screen.SelectedCategory).ToList();
                    int index=tabs.FindIndex(t=>t==screen.SelectedSubScreen);
                    if (index>=0 && tabs.Count>1) screen.SelectedSubScreen=tabs[(index+delta+tabs.Count)%tabs.Count];
                }
                else
                {
                    var tabs=screen.Categories.Where(t=>t.IsVisible).ToList();
                    int index=tabs.FindIndex(t=>t==screen.SelectedCategory);
                    if (index>=0 && tabs.Count>1) screen.SelectedCategory=tabs[(index+delta+tabs.Count)%tabs.Count];
                }
            }
            catch(Exception ex) { Logging.Exception(ex); }
        });
    }
}
