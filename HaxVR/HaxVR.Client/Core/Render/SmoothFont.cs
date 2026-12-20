namespace HaxVR.Client.Core.Render;

// Shared stroke outlines for the cockpit mesh and antialiased overlay textures.
// Each pair is a hexadecimal x,y on an 8 by 12 grid. Spaces lift the pen.
internal static class SmoothFont
{
    internal readonly record struct Stroke(float X,float Y,float U,float V);
    private static readonly Stroke[][] Letters=Build();
    private static Stroke[][] Build()
    {
        var letters=new Stroke[128][];
        void Add(char c,string paths)
        {
            var strokes=new List<Stroke>();
            static int Digit(char d)=>d<='9'?d-'0':d-'A'+10;
            foreach(string path in paths.Split(' '))
            {
                for(int i=2;i<path.Length;i+=2)
                    strokes.Add(new(Digit(path[i-2])*.32f,Digit(path[i-1])*.36f,
                        Digit(path[i])*.32f,Digit(path[i+1])*.36f));
            }
            letters[c]=strokes.ToArray();
        }
        Add(' ',"");
        Add('A',"0C408C 1878");
        Add('B',"0C00507183755606 5677897B5C0C");
        Add('C',"82716030211203091A2B3C6C7B8A");
        Add('D',"0C0040617284897A6B4C0C");
        Add('E',"80000C8C 0666");
        Add('F',"80000C 0676");
        Add('G',"82716030211203091A2B3C6C7B8A8747");
        Add('H',"000C 0686 808C");
        Add('I',"1070 404C 1C7C");
        Add('J',"2080897B6C2C1B0A");
        Add('K',"000C 0880 358C");
        Add('L',"000C8C");
        Add('M',"0C0048808C");
        Add('N',"0C008C80");
        Add('O',"30211203091A2B3C5C6B7A898372615030");
        Add('P',"0C0050718284755707");
        Add('Q',"30211203091A2B3C5C6B7A898372615030 588C");
        Add('R',"0C0050718284755707 478C");
        Add('S',"8271602011020415266677888A7B6C2C1B0A");
        Add('T',"0080 404C");
        Add('U',"00091A2B3C5C6B7A8980");
        Add('V',"004C80");
        Add('W',"001C466C80");
        Add('X',"008C 800C");
        Add('Y',"004680 464C");
        Add('Z',"00800C8C");
        Add('0',"30211203091A2B3C5C6B7A898372615030 1963");
        Add('1',"13404C 1C7C");
        Add('2',"03112060718284750C8C");
        Add('3',"0080456577888A7B6C2C1B0A");
        Add('4',"6C600888");
        Add('5',"800005256586888A7B6C2C1B0A");
        Add('6',"716030211203091A2B3C5C6B7A89877565251607");
        Add('7',"00802C");
        Add('8',"30210204152666758482716030 2617080A1B2C6C7B8A887766");
        Add('9',"1B2C5C6B7A898372615030211203051627677685");
        Add('+',"0686 424A");
        Add('-',"1676");
        Add('/',"0C80");
        Add('%',"0C80 001021130300 69798A8C6C69");
        Add('>',"12861A");
        Add('<',"72067A");
        Add('(',"7031131418296C");
        Add(')',"1051737478692C");
        Add('.', "4B4C");
        Add(',', "4B3D");
        Add(':',"4344 4849");
        Add('_',"0C8C");
        Add('!',"4048 4B4C");
        Add('?', "03112060718284754748 4B4C");
        return letters;
    }

    internal static Stroke[] Get(char c)
    {
        int index=char.ToUpperInvariant(c);
        return index<Letters.Length && Letters[index]!=null?Letters[index]:Letters['?'];
    }

    // The overlay uses straight RGBA. Blend only edge pixels, keeping the
    // background intact so thin lettering stays smooth when viewed at an angle.
    internal static void Draw(uint[] buffer,int width,string label,int x,int y,int scale,uint ink)
    {
        int height=buffer.Length/width;
        float radius=.34f*scale;
        foreach(char c in label)
        {
            if (x+3*scale>=width) break;
            foreach(var line in Get(c))
            {
                float ax=x+(.22f+line.X)*scale,ay=y+(.34f+line.Y)*scale;
                float dx=(line.U-line.X)*scale,dy=(line.V-line.Y)*scale;
                float length=dx*dx+dy*dy;
                if (length==0) continue;
                int left=Math.Max(0,(int)(ax+Math.Min(dx,0)-radius-1));
                int right=Math.Min(width-1,(int)(ax+Math.Max(dx,0)+radius+1));
                int top=Math.Max(0,(int)(ay+Math.Min(dy,0)-radius-1));
                int bottom=Math.Min(height-1,(int)(ay+Math.Max(dy,0)+radius+1));
                for(int row=top;row<=bottom;row++)
                for(int col=left;col<=right;col++)
                {
                    float px=col+.5f-ax,py=row+.5f-ay;
                    float t=Math.Clamp((px*dx+py*dy)/length,0,1);
                    px-=t*dx; py-=t*dy;
                    float fraction=radius+.5f-MathF.Sqrt(px*px+py*py);
                    if (fraction<=0) continue;
                    int i=row*width+col;
                    if (fraction>=1) { buffer[i]=ink; continue; }
                    uint a=(uint)(fraction*256),b=256-a,old=buffer[i];
                    const uint mask=0x00ff00ff;
                    buffer[i]=((((ink&mask)*a+(old&mask)*b)>>8)&mask) |
                        ((((ink>>8)&mask)*a+((old>>8)&mask)*b)&0xff00ff00);
                }
            }
            x+=4*scale;
        }
    }
}
