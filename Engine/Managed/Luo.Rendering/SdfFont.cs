using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Luo.Rendering;

// Static Alpha8 SDF faces exported by Tests/Rendering/Tools/ExportTmpFont.py.
internal sealed class SdfFont
{
    private readonly record struct Glyph(float Width, float Height, float BearingX, float BearingY,
        float Advance, int X, int Y, int RectWidth, int RectHeight, float Scale, int Atlas);
    private readonly record struct Atlas(int Width, int Height, byte[] Pixels);
    private readonly record struct Adjustment(float X, float Y, float Advance);
    private readonly record struct Pair(Adjustment First, Adjustment Second);
    private readonly record struct Item(Glyph Glyph, float X, float Y, float Scale);
    private sealed record Line(List<Item> Items, float Width);

    private readonly Dictionary<int, Glyph> glyphs = new();
    private readonly Dictionary<int, int> characters = new();
    private readonly Dictionary<(int, int), Pair> pairs = new();
    private readonly List<Atlas> atlases = new();
    private readonly float pointSize, ascent, descent, lineHeight, gradient, normalWeight, boldWeight;
    private readonly float faceDilate, scaleRatio, padding;

    private static float Float(JsonElement value)
    {
        float result=value.GetSingle();
        return float.IsFinite(result) ? result : throw new InvalidDataException("Non-finite SDF font value.");
    }
    private static float Positive(JsonElement obj, string name)
    {
        float value=Float(obj.GetProperty(name));
        return value>0 ? value : throw new InvalidDataException("Invalid SDF font " + name);
    }
    private static byte[] ReadEntry(ZipArchive archive, string name, int limit)
    {
        var entry=archive.GetEntry(name) ?? throw new InvalidDataException("Missing SDF font entry " + name);
        if (entry.Length<0 || entry.Length>limit) throw new InvalidDataException("SDF font entry is too large.");
        using var stream=entry.Open();
        byte[] data=new byte[checked((int)entry.Length)];
        stream.ReadExactly(data);
        if (stream.ReadByte()!=-1) throw new InvalidDataException("Invalid SDF font entry length.");
        return data;
    }

    internal SdfFont(string path)
    {
        using var archive=ZipFile.OpenRead(path);
        using var document=JsonDocument.Parse(ReadEntry(archive,"manifest.json",32*1024*1024));
        JsonElement root=document.RootElement;
        if (root.GetProperty("version").GetInt32()!=1) throw new InvalidDataException("Unsupported SDF font version.");
        pointSize=Positive(root,"pointSize"); lineHeight=Positive(root,"lineHeight");
        ascent=Float(root.GetProperty("ascent")); descent=Float(root.GetProperty("descent"));
        gradient=Positive(root,"gradient"); padding=Positive(root,"quadPadding");
        normalWeight=Float(root.GetProperty("weightNormal")); boldWeight=Float(root.GetProperty("weightBold"));
        faceDilate=Float(root.GetProperty("faceDilate")); scaleRatio=Float(root.GetProperty("scaleRatio"));

        long total=0;
        foreach (JsonElement dimensions in root.GetProperty("atlases").EnumerateArray())
        {
            int w=dimensions[0].GetInt32(), h=dimensions[1].GetInt32();
            if (w<=0 || h<=0 || w>8192 || h>8192 || (total+=(long)w*h)>128*1024*1024 || atlases.Count>=64)
                throw new InvalidDataException("Invalid SDF font atlas dimensions.");
            byte[] data=ReadEntry(archive,$"atlas/{atlases.Count}.bin",checked(w*h));
            if (data.Length!=w*h) throw new InvalidDataException("Invalid SDF font atlas size.");
            atlases.Add(new Atlas(w,h,data));
        }
        foreach (JsonProperty property in root.GetProperty("glyphs").EnumerateObject())
        {
            JsonElement a=property.Value;
            if (a.GetArrayLength()!=11) throw new InvalidDataException("Invalid SDF glyph.");
            var g=new Glyph(Float(a[0]),Float(a[1]),Float(a[2]),Float(a[3]),Float(a[4]),
                a[5].GetInt32(),a[6].GetInt32(),a[7].GetInt32(),a[8].GetInt32(),Float(a[9]),a[10].GetInt32());
            if (g.Atlas<0 || g.Atlas>=atlases.Count || g.Width<0 || g.Height<0 || g.Scale<=0 ||
                g.X<0 || g.Y<0 || g.RectWidth<0 || g.RectHeight<0 ||
                (long)g.X+g.RectWidth>atlases[g.Atlas].Width || (long)g.Y+g.RectHeight>atlases[g.Atlas].Height)
                throw new InvalidDataException("Invalid SDF glyph bounds.");
            glyphs.Add(int.Parse(property.Name,System.Globalization.CultureInfo.InvariantCulture),g);
        }
        foreach (JsonProperty property in root.GetProperty("characters").EnumerateObject())
        {
            int code=int.Parse(property.Name,System.Globalization.CultureInfo.InvariantCulture), index=property.Value.GetInt32();
            if (!Rune.IsValid(code) || !glyphs.ContainsKey(index)) throw new InvalidDataException("Invalid SDF character.");
            characters.Add(code,index);
        }
        foreach (JsonProperty property in root.GetProperty("pairs").EnumerateObject())
        {
            string[] ids=property.Name.Split(',');
            if (ids.Length!=2 || property.Value.GetArrayLength()!=6) throw new InvalidDataException("Invalid SDF pair.");
            int a=int.Parse(ids[0],System.Globalization.CultureInfo.InvariantCulture);
            int b=int.Parse(ids[1],System.Globalization.CultureInfo.InvariantCulture);
            var v=property.Value;
            pairs.Add((a,b),new Pair(new(Float(v[0]),Float(v[1]),Float(v[2])),
                new(Float(v[3]),Float(v[4]),Float(v[5]))));
        }
        if (atlases.Count==0 || characters.Count==0) throw new InvalidDataException("Empty SDF font.");
    }

    internal float LineAdvance => lineHeight/pointSize;

    private int Resolve(Rune rune)
    {
        if (characters.TryGetValue(rune.Value,out int index) ||
            characters.TryGetValue(0xfffd,out index) || characters.TryGetValue('?',out index)) return index;
        throw new InvalidDataException($"SDF font has no glyph for U+{rune.Value:X} or replacement character.");
    }

    private List<Line> Layout(string text, float size, bool bold, float wrapWidth)
    {
        float scale=size/pointSize;
        var lines=new List<Line>();
        string[] paragraphs=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
        foreach (string paragraph in paragraphs)
        {
            var runes=paragraph.Replace("\t","    ").EnumerateRunes().ToArray();
            var ids=new int[runes.Length];
            for (int i=0;i<ids.Length;i++) ids[i]=Resolve(runes[i]);

            Line Shape(int start, int end)
            {
                var offsets=new Adjustment[end-start];
                for (int i=start;i+1<end;i++)
                    if (pairs.TryGetValue((ids[i],ids[i+1]),out Pair p))
                    {
                        int j=i-start;
                        var a=offsets[j]; var b=offsets[j+1];
                        offsets[j]=new(a.X+p.First.X,a.Y+p.First.Y,a.Advance+p.First.Advance);
                        offsets[j+1]=new(b.X+p.Second.X,b.Y+p.Second.Y,b.Advance+p.Second.Advance);
                    }
                float x=0;
                var items=new List<Item>(end-start);
                for (int i=start;i<end;i++)
                {
                    Glyph g=glyphs[ids[i]]; Adjustment a=offsets[i-start];
                    items.Add(new(g,x+a.X*scale,a.Y*scale,scale*g.Scale));
                    x+=(g.Advance*g.Scale+a.Advance)*scale;
                }
                return new(items,x);
            }

            if (ids.Length==0) { lines.Add(new(new(),0)); continue; }
            int begin=0;
            while (begin<ids.Length)
            {
                int end=begin, lastBreak=-1;
                float x=0;
                while (end<ids.Length)
                {
                    Glyph g=glyphs[ids[end]];
                    float next=x+g.Advance*g.Scale*scale;
                    if (end>begin && pairs.TryGetValue((ids[end-1],ids[end]),out Pair pair))
                        next+=pair.First.Advance*scale+pair.Second.Advance*scale;
                    if (end>begin && next>wrapWidth) break;
                    x=next;
                    if (Rune.IsWhiteSpace(runes[end]) || runes[end].Value>=0x2e80) lastBreak=end+1;
                    end++;
                }
                if (end<ids.Length && lastBreak>begin) end=lastBreak;
                lines.Add(Shape(begin,end));
                begin=end;
            }
        }
        return lines;
    }

    internal float MeasureWidth(string text, float size, bool bold) =>
        Layout(text,size,bold,float.PositiveInfinity).Max(line=>line.Width);

    private static float Sample(Atlas atlas, float x, float y)
    {
        int x0=(int)MathF.Floor(x), y0=(int)MathF.Floor(y);
        float fx=x-x0, fy=y-y0;
        float At(int i,int j) => (uint)i<(uint)atlas.Width && (uint)j<(uint)atlas.Height
            ? atlas.Pixels[j*atlas.Width+i]/255f : 0;
        return (At(x0,y0)*(1-fx)+At(x0+1,y0)*fx)*(1-fy) +
            (At(x0,y0+1)*(1-fx)+At(x0+1,y0+1)*fx)*fy;
    }

    internal byte[] Rasterize(string text, int width, int height, float size, bool bold,
        ScreenTextAlign horizontal, ScreenTextAlign vertical, float baselineOffset, ScreenTextLayout mode,
        float? layoutWidth=null, float? layoutHeight=null, float offsetX=0, float offsetY=0)
    {
        float layoutW=layoutWidth ?? width, layoutH=layoutHeight ?? height;
        var lines=Layout(text,size,bold,layoutW);
        float scale=size/pointSize, advance=lineHeight*scale;
        float top=-ascent*scale, bottom=(lines.Count-1)*advance-descent*scale;
        if (mode==ScreenTextLayout.Midline)
        {
            top=float.PositiveInfinity; bottom=float.NegativeInfinity;
            for (int i=0;i<lines.Count;i++)
                foreach (Item item in lines[i].Items)
                {
                    Glyph g=item.Glyph;
                    if (g.Width<=0 || g.Height<=0) continue;
                    float baseline=i*advance-item.Y;
                    top=MathF.Min(top,baseline-(g.BearingY+padding)*item.Scale);
                    bottom=MathF.Max(bottom,baseline-(g.BearingY-g.Height-padding)*item.Scale);
                }
            if (!float.IsFinite(top)) { top=0; bottom=0; }
        }
        float origin=vertical switch {
            ScreenTextAlign.Near => -top,
            ScreenTextAlign.Far => layoutH-bottom,
            _ => (layoutH-top-bottom)*.5f
        };
        origin+=baselineOffset;
        float weight=((bold ? boldWeight : normalWeight)/4+faceDilate)*scaleRatio*.5f;
        float sdfScale=scale*gradient*MathF.Sqrt(2);
        byte[] rgba=new byte[checked(width*height*4)];
        for (int i=0;i<rgba.Length;i+=4) rgba[i]=rgba[i+1]=rgba[i+2]=255;
        for (int i=0;i<lines.Count;i++)
        {
            Line line=lines[i];
            float x=horizontal switch { ScreenTextAlign.Center => (layoutW-line.Width)*.5f,
                ScreenTextAlign.Far => layoutW-line.Width, _ => 0 };
            x+=offsetX;
            float baseline=origin+i*advance+offsetY;
            foreach (Item item in line.Items)
            {
                Glyph g=item.Glyph;
                if (g.Width<=0 || g.Height<=0 || g.RectWidth<=0 || g.RectHeight<=0) continue;
                float left=x+item.X+(g.BearingX-padding)*item.Scale;
                float y=baseline-item.Y-(g.BearingY+padding)*item.Scale;
                float w=(g.Width+2*padding)*item.Scale, h=(g.Height+2*padding)*item.Scale;
                int x0=Math.Max(Math.Max(0,(int)MathF.Ceiling(offsetX-.5f)),(int)MathF.Ceiling(left-.5f));
                int x1=Math.Min(Math.Min(width,(int)MathF.Ceiling(offsetX+layoutW-.5f)),(int)MathF.Ceiling(left+w-.5f));
                int y0=Math.Max(Math.Max(0,(int)MathF.Ceiling(offsetY-.5f)),(int)MathF.Ceiling(y-.5f));
                int y1=Math.Min(Math.Min(height,(int)MathF.Ceiling(offsetY+layoutH-.5f)),(int)MathF.Ceiling(y+h-.5f));
                for (int py=y0;py<y1;py++)
                {
                    float v=(py+.5f-y)/h;
                    for (int px=x0;px<x1;px++)
                    {
                        float u=(px+.5f-left)/w;
                        float c=Sample(atlases[g.Atlas],g.X-padding+u*(g.RectWidth+2*padding)-.5f,
                            g.Y-padding+(1-v)*(g.RectHeight+2*padding)-.5f);
                        float alpha=Math.Clamp(.5f+(c-.5f+weight)*sdfScale,0,1);
                        int index=(py*width+px)*4+3;
                        rgba[index]=(byte)Math.Clamp((int)MathF.Round(alpha*255+rgba[index]*(1-alpha)),0,255);
                    }
                }
            }
        }
        return rgba;
    }
}
