using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private const int ShortcutPageSize = 10;

    private void ShowBindings(GameContext context)
    {
        if (settingsDraft == null) return;
        bindingChoice = null; secondaryFocus.Remove(SecondaryMenuKind.Bindings); secondaryScroll.Remove(SecondaryMenuKind.Bindings);
        screen = Screen.Bindings;
        BeginOverlay(context, "快捷键设置");
        for (int i = 0; i < BindingCount; i++)
        {
            int index = i;
            Button(context, (index < ShortcutCount ? Text(ShortcutBindings.Label((ShortcutAction)index)) : BindingLabel(index)) + "  " + BindingKey(settingsDraft, index),
                () => ShowBindingKeys(context, index, 0));
        }
        if (current == null) Button(context, "导入 Unity 按键", () => BeginUnityBindingsImport(context, null));
        Button(context, English ? "Reset All Keys" : "重置全部按键", () => { if (settingsDraft != null) ResetBindings(settingsDraft); ShowBindings(context); });
        Button(context, "返回设置", () => RenderSettings(context));
    }

    private void ShowBindingKeys(GameContext context, int index, int page)
    {
        if (settingsDraft == null) return;
        screen = Screen.BindingKey;
        BeginOverlay(context, "选择按键");
        Line(context, Text(BindingLabel(index)) + "  " + BindingKey(settingsDraft, index));
        var keys = BindingOptions(index);
        int pages = Math.Max(1, (keys.Length + ShortcutPageSize - 1) / ShortcutPageSize);
        page = Math.Clamp(page, 0, pages - 1);
        foreach (string key in keys.Skip(page * ShortcutPageSize).Take(ShortcutPageSize))
        {
            string captured = key;
            string prefix = key == BindingKey(settingsDraft, index) ? "✓ " : "";
            Button(context, prefix + key, () =>
            {
                if (settingsDraft != null && SetBinding(settingsDraft, index, captured)) ShowBindings(context);
            });
        }
        Line(context, $"第 {page + 1}/{pages} 页");
        if (page > 0) Button(context, "上一页", () => ShowBindingKeys(context, index, page - 1));
        if (page + 1 < pages) Button(context, "下一页", () => ShowBindingKeys(context, index, page + 1));
        Button(context, "返回", () => ShowBindings(context));
    }
}
