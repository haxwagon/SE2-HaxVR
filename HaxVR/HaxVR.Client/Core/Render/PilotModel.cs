using Keen.VRage.Core.Render;
using Keen.VRage.Library.Mathematics;

namespace HaxVR.Client.Core.Render;

/// <summary>Fallback gloves and interactive cockpit displays, in cockpit meters.</summary>
internal sealed partial class PilotModel
{
    private MeshBuilder _mesh = null!;
    private MatrixD _toWorld;
    private static readonly ColorSRGB Carbon = new(28,38,51,255);
    private static readonly ColorSRGB Rubber = new(53,65,75,255);
    private static readonly ColorSRGB Cloth = new(156,175,185,255);
    private static readonly ColorSRGB Armor = new(222,232,232,255);
    private static readonly ColorSRGB Amber = new(245,152,43,255);
    private static readonly ColorSRGB Cyan = new(63,208,235,255);

    internal void Begin(MeshBuilder mesh, MatrixD view)
    {
        _mesh = mesh;
        var offset=CockpitLayout.ViewOffset;
        view.Translation+=view.Up*offset.Y+view.Right*offset.X+view.Backward*offset.Z;
        _toWorld = view;
    }

    private Vector3D World(Vector3 v) => Vector3D.Transform((Vector3D)v, _toWorld);

    private void Tube(Vector3 a, Vector3 b, float r, float end, ColorSRGB lit, ColorSRGB shade)
    {
        var z = b-a;
        if (z.LengthSquared() < .0000001f) return;
        z = Vector3.Normalize(z);
        var x = Vector3.Normalize(Vector3.Cross(z, MathF.Abs(z.Y)>.93f ? Vector3.Right : Vector3.Up));
        var y = Vector3.Cross(z,x);
        var start = World(a);
        var finish = World(b);
        var lastA = World(a+x*r);
        var lastB = World(b+x*end);
        const int sides = 8;
        for (int i=1;i<=sides;i++)
        {
            float angle = MathF.Tau * i / sides;
            var n = MathF.Cos(angle)*x + MathF.Sin(angle)*y;
            var nextA = World(a+n*r);
            var nextB = World(b+n*end);
            var color = n.Y + .55f*n.Z - .25f*n.X > -.15f ? lit : shade;
            _mesh.AddTriangle(lastA,nextA,nextB,color);
            _mesh.AddTriangle(lastA,nextB,lastB,color);
            _mesh.AddTriangle(start,nextA,lastA,shade);
            _mesh.AddTriangle(finish,lastB,nextB,lit);
            lastA = nextA;
            lastB = nextB;
        }
    }

    internal static Vector3 Finger(PilotHand h, int i, PilotModel? body)
    {
        var p = h.Pose;
        var inward = -h.Side * p.Right;
        float bend = h.Curl[i];
        float scale = i switch { 2=>1.06f, 3=>.96f, 4=>.80f, _=>1 };
        var at = p.Translation + p.Up*(.053f-.021f*i) + p.Forward*.036f - inward*.013f;
        for (int j=0;j<3;j++)
        {
            float phi = bend * (j switch { 0 => .99f, 1 => 2.25f, _ => 3.15f });
            float length = scale*(j switch { 0=>.039f, 1=>.026f, _=>.021f });
            var next = at + length*(p.Forward*MathF.Cos(phi)+inward*MathF.Sin(phi)+p.Up*((2-i)*.045f));
            float radius = (.0107f - j*.001f)*scale;
            body?.Tube(at,next,radius,radius*.94f,j==2 ? Rubber : Cloth,Carbon);
            body?.Tube(at,at+(next-at)*.18f,radius*1.05f,radius*1.05f,Rubber,Carbon);
            at = next;
        }
        return at;
    }

    internal void Control(PilotHand h)
    {
        // The native cabin mesh supplies both handles.
        var accent=h.Held?Amber:Cyan;
        if (h.Native || !h.Valid || !CockpitOptions.Current.Hands) return;

        var p = h.Pose;
        var c = p.Translation;
        var inward = p.Right * -h.Side;
        var wrist = c - p.Forward*.047f;
        Tube(wrist-p.Forward*.081f,wrist,.049f,.036f,Cloth,Rubber);
        Tube(wrist-p.Forward*.025f,wrist-p.Forward*.006f,.047f,.046f,Carbon,Rubber);
        Tube(wrist-p.Forward*.018f,wrist-p.Forward*.012f,.048f,.048f,accent,Carbon);
        // Overlapping tapered segments give the palm width without a spherical wrist.
        for (int j=-1;j<=1;j++)
        {
            var offset = p.Up*(j*.020f)-inward*.016f;
            Tube(wrist+offset*.52f,c+offset+p.Forward*.039f,.018f,.020f,Rubber,Carbon);
            Tube(c+offset-inward*.017f-p.Forward*.019f,c+offset-inward*.017f+p.Forward*.031f,.010f,.012f,Armor,Cloth);
        }
        for (int i=1;i<=4;i++) Finger(h,i,this);
        var thumb=c+p.Up*.026f-p.Forward*.022f+inward*.010f;
        for (int j=1;j<=3;j++)
        {
            var next=thumb+ThumbPose.Glove(j,p.Forward,inward,p.Up,h.Curl[0]);
            float radius=.020f-.002f*j;
            Tube(thumb,next,radius,radius-.002f,j==3?Armor:Cloth,Rubber);
            thumb=next;
        }
    }

    private void Face(Vector3 center,Vector3 right,Vector3 up,float width,float height,ColorSRGB color)
    {
        var x=right*(width*.5f);
        var y=up*(height*.5f);
        var a=World(center-x+y);
        var b=World(center-x-y);
        var c=World(center+x-y);
        var d=World(center+x+y);
        _mesh.AddTriangle(a,b,c,color,false);
        _mesh.AddTriangle(a,c,d,color,false);
        _mesh.AddTriangle(a,c,b,color,false);
        _mesh.AddTriangle(a,d,c,color,false);
    }

    private void Text(Vector3 center,Vector3 right,Vector3 up,string text,float pitch,ColorSRGB color)
    {
        var pen=new Pen(this,center,right,up,pitch);
        for(int n=0;n<text.Length;n++)
        {
            float x=(n-(text.Length-1)*.5f)*4-1.28f;
            foreach(var stroke in SmoothFont.Get(text[n]))
                pen.Line(x+stroke.X,2.16f-stroke.Y,x+stroke.U,2.16f-stroke.V,.68f,color);
        }
    }

    internal void Caption(Vector3 at,string text,bool contact=false,float pitch=.0027f,Vector3? fixedNormal=null)
    {
        var normal=fixedNormal??Vector3.Normalize(-at);
        var right=Vector3.Normalize(Vector3.Cross(Vector3.Up,normal));
        var up=Vector3.Cross(normal,right);
        Face(at,right,up,(4*text.Length+4)*pitch,8*pitch,Carbon);
        Text(at+normal*.001f,right,up,text,pitch,contact?Amber:Cyan);
    }
}
