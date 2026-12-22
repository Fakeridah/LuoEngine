using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Luo.Engine;

namespace Luo.Runtime;

public sealed class SaveStore : ISaveStore
{
    private readonly string directory;
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public SaveStore(string projectId, string? root = null)
    {
        directory = Path.Combine(root ?? Path.Combine(UserDataPaths.LocalApplicationData() ?? throw new IOException("Local application data folder is unavailable."), "LuoEngine", "Saves"), Hash(projectId));
    }
    private string FileFor(string key) => Path.Combine(directory, Hash(key) + ".json");
    public T? Read<T>(string key)
    {
        string file = FileFor(key);
        if (!File.Exists(file)) return default;
        return JsonSerializer.Deserialize<T>(File.ReadAllText(file), LuoJson.Options);
    }
    public void Write<T>(string key, T value)
    {
        Directory.CreateDirectory(directory);
        string file = FileFor(key), temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(value, LuoJson.Options));
            File.Move(temp, file, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
