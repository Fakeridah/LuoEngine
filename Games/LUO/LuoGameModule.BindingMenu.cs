using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private int? bindingChoice;
    private int bindingChoiceFocus, bindingChoiceSelected;
    private float bindingChoiceScroll;
    private static int ShortcutCount => Enum.GetValues<ShortcutAction>().Length;
    private static int BindingCount => ShortcutCount + Enum.GetValues<PlayerControlAction>().Length;

    private string BindingLabel(ShortcutAction action) => !English ? ShortcutBindings.Label(action) : action switch
    {
        ShortcutAction.FreeView => "Toggle free view",
        ShortcutAction.Gravity => "Toggle gravity",
        ShortcutAction.CreateCheckpoint => "Create checkpoint",
        ShortcutAction.LoadCheckpoint => "Load checkpoint",
        ShortcutAction.SaveLocation => "Save location",
        ShortcutAction.LoadLocation => "Load location",
        ShortcutAction.Interact => "Interact",
        ShortcutAction.Paint => "Place paint",
        ShortcutAction.Screenshot => "Screenshot",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    private string BindingLabel(int index)
    {
        if (index < ShortcutCount) return BindingLabel((ShortcutAction)index);
        var action = (PlayerControlAction)(index - ShortcutCount);
        return (action, English) switch
        {
            (PlayerControlAction.Forward, false) => "向前", (PlayerControlAction.Forward, true) => "Forward",
            (PlayerControlAction.Back, false) => "向后", (PlayerControlAction.Back, true) => "Back",
            (PlayerControlAction.Left, false) => "向左", (PlayerControlAction.Left, true) => "Left",
            (PlayerControlAction.Right, false) => "向右", (PlayerControlAction.Right, true) => "Right",
            (PlayerControlAction.Jump, false) => "跳跃", (PlayerControlAction.Jump, true) => "Jump",
            (PlayerControlAction.Crouch, false) => "蹲下", (PlayerControlAction.Crouch, true) => "Crouch",
            (PlayerControlAction.Pause, false) => "暂停", (PlayerControlAction.Pause, true) => "Pause",
            (PlayerControlAction.Walk, false) => "慢走", (PlayerControlAction.Walk, true) => "Walk",
            (PlayerControlAction.Choose, false) => "选择", (PlayerControlAction.Choose, true) => "Choose",
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
    }

    private static string BindingKey(GameSettings draft, int index) => index < ShortcutCount
        ? ShortcutBindings.KeyFor(draft.ShortcutKeys, (ShortcutAction)index)
        : PlayerControlBindings.KeyFor(draft.ControlKeys, (PlayerControlAction)(index - ShortcutCount));

    private static bool SetBinding(GameSettings draft, int index, string key) => index >= 0 && index < BindingCount &&
        (index < ShortcutCount
            ? PlayerControlBindings.TrySetShortcut(draft.ShortcutKeys, draft.ControlKeys, (ShortcutAction)index, key)
            : PlayerControlBindings.TrySet(draft.ControlKeys, (PlayerControlAction)(index - ShortcutCount), key, draft.ShortcutKeys));

    private static void ResetBindings(GameSettings draft)
    {
        draft.ShortcutKeys.Clear();
        draft.ControlKeys.Clear();
    }

    private SecondaryDefinition? BindingMenuDefinition()
    {
        if (screen != Screen.Bindings || settingsDraft is not { } draft) return null;
        string L(string zh, string en) => English ? en : zh;
        var rows = Enumerable.Range(0, BindingCount).Select(i => new SecondaryMenuItem(
            SecondaryMenuAction.BindingSelect, BindingLabel(i), Value: BindingKey(draft, i), Dropdown: true)).ToArray();
        List<SecondaryMenuItem> footer = [new(SecondaryMenuAction.BindingsBack, L("返回", "Back"), Key: "ESC"),
            new(SecondaryMenuAction.BindingsReset, L("恢复全部默认", "Reset all keys"))];
        if (current == null) footer.Add(new(SecondaryMenuAction.BindingsImport, L("导入 Unity 按键", "Import Unity bindings")));
        var focus = secondaryFocus.GetValueOrDefault(SecondaryMenuKind.Bindings);
        int index = focus.Region == SecondaryMenuRegion.Rows ? Math.Clamp(focus.Index, 0, rows.Length - 1) : 0;
        return new(SecondaryMenuKind.Bindings, L("按键设置", "Key Settings"), "KEYS", rows, footer.ToArray(),
            BindingLabel(index), L("选择未占用的键。应用游戏设置后保存。", "Choose an unused key. Apply game settings to save."));
    }

    private string[] BindingOptions(int index)
    {
        if (settingsDraft == null || index < 0 || index >= BindingCount) return [];
        var keys = index < ShortcutCount ? ShortcutBindings.AvailableKeys : PlayerControlBindings.AvailableKeys;
        return keys.Where(k => SetBinding(settingsDraft.Copy(), index, k)).ToArray();
    }

    private bool OpenBindingChoice(GameContext context, int index)
    {
        if (screen != Screen.Bindings || settingsDraft == null || index < 0 || index >= BindingCount) return false;
        var keys = BindingOptions(index);
        if (keys.Length == 0) return false;
        bindingChoice = index;
        bindingChoiceSelected = bindingChoiceFocus = Math.Max(0, Array.IndexOf(keys, BindingKey(settingsDraft, index)));
        bindingChoiceScroll = SecondaryMenuChoicePopup.EnsureVisible(bindingChoiceFocus, keys.Length, 0);
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        return true;
    }

    private bool SelectBindingChoice(GameContext context)
    {
        if (bindingChoice is not { } index || settingsDraft == null) return false;
        var keys = BindingOptions(index);
        if (bindingChoiceFocus < 0 || bindingChoiceFocus >= keys.Length ||
            !SetBinding(settingsDraft, index, keys[bindingChoiceFocus])) return false;
        bindingChoice = null;
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        return true;
    }

    private bool DismissBindingChoice()
    {
        if (bindingChoice == null) return false;
        bindingChoice = null; return true;
    }

    private bool ExecuteBindingMenuAction(GameContext context, SecondaryMenuAction action)
    {
        if (screen != Screen.Bindings || settingsDraft == null || bindingChoice != null) return false;
        if (action != SecondaryMenuAction.BindingSelect) PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        switch (action)
        {
            case SecondaryMenuAction.BindingSelect:
                var focus = secondaryFocus.GetValueOrDefault(SecondaryMenuKind.Bindings);
                return focus.Region == SecondaryMenuRegion.Rows && OpenBindingChoice(context, focus.Index);
            case SecondaryMenuAction.BindingsReset:
                ResetBindings(settingsDraft); return true;
            case SecondaryMenuAction.BindingsImport when current == null:
                BeginUnityBindingsImport(context, null); return true;
            case SecondaryMenuAction.BindingsBack:
                RenderSettings(context); return true;
            default: return false;
        }
    }
}
