using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LUO.Game.Gameplay;

public enum SelfDialogueTrigger { Collision, Input }

public sealed class SelfDialogueLine
{
    public string Text { get; set; } = "";
    public string Audio { get; set; } = "";
}

public sealed class SelfDialogueDefinition
{
    public SelfDialogueTrigger Trigger { get; set; } = SelfDialogueTrigger.Input;
    public string ActionKey { get; set; } = "F";
    public bool AnimateText { get; set; } = true;
    public float AnimationSpeed { get; set; } = .5f;
    public List<SelfDialogueLine> Lines { get; set; } = [];
}

public enum SelfDialogueAdvance { Inactive, CoolingDown, NextLine, Ended }

// The original self-dialogue UI writes its first character immediately and waits
// 0.1 * (1 - speed) seconds between characters. Each sentence locks input for 0.5 s.
public sealed class SelfDialogue
{
    public const float InputCooldown = .5f;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private int[] characters = [];
    private int visibleCharacters;
    private float characterTime, cooldown;
    public uint Owner { get; private set; }
    public SelfDialogueDefinition? Definition { get; private set; }
    public int LineIndex { get; private set; } = -1;
    public bool Active => Definition != null;
    public SelfDialogueLine? Current => Active ? Definition!.Lines[LineIndex] : null;
    public string VisibleText => Current is { } line
        ? visibleCharacters >= characters.Length ? line.Text
        : visibleCharacters == 0 ? "" : line.Text[..characters[visibleCharacters]]
        : "";

    public static bool TryParse(string json, out SelfDialogueDefinition? definition)
    {
        definition = null;
        try
        {
            var value = JsonSerializer.Deserialize<SelfDialogueDefinition>(json, JsonOptions);
            if (!Valid(value)) return false;
            definition = value;
            return true;
        }
        catch (JsonException) { return false; }
    }

    private static bool Valid(SelfDialogueDefinition? value) => value != null &&
        Enum.IsDefined(value.Trigger) && !string.IsNullOrWhiteSpace(value.ActionKey) &&
        value.ActionKey.Length <= 24 && float.IsFinite(value.AnimationSpeed) &&
        value.AnimationSpeed is >= 0 and <= 1 && value.Lines is { Count: > 0 } &&
        value.Lines.All(line => line != null && line.Text != null && line.Audio != null);

    public bool Start(uint owner, SelfDialogueDefinition definition)
    {
        if (owner == 0 || !Valid(definition) || Active) return false;
        Owner = owner;
        Definition = definition;
        LineIndex = 0;
        BeginLine();
        return true;
    }

    private void BeginLine()
    {
        characters = StringInfo.ParseCombiningCharacters(Current!.Text);
        visibleCharacters = Definition!.AnimateText ? Math.Min(1, characters.Length) : characters.Length;
        characterTime = 0;
        cooldown = InputCooldown;
    }

    public void Tick(float dt)
    {
        if (!Active || !float.IsFinite(dt) || dt <= 0) return;
        cooldown = MathF.Max(0, cooldown - dt);
        if (visibleCharacters >= characters.Length) return;
        float interval = .1f * (1 - Definition!.AnimationSpeed);
        if (interval <= 0)
        {
            visibleCharacters++;
            return;
        }
        characterTime += dt;
        int count = (int)MathF.Min(characters.Length - visibleCharacters, MathF.Floor((characterTime + .000001f) / interval));
        visibleCharacters += count;
        characterTime = MathF.Max(0, characterTime - count * interval);
    }

    public SelfDialogueAdvance Advance()
    {
        if (!Active) return SelfDialogueAdvance.Inactive;
        if (cooldown > .000001f) return SelfDialogueAdvance.CoolingDown;
        if (LineIndex + 1 >= Definition!.Lines.Count)
        {
            Stop();
            return SelfDialogueAdvance.Ended;
        }
        LineIndex++;
        BeginLine();
        return SelfDialogueAdvance.NextLine;
    }

    public void Stop()
    {
        Owner = 0; Definition = null; LineIndex = -1;
        characters = []; visibleCharacters = 0; characterTime = cooldown = 0;
    }
}