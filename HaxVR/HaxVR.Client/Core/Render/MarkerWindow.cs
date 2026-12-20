using System.Numerics;

namespace HaxVR.Client.Core.Render;

// Eye space is right handed, +Y up. Use the same signed projection tangents
// as VRUtils.GetPerspectiveFovRhInfiniteComplementary, including canted eyes.
internal sealed record EyeWindow(Matrix4x4 HeadToEye,float Left,float Right,float Low,float High,Vector2[] Hidden)
{
    internal bool Contains(Vector3 point)
    {
        Vector3 p=Vector3.Transform(point,HeadToEye);
        if (!(p.Z<0)) return false;
        float u=(p.X/-p.Z-Left)/(Right-Left);
        float v=(p.Y/-p.Z-Low)/(High-Low);
        if (!(u>=0 && u<=1 && v>=0 && v<=1)) return false;
        var uv=new Vector2(u,v);
        static float Side(Vector2 a,Vector2 b,Vector2 p)=>(b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
        for(int i=0;i+2<Hidden.Length;i+=3)
        {
            var a=Hidden[i]; var b=Hidden[i+1]; var c=Hidden[i+2];
            float ab=Side(a,b,uv),bc=Side(b,c,uv),ca=Side(c,a,uv);
            if ((ab>0 && bc>0 && ca>0) || (ab<0 && bc<0 && ca<0)) return false;
        }
        return true;
    }

    // UVs follow the same asymmetric projection as the eye render, including
    // the eye translation for nearby objects. Convert from +Y up to texture Y.
    internal Vector2 ProjectUV(Vector3 head)
    {
        Vector3 p=Vector3.Transform(head,HeadToEye);
        return new((p.X/-p.Z-Left)/(Right-Left),(High-p.Y/-p.Z)/(High-Low));
    }

    internal Vector2 Limits()
    {
        Matrix4x4.Invert(HeadToEye,out var eyeToHead);
        Vector2 max=default;
        foreach(float x in new[]{Left,Right})
        foreach(float y in new[]{Low,High})
        {
            var p=Vector3.TransformNormal(new Vector3(x,y,-1),eyeToHead);
            max=Vector2.Max(max,Vector2.Abs(new Vector2(p.X,p.Y))/Math.Max(.1f,-p.Z));
        }
        return max;
    }
}

internal sealed class MarkerWindow(EyeWindow left,EyeWindow right)
{
    private readonly Vector2 _limits=Vector2.Max(left.Limits(),right.Limits());
    internal float HalfWidth(float aspect)=>1.04f*Math.Max(_limits.X,_limits.Y*aspect);

    internal (Vector2 Position,bool Outside) Project(Vector3 p,float aspect)
    {
        float half=HalfWidth(aspect);
        var extent=new Vector2(half,half/aspect);
        var ray=new Vector2(p.X,p.Y);
        if (left.Contains(p) || right.Contains(p))
        {
            var location=ray/Math.Max(.0001f,-p.Z)/extent;
            return (Vector2.Clamp(location,new(-.99f),new(.99f)),false);
        }

        // Direction survives the rear hemisphere without dividing by negative
        // depth. At exactly six o'clock either turn works. Prefer right.
        if (ray.LengthSquared()<1e-10f) ray=Vector2.UnitX;
        var rim=Vector2.Min(_limits*.67f,new Vector2(.78f,.65f));
        var arrow=ray/(ray/rim).Length();
        // Keep even a diagonal arrow out of masked lens corners.
        for(int i=0;i<8;i++)
        {
            var at=new Vector3(arrow,-1)*Distance;
            if (left.Contains(at) && right.Contains(at)) break;
            arrow*=.88f;
        }
        return (arrow/extent,true);
    }

    internal readonly record struct Placement(bool Visible,bool Arrow,Vector2 UV,float Radius,float Rotation);

    internal Placement ForEye(Vector3 position,bool isRight)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return default;
        var eye=isRight?right:left;
        bool outside=!left.Contains(position) && !right.Contains(position);
        float rotation=0;
        if (outside)
        {
            var direction=Project(position,1).Position*HalfWidth(1);
            rotation=MathF.Atan2(-direction.Y,direction.X);
            position=new Vector3(direction,-1)*Distance;
        }
        // If only the other eye can see a target, never substitute an arrow.
        if (!eye.Contains(position)) return default;
        // About 1.25 degrees at centre, independent of render resolution.
        float radius=(outside?.01125f:.011f)/(eye.High-eye.Low);
        return new(true,outside,eye.ProjectUV(position),radius,rotation);
    }

    internal const float Distance=8;
}
