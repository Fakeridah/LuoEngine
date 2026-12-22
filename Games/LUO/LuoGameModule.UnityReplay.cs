using System.Text.Json;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private void BeginUnityReplayImport(GameContext context, string? path)
    {
        if (current == null || player == null || playback != null ||
            screen is not (Screen.Play or Screen.Pause or Screen.Replay or Screen.Results)) return;
        if (screen == Screen.Play) ShowPause(context);
        screen = Screen.ReplayImport;
        BeginOverlay(context, "Unity 回放预览");
        string source = string.IsNullOrWhiteSpace(path) ? UnityReplayImport.DefaultPath : path.Trim().Trim('"');
        UnityReplayPreview preview;
        try { preview = UnityReplayImport.Read(source, current.Id); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            Line(context, "无法读取 Unity 回放。");
            Line(context, source);
            context.Log("Unity 回放导入失败：" + e.Message);
            Button(context, "返回回放", () => ShowReplayTools(context));
            return;
        }
        Line(context, "当前关卡 " + CatalogLabel(current));
        Line(context, $"帧数 {preview.Clip.Frames.Count} · {preview.Clip.Frames.Count * SourcePlayer.TickInterval:F2} 秒");
        Line(context, "原文件不包含关卡、重力或梯子状态，请确认关卡及整段重力方向。");
        Line(context, "旋转使用原文件记录的角色旋转。");
        if (preview.TimingDiffers) Line(context, "原时间戳有变化，播放按每固定步一帧进行。");
        if (manualReplay != null) Line(context, "采用会替换当前内存中的手动录制。");
        void Adopt(int sign)
        {
            foreach (var frame in preview.Clip.Frames) frame.GravitySign = sign;
            manualReplay = preview.Clip;
            manualRecording = false;
            ShowReplayTools(context);
        }
        Button(context, "普通重力并采用", () => Adopt(1));
        Button(context, "反向重力并采用", () => Adopt(-1));
        Button(context, "返回回放", () => ShowReplayTools(context));
    }
}
