using System.Text.Json;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private void BeginUnityAtlasImport(GameContext context, string? path)
    {
        if (current != null || player != null || screen is not (Screen.Main or Screen.Atlas)) return;
        if (screen == Screen.Main) OpenAtlas(context);
        string source = string.IsNullOrWhiteSpace(path) ? UnityAtlasImport.DefaultPath : path.Trim().Trim('"');
        screen = Screen.AtlasImport;
        BeginOverlay(context, "Unity 图鉴预览");
        UnityAtlasPreview preview;
        try { preview = UnityAtlasImport.Read(source, Atlas.Snapshot(), Index); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            Line(context, "无法读取 Unity 图鉴。");
            Line(context, source);
            context.Log("Unity 图鉴导入失败：" + e.Message);
            Button(context, "返回", () => ShowAtlas(context, atlasPage));
            return;
        }
        Line(context, $"匹配 {preview.Matched} 项 · 新阅读 {preview.NewRead} 项 · 新收藏 {preview.NewFavorites} 项 · 更新日期 {preview.UpdatedTimes} 项 · 未知 {preview.Unknown} 项");
        Line(context, "已有阅读与收藏状态将保留。");
        Line(context, "导入进度文件时仅处理收藏。");
        Button(context, "合并并保存", () =>
        {
            if (!Save(context, AtlasKey, preview.Merged)) return;
            Atlas = new(preview.Merged);
            ShowAtlas(context, atlasPage);
            Line(context, "图鉴已合并并保存。");
        });
        Button(context, "返回", () => ShowAtlas(context, atlasPage));
    }
}
