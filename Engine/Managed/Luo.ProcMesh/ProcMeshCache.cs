using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Luo.Engine;

namespace Luo.ProcMesh;

public static class ProcMeshCache
{
    public const int MaxEntries = 512;
    private static readonly ConcurrentDictionary<string, ProcMeshResult> Entries = new(StringComparer.Ordinal);

    public static string BuildCacheKey(ProcMeshSpec spec, ProcMeshBudgetLimits budget)
    {
        var gen = spec.Generator ?? "";
        var canonical = CanonicalizeParams(spec.Params);
        var budgetPart = budget.ToCacheFragment();
        return $"{gen}|v{spec.Version}|s{spec.Seed}|{canonical}|{budgetPart}";
    }

    public static string CanonicalizeParams(IReadOnlyDictionary<string, JsonElement> parameters)
    {
        if (parameters.Count == 0)
            return "{}";
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in parameters.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                value.WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static bool TryGet(string cacheKey, out ProcMeshResult? result) =>
        Entries.TryGetValue(cacheKey, out result);

    public static ProcMeshResult GetOrAdd(string cacheKey, Func<ProcMeshResult> factory)
    {
        if (Entries.Count > MaxEntries)
            Entries.Clear();
        return Entries.GetOrAdd(cacheKey, _ => factory());
    }

    public static void Clear() => Entries.Clear();
}