using Keen.VRage.Library.Mathematics;

namespace HaxVR.Client.Core.Render;

// Use local right/up/back axes of the active seat or camera.
internal readonly record struct FlightCue(float Speed,float G,int? Altitude,float Pitch,Vector2 Up,
    Vector2 Marker,bool Moving,bool AtEdge,bool Aft)
{
    internal bool HasGravity=>G>0;
    internal static FlightCue From(Vector3 velocity,Vector3 gravity,int? altitude)
    {
        float speed=velocity.Length();
        if (!float.IsFinite(speed)) speed=0;
        float g=gravity.Length();
        bool hasGravity=float.IsFinite(g) && g>.01f;
        float pitch=0;
        var up=Vector2.UnitY;
        if (hasGravity)
        {
            pitch=MathF.Asin(Math.Clamp(gravity.Z/g,-1f,1f))*(180f/MathF.PI);
            float vertical=MathF.Sqrt(gravity.X*gravity.X+gravity.Y*gravity.Y);
            if (vertical>g*.001f) up=new Vector2(-gravity.X/vertical,-gravity.Y/vertical);
        }

        bool moving=speed>.1f, edge=false, aft=moving && velocity.Z>0;
        var marker=Vector2.Zero;
        if (moving)
        {
            // Clamp to the combiner field and use an arrow outside it.
            float forward=MathF.Max(-velocity.Z,speed*.0001f);
            marker=new Vector2(velocity.X/forward,velocity.Y/forward);
            if (aft && marker.LengthSquared()<.0001f) marker=-Vector2.UnitY;
            float extent=MathF.Max(MathF.Abs(marker.X)/.127f,MathF.Abs(marker.Y)/.099f);
            edge=extent>1 || aft;
            if (extent>0 && edge) marker/=extent;
        }
        return new FlightCue(speed,hasGravity?g/9.80665f:0,hasGravity?altitude:null,pitch,up,marker,moving,edge,aft);
    }

    // Perspective on the cabin's external monitor in units of panel height.
    internal static (Vector2 Position,bool Arrow)? Monitor(Vector3 v,float aspect)
    {
        float speed=v.Length();
        if (!float.IsFinite(speed) || speed<=.1f || !(aspect>.2f)) return null;
        var xy=new Vector2(v.X,v.Y);
        if (v.Z>=0 && xy.LengthSquared()<1e-8f) xy=-Vector2.UnitY;
        float span=Math.Max(Math.Abs(xy.X)/(.5f*aspect-.09f),Math.Abs(xy.Y)/.41f);
        float depth=-v.Z/.825f;
        if (depth<=span) return (xy/span,true);
        return (xy/depth,false);
    }

    internal float Rung(int degrees)=>MathF.Tan((degrees-Pitch)*(MathF.PI/180f));
}