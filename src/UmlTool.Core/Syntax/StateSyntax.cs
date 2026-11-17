namespace UmlTool.Core.Syntax;

/// <summary>Az átmenet címkéje: <c>trigger [guard] / effect</c>, mindhárom rész elhagyható.</summary>
public readonly record struct TransitionLabel(string? Trigger, string? Guard, string? Effect);

public enum TransitionLabelError { None, UnclosedGuard }

public static class StateSyntax
{
    /// <summary>
    /// A címke szétbontása. A szögletes zárójelben álló rész az őrfeltétel, a perjel utáni a hatás, ami előttük áll, az
    /// eseményindító. Az őrfeltétel belsejében lehet perjel vagy szögletes zárójel pár ("[a / b]"), ezért a zárójelet
    /// előbb keressük, mint a perjelet.
    /// </summary>
    public static TransitionLabelError TryParseTransition(string? text, out TransitionLabel label)
    {
        label = default;
        var s = (text ?? "").Trim();
        if (s.Length == 0) return TransitionLabelError.None;

        string? guard = null;
        var open = s.IndexOf('[');
        string head = s, tail = "";
        if (open >= 0)
        {
            var close = MatchingBracket(s, open);
            if (close < 0) return TransitionLabelError.UnclosedGuard;
            guard = s[(open + 1)..close].Trim();
            head = s[..open];
            tail = s[(close + 1)..];
        }

        string? effect;
        string? trigger;
        if (open >= 0)
        {
            trigger = head.Trim();
            var slash = tail.IndexOf('/');
            effect = slash >= 0 ? tail[(slash + 1)..].Trim() : null;
        }
        else
        {
            var slash = head.IndexOf('/');
            trigger = (slash >= 0 ? head[..slash] : head).Trim();
            effect = slash >= 0 ? head[(slash + 1)..].Trim() : null;
        }

        label = new TransitionLabel(Blank(trigger), Blank(guard), Blank(effect));
        return TransitionLabelError.None;
    }

    /// <summary>A címke szövege a vásznon és a tulajdonságpanelen: "trigger [guard] / effect".</summary>
    public static string FormatTransition(string? trigger, string? guard, string? effect)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(trigger)) parts.Add(trigger!.Trim());
        if (!string.IsNullOrWhiteSpace(guard)) parts.Add("[" + guard!.Trim() + "]");
        var text = string.Join(" ", parts);
        if (!string.IsNullOrWhiteSpace(effect)) text = (text.Length > 0 ? text + " " : "") + "/ " + effect!.Trim();
        return text;
    }

    private static int MatchingBracket(string s, int open)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] == '[') depth++;
            else if (s[i] == ']' && --depth == 0) return i;
        }
        return -1;
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
