using System.Globalization;
using System.Text.Json;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private void BeginUnitySettingsImport(GameContext context, string? path)
    {
        // Scene-specific profiles remain unchanged. Import global defaults from the menu.
        if (current != null || player != null || screen is not (Screen.Main or Screen.Settings)) return;
        if (screen == Screen.Main) ShowSettings(context);
        if (settingsDraft == null) return;

        string source = string.IsNullOrWhiteSpace(path) ? UnitySettingsImport.DefaultPath : path.Trim().Trim('"');
        screen = Screen.SettingsImport;
        BeginOverlay(context, "Unity 设置预览");
        UnitySettingsPreview preview;
        try { preview = UnitySettingsImport.Read(source, settingsDraft); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            Line(context, "无法读取 Unity 设置。");
            Line(context, source);
            context.Log("Unity 设置导入失败：" + e.Message);
            Button(context, "返回设置", () => RenderSettings(context));
            return;
        }

        Line(context, "以下设置将写入草稿，应用后保存。");
        Line(context, "Unity v" + preview.SchemaVersion);
        foreach (string field in preview.Imported)
        {
            if (field == "bindingOverridesJson" && preview.Bindings is { } bindings)
                foreach (string change in bindings.Changes) Line(context, change);
            else Line(context, field + " = " + PreviewValue(preview.Draft, field));
        }
        if (preview.Bindings?.Conflict == true) Line(context, "快捷键冲突，已保留原绑定。");
        if (preview.Skipped.Length > 0)
        {
            Line(context, "未支持的字段将保留当前值。");
            if (preview.Skipped.Contains("antiAliasing")) Line(context, "高倍多重采样需要宿主设备能力。");
            if (preview.Skipped.Contains("bindingOverridesJson")) Line(context, "部分按键覆盖无法映射，已保留当前绑定。");
            Line(context, string.Join(", ", preview.Skipped.Take(8).Select(s => s.Length <= 48 ? s : s[..48] + "…")));
        }
        Button(context, "采用到草稿", () =>
        {
            settingsDraft = preview.Draft.Copy();
            RenderSettings(context);
        });
        Button(context, "返回设置", () => RenderSettings(context));
    }

    private static string PreviewValue(GameSettings s, string field) => field switch
    {
        "showSpeed" => s.ShowSpeed.ToString(), "showTimer" => s.ShowTimer.ToString(),
        "showMovementData" => s.ShowJumpStats.ToString(), "showTips" => s.ShowTips.ToString(),
        "showSubtitles" => s.ShowSubtitles.ToString(), "autoSave" => s.AutoSave.ToString(),
        "english" => s.AtlasEnglish.ToString(), "antiAliasing" => s.MsaaSamples.ToString(CultureInfo.InvariantCulture),
        "sensitivity" => s.Sensitivity.ToString("0.####", CultureInfo.InvariantCulture),
        "masterVolume" => s.MasterVolume.ToString("0.####", CultureInfo.InvariantCulture),
        "musicVolume" => s.MusicVolume.ToString("0.####", CultureInfo.InvariantCulture),
        "effectsVolume" => s.EffectsVolume.ToString("0.####", CultureInfo.InvariantCulture),
        _ => ""
    };
}
