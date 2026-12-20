using System.Globalization;
using Keen.VRage.Library.Mathematics;

namespace HaxVR.Client.Core.Render;

internal sealed partial class PilotModel
{
    internal void DrawFlightHud(MatrixD frame,FlightCue cue,bool external=false)
    {
        var previous=_toWorld;
        _toWorld=frame;
        try
        {
            var cfg=CockpitOptions.Current;
            float unit=cfg.Distance;
            // Fixed glass in front of the seat. The player can lean or look past it.
            var center=unit*Vector3.Forward+Vector3.Up*(cfg.HudY+.05f);
            var pitchUp=new Vector3(cue.Up.X,cue.Up.Y,0);
            var level=new Vector3(cue.Up.Y,-cue.Up.X,0);
            for(int pass=0;pass<2;pass++)
            {
                bool outline=pass==0;
                var plane=center+Vector3.Backward*(outline?0:.0006f);
                var markerColor=outline?Black:cue.Aft?Amber:Green;
                var ticks=outline?Black:Green;
                float stroke=outline?.0043f:.0022f;
                var fixedPen=new Pen(this,plane,Vector3.Right,Vector3.Up,unit);
                if (!external && cue.HasGravity)
                {
                    var ladder=new Pen(this,plane,level,pitchUp,unit);
                    int closest=5*(int)MathF.Round(cue.Pitch/5);
                    for (int angle=closest-5;angle<=closest+5;angle+=5)
                    {
                        if (Math.Abs(angle)>90) continue;
                        float y=cue.Rung(angle);
                        if (MathF.Abs(y)>.112f) continue;
                        float width=angle==0?.079f:.047f;
                        for(int side=-1;side<=1;side+=2)
                        {
                            float end=width*side;
                            if (angle<0)
                            {
                                ladder.Line(.018f*side,y,.029f*side,y,stroke,ticks);
                                ladder.Line(.036f*side,y,end,y,stroke,ticks);
                            }
                            else ladder.Line(.018f*side,y,end,y,stroke,ticks);
                            if (angle!=0) ladder.Line(end,y,end,y-Math.Sign(angle)*.007f,stroke,ticks);
                        }
                        var label=plane+unit*(pitchUp*y+level*(width+.021f));
                        string digits=angle.ToString(CultureInfo.InvariantCulture);
                        Text(label,level,pitchUp,digits,unit*(outline?.00265f:.00237f),ticks);
                    }
                    fixedPen.Line(-.013f,0,-.005f,0,stroke,outline?Black:White);
                    fixedPen.Line(.005f,0,.013f,0,stroke,outline?Black:White);
                }
                if (cue.Moving)
                {
                    float x=cue.Marker.X,y=cue.Marker.Y;
                    if (cue.AtEdge)
                    {
                        float len=cue.Marker.Length();
                        if (len>.0001f)
                        {
                            float dx=x/len,dy=y/len;
                            fixedPen.Line(x,y,x-dx*.014f+dy*.007f,y-dy*.014f-dx*.007f,stroke,markerColor);
                            fixedPen.Line(x,y,x-dx*.014f-dy*.007f,y-dy*.014f+dx*.007f,stroke,markerColor);
                        }
                    }
                    else
                    {
                        fixedPen.Arc(x,y,.009f,0,MathF.Tau,stroke,markerColor,24);
                        fixedPen.Line(x-.021f,y,x-.009f,y,stroke,markerColor);
                        fixedPen.Line(x+.009f,y,x+.021f,y,stroke,markerColor);
                        fixedPen.Line(x,y+.009f,x,y+.018f,stroke,markerColor);
                    }
                }
            }
            if (external) return;
            // Keep the center clear and omit fields without a meaningful reading.
            void Readout(float x,float y,string text,ColorSRGB ink)
            {
                var at=center+unit*(Vector3.Right*x+Vector3.Up*y);
                float p=.00275f*unit;
                Face(at,Vector3.Right,Vector3.Up,(4*text.Length+4)*p,7.6f*p,Black);
                Text(at+Vector3.Backward*.0008f,Vector3.Right,Vector3.Up,text,p,ink);
            }
            if (cue.HasGravity)
            {
                Readout(-.217f,-.027f,FormattableString.Invariant($"{cue.G:0.00} G"),White);
                Readout(.217f,0,FormattableString.Invariant($"{cue.Pitch:+0;-0;0} DEG"),Green);
                if (cue.Altitude is int altitude)
                    Readout(.217f,-.027f,FormattableString.Invariant($"{altitude} M"),White);
            }
        }
        finally { _toWorld=previous; }
    }
}