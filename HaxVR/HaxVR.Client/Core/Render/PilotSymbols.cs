using Keen.VRage.Library.Mathematics;

namespace HaxVR.Client.Core.Render;

internal sealed partial class PilotModel
{
    private static readonly ColorSRGB Black=new(4,7,11,255);
    private static readonly ColorSRGB White=new(252,255,255,255);
    private static readonly ColorSRGB Halo=new(66,102,121,255);
    private static readonly ColorSRGB Dim=new(180,190,198,255);
    private static readonly ColorSRGB Green=new(153,255,210,255);

    // Draw directly in the plane of a physical switch or a ship-fixed glass panel.
    private readonly struct Pen(PilotModel model,Vector3 origin,Vector3 right,Vector3 up,float unit)
    {
        private Vector3 Point(float x,float y)=>origin+(right*x+up*y)*unit;
        internal void Line(float ax,float ay,float bx,float by,float stroke,ColorSRGB color)
        {
            float x=bx-ax,y=by-ay;
            float length=MathF.Sqrt(x*x+y*y);
            if (length<.00001f) return;
            model.Face(Point((ax+bx)*.5f,(ay+by)*.5f),(right*x+up*y)/length,
                (up*x-right*y)/length,(length+stroke*.36f)*unit,stroke*unit,color);
        }

        internal void Arc(float x,float y,float radius,float start,float sweep,float width,ColorSRGB ink,int count=20)
        {
            float ax=x+radius*MathF.Cos(start),ay=y+radius*MathF.Sin(start);
            for (int i=1;i<=count;i++)
            {
                float angle=start+sweep*i/count;
                float bx=x+radius*MathF.Cos(angle),by=y+radius*MathF.Sin(angle);
                Line(ax,ay,bx,by,width,ink);
                ax=bx; ay=by;
            }
        }

        internal void Backing(bool power)
        {
            const int sides=32;
            var mid=model.World(origin);
            var last=model.World(Point(1,0));
            var center=power?new ColorSRGB(32,48,56,255):Black;
            for(int i=1;i<=sides;i++)
            {
                float angle=i*(MathF.Tau/sides);
                var next=model.World(Point(MathF.Cos(angle),MathF.Sin(angle)));
                model._mesh.AddTriangle(mid,center,last,Black,next,Black,false);
                model._mesh.AddTriangle(mid,center,next,Black,last,Black,false);
                last=next;
            }
        }

        internal void Icon(int id,ColorSRGB ink,float w)
        {
            const float pi=MathF.PI;
            switch(id)
            {
                case 0: case 8: // door
                    Line(-.49f,-.54f,-.49f,.54f,w,ink);
                    Line(-.49f,.54f,.09f,.54f,w,ink); Line(-.49f,-.54f,.09f,-.54f,w,ink);
                    Line(-.18f,0,.58f,0,w,ink); Line(.29f,.31f,.60f,0,w,ink); Line(.29f,-.31f,.60f,0,w,ink); break;
                case 1: // light
                    Arc(0,.15f,.42f,-.79f,4.72f,w,ink,16);
                    Line(-.29f,-.15f,-.20f,-.36f,w,ink); Line(.29f,-.15f,.20f,-.36f,w,ink);
                    Line(-.20f,-.36f,.20f,-.36f,w,ink); Line(-.15f,-.61f,.15f,-.61f,w,ink); break;
                case 2: // dampeners
                    Line(0,-.53f,0,.53f,w,ink);
                    Line(-.61f,.36f,-.28f,0,w,ink); Line(-.61f,-.36f,-.28f,0,w,ink);
                    Line(.61f,.36f,.28f,0,w,ink); Line(.61f,-.36f,.28f,0,w,ink); break;
                case 3: // parking brake
                    Line(-.19f,-.48f,-.19f,.49f,w,ink); Line(-.19f,.49f,.08f,.49f,w,ink);
                    Arc(.08f,.23f,.26f,-pi/2,pi,w,ink,10); Line(-.19f,-.03f,.08f,-.03f,w,ink);
                    Arc(0,0,.65f,-.68f,1.36f,w,ink,7); Arc(0,0,.65f,pi-.68f,1.36f,w,ink,7); break;
                case 4: // crescent
                    Arc(0,0,.58f,1.36f,4.08f,w,ink);
                    Arc(.34f,.21f,.43f,2.10f,2.83f,w,ink,13); break;
                case 5:
                    Arc(0,-.055f,.51f,2.19f,5.05f,w,ink); Line(0,.62f,0,-.04f,w,ink); break;
                case 9: case 10:
                    float dx=id==9?-1:1;
                    Line(-.19f*dx,.50f,.29f*dx,0,w,ink); Line(-.19f*dx,-.50f,.29f*dx,0,w,ink); break;
                case 20: case 21: case 22: case 23:
                    float y=id==20 || id==22?1:-1;
                    Line(-.46f,0,0,.48f*y,w,ink); Line(.46f,0,0,.48f*y,w,ink);
                    if (id<=21) Line(0,-.57f*y,0,.44f*y,w,ink);
                    else { Line(-.46f,-.48f*y,0,0,w,ink); Line(.46f,-.48f*y,0,0,w,ink); }
                    break;
                case 24: // HUD
                    Line(-.62f,.37f,.62f,.37f,w,ink); Line(-.62f,.37f,-.48f,-.39f,w,ink);
                    Line(.62f,.37f,.48f,-.39f,w,ink); Line(-.48f,-.39f,.48f,-.39f,w,ink);
                    Line(-.32f,.02f,-.13f,.02f,w,ink); Line(.13f,.02f,.32f,.02f,w,ink); break;
                case 25:
                    Line(-.55f,.34f,.14f,.34f,w,ink); Line(-.55f,-.34f,.14f,-.34f,w,ink);
                    Line(-.55f,-.34f,-.55f,.34f,w,ink); Line(.14f,-.34f,.14f,.34f,w,ink);
                    Line(.14f,0,.58f,.34f,w,ink); Line(.14f,0,.58f,-.34f,w,ink); Line(.58f,.34f,.58f,-.34f,w,ink); break;
                case 26:
                    Arc(0,0,.42f,0,MathF.Tau,w,ink);
                    Line(-.70f,0,-.26f,0,w,ink); Line(.26f,0,.70f,0,w,ink);
                    Line(0,-.70f,0,-.26f,w,ink); Line(0,.26f,0,.70f,w,ink); break;
                case 27:
                    Arc(0,-.39f,.76f,.56f,2.02f,w,ink,12);
                    Arc(0,.39f,.76f,pi+.56f,2.02f,w,ink,12);
                    Arc(0,0,.13f,0,MathF.Tau,w,ink,8); break;
                default: Arc(0,0,.31f,0,MathF.Tau,w,ink,12); break;
            }
        }
    }

    internal void ToolbarLabel(Vector3 center,Cabin cabin,string name,bool preview)
    {
        var normal=cabin.PanelNormal(15);
        var right=cabin.StripRight;
        var up=Vector3.Cross(normal,right);
        float pitch=cabin.StripPitch;
        float pixel=Math.Min(.0015f,pitch*.062f);
        int max=Math.Max(4,(int)(pitch*8/(4*pixel)));
        if (name.Length>max) name=name[..(max-3)]+"...";
        var at=center+up*(pitch*.99f)+normal*.003f;
        Face(at,right,up,(4*name.Length+5)*pixel,7*pixel,Black);
        Text(at+normal*.001f,right,up,name,pixel,preview?Amber:Cyan);
    }

    internal void Symbol(Vector3 at,int id,bool hover,bool lit,bool powered,Cabin cabin)
    {
        var normal=cabin.PanelNormal(id);
        var right=MathF.Abs(normal.Y)>.95f?Vector3.Right:Vector3.Normalize(Vector3.Cross(Vector3.Up,normal));
        var up=Vector3.Cross(normal,right);
        float w=cabin.IconSize(id);
        if (id is >=11 and <=19 or 28)
        {
            // SteamVR draws its icon strip over scene geometry. Keep the active
            // marker below the tile and the hover cue above, in the strip's axes.
            right=cabin.StripRight;
            up=Vector3.Cross(normal,right);
            float pitch=cabin.StripPitch;
            if (lit)
            {
                var center=at-up*(pitch*.76f)+normal*.0025f;
                Face(center,right,up,pitch*.86f,pitch*.36f,Black);
                var mark=new Pen(this,center+normal*.001f,right,up,pitch);
                mark.Line(-.34f,-.085f,.34f,-.085f,.075f,Cyan);
                mark.Line(-.15f,-.06f,0,.105f,.090f,Cyan);
                mark.Line(0,.105f,.15f,-.06f,.090f,Cyan);
            }
            if (hover)
            {
                var top=at+up*(pitch*(ToolbarMirror.Visible?1.46f:.65f))+normal*.0025f;
                Face(top,right,up,pitch*.78f,pitch*.18f,Black);
                Face(top+normal*.001f,right,up,pitch*.66f,pitch*.10f,Amber);
            }
            if (ToolbarMirror.Visible) return;
        }
        float radius=w*(id is >=11 and <=19?.48f:.60f);
        new Pen(this,at+normal*.001f,right,up,radius).Backing(powered);
        var icon=new Pen(this,at+normal*.0018f,right,up,radius);
        if (hover || lit) icon.Arc(0,0,.91f,0,MathF.Tau,.12f,hover?Amber:Cyan,28);
        if (powered) icon.Icon(id,Halo,.27f);
        icon.Icon(id,powered?White:Dim,.158f);
    }
}