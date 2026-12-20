using Rectangle = System.Drawing.Rectangle;

namespace HaxVR.Client.Core.Render;

// Bounds are measured in Avalonia's visual root. Convert at capture time so UI
// scaling and the headset's render resolution can change independently.
internal sealed record HudRegion(float L,float T,float R,float B)
{
    internal static readonly HudRegion Full=new(0,0,1,1);

    internal Rectangle? Pixels(int width,int height,int pad=0)
    {
        if (width<=0 || height<=0 || !(L>=0 && T>=0 && R>L && B>T && R<=1 && B<=1)) return null;
        return Rectangle.FromLTRB(Math.Max(0,(int)MathF.Floor(L*width)-pad),
            Math.Max(0,(int)MathF.Floor(T*height)-pad),
            Math.Min(width,(int)MathF.Ceiling(R*width)+pad),
            Math.Min(height,(int)MathF.Ceiling(B*height)+pad));
    }

    internal Rectangle? ToolbarMask(int width,int height,HudRegion? panel)
    {
        var strip=Pixels(width,height,3);
        if (strip is not { } icons || R-L>.9f || B-T>.3f) return null;
        // Negative margins let the tiles overhang their parent. Ignore a parent
        // that spans the whole HUD or no longer belongs to these tiles.
        if (panel?.Pixels(width,height,3) is { } box && box.IntersectsWith(icons)
            && box.Width<=width*.92f && box.Height<=height*.35f)
            return Rectangle.Union(icons,box);
        return icons;
    }

    internal Rectangle? ViewToolbar(int width,int height,HudRegion? panel)
    {
        if (ToolbarMask(width,height,panel) is not { } row) return null;
        // The measured nine slots exclude the left page badge and the extra
        // rightmost empty-hands slot. The small caption sits above the row.
        float cell=(R-L)/9;
        var extended=new HudRegion(Math.Max(0,L-.7f*cell),Math.Max(0,T-.5f*(B-T)),
            Math.Min(1,R+cell),B);
        return extended.Pixels(width,height,3) is { } outer ? Rectangle.Union(row,outer) : row;
    }

    internal HudRegion Union(HudRegion other)=>new(Math.Min(L,other.L),Math.Min(T,other.T),
        Math.Max(R,other.R),Math.Max(B,other.B));

    internal Rectangle? ToggleMask(int width,int height) =>
        R-L<=.5f && B-T<=.3f ? Pixels(width,height,3) : null;
}

// Only the ten native icons are displayed. Mask the wider original area
// (including its page badge and caption) after the replacement is visible.
internal static class ToolbarFrame
{
    internal static Rectangle? Icons(HudRegion? tiles,int width,int height)
    {
        if (tiles==null || tiles.ToolbarMask(width,height,null)==null) return null;
        float pitch=(tiles.R-tiles.L)/9;
        if (pitch*width<1) return null;
        return new HudRegion(tiles.L,tiles.T,tiles.R+pitch,tiles.B).Pixels(width,height);
    }
}
