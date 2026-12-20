using System.Runtime.InteropServices;
using Keen.VRage.Input;
using HaxVR.Simulation;

namespace HaxVR.Client.Core.Render;

internal static class SimulatedBinding
{
    internal static bool Available(GameInputProcessorComponent input,InputActionDefinition action)
        => input.Mapping.TryGetActionControls(action,out var controls) && controls.Count>0;
}

internal static class ButtonSound
{
    private static readonly byte[] Wave=MakeClick();
    private static int _disabled;
    [DllImport("winmm.dll",EntryPoint="PlaySoundW",ExactSpelling=true)]
    private static extern bool PlaySound(byte[] wave,IntPtr module,uint flags);

    internal static void Click()
    {
        if (!CockpitOptions.Current.Sound || Volatile.Read(ref _disabled)!=0) return;
        ThreadPool.QueueUserWorkItem(static _ =>
        {
            try
            {
                // Synchronous on a worker so the wave stays pinned through playback.
                if (!PlaySound(Wave,IntPtr.Zero,0x0004 | 0x0002)) Disable();
            }
            catch (Exception) { Disable(); }
        });
    }

    private static void Disable()
    {
        if (Interlocked.Exchange(ref _disabled,1)==0) Logging.Info("Click sound unavailable. Haptics remain enabled.");
    }

    private static byte[] MakeClick()
    {
        const int rate=24000, samples=840;
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        w.Write("RIFF"u8); w.Write(36+samples*2); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate*2);
        w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(samples*2);
        var noise=new Random(27);
        for (int i=0;i<samples;i++)
        {
            double t=i/(double)rate;
            double x=.53*Math.Sin(2*Math.PI*1240*t)+.28*Math.Sin(2*Math.PI*2450*t)+.19*(noise.NextDouble()*2-1);
            w.Write((short)(8500*x*Math.Exp(-195*t)));
        }
        return stream.ToArray();
    }
}