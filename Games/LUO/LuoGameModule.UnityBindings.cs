using System.Text.Json;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private void BeginUnityBindingsImport(GameContext context, string? path)
    {
        if (current != null || player != null || screen is not (Screen.Main or Screen.Settings or Screen.Bindings)) return;
        if (screen == Screen.Main) ShowSettings(context);
        if (settingsDraft == null) return;
        screen = Screen.BindingsImport;
        BeginOverlay(context, "Unity 按键预览");
        string source = string.IsNullOrWhiteSpace(path) ? UnityBindingOverrides.DefaultPath : path.Trim().Trim('"');
        UnityInputBindingPreview preview;
        try { preview = UnityInputBindingsImport.Read(source, settingsDraft); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            Line(context, "无法读取 Unity 按键覆盖。");
            Line(context, source);
            context.Log("Unity 按键导入失败：" + e.Message);
            Button(context, "返回快捷键", () => ShowBindings(context));
            return;
        }
        foreach (string change in preview.Changes) Line(context, change);
        if (preview.Skipped > 0) Line(context, $"跳过 {preview.Skipped} 项，保留现有绑定。");
        if (preview.Conflict) Line(context, "按键冲突，未采用本次覆盖。");
        if (preview.Changes.Length > 0)
            Button(context, "采用到草稿", () =>
            {
                if (settingsDraft != null)
                {
                    settingsDraft.ShortcutKeys = new(preview.ShortcutKeys, StringComparer.Ordinal);
                    settingsDraft.ControlKeys = new(preview.ControlKeys, StringComparer.Ordinal);
                }
                ShowBindings(context);
            });
        Button(context, "返回快捷键", () => ShowBindings(context));
    }
}
