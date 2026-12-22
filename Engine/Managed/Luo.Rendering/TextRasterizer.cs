using System.Runtime.InteropServices;

namespace Luo.Rendering;

// Rasterizes text to straight-alpha white pixels. The sprite supplies the final color.
internal sealed class TextRasterizer : IDisposable
{
    private const int Argb = 0x26200a;
    private const int Pixel = 2;
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInput
    {
        public uint Version;
        public nint DebugCallback;
        public int SuppressBackgroundThread, SuppressExternalCodecs;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)]
    private struct RectF { public float X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapData
    {
        public uint Width, Height;
        public int Stride, PixelFormat;
        public nint Scan0;
        public nuint Reserved;
    }
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdiplusStartup(out nuint token, in StartupInput input, nint output);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern void GdiplusShutdown(nuint token);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipNewPrivateFontCollection(out nint collection);
    [DllImport("gdiplus.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    private static extern int GdipPrivateAddFontFile(nint collection, string filename);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipGetFontCollectionFamilyCount(nint collection, out int count);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipGetFontCollectionFamilyList(nint collection, int count, [Out] nint[] families, out int found);
    [DllImport("gdiplus.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    private static extern int GdipCreateFontFamilyFromName(string name, nint collection, out nint family);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipDeleteFontFamily(nint family);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipCloneFontFamily(nint family, out nint clone);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipDeletePrivateFontCollection(ref nint collection);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipCreateFont(nint family, float size, int style, int unit, out nint font);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipDeleteFont(nint font);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipGetEmHeight(nint family,int style,out ushort height);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipGetLineSpacing(nint family,int style,out ushort spacing);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, nint scan0, out nint bitmap);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipGetImageGraphicsContext(nint image, out nint graphics);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipGraphicsClear(nint graphics, uint color);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipSetPageUnit(nint graphics, int unit);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipSetTextRenderingHint(nint graphics, int hint);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipDeleteGraphics(nint graphics);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipCreateSolidFill(uint color, out nint brush);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipDeleteBrush(nint brush);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipCreateStringFormat(int flags, ushort language, out nint format);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipStringFormatGetGenericTypographic(out nint format);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipGetStringFormatFlags(nint format, out int flags);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipSetStringFormatFlags(nint format, int flags);
    [DllImport("gdiplus.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    private static extern int GdipMeasureString(nint graphics, string text, int length, nint font,
        in RectF layout, nint format, out RectF bounds, out int fitted, out int lines);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipSetStringFormatAlign(nint format, int align);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipSetStringFormatLineAlign(nint format, int align);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipDeleteStringFormat(nint format);
    [DllImport("gdiplus.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    private static extern int GdipDrawString(nint graphics, string text, int length, nint font, in RectF layout, nint format, nint brush);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipBitmapLockBits(nint bitmap, in Rect rect, uint flags, int format, out BitmapData data);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipBitmapUnlockBits(nint bitmap, in BitmapData data);
    [DllImport("gdiplus.dll", ExactSpelling=true)]
    private static extern int GdipDisposeImage(nint image);

    private readonly record struct Face(nint Family, nint Collection);
    private readonly Dictionary<(string? File,string Family),Face> faces = new();
    private readonly Dictionary<(string? File,string Family,bool Bold),float> lineAdvances = new();
    private readonly Dictionary<string,SdfFont> sdfFonts = new(StringComparer.OrdinalIgnoreCase);
    private static bool IsSdfFont(string? file) =>
        file is not null && string.Equals(Path.GetExtension(file),".luofont",StringComparison.OrdinalIgnoreCase);
    private SdfFont Sdf(string file)
    {
        if (!sdfFonts.TryGetValue(file,out var font))
            sdfFonts.Add(file,font=new SdfFont(file));
        return font;
    }
    private nuint token;

    private static void Check(int status, string operation)
    {
        if (status != 0) throw new InvalidOperationException($"{operation} failed with GDI+ status {status}.");
    }
    internal TextRasterizer()
    {
        var input=new StartupInput { Version=1 };
        Check(GdiplusStartup(out token,in input,0),"GDI+ startup");
    }
    private nint Family(string? file, string family)
    {
        var key=(file, file is null ? family : "");
        if (faces.TryGetValue(key,out var face)) return face.Family;
        nint collection=0, selected=0;
        try
        {
            if (file is null) Check(GdipCreateFontFamilyFromName(family,0,out selected),"Load font family " + family);
            else
            {
                Check(GdipNewPrivateFontCollection(out collection),"Create font collection");
                Check(GdipPrivateAddFontFile(collection,file),"Load font " + file);
                Check(GdipGetFontCollectionFamilyCount(collection,out int count),"Count font families");
                if (count <= 0) throw new InvalidOperationException("Font file has no families: " + file);
                nint[] families=new nint[count];
                Check(GdipGetFontCollectionFamilyList(collection,count,families,out int found),"Read font families");
                if (found <= 0) throw new InvalidOperationException("Font file has no usable family: " + file);
                // The collection owns the returned family pointers. Clone the one we retain.
                Check(GdipCloneFontFamily(families[0],out selected),"Clone font family");
            }
            faces.Add(key,new Face(selected,collection));
            return selected;
        }
        catch
        {
            if (selected!=0) GdipDeleteFontFamily(selected);
            if (collection!=0) GdipDeletePrivateFontCollection(ref collection);
            throw;
        }
    }

    // Font line advance in em units, including the font's line gap.
    internal float LineAdvance(string? file,string family,bool bold)
    {
        if (IsSdfFont(file)) return Sdf(file!).LineAdvance;
        var key=(file,file is null ? family : "",bold);
        if (lineAdvances.TryGetValue(key,out float value)) return value;
        nint face=Family(file,family); int style=bold ? 1 : 0;
        Check(GdipGetEmHeight(face,style,out ushort em),"Read font em height");
        Check(GdipGetLineSpacing(face,style,out ushort spacing),"Read font line spacing");
        if (em==0 || spacing==0) throw new InvalidOperationException("Invalid font line metrics.");
        value=(float)spacing/em; lineAdvances.Add(key,value); return value;
    }

    internal float MeasureWidth(string text,float size,string? file,string family,bool bold)
    {
        if (IsSdfFont(file)) return Sdf(file!).MeasureWidth(text,size,bold);
        nint font=0,bitmap=0,graphics=0,format=0;
        try
        {
            Check(GdipCreateFont(Family(file,family),size,bold ? 1 : 0,Pixel,out font),"Create measure font");
            Check(GdipCreateBitmapFromScan0(1,1,0,Argb,0,out bitmap),"Create measure bitmap");
            Check(GdipGetImageGraphicsContext(bitmap,out graphics),"Create measure graphics");
            Check(GdipSetPageUnit(graphics,Pixel),"Set measure units");
            Check(GdipSetTextRenderingHint(graphics,4),"Set measure antialiasing");
            Check(GdipStringFormatGetGenericTypographic(out format),"Create measure format");
            Check(GdipGetStringFormatFlags(format,out int flags),"Read measure flags");
            // NoWrap and MeasureTrailingSpaces retain the full advance of a label.
            Check(GdipSetStringFormatFlags(format,flags | 0x1000 | 0x0800),"Set measure flags");
            var layout=new RectF { Width=1000000,Height=1000000 };
            Check(GdipMeasureString(graphics,text,-1,font,in layout,format,out var bounds,out _,out _),"Measure text");
            return bounds.Width;
        }
        finally
        {
            if (format!=0) GdipDeleteStringFormat(format);
            if (graphics!=0) GdipDeleteGraphics(graphics);
            if (bitmap!=0) GdipDisposeImage(bitmap);
            if (font!=0) GdipDeleteFont(font);
        }
    }

    private static unsafe float? InkCenter(nint bitmap,int width,int height)
    {
        var rect=new Rect { Width=width,Height=height };
        Check(GdipBitmapLockBits(bitmap,in rect,1,Argb,out var data),"Read text bounds");
        try
        {
            int first=height,last=-1;
            for (int y=0;y<height;++y)
            {
                byte* row=(byte*)data.Scan0+(nint)y*data.Stride;
                for (int x=0;x<width;++x)
                    if (row[x*4+3]>=128) { first=Math.Min(first,y); last=y; break; }
            }
            return last<0 ? null : (first+last+1)*.5f;
        }
        finally { GdipBitmapUnlockBits(bitmap,in data); }
    }

    internal unsafe byte[] Rasterize(string text, int width, int height, float size, string? file,
        string family, bool bold, ScreenTextAlign horizontal, ScreenTextAlign vertical, float baselineOffsetPixels, ScreenTextLayout layoutMode,
        float? layoutWidth=null, float? layoutHeight=null, float offsetX=0, float offsetY=0)
    {
        if (IsSdfFont(file))
            return Sdf(file!).Rasterize(text,width,height,size,bold,horizontal,vertical,baselineOffsetPixels,layoutMode,
                layoutWidth,layoutHeight,offsetX,offsetY);
        nint font=0, bitmap=0, graphics=0, brush=0, format=0;
        try
        {
            Check(GdipCreateFont(Family(file,family),size,bold ? 1 : 0,Pixel,out font),"Create font");
            Check(GdipCreateBitmapFromScan0(width,height,0,Argb,0,out bitmap),"Create text bitmap");
            Check(GdipGetImageGraphicsContext(bitmap,out graphics),"Create text graphics");
            Check(GdipGraphicsClear(graphics,0),"Clear text bitmap");
            Check(GdipSetPageUnit(graphics,Pixel),"Set pixel units");
            Check(GdipSetTextRenderingHint(graphics,4),"Set antialiasing");
            Check(GdipCreateSolidFill(0xffffffff,out brush),"Create text brush");
            Check(layoutMode!=ScreenTextLayout.Default ? GdipStringFormatGetGenericTypographic(out format) :
                GdipCreateStringFormat(0,0,out format),"Create text format");
            Check(GdipSetStringFormatAlign(format,(int)horizontal),"Set horizontal alignment");
            Check(GdipSetStringFormatLineAlign(format,(int)vertical),"Set vertical alignment");
            var layout=new RectF { Y=baselineOffsetPixels, Width=width, Height=height };
            Check(GdipDrawString(graphics,text,-1,font,in layout,format,brush),"Draw text");
            Check(GdipDeleteGraphics(graphics),"Finish text graphics"); graphics=0;
            if (layoutMode==ScreenTextLayout.Midline)
            {
                float? center=InkCenter(bitmap,width,height);
                if (center.HasValue)
                {
                    float shift=height*.5f+baselineOffsetPixels-center.Value;
                    if (Math.Abs(shift)>.01f)
                    {
                        Check(GdipGetImageGraphicsContext(bitmap,out graphics),"Create text graphics");
                        Check(GdipGraphicsClear(graphics,0),"Clear text bitmap");
                        Check(GdipSetPageUnit(graphics,Pixel),"Set pixel units");
                        Check(GdipSetTextRenderingHint(graphics,4),"Set antialiasing");
                        layout.Y+=shift;
                        Check(GdipDrawString(graphics,text,-1,font,in layout,format,brush),"Draw centered text");
                        Check(GdipDeleteGraphics(graphics),"Finish text graphics"); graphics=0;
                    }
                }
            }
            var rect=new Rect { Width=width,Height=height };
            Check(GdipBitmapLockBits(bitmap,in rect,1,Argb,out var data),"Read text bitmap");
            try
            {
                byte[] rgba=new byte[checked(width*height*4)];
                for (int y=0;y<height;++y)
                {
                    byte* src=(byte*)data.Scan0+(nint)y*data.Stride;
                    int dst=y*width*4;
                    for (int x=0;x<width;++x,src+=4,dst+=4)
                    {
                        rgba[dst]=rgba[dst+1]=rgba[dst+2]=255;
                        rgba[dst+3]=src[3];
                    }
                }
                return rgba;
            }
            finally { GdipBitmapUnlockBits(bitmap,in data); }
        }
        finally
        {
            if (graphics!=0) GdipDeleteGraphics(graphics);
            if (format!=0) GdipDeleteStringFormat(format);
            if (brush!=0) GdipDeleteBrush(brush);
            if (bitmap!=0) GdipDisposeImage(bitmap);
            if (font!=0) GdipDeleteFont(font);
        }
    }
    public void Dispose()
    {
        if (token==0) return;
        foreach (var face in faces.Values)
        {
            GdipDeleteFontFamily(face.Family);
            nint collection=face.Collection;
            if (collection!=0) GdipDeletePrivateFontCollection(ref collection);
        }
        faces.Clear(); lineAdvances.Clear(); sdfFonts.Clear();
        GdiplusShutdown(token); token=0;
    }
}
