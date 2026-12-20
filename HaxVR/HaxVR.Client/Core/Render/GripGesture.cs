namespace HaxVR.Client.Core.Render;

// The capture point lies just forward of the palm. Use the inverse offset
// when drawing the held hand so its fingers close around the fixed handle.
internal static class GripContact
{
    internal const float Forward=.012f, Radius=.069f;
    internal static bool Near(float squaredDistance)=>squaredDistance<=Radius*Radius;
}

internal sealed class GripGesture
{
    private bool _armed, _pressed, _releaseOnUp;
    private long _start;
    internal bool Held { get; private set; }
    internal void Reset() { Held = _armed = _pressed = _releaseOnUp = false; }

    internal bool Update(bool valid, bool down, bool close, string mode, long now)
    {
        if (!valid || mode == "Off") { Reset(); return false; }
        if (!down)
        {
            _armed=true;
            if (_pressed && (_releaseOnUp || mode=="Hold" || (mode=="TapHold" && now-_start>=300))) Held=false;
            _pressed=_releaseOnUp=false;
        }
        else if (_armed && !_pressed)
        {
            _pressed=true;
            _start=now;
            _releaseOnUp=Held;
            if (close) Held=true;
        }
        return Held;
    }
}

internal sealed class TriggerGate
{
    private bool _armed;
    internal bool Update(bool held, bool pressed)
    {
        if (!held) _armed=false;
        else if (!pressed) _armed=true;
        return held && pressed && _armed;
    }
}
