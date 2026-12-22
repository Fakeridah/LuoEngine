using System.Globalization;
using System.Text;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Luo.Rendering.ManagedTests")]

namespace Luo.Rendering;

// Radiance RGBE images with a Y scanline axis and either X orientation.
internal static class RadianceHdr
{
    private const long MaxPixels = 33_554_432;

    private static string Line(Stream stream)
    {
        var text = new StringBuilder();
        for (int i = 0; i < 4096; ++i)
        {
            int b = stream.ReadByte();
            if (b < 0) throw new EndOfStreamException("Truncated Radiance header.");
            if (b == '\n') return text.ToString().TrimEnd('\r');
            text.Append((char)b);
        }
        throw new InvalidDataException("Radiance header line is too long.");
    }
    private static byte ReadByte(Stream stream)
    {
        int b = stream.ReadByte();
        return b < 0 ? throw new EndOfStreamException("Truncated Radiance pixels.") : (byte)b;
    }
    private static void ReadRow(Stream stream, byte[] row, int width)
    {
        Span<byte> first = stackalloc byte[4];
        stream.ReadExactly(first);
        if (width >= 8 && width <= 32767 && first[0] == 2 && first[1] == 2 && (first[2] & 128) == 0)
        {
            if ((first[2] << 8 | first[3]) != width) throw new InvalidDataException("Invalid Radiance scanline width.");
            for (int channel = 0; channel < 4; ++channel)
            {
                int x = 0;
                while (x < width)
                {
                    int code = ReadByte(stream);
                    if (code == 0) throw new InvalidDataException("Invalid Radiance RLE packet.");
                    int count = code > 128 ? code - 128 : code;
                    if (count > width - x) throw new InvalidDataException("Radiance RLE packet exceeds scanline.");
                    if (code > 128)
                    {
                        byte value = ReadByte(stream);
                        for (int j = 0; j < count; ++j) row[(x++ * 4) + channel] = value;
                    }
                    else
                        for (int j = 0; j < count; ++j) row[(x++ * 4) + channel] = ReadByte(stream);
                }
            }
            return;
        }
        int index = 0, shift = 0;
        while (index < width)
        {
            if (first[0] == 1 && first[1] == 1 && first[2] == 1)
            {
                if (index == 0 || shift > 24) throw new InvalidDataException("Invalid legacy Radiance run.");
                ulong count = (ulong)first[3] << shift;
                if (count > (ulong)(width - index)) throw new InvalidDataException("Legacy Radiance run exceeds scanline.");
                for (ulong j = 0; j < count; ++j)
                {
                    row.AsSpan((index - 1) * 4, 4).CopyTo(row.AsSpan(index * 4, 4));
                    ++index;
                }
                shift += 8;
            }
            else
            {
                first.CopyTo(row.AsSpan(index++ * 4, 4));
                shift = 0;
            }
            if (index < width) stream.ReadExactly(first);
        }
    }
    internal static (int Width, int Height, float[] Rgba) Decode(string path)
    {
        using var stream = File.OpenRead(path);
        string signature = Line(stream);
        if (signature != "#?RADIANCE" && signature != "#?RGBE") throw new InvalidDataException("Not a Radiance RGBE file: " + path);
        bool format = false;
        int lines = 0;
        while (true)
        {
            if (++lines > 64) throw new InvalidDataException("Radiance header is too long.");
            string line = Line(stream);
            if (line.Length == 0) break;
            if (line.StartsWith("FORMAT=", StringComparison.Ordinal))
            {
                if (line != "FORMAT=32-bit_rle_rgbe") throw new NotSupportedException("Only Radiance RGBE is supported: " + path);
                format = true;
            }
        }
        if (!format) throw new InvalidDataException("Missing Radiance RGBE format: " + path);
        string[] axes = Line(stream).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (axes.Length != 4 || (axes[0] != "-Y" && axes[0] != "+Y") || (axes[2] != "+X" && axes[2] != "-X") ||
            !int.TryParse(axes[1], NumberStyles.None, CultureInfo.InvariantCulture, out int height) ||
            !int.TryParse(axes[3], NumberStyles.None, CultureInfo.InvariantCulture, out int width) ||
            width <= 0 || height <= 0 || width > 16384 || height > 16384 || (long)width * height > MaxPixels)
            throw new InvalidDataException("Unsupported Radiance dimensions or orientation: " + path);
        float[] rgba = new float[checked(width * height * 4)];
        byte[] row = new byte[checked(width * 4)];
        for (int y = 0; y < height; ++y)
        {
            ReadRow(stream, row, width);
            int destY = axes[0] == "-Y" ? y : height - 1 - y;
            for (int x = 0; x < width; ++x)
            {
                int destX = axes[2] == "+X" ? x : width - 1 - x;
                int source = x * 4, dest = (destY * width + destX) * 4;
                byte e = row[source + 3];
                float scale = e == 0 ? 0 : MathF.ScaleB(1f, e - 136);
                rgba[dest] = row[source] * scale;
                rgba[dest + 1] = row[source + 1] * scale;
                rgba[dest + 2] = row[source + 2] * scale;
                rgba[dest + 3] = 1;
            }
        }
        return (width, height, rgba);
    }
}
