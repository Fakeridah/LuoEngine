using System.Text.Json;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private void BeginUnityProgressImport(GameContext context, string? path)
    {
        if (current != null || player != null || screen is not (Screen.Main or Screen.LevelRecords)) return;
        if (screen == Screen.Main) OpenLevelRecords(context);
        string source = string.IsNullOrWhiteSpace(path) ? UnityProgressImport.DefaultPath : path.Trim().Trim('"');
        screen = Screen.ProgressImport;
        BeginOverlay(context, "Unity 进度预览");
        UnityProgressPreview preview;
        try { preview = UnityProgressImport.Read(source, progress); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            Line(context, "无法读取 Unity 进度。");
            Line(context, source);
            context.Log("Unity 进度导入失败：" + e.Message);
            Button(context, "返回", () => ShowLevelRecords(context, levelRecordPage));
            return;
        }

        Line(context, $"匹配 {preview.Matched} 项 · 新完成 {preview.NewlyCompleted} 项 · 未知 {preview.Unknown} 项");
        Line(context, "已有进度保留较高的尝试次数和较快的最佳时间。");
        Line(context, "收藏与最近列表不会导入。");
        Line(context, preview.ResumeAdopted ? "继续位置从导入文件恢复。" : "未采用导入的继续位置。");
        if (preview.ResumeAdopted && !preview.CheckpointAdopted) Line(context, "继续时使用已有检查点或关卡起点。");
        if (preview.CheckpointAdopted) Line(context, "检查点时间与跳跃数从零开始。");
        Button(context, "合并并保存", () =>
        {
            if (!Save(context, ProgressKey, preview.Merged)) return;
            progress = preview.Merged;
            ShowLevelRecords(context, levelRecordPage);
            Line(context, "进度已合并并保存。");
        });
        Button(context, "返回", () => ShowLevelRecords(context, levelRecordPage));
    }
}
