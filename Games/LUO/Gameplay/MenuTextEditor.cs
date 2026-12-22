using System.Globalization;

namespace LUO.Game.Gameplay;

// UTF-16 offsets always refer to text-element boundaries.
public sealed class MenuTextEditor
{
    public int Caret { get; private set; }
    public int Anchor { get; private set; }
    public float Scroll { get; private set; }
    public bool HasSelection => Caret != Anchor;
    public int SelectionStart => Math.Min(Caret, Anchor);
    public int SelectionEnd => Math.Max(Caret, Anchor);

    public void Reset() { Caret = Anchor = 0; Scroll = 0; }

    private static int[] Boundaries(string value)
    {
        var starts = StringInfo.ParseCombiningCharacters(value);
        Array.Resize(ref starts, starts.Length + 1);
        starts[^1] = value.Length;
        return starts;
    }

    private static int Floor(int[] boundaries, int index)
    {
        int found = Array.BinarySearch(boundaries, index);
        return found >= 0 ? found : Math.Max(0, ~found - 1);
    }

    private void Clamp(string value)
    {
        var b = Boundaries(value);
        Caret = b[Floor(b, Math.Clamp(Caret, 0, value.Length))];
        Anchor = b[Floor(b, Math.Clamp(Anchor, 0, value.Length))];
    }

    private void Move(int position, bool extend)
    {
        Caret = position;
        if (!extend) Anchor = Caret;
    }

    public void Place(string value, float x, Func<string, float> measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        var b = Boundaries(value);
        float target = Math.Max(0, x + Scroll);
        int lo = 0, hi = b.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (measure(value[..b[mid]]) < target) lo = mid + 1;
            else hi = mid;
        }
        int index = lo;
        if (index > 0 && Math.Abs(measure(value[..b[index - 1]]) - target) <=
            Math.Abs(measure(value[..b[index]]) - target)) index--;
        Move(b[index], false);
    }

    public string SelectedText(string value)
    {
        Clamp(value);
        return value[SelectionStart..SelectionEnd];
    }

    public string ReplaceSelection(string value, string replacement)
    {
        Clamp(value);
        int start = SelectionStart;
        string result = value.Remove(start, SelectionEnd - start).Insert(start, replacement);
        var b = Boundaries(result);
        int desired = start + replacement.Length;
        int index = Array.BinarySearch(b, desired);
        Move(b[index >= 0 ? index : ~index], false);
        return result;
    }

    public string Insert(string value, char input) =>
        char.IsControl(input) ? value : ReplaceSelection(value, input.ToString());

    private static bool Word(string value, int start) =>
        start < value.Length && (char.IsLetterOrDigit(value, start) || value[start] == '_');

    private static int WordBoundary(string value, int[] b, int index, int direction)
    {
        if (direction < 0)
        {
            while (index > 0 && !Word(value, b[index - 1])) index--;
            while (index > 0 && Word(value, b[index - 1])) index--;
        }
        else
        {
            while (index < b.Length - 1 && Word(value, b[index])) index++;
            while (index < b.Length - 1 && !Word(value, b[index])) index++;
        }
        return b[index];
    }

    public bool Handle(string value, string key, out string result)
    {
        result = value;
        Clamp(value);
        var b = Boundaries(value);
        int index = Floor(b, Caret);
        var parts = key.Split('+');
        bool extend = parts.Contains("Shift");
        bool control = parts.Contains("Ctrl");
        string action = parts[^1];
        if (parts.Length > 3 || parts[..^1].Any(p => p is not ("Shift" or "Ctrl"))) return false;
        if (control && action == "A") { Anchor = 0; Caret = value.Length; return true; }
        switch (action)
        {
            case "Home": Move(0, extend); return true;
            case "End": Move(value.Length, extend); return true;
            case "Left":
                Move(!extend && !control && HasSelection ? SelectionStart :
                    control ? WordBoundary(value, b, index, -1) : b[Math.Max(0, index - 1)], extend);
                return true;
            case "Right":
                Move(!extend && !control && HasSelection ? SelectionEnd :
                    control ? WordBoundary(value, b, index, 1) : b[Math.Min(b.Length - 1, index + 1)], extend);
                return true;
            case "Back":
            case "Delete":
                if (!HasSelection)
                {
                    int target = control ? WordBoundary(value, b, index, action == "Back" ? -1 : 1) :
                        b[Math.Clamp(index + (action == "Back" ? -1 : 1), 0, b.Length - 1)];
                    Anchor = target;
                }
                result = ReplaceSelection(value, "");
                return true;
            default: return false;
        }
    }

    public float CaretPosition(string value, float width, Func<string, float> measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        Clamp(value);
        float caret = Math.Max(0, measure(value[..Caret]));
        float total = Math.Max(caret, measure(value));
        float available = Math.Max(1, width - 2);
        Scroll = Math.Clamp(Scroll, Math.Max(0, caret - available), caret);
        Scroll = Math.Clamp(Scroll, 0, Math.Max(0, total - available));
        return caret - Scroll;
    }
}
