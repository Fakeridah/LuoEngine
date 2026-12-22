using System.Numerics;
using System.Text.Json;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public sealed record UnityReplayPreview(ReplayData Clip, bool TimingDiffers);

// Unity GokzReplayClip has no level ID, gravity state, or ladder state.
public static class UnityReplayImport
{
    public const int MaxBytes = 32 * 1024 * 1024;
    public const int MaxFrames = 128 * 300;
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Imports", "UnityReplay.json");

    public static UnityReplayPreview Read(string path, string levelId, int gravitySign = 1) =>
        Parse(UnityJsonFile.Read(path, MaxBytes), levelId, gravitySign);

    public static UnityReplayPreview Parse(string json, string levelId, int gravitySign = 1)
    {
        if (string.IsNullOrWhiteSpace(levelId) || gravitySign is not (-1 or 1))
            throw new ArgumentException("需要关卡标识和有效重力方向。");
        if (json.Length > MaxBytes) throw new InvalidDataException("回放文件超过大小限制。");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        static Dictionary<string, JsonElement> Fields(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("回放记录格式无效。");
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var p in value.EnumerateObject())
                if (!fields.TryAdd(p.Name, p.Value)) throw new InvalidDataException("回放包含重复字段。");
            return fields;
        }
        static JsonElement Field(Dictionary<string, JsonElement> fields, string name) =>
            fields.TryGetValue(name, out var value) ? value : throw new InvalidDataException("回放缺少字段：" + name);
        static float Number(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetSingle(out float n) || !float.IsFinite(n))
                throw new InvalidDataException("回放数值无效。");
            return n;
        }
        static int Integer(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int n))
                throw new InvalidDataException("回放整数无效。");
            return n;
        }
        static bool Bool(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("回放状态无效。")
        };
        static Vector3 Vector(JsonElement value)
        {
            var f = Fields(value);
            var v = new Vector3(Number(Field(f, "x")), Number(Field(f, "y")), Number(Field(f, "z")));
            if (!float.IsFinite(v.LengthSquared())) throw new InvalidDataException("回放向量无效。");
            return v;
        }
        static Quaternion Rotation(JsonElement value)
        {
            var f = Fields(value);
            var q = new Quaternion(Number(Field(f, "x")), Number(Field(f, "y")),
                Number(Field(f, "z")), Number(Field(f, "w")));
            float length = q.LengthSquared();
            if (!float.IsFinite(length) || length < .5f || length > 1.5f)
                throw new InvalidDataException("回放旋转无效。");
            return Quaternion.Normalize(q);
        }

        var root = Fields(doc.RootElement);
        if (Integer(Field(root, "tickRate")) != 128) throw new InvalidDataException("仅支持 128 Hz 回放。");
        var frames = Field(root, "frames");
        if (frames.ValueKind != JsonValueKind.Array || frames.GetArrayLength() is < 1 or > MaxFrames)
            throw new InvalidDataException("回放帧数无效。");
        var clip = new ReplayData { LevelId = levelId };
        bool timingDiffers = false;
        int index = 0;
        foreach (var item in frames.EnumerateArray())
        {
            var f = Fields(item);
            float time = Number(Field(f, "time"));
            if (time < 0 || Integer(Field(f, "jumpCount")) < 0)
                throw new InvalidDataException("回放时间或跳跃数无效。");
            timingDiffers |= MathF.Abs(time - index * SourcePlayer.TickInterval) > .0001f;
            _ = Bool(Field(f, "grounded"));
            bool crouched = Bool(Field(f, "crouched"));
            clip.Frames.Add(new PlayerLocation
            {
                Feet = Vector(Field(f, "position")), Rotation = Rotation(Field(f, "rotation")),
                Velocity = Vector(Field(f, "velocity")), GravitySign = gravitySign,
                Crouched = crouched, DuckAmount = crouched ? 1 : 0
            });
            index++;
        }
        if (!ReplayValidation.IsValid(clip, levelId, MaxFrames)) throw new InvalidDataException("回放姿态无效。");
        return new(clip, timingDiffers);
    }
}
