namespace HaxVR.Client.Core.Render;

internal sealed class FingerPress
{
    private long _start=-1;
    internal bool Pressing=>_start>=0;
    internal void Reset()=>_start=-1;
    internal float Sample(bool pointing,bool highlighted,bool edge,bool trigger,long now)
    {
        if (!pointing) { Reset(); return 0; }
        if (edge) _start=highlighted?now:-1;
        if (_start<0) return 0;
        long elapsed=now-_start;
        if (elapsed>=155 || elapsed<0)
        {
            if (!trigger || elapsed<0) Reset();
            return 0;
        }
        // A brief knuckle flex with a soft return, independent of trigger hold.
        return .16f*(elapsed<45 ? (elapsed+15)/60f : (155-elapsed)/110f);
    }
}