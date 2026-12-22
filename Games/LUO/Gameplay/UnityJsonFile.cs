using System.Text;

namespace LUO.Game.Gameplay;

// Import files are read only and bounded before decoding.
internal static class UnityJsonFile
{
    public static string Read(string path, int maxBytes)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > maxBytes) throw new InvalidDataException("JSON 文件超过大小限制。");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("JSON 文件在读取时发生变化。");
        return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
    }
}
