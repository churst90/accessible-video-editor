using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AccessibleVideoEditor.Core.Model;

/// <summary>
/// A segment's picture correction, in words a person can say and hear back.
/// Four controls, each in a unit that means something without looking:
/// exposure in stops, warmth and saturation and contrast in percent.
///
/// <see cref="Describe"/> is also what <see cref="Parse"/> reads, so the
/// sentence heard is the sentence to type to get it again.
/// </summary>
public sealed partial record ColourCorrection
{
    public const double MaxStops = 3;
    public const double MaxWarmth = 100;

    /// <summary>Stops, up or down. One stop doubles the brightness above black.</summary>
    public double Exposure { get; init; }

    /// <summary>Percent toward warm, negative toward cool. 100 is about 3000 K.</summary>
    public double Warmth { get; init; }

    /// <summary>Percent of the original; 100 leaves it alone, 0 is black and white.</summary>
    public double Saturation { get; init; } = 100;

    /// <summary>Percent of the original; 100 leaves it alone.</summary>
    public double Contrast { get; init; } = 100;

    public static ColourCorrection None { get; } = new();

    [JsonIgnore]
    public bool IsNeutral =>
        Math.Abs(Exposure) < 0.01 && Math.Abs(Warmth) < 0.5
        && Math.Abs(Saturation - 100) < 0.5 && Math.Abs(Contrast - 100) < 0.5;

    /// <summary>"exposure up 1.5 stops, cooler 20 percent, saturation 110 percent".</summary>
    public string Describe()
    {
        if (IsNeutral) return "no colour correction";

        var parts = new List<string>();

        if (Math.Abs(Exposure) >= 0.01)
        {
            var stops = Math.Abs(Exposure).ToString("0.##", CultureInfo.InvariantCulture);
            parts.Add($"exposure {(Exposure > 0 ? "up" : "down")} {stops} {(stops == "1" ? "stop" : "stops")}");
        }

        if (Math.Abs(Warmth) >= 0.5) parts.Add($"{(Warmth > 0 ? "warmer" : "cooler")} {Math.Abs(Warmth):0} percent");
        if (Math.Abs(Saturation - 100) >= 0.5) parts.Add($"saturation {Saturation:0} percent");
        if (Math.Abs(Contrast - 100) >= 0.5) parts.Add($"contrast {Contrast:0} percent");

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Reads "exposure up 1, warmer 20, saturation 110", in any order, parts
    /// split by commas or "and". "none" or "reset" is no correction. Anything
    /// it cannot read, or a value out of range, gives null rather than a guess.
    /// </summary>
    public static ColourCorrection? Parse(string text)
    {
        var cleaned = text.Trim().ToLowerInvariant();
        if (cleaned is "none" or "reset" or "neutral" or "off" or "no colour correction" or "no color correction")
        {
            return None;
        }

        var parts = SeparatorPattern().Split(cleaned).Where(p => p.Length > 0).ToList();
        if (parts.Count == 0) return null;

        var result = None;

        foreach (var part in parts)
        {
            if (PartPattern().Match(part) is not { Success: true } match) return null;

            var amount = double.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
            var down = match.Groups["dir"].Value is "down" or "-" || match.Groups["minus"].Success;
            var signed = down ? -amount : amount;

            switch (match.Groups["what"].Value)
            {
                case "exposure":
                case "brighter":
                    if (Math.Abs(signed) > MaxStops) return null;
                    result = result with { Exposure = signed };
                    break;

                case "darker":
                    if (amount > MaxStops) return null;
                    result = result with { Exposure = -amount };
                    break;

                case "warmer":
                case "warmth":
                    if (Math.Abs(signed) > MaxWarmth) return null;
                    result = result with { Warmth = signed };
                    break;

                case "cooler":
                    if (amount > MaxWarmth) return null;
                    result = result with { Warmth = -amount };
                    break;

                case "saturation":
                    if (signed is < 0 or > 200) return null;
                    result = result with { Saturation = signed };
                    break;

                case "contrast":
                    if (signed is < 50 or > 200) return null;
                    result = result with { Contrast = signed };
                    break;
            }
        }

        return result;
    }

    [GeneratedRegex(@"\s*(?:,|\band\b)\s*")]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(
        @"^(?<what>exposure|brighter|darker|warmer|warmth|cooler|saturation|contrast)\s*(?:by\s*)?"
        + @"(?<dir>up|down)?\s*(?:by\s*)?(?<minus>-)?\s*(?<n>\d+(?:\.\d+)?)\s*(?:stops?|percent|%)?$")]
    private static partial Regex PartPattern();
}
