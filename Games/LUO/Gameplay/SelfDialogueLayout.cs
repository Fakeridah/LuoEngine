using System.Globalization;
using System.Numerics;
using System.Text;
using Luo.Engine;

namespace LUO.Game.Gameplay;

public static class SelfDialogueLayout
{
    public const string FontPath = "Content/UI/LiberationSans.ttf";
    public const string BackgroundTexture = "Content/UI/UnityBackground.png";
    // Unity's built-in sprite bounds, from the captured outer and inner UVs.
    private const float OuterLeft = .00083596818f, OuterBottom = .00160364620f;
    private const float OuterRight = .99916404486f, OuterTop = .99839633703f;
    private static readonly Vector4 BackgroundUv = new(OuterLeft, 1 - OuterTop,
        OuterRight - OuterLeft, OuterTop - OuterBottom);
    private static readonly Vector4 SourceBorder = new(
        (.3125f - OuterLeft) / (OuterRight - OuterLeft),
        (OuterTop - .6875f) / (OuterTop - OuterBottom),
        (OuterRight - .6875f) / (OuterRight - OuterLeft),
        (.3125f - OuterBottom) / (OuterTop - OuterBottom));
    // SpeakSelfUI uses CanvasScaler Expand with an 800 x 600 reference.
    // The parent and child anchors are centered on the expanded canvas.
    public static HudScreenView Build(SelfDialogue dialogue, int width, int height,
        Func<string, float, Vector2> measure)
    {
        ArgumentNullException.ThrowIfNull(dialogue);
        ArgumentNullException.ThrowIfNull(measure);
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (!dialogue.Active) return HudScreenView.Empty;
        float scale = MathF.Min(width / 800f, height / 600f);
        float x = (width - 800 * scale) * .5f, y = (height - 600 * scale) * .5f;
        Vector4 Rect(float left, float top, float w, float h) =>
            new(x + left * scale, y + top * scale, w * scale, h * scale);
        Vector2 Size(string text, float font)
        {
            Vector2 size = measure(text, font);
            if (!float.IsFinite(size.X) || !float.IsFinite(size.Y) || size.X < 0 || size.Y <= 0)
                throw new InvalidDataException("Invalid dialogue font metrics.");
            return size;
        }
        List<HudScreenText> texts = [];
        const float referenceMessageSize = 25, referencePromptSize = 12.89f;
        float messageSize = referenceMessageSize * scale, promptSize = referencePromptSize * scale;
        float lineHeight = Size("Ag", messageSize).Y;
        // TextMeshPro margins extend the message rect on its left, top and right.
        float maxWidth = (380 + 27.549644f + 155.50519f) * scale;
        var lines = Wrap(dialogue.VisibleText, maxWidth, text => Size(text, messageSize).X);
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Length == 0) continue;
            texts.Add(new(lines[i], new(x + 102.450356f * scale, y + 504.545625f * scale + i * lineHeight,
                maxWidth, lineHeight), Vector4.One, messageSize, FontPath));
        }
        string prompt = "Continue \"" + dialogue.Definition!.ActionKey + "\"";
        Vector2 promptSizePx = Size(prompt, promptSize);
        // The prompt is centered within its rect after the prefab's left and bottom margins.
        texts.Add(new(prompt, new(x + 380.678585f * scale - promptSizePx.X * .5f,
            y + 479.655785f * scale - promptSizePx.Y * .5f, promptSizePx.X, promptSizePx.Y),
            Vector4.One, promptSize, FontPath));
        return new([new(Rect(54.9f, 489.1f, 688.6f, 100), new(0, 0, 0, .392f),
            BackgroundTexture, BackgroundUv, new SceneSpriteSlice(SourceBorder, new(5 * scale)))], texts);
    }

    private static List<string> Wrap(string text, float maxWidth, Func<string, float> measure)
    {
        List<string> result = [];
        foreach (string paragraph in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (paragraph.Length == 0) { result.Add(""); continue; }
            var elements = StringInfo.GetTextElementEnumerator(paragraph);
            StringBuilder line = new();
            while (elements.MoveNext())
            {
                string element = elements.GetTextElement();
                if (line.Length > 0 && measure(line.ToString() + element) > maxWidth)
                {
                    string value = line.ToString();
                    int space = value.LastIndexOf(' ');
                    if (space > 0)
                    {
                        result.Add(value[..space].TrimEnd());
                        line.Clear().Append(value[(space + 1)..].TrimStart());
                    }
                    else
                    {
                        result.Add(value);
                        line.Clear();
                    }
                }
                line.Append(element);
            }
            if (line.Length > 0) result.Add(line.ToString());
        }
        return result;
    }
}