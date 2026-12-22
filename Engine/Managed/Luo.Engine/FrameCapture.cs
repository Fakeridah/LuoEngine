using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Luo.Engine;

// RGBA8 pixels in display order, with the top row first.
public sealed class FrameImage
{
    private readonly byte[] pixels;
    public int Width { get; }
    public int Height { get; }
    public ReadOnlyMemory<byte> Rgba => pixels;

    public FrameImage(int width, int height, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width<=0 || height<=0 || rgba.Length!=checked(width*height*4))
            throw new ArgumentException("Invalid frame dimensions or pixel length.");
        Width=width; Height=height; pixels=rgba;
    }

    public void WritePng(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Write(new byte[] { 137,80,78,71,13,10,26,10 });
        Span<byte> header=stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header,Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..],Height);
        header[8]=8; header[9]=6; header[10]=0; header[11]=0; header[12]=0;
        WriteChunk(output,"IHDR",header);
        using var compressed=new MemoryStream();
        using (var zlib=new ZLibStream(compressed,CompressionLevel.Fastest,true))
            for (int y=0;y<Height;y++)
            {
                zlib.WriteByte(0);
                zlib.Write(pixels.AsSpan(y*Width*4,Width*4));
            }
        WriteChunk(output,"IDAT",compressed.GetBuffer().AsSpan(0,checked((int)compressed.Length)));
        WriteChunk(output,"IEND",ReadOnlySpan<byte>.Empty);
    }

    private static void WriteChunk(Stream output,string type,ReadOnlySpan<byte> data)
    {
        Span<byte> number=stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number,data.Length); output.Write(number);
        byte[] name=Encoding.ASCII.GetBytes(type); output.Write(name); output.Write(data);
        uint crc=uint.MaxValue;
        foreach (byte b in name) crc=UpdateCrc(crc,b);
        foreach (byte b in data) crc=UpdateCrc(crc,b);
        BinaryPrimitives.WriteUInt32BigEndian(number,~crc); output.Write(number);
    }
    private static uint UpdateCrc(uint crc,byte value)
    {
        crc^=value;
        for (int i=0;i<8;i++) crc=(crc>>1)^((crc&1)!=0 ? 0xedb88320u : 0u);
        return crc;
    }
}

// Requests and callbacks run on the game/window thread. All requests for a frame
// share one readback, performed after the main view and its screen UI are drawn.
public sealed class FrameCaptureQueue
{
    private readonly List<(Action<FrameImage> Complete, Action<Exception>? Failed)> pending=new();
    public void Request(Action<FrameImage> complete,Action<Exception>? failed=null)
    {
        ArgumentNullException.ThrowIfNull(complete);
        if (pending.Count>=8) throw new InvalidOperationException("Too many pending frame captures.");
        pending.Add((complete,failed));
    }
    public void Process(Func<FrameImage> readFrame,Action<string> log)
    {
        if (pending.Count==0) return;
        var requests=pending.ToArray(); pending.Clear();
        FrameImage frame;
        try { frame=readFrame(); }
        catch (Exception error)
        {
            log("Frame capture failed: "+error.Message);
            foreach (var request in requests)
                try { request.Failed?.Invoke(error); }
                catch (Exception callbackError) { log("Frame capture callback failed: "+callbackError.Message); }
            return;
        }
        foreach (var request in requests)
            try { request.Complete(frame); }
            catch (Exception error) { log("Frame capture callback failed: "+error.Message); }
    }
}
