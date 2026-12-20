namespace HaxVR.Client.Core.Render;

// One transparent layer over the game's live icons and bars. The full width
// is a multiple of 256 bytes so it can also be used as the D3D12 row pitch.
internal sealed record ToolbarArt(TileInfo Tiles,int Hover,bool Paired,string[] Lines,int Level=0,bool ShowLevels=true)
{
    internal const int Cell=128,Width=12*Cell,Height=266;
    private const uint Cyan=0xfffbdf77,Amber=0xff72baff,White=0xfffaf7ef,Dark=0xff221708;
    private static int Pixels(float cells)=>(int)MathF.Round(cells*Cell);

    internal bool Same(TileInfo tiles,int hover,bool paired,string[] lines,int level=0,bool showLevels=true) =>
        level==Level && showLevels==ShowLevels &&
        ReferenceEquals(tiles,Tiles) && hover==Hover && paired==Paired && Lines.SequenceEqual(lines);

    internal static string[] Wrap(string caption)
    {
        if (caption.Length<=11) return [caption];
        int split=-1;
        for(int i=1;i<caption.Length-1;i++)
            if (caption[i]==' ' && (split<0 || Math.Abs(2*i-caption.Length)<Math.Abs(2*split-caption.Length)))
                split=i;
        if (split<0 || Math.Max(split,caption.Length-split-1)>21) split=Math.Min(21,caption.Length/2);
        string rest=caption[split..].TrimStart();
        return [caption[..split],rest.Length>21?rest[..18]+"...":rest];
    }

    internal void Draw(uint[] pixels)
    {
        Array.Clear(pixels);
        void Box(int x,int y,int w,int h,uint color)
        {
            for(int i=0;i<h;i++) Array.Fill(pixels,color,(y+i)*Width+x,w);
        }
        void Text(string s,int x,int y,int scale,uint color) =>
            SmoothFont.Draw(pixels,Width,s,x-(s.Length*4-1)*scale/2,y-5*scale/2,scale,color);

        int top=Pixels(LowerHud.RowHeight);
        int label=Width-Pixels(LowerHud.Caption);
        int start=Pixels(LowerHud.Levels(Paired)+LowerHud.Gap),end=label-Pixels(LowerHud.Gap);
        if (ShowLevels)
        {
            int field=Pixels(LowerHud.Levels(Paired)/(Paired?2:1)),icon=Pixels(LowerHud.Icon);
            for(int i=0;i<(Paired?2:1);i++)
            {
                bool selected=Level==i+1;
                int left=i*field;
                Box(left,0,icon-1,top,selected?0xff172432:Dark);
                uint ink=selected?Amber:i==0?Cyan:White;
                for(int y=-22;y<=22;y++)
                for(int x=-20;x<=20;x++)
                {
                    int d=Math.Abs(x);
                    // Helmet with a cut-out visor and collar, or a swept-wing ship.
                    bool helmet=(x*x+(y+4)*(y+4)<=17*17 && !(d<=12 && y>=-10 && y<=1))
                        || (d>=16 && d<=19 && y>=-6 && y<=5)
                        || (d<=13 && y>=15 && y<=19);
                    bool ship=(y<=14 && d*5<=y+23)
                        || (d<=19 && y>=d-9 && y<=10+d/3)
                        || (d>=4 && d<=8 && y>=12 && y<=20);
                    if (i==0?helmet:ship) pixels[(top/2+y)*Width+left+icon/2+x]=ink;
                }
            }
        }
        Box(start,0,end-start,top,Dark);
        // Keep the numbers centred over the toolbar even with just suit bars.
        if (Lines.Length>0)
        {
            int available=end-start;
            int units=Lines.Sum(s=>s.Length+1);
            int scale=Math.Clamp(available/(4*units),1,10);
            int first=Math.Clamp(Width/2-2*scale*units,start,end-4*scale*units);
            int x=first;
            foreach(string value in Lines)
            {
                int w=(value.Length+1)*4*scale;
                if (x>first) Box(x-1,top/4,2,top/2,0xff645038);
                Text(value,x+w/2,top/2,scale,White);
                x+=w;
            }
        }
        Box(label,0,Width-label,top,Hover>=0?Amber:0xff594830);
        Box(label+3,3,Width-label-6,top-6,Hover>=0?0xff172432:Dark);
        var names=Wrap(Tiles.Caption(Hover));
        int font=Math.Min(9,(Width-label-24)/(4*Math.Max(1,names.Max(s=>s.Length))));
        for(int i=0;i<names.Length;i++)
            Text(names[i],(label+Width)/2,top/2+(names.Length==1?0:i==0?-27:27),font,Hover>=0?Amber:Cyan);

        int row=Height-Cell;
        for(int i=0;i<12;i++)
        {
            int id=LowerHud.Hit(i-5.5f,0);
            int x=i*Cell;
            bool over=id==Hover;
            if (i==0 || i==11)
            {
                Box(x+2,row+2,Cell-4,Cell-4,over?0xff172432:Dark);
                Text(i==0?"<":">",x+Cell/2,row+Cell/2,13,over?Amber:Cyan);
            }
            if (Tiles.Page>0 && i==(Tiles.Selected<0?10:Tiles.Selected+1))
                Box(x+9,Height-9,Cell-18,8,Cyan);
            if (over)
            {
                Box(x+3,row+2,Cell-6,7,Amber);
                Box(x+3,row+2,5,Cell-14,Amber);
                Box(x+Cell-8,row+2,5,Cell-14,Amber);
            }
        }
    }
}
