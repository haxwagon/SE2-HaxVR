using HarmonyLib;
using EngineTask=Keen.VRage.Library.Threading.Task;
using Rectangle = System.Drawing.Rectangle;
using Keen.VRage.Library.Mathematics;
using HaxVR.Client.Wrappers;
using HaxVR.Simulation;
using System.Reflection;
using Vortice.Direct3D12;

namespace HaxVR.Client.Core.Render;

// Reuse the game's GPU scaler on the render thread. The input coordinate space
// always stays at the original UI resolution, including during initialization.
internal sealed class TheaterScaler : IDisposable
{
    private readonly MyTexture?[] _output=new MyTexture?[2];
    private IDisposable? _job;
    private EngineTask? _ready;
    private MethodInfo? _copy;
    private object? _channels;
    private bool _disabled;
    private MyTexture? _transparent;

    internal static Vector2I OutputSize(Vector2I size,int requested)
    {
        if (requested<=0 || size.X<=0 || size.Y<=0) return size;
        double scale=Math.Min((double)requested/size.X,4096d/size.Y);
        return new Vector2I(Math.Max(1,(int)Math.Round(size.X*scale)),Math.Max(1,(int)Math.Round(size.Y*scale)));
    }

    internal MyTexture Scale(MyCommandList commands,MyTexture source,int index,Rectangle? crop=null)
    {
        var size=crop is { } rect ? new Vector2I(rect.Width,rect.Height) : OutputSize(source.Resolution,CockpitOptions.Current.ScreenPixels);
        if (_disabled || size==source.Resolution) return source;
        try
        {
            if (!Ready(source)) return source;
            var output=_output[index];
            if (output==null || output.Resolution!=size)
            {
                output?.Dispose();
                _output[index]=output=TheaterScreen.Allocate($"TheaterScaled{index}",size);
                Logging.Info($"Display {source.Resolution} to {size}, crop {crop}.");
            }
            _copy!.Invoke(_job,[commands.Instance,output.Instance,source.Instance,null,null,_channels,null,crop]);
            commands.TransitionTo(output,ResourceStates.PixelShaderResource);
            return output;
        }
        catch (Exception ex)
        {
            _disabled=true;
            Logging.Info("Screen scaler unavailable. Using game resolution.");
            Logging.Exception(ex);
            return source;
        }
    }

    private bool Ready(MyTexture source)
    {
        if (_job==null)
        {
            var type=AccessTools.TypeByName("Keen.VRage.Render12.PostProcessStage.CopyJob");
            var ctor=type.GetConstructors().Single(c=>c.GetParameters().Length==4);
            var pars=ctor.GetParameters();
            var tasks=new List<EngineTask>();
            var format=AccessTools.Field(source.Instance.GetType(),"_rtvFormat").GetValue(source.Instance);
            _copy=AccessTools.Method(type,"DoWork");
            _channels=Enum.Parse(_copy.GetParameters()[5].ParameterType,"All");
            _job=(IDisposable)ctor.Invoke([tasks,format,Enum.Parse(pars[2].ParameterType,"Opaque"),Enum.Parse(pars[3].ParameterType,"Linear")]);
            _ready=EngineTask.AwaitAll(tasks);
        }
        if (!_ready!.Value.IsCompleted) return false;
        _ready.Value.GetAwaiter().GetResult();
        return true;
    }

    // Draw transparent pixels into only the measured rectangles. ClearRenderTargetView
    // on the HUD itself would also erase flight cues and all projected identifiers.
    internal void Mask(MyCommandList commands,MyTexture target,Rectangle? area)
    {
        if (_disabled || area==null) return;
        try
        {
            if (!Ready(target)) return;
            if (_transparent==null)
            {
                var color=AccessTools.Field(target.Instance.GetType(),"_d3dClearColor").FieldType;
                _transparent=TheaterScreen.Allocate("CockpitBlank",new Vector2I(8,8),Activator.CreateInstance(color));
                commands.ClearRenderTargetView(_transparent);
                commands.TransitionTo(_transparent,ResourceStates.PixelShaderResource);
            }
            _copy!.Invoke(_job,[commands.Instance,target.Instance,_transparent.Instance,area,null,_channels,null,null]);
        }
        catch (Exception ex)
        {
            _disabled=true;
            Logging.Info("Cockpit cropping unavailable. Keeping the full HUD.");
            Logging.Exception(ex);
        }
    }

    public void Dispose()
    {
        _transparent?.Dispose();
        foreach (var frame in _output) frame?.Dispose();
        if (_ready?.IsCompleted==true) _job?.Dispose();
    }
}