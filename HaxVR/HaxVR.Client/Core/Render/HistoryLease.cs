using System.Reflection;

namespace HaxVR.Client.Core.Render;

// A pooled texture may still have GPU storage after CPU Dispose has queued it.
// Its token is reused too. Initialize stores the caller's exact debug name
// object until GPU release. Each right-eye clone receives a fresh name string.
internal sealed class HistoryLease : IDisposable
{
    private const BindingFlags Members=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    private readonly FieldInfo _name,_lifetime;
    private readonly object _token,_used;
    private readonly string _allocation;
    private bool _released;
    internal object Texture { get; }

    internal HistoryLease(object texture)
    {
        Texture=texture;
        var type=texture.GetType();
        _token=type.GetProperty("Token",Members)!.GetValue(texture)!;
        _name=type.GetField("_debugName",Members)!;
        _allocation=(string)_name.GetValue(texture)!;
        _lifetime=_token.GetType().GetField("_lifetime",Members)!;
        _used=Enum.Parse(_lifetime.FieldType,"Used");
    }

    internal bool Live=>!_released && _allocation!=null &&
        ReferenceEquals(_allocation,_name.GetValue(Texture)) && _used.Equals(_lifetime.GetValue(_token));

    public void Dispose()
    {
        bool release=Live;
        _released=true;
        if (release) ((IDisposable)Texture).Dispose();
    }
}
