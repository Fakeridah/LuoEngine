using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Keep unreadable or newer saves intact. A readable recovery key takes priority
// on later launches so progress saved after recovery remains available.
public sealed class SaveRecovery
{
    public const string RecoverySuffix = ".recovered.v1";
    private readonly Dictionary<string, string?> targets = new(StringComparer.Ordinal);
    private readonly List<string> warnings = [];
    public IReadOnlyList<string> Warnings => warnings;

    public void Reset() { targets.Clear(); warnings.Clear(); }

    private static bool Supported(object value) => value switch
    {
        GameProgress p => p.Version == 1 && p.Levels != null && p.CompletedIds != null &&
            p.Levels.Values.All(v => v != null),
        GameSettings s => s.Version == 1 && Enum.IsDefined(s.Mode),
        ScenePlayerProfile p => p.Version == 1,
        AtlasStateData a => a.Version == 1 && a.Entries != null,
        RunRecordData r => r.Version == 1 && r.Records != null,
        ReplayData r => r.Version == 1 && r.Frames != null,
        _ => true
    };

    private static bool ReadKey<T>(ISaveStore store, string key, out T? value, out string? error) where T : class
    {
        try { value = store.Read<T>(key); error = null; return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        { value = null; error = e.Message; return false; }
    }

    private void Warn(string message, Action<string> log)
    {
        if (warnings.Contains(message)) return;
        warnings.Add(message); log(message);
    }

    private string? Resolve<T>(ISaveStore store, string key, Action<string> log) where T : class
    {
        if (targets.TryGetValue(key, out var target)) return target;
        string recovery = key + RecoverySuffix;
        bool recoveryReadable = ReadKey<T>(store, recovery, out var recovered, out var recoveryError);
        if (recoveryReadable && recovered != null)
        {
            if (!Supported(recovered))
            {
                targets[key] = null;
                Warn("恢复存档版本或内容不受支持，已保留原文件：" + recovery, log);
                return null;
            }
            targets[key] = recovery;
            Warn("正在使用恢复存档：" + key, log);
            return recovery;
        }

        bool primaryReadable = ReadKey<T>(store, key, out var primary, out var primaryError);
        if (primaryReadable)
        {
            if (primary != null && !Supported(primary))
            {
                targets[key] = null;
                Warn("存档版本或内容不受支持，已保留原文件：" + key, log);
                return null;
            }
            targets[key] = key;
            if (!recoveryReadable) Warn("恢复存档无法读取，已保留该文件：" + recovery + "，" + recoveryError, log);
            return key;
        }

        if (recoveryReadable)
        {
            targets[key] = recovery;
            Warn("存档无法读取，原文件已保留。后续写入恢复存档：" + key + "，" + primaryError, log);
            return recovery;
        }

        targets[key] = null;
        Warn("原存档和恢复存档均无法读取，已停止写入：" + key + "，" + primaryError + "，" + recoveryError, log);
        return null;
    }

    public T Read<T>(ISaveStore store, string key, T fallback, Action<string> log) where T : class
    {
        string? target = Resolve<T>(store, key, log);
        if (target == null) return fallback;
        if (ReadKey<T>(store, target, out var value, out var error)) return value ?? fallback;
        targets[key] = null;
        Warn("存档读取失败，已停止写入：" + target + "，" + error, log);
        return fallback;
    }

    public void Write<T>(ISaveStore store, string key, T value, Action<string> log) where T : class
    {
        string? target = Resolve<T>(store, key, log);
        if (target == null) throw new IOException("存档已保护，不能覆盖：" + key);
        store.Write(target, value);
    }
}
