namespace HaxVR.Client.Core.Render;

// Measurements in key pitches. The toolbar origin is the centre of the icon row.
internal static class LowerHud
{
    internal const float Bottom=-.60f, Opacity=.82f, Pitch=.030f, FreePitch=Pitch*1.5f;
    internal static float Spacing(bool mounted)=>mounted?Pitch:FreePitch;
    internal const float Half=6, Caption=3.07f, RowHeight=.98f, RowY=1.09f, Gap=.078f;
    internal const float Icon=.36f;
    internal static float BarWidth(bool paired)=>paired?Caption/2:1.86f;
    internal static float Levels(bool paired)=>(BarWidth(paired)+Icon)*(paired?2:1);
    internal static float BarCenter(bool paired,bool ship)=>
        -Half+Icon+BarWidth(paired)/2+(ship?BarWidth(paired)+Icon:0);
    internal const int Suit=1,Ship=2;
    internal static int Level(float x,float y,bool paired)
    {
        float start=x+Half;
        if (!(start>=0 && start<Levels(paired) && Math.Abs(y-RowY)<=RowHeight*.5f)) return 0;
        return paired && start>=Levels(true)/2?Ship:Suit;
    }

    internal static int Hit(float x,float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || Math.Abs(y)>.5f || x< -Half || x>=Half)
            return -1;
        return (int)MathF.Floor(x+Half) switch {0=>9,10=>28,11=>10,var n=>10+n};
    }
}
