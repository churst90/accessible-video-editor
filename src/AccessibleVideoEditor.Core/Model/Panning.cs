using System.Globalization;
using System.Text.RegularExpressions;

namespace AccessibleVideoEditor.Core.Model;

/// <summary>
/// Pan as words. A pan knob is a position you see; here it is "30 percent
/// left", said back exactly as it is typed, so the number heard is the number
/// to type to get it again.
///
/// It is balance, not a panner: the far side is turned down and nothing is
/// boosted, so panning never pushes a track into clipping.
/// </summary>
public static partial class Panning
{
    /// <summary>"centre", "30 percent left", "fully right".</summary>
    public static string Speak(double pan)
    {
        var percent = (int)Math.Round(Math.Abs(pan) * 100);
        var side = pan < 0 ? "left" : "right";

        return percent switch
        {
            0 => "centre",
            100 => $"fully {side}",
            _ => $"{percent} percent {side}",
        };
    }

    /// <summary>
    /// "centre", "left 30", "30 left", "fully left", "right", "-30", "30". A
    /// bare number is right when positive. Null when it is none of these, names
    /// both sides, or goes past 100.
    /// </summary>
    public static double? Parse(string text)
    {
        var words = text.Trim().ToLowerInvariant()
            .Replace("percent", " ").Replace("%", " ")
            .Replace("fully", " ").Replace("hard", " ")
            .Trim();

        if (words is "centre" or "center" or "c" or "middle") return 0;

        var match = Spoken().Match(words);
        if (!match.Success) return null;

        var before = match.Groups["before"];
        var after = match.Groups["after"];
        var number = match.Groups["n"];

        // "left right" is two answers, and nothing at all is none.
        if (before.Success && after.Success) return null;
        if (!before.Success && !after.Success && !number.Success) return null;

        var side = before.Success ? before.Value : after.Success ? after.Value : string.Empty;
        var amount = number.Success ? double.Parse(number.Value, CultureInfo.InvariantCulture) : 100;

        if (amount > 100) return null;

        var left = side.StartsWith('l') || (side.Length == 0 && match.Groups["minus"].Success);
        return (left ? -amount : amount) / 100;
    }

    /// <summary>Gains for the left and right channels.</summary>
    public static (double Left, double Right) Gains(double pan) =>
        (pan > 0 ? 1 - pan : 1, pan < 0 ? 1 + pan : 1);

    [GeneratedRegex(@"^\s*(?<before>left|right|l|r)?\s*(?<minus>-)?\s*(?<n>\d+(\.\d+)?)?\s*(?<after>left|right|l|r)?\s*$")]
    private static partial Regex Spoken();
}
