using System.Numerics;
using System.Text;
using System.Text.Json;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace Luo.Gameplay.Tests;

internal static class UnityReplayImportSuite
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    internal static string Sample(float secondTime = 1f / 128)
    {
        static object Frame(float time, bool crouched) => new
        {
            time, position = new { x = 1, y = 2, z = 3 },
            rotation = new { x = 0, y = 0, z = 0, w = 1 },
            velocity = new { x = 4, y = 5, z = 6 },
            grounded = !crouched, crouched, jumpCount = 2
        };
        return JsonSerializer.Serialize(new { tickRate = 128, frames = new[] { Frame(0, false), Frame(secondTime, true) } });
    }
    private static void Invalid(string json)
    {
        try { UnityReplayImport.Parse(json, "level"); }
        catch (InvalidDataException) { return; }
        catch (JsonException) { return; }
        throw new Exception("invalid replay accepted");
    }
    public static void Run(Action<string, Action> run)
    {
        run("Unity replay imports poses with explicit level and gravity", () =>
        {
            var result = UnityReplayImport.Parse(Sample(), "level", -1);
            Check(!result.TimingDiffers && result.Clip.LevelId == "level" && result.Clip.TickInterval == SourcePlayer.TickInterval &&
                result.Clip.Frames.Count == 2, "clip metadata");
            var first = result.Clip.Frames[0]; var second = result.Clip.Frames[1];
            Check(first.Feet == new Vector3(1, 2, 3) && first.Velocity == new Vector3(4, 5, 6) &&
                first.Rotation == Quaternion.Identity && first.GravitySign == -1 && !first.Crouched &&
                second.Crouched && second.DuckAmount == 1 && !second.OnLadder, "pose mapping");
            Check(ReplayValidation.IsValid(result.Clip, "level", 2) &&
                UnityReplayImport.Parse(Sample(.5f), "level").TimingDiffers, "validation or timing");
            try { UnityReplayImport.Parse(Sample(), "", 1); throw new Exception("empty level accepted"); }
            catch (ArgumentException) {}
            try { UnityReplayImport.Parse(Sample(), "level", 0); throw new Exception("bad gravity accepted"); }
            catch (ArgumentException) {}
        });
        run("Unity replay rejects malformed and unsupported data", () =>
        {
            string valid = Sample();
            foreach (string bad in new[] { "{}", "[]", "{", """{"tickRate":64,"frames":[]}""",
                """{"tickRate":128,"frames":[]}""", valid.Replace("\"tickRate\":128", "\"tickRate\":128,\"tickRate\":128"),
                valid.Replace("\"w\":1", "\"w\":0"), valid.Replace("\"x\":4", "\"x\":1e99"),
                valid.Replace("\"jumpCount\":2", "\"jumpCount\":-1"),
                valid.Replace("\"grounded\":true", "\"grounded\":1"),
                valid.Replace("\"time\":0", "\"time\":-1") })
                Invalid(bad);
            string tooMany = "{\"tickRate\":128,\"frames\":[" + string.Join(",", Enumerable.Repeat("{}", UnityReplayImport.MaxFrames + 1)) + "]}";
            Invalid(tooMany);
        });
        run("Unity import interface labels have English text", () =>
        {
            foreach (string text in new[] { "导入 Unity 回放", "Unity 回放预览", "反向重力并采用",
                "原文件不包含关卡、重力或梯子状态，请确认关卡及整段重力方向。", "导入 Unity 按键",
                "切换重力 = H", "跳过 2 项，保留现有绑定。", "帧数 2 · 0.02 秒" })
                Check(!GameText.Localize(text, true).Any(c => c >= '\u4e00' && c <= '\u9fff'), "untranslated " + text);
        });
        run("Unity replay file is bounded and read only", () =>
        {
            string path = Path.GetTempFileName();
            try
            {
                string json = Sample();
                File.WriteAllText(path, json, new UTF8Encoding(true));
                Check(UnityReplayImport.Read(path, "level").Clip.Frames.Count == 2 && File.ReadAllText(path) == json, "read-only");
                using (var stream = File.OpenWrite(path)) stream.SetLength(UnityReplayImport.MaxBytes + 1L);
                try { UnityReplayImport.Read(path, "level"); throw new Exception("oversize accepted"); }
                catch (InvalidDataException) {}
            }
            finally { File.Delete(path); }
        });
    }
}
