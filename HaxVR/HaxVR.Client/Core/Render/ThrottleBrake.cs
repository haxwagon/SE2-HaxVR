using Keen.VRage.Library.Mathematics;

namespace HaxVR.Client.Core.Render;

// A brake press replaces only translation. Never toggle the grid's saved dampener mode.
internal sealed class ThrottleBrake
{
    private readonly TriggerGate _trigger=new();
    private Vector3 _command;
    private long _sampled;
    internal bool Active { get; private set; }

    internal void Reset()
    {
        _trigger.Update(false,false);
        Active=false;
        _command=Vector3.Zero;
    }

    internal Vector3 Apply(Vector3 manual,bool held,bool trigger,long now)
    {
        Active=_trigger.Update(held,trigger);
        if (!Active) { _command=Vector3.Zero; return manual; }
        // Neutral lets native dampeners brake immediately, including on the first frame.
        return now-_sampled<=150?_command:Vector3.Zero;
    }

    internal void Sample(Vector3 command,long now)
    {
        _command=command;
        _sampled=now;
    }

    // With dampeners off, command opposing thrust in grid axes. Ease off as
    // each component approaches zero, allowing for the input-to-physics delay.
    internal static float Axis(float speed,float gravity,float positive,float negative,
        float brakePositive=0,float brakeNegative=0,float multiplier=1)
    {
        if (!float.IsFinite(speed) || !float.IsFinite(gravity)) return 0;
        float target=-(Math.Abs(speed)<.01f?0:speed/.30f)-gravity;
        float available=target>0?positive:negative;
        // SE2 switches thrust ratings when pushing against motion. Use the
        // low-speed multiplier for the final approach and reduce it against gravity.
        float braking=target>0?brakePositive:brakeNegative;
        if (target*speed<0 && braking>0)
        {
            float againstGravity=Math.Clamp((target>0?-gravity:gravity)/9.80665f,0f,1f);
            available=braking*(multiplier+(1-multiplier)*againstGravity);
        }
        if (!float.IsFinite(available) || available<=0) return 0;
        return Math.Clamp(target/available,-1f,1f);
    }
}
