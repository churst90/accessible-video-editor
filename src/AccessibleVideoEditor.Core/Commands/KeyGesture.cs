namespace AccessibleVideoEditor.Core.Commands;

[Flags]
public enum KeyModifiers
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
}

/// <summary>
/// One key and the modifiers held with it, spelled the way the registry
/// spells it: <c>Ctrl+Shift+P</c>, <c>F2</c>, <c>Shift+Comma</c>.
///
/// Key names are the X keysym names with a capital, so whatever a toolkit
/// reports - <c>semicolon</c>, <c>KP_1</c>, <c>colon</c> - normalises to
/// the same gesture as the registry string without the toolkit's own
/// names reaching Core.
/// </summary>
public readonly record struct KeyGesture
{
    public KeyGesture(KeyModifiers modifiers, string key)
    {
        var (name, impliedShift) = Normalise(key);
        Modifiers = impliedShift ? modifiers | KeyModifiers.Shift : modifiers;
        Key = name;
    }

    public KeyModifiers Modifiers { get; }

    public string Key { get; }

    /// <summary>
    /// What a text field would use for typing or editing: anything without
    /// Control (Alt and an arrow moves by paragraph in some fields, and Alt
    /// with a letter is a mnemonic), and the Control chords every text field
    /// has. A window
    /// that dispatches commands must leave these alone while a field has
    /// focus, or typing in the chat box runs the editor.
    /// </summary>
    public bool BelongsToText
    {
        get
        {
            if (Key.Length is 2 or 3 && Key[0] == 'F' && char.IsAsciiDigit(Key[1])) return false;
            if (!Modifiers.HasFlag(KeyModifiers.Ctrl)) return true;
            if (Modifiers.HasFlag(KeyModifiers.Alt)) return false;

            // Control and Shift and U starts typing a character by its code.
            if (Modifiers.HasFlag(KeyModifiers.Shift) && Key == "U") return true;

            return Key is "A" or "C" or "V" or "X" or "Z" or "Y"
                or "Left" or "Right" or "Up" or "Down" or "Home" or "End"
                or "BackSpace" or "Delete" or "Insert"
                // Control and full stop or semicolon open the emoji chooser.
                or "Period" or "Semicolon";
        }
    }

    public override string ToString()
    {
        var prefix = "";
        if (Modifiers.HasFlag(KeyModifiers.Ctrl)) prefix += "Ctrl+";
        if (Modifiers.HasFlag(KeyModifiers.Alt)) prefix += "Alt+";
        if (Modifiers.HasFlag(KeyModifiers.Shift)) prefix += "Shift+";
        return prefix + Key;
    }

    /// <summary>A single gesture such as <c>Ctrl+Alt+F5</c>, or null if it is not one.</summary>
    public static KeyGesture? TryParse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var parts = text.Trim().Split('+');
        var modifiers = KeyModifiers.None;

        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].Trim().ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= KeyModifiers.Ctrl; break;
                case "shift": modifiers |= KeyModifiers.Shift; break;
                case "alt": modifiers |= KeyModifiers.Alt; break;
                default: return null;
            }
        }

        var key = parts[^1].Trim();
        if (key.Length == 0 || key.Contains(' ')) return null;

        var gesture = new KeyGesture(modifiers, key);
        return IsKnownKey(gesture.Key) ? gesture : null;
    }

    /// <summary>
    /// Every gesture a registry binding stands for. <c>1 to 9</c> and
    /// <c>[ and ]</c> are several keys; <c>X, then sound</c> and
    /// <c>W while sweeping</c> are descriptions of a mode the view handles
    /// itself, and give none.
    /// </summary>
    public static IReadOnlyList<KeyGesture> ParseBinding(string binding)
    {
        if (TryParse(binding) is { } single) return [single];

        var range = binding.Split(" to ");
        if (range.Length == 2 && TryParse(range[0]) is { } from && TryParse(range[1]) is { } to
            && from.Modifiers == to.Modifiers
            && from.Key.Length == 1 && char.IsAsciiDigit(from.Key[0])
            && to.Key.Length == 1 && char.IsAsciiDigit(to.Key[0])
            && from.Key[0] <= to.Key[0])
        {
            return [.. Enumerable.Range(from.Key[0], to.Key[0] - from.Key[0] + 1)
                .Select(c => new KeyGesture(from.Modifiers, ((char)c).ToString()))];
        }

        var pair = binding.Split(" and ");
        if (pair.Length == 2 && TryParse(pair[0]) is { } first && TryParse(pair[1]) is { } second)
        {
            return [first, second];
        }

        // "Numpad1-9" and the arrow families are written for reading aloud.
        var modifiers = KeyModifiers.None;
        var rest = binding.Trim();
        while (TryStripModifier(ref rest, out var modifier)) modifiers |= modifier;

        if (rest.Equals("Numpad1-9", StringComparison.OrdinalIgnoreCase))
        {
            return [.. Enumerable.Range(1, 9).Select(n => new KeyGesture(modifiers, $"Numpad{n}"))];
        }

        if (rest.ToLowerInvariant() is "arrows" or "arrow keys")
        {
            return [.. new[] { "Left", "Right", "Up", "Down" }.Select(k => new KeyGesture(modifiers, k))];
        }

        return [];
    }

    private static bool TryStripModifier(ref string text, out KeyModifiers modifier)
    {
        foreach (var (prefix, value) in new[]
                 {
                     ("Ctrl+", KeyModifiers.Ctrl), ("Control+", KeyModifiers.Ctrl),
                     ("Shift+", KeyModifiers.Shift), ("Alt+", KeyModifiers.Alt),
                 })
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[prefix.Length..];
                modifier = value;
                return true;
            }
        }

        modifier = KeyModifiers.None;
        return false;
    }

    private static readonly string[] Named =
    [
        "Space", "Tab", "Return", "Escape", "BackSpace", "Delete", "Insert",
        "Home", "End", "PageUp", "PageDown", "Left", "Right", "Up", "Down",
        "Applications",
        "Comma", "Period", "Semicolon", "Apostrophe", "Grave", "Backslash", "Slash",
        "Minus", "Equals", "BracketLeft", "BracketRight",
    ];

    private static readonly Dictionary<string, string> NamedByLowerCase =
        Named.ToDictionary(n => n.ToLowerInvariant(), n => n);

    /// <summary>Other spellings of the same key, from the registry and from X keysyms.</summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        [","] = "Comma", ["."] = "Period", [";"] = "Semicolon", ["'"] = "Apostrophe",
        ["`"] = "Grave", ["\\"] = "Backslash", ["/"] = "Slash", ["-"] = "Minus",
        ["="] = "Equals", ["equal"] = "Equals", ["["] = "BracketLeft", ["]"] = "BracketRight",
        ["Enter"] = "Return", ["KP_Enter"] = "Return", ["Esc"] = "Escape",
        ["Del"] = "Delete", ["Menu"] = "Applications",
        ["Page_Up"] = "PageUp", ["Prior"] = "PageUp", ["Page_Down"] = "PageDown", ["Next"] = "PageDown",
        ["ISO_Left_Tab"] = "Tab",
    };

    /// <summary>
    /// Characters only reachable with Shift, back to the key they are on. US
    /// layout, as the registry is; a toolkit reporting <c>colon</c> with Shift
    /// held then matches the registry's <c>:</c>.
    /// </summary>
    private static readonly Dictionary<string, string> Shifted = new(StringComparer.OrdinalIgnoreCase)
    {
        [":"] = "Semicolon", ["colon"] = "Semicolon",
        ["<"] = "Comma", ["less"] = "Comma",
        [">"] = "Period", ["greater"] = "Period",
        ["?"] = "Slash", ["question"] = "Slash",
        ["\""] = "Apostrophe", ["quotedbl"] = "Apostrophe",
        ["+"] = "Equals", ["plus"] = "Equals",
        ["_"] = "Minus", ["underscore"] = "Minus",
        ["{"] = "BracketLeft", ["braceleft"] = "BracketLeft",
        ["}"] = "BracketRight", ["braceright"] = "BracketRight",
        ["|"] = "Backslash", ["bar"] = "Backslash",
        ["~"] = "Grave", ["asciitilde"] = "Grave",
        ["!"] = "1", ["exclam"] = "1", ["@"] = "2", ["at"] = "2",
        ["#"] = "3", ["numbersign"] = "3", ["$"] = "4", ["dollar"] = "4",
        ["%"] = "5", ["percent"] = "5", ["^"] = "6", ["asciicircum"] = "6",
        ["&"] = "7", ["ampersand"] = "7", ["*"] = "8", ["asterisk"] = "8",
        ["("] = "9", ["parenleft"] = "9", [")"] = "0", ["parenright"] = "0",
    };

    private static (string Name, bool ImpliedShift) Normalise(string key)
    {
        var trimmed = key.Trim();

        if (Shifted.TryGetValue(trimmed, out var unshifted)) return (unshifted, true);
        if (Aliases.TryGetValue(trimmed, out var alias)) return (alias, false);
        if (NamedByLowerCase.TryGetValue(trimmed.ToLowerInvariant(), out var named)) return (named, false);

        if (trimmed.Length == 1 && char.IsAsciiLetter(trimmed[0])) return (trimmed.ToUpperInvariant(), false);

        if (((trimmed.Length == 4 && trimmed.StartsWith("KP_", StringComparison.OrdinalIgnoreCase))
             || (trimmed.Length == 7 && trimmed.StartsWith("Numpad", StringComparison.OrdinalIgnoreCase)))
            && char.IsAsciiDigit(trimmed[^1]))
        {
            return ($"Numpad{trimmed[^1]}", false);
        }

        if (trimmed.Length is 2 or 3 && trimmed[0] is 'f' or 'F'
            && int.TryParse(trimmed.AsSpan(1), out var function) && function is >= 1 and <= 24)
        {
            return ($"F{function}", false);
        }

        return (trimmed, false);
    }

    private static bool IsKnownKey(string key) =>
        NamedByLowerCase.ContainsKey(key.ToLowerInvariant())
        || (key.Length == 1 && (char.IsAsciiLetterUpper(key[0]) || char.IsAsciiDigit(key[0])))
        || (key.StartsWith("Numpad", StringComparison.Ordinal) && key.Length == 7)
        || (key.StartsWith('F') && key.Length is 2 or 3 && int.TryParse(key.AsSpan(1), out _));
}
