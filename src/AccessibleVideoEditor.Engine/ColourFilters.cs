using System.Globalization;
using AccessibleVideoEditor.Core.Model;

namespace AccessibleVideoEditor.Engine;

/// <summary>
/// A colour correction as ffmpeg filters, and a correction suggested from a
/// measurement, so the editor is never asked to judge a picture by eye.
///
/// The constants were measured, not assumed. One stop of the exposure filter
/// doubles luma above black, on any footage. Warmth is less regular: one
/// percent (30 K) moved the analyser's warmth reading by 0.07 on dark footage
/// and 0.4 on a grey frame, and exposure doubles a cast along with the
/// brightness. So the picture is measured through its current correction and
/// the advice is an adjustment on top of it; asking again refines it.
/// </summary>
public static class ColourFilters
{
    public const double NeutralKelvin = 6500;
    public const double KelvinPerPercent = 30;
    public const double WarmthPointsPerPercent = 0.3;

    /// <summary>Mid-grey in video levels, 16 to 235, which is where exposure aims.</summary>
    public const double TargetBrightness = 125;

    /// <summary>Exposure, then warmth, then saturation and contrast; null for none.</summary>
    public static string? Build(ColourCorrection? colour)
    {
        if (colour is null || colour.IsNeutral) return null;

        var steps = new List<string>();

        if (Math.Abs(colour.Exposure) >= 0.01) steps.Add($"exposure=exposure={N(colour.Exposure)}");

        if (Math.Abs(colour.Warmth) >= 0.5)
        {
            // Lower kelvin is warmer. pl keeps the brightness where it was;
            // without it a warmer picture is also a darker one.
            steps.Add($"colortemperature=temperature={N(NeutralKelvin - colour.Warmth * KelvinPerPercent)}:pl=1");
        }

        if (Math.Abs(colour.Saturation - 100) >= 0.5 || Math.Abs(colour.Contrast - 100) >= 0.5)
        {
            steps.Add($"eq=contrast={N(colour.Contrast / 100)}:saturation={N(colour.Saturation / 100)}");
        }

        return string.Join(',', steps);
    }

    /// <summary>
    /// The adjustment that would bring this measurement back to neutral. Only
    /// what is clearly off is touched: exposure under half a stop and a cast
    /// the analyser does not report are left alone, and a picture that is
    /// merely pale is not saturated, because black and white may be the point.
    /// </summary>
    public static ColourCorrection Suggest(QualityReport report)
    {
        var exposure = 0.0;
        if (report.Brightness is { } luma and > 16)
        {
            var stops = Math.Log2((TargetBrightness - 16) / (luma - 16));
            var quarter = Math.Round(Math.Clamp(stops, -2, 2) * 4, MidpointRounding.AwayFromZero) / 4;
            if (Math.Abs(quarter) >= 0.5) exposure = quarter;
        }

        var warmth = 0.0;
        if (report.Warmth is { } cast && Math.Abs(cast) > 12)
        {
            var percent = Math.Round(-cast / WarmthPointsPerPercent / 5, MidpointRounding.AwayFromZero) * 5;
            warmth = Math.Clamp(percent, -ColourCorrection.MaxWarmth, ColourCorrection.MaxWarmth);
        }

        var saturation = report.Saturation is > 110 ? 85 : 100;

        return new ColourCorrection { Exposure = exposure, Warmth = warmth, Saturation = saturation };
    }

    /// <summary>An adjustment added to what is already there, within the limits.</summary>
    public static ColourCorrection Combine(ColourCorrection? current, ColourCorrection adjustment)
    {
        var now = current ?? ColourCorrection.None;

        return now with
        {
            Exposure = Math.Clamp(now.Exposure + adjustment.Exposure, -ColourCorrection.MaxStops, ColourCorrection.MaxStops),
            Warmth = Math.Clamp(now.Warmth + adjustment.Warmth, -ColourCorrection.MaxWarmth, ColourCorrection.MaxWarmth),
            Saturation = Math.Round(now.Saturation * adjustment.Saturation / 100),
        };
    }

    /// <summary>
    /// "take1.mkv is dark and warm. Suggest exposure up 1.25 stops, cooler 60
    /// percent". The state comes from the adjustment; the suggestion is the
    /// whole correction it would leave, which is what gets applied. When that
    /// is what is already there, the limits are reached and it says so rather
    /// than offering the same thing again.
    /// </summary>
    public static string Advise(
        QualityReport report, ColourCorrection adjustment, ColourCorrection result, ColourCorrection? current = null)
    {
        if (report.Brightness is null) return $"{report.Name} has no picture to measure";
        if (adjustment.IsNeutral) return $"{report.Name} looks right, nothing to correct";

        var state = new List<string>();
        if (adjustment.Exposure > 0) state.Add("dark");
        if (adjustment.Exposure < 0) state.Add("bright");
        if (adjustment.Warmth < 0) state.Add("warm");
        if (adjustment.Warmth > 0) state.Add("cool");
        if (adjustment.Saturation < 100) state.Add("oversaturated");

        var said = state.Count == 1
            ? state[0]
            : $"{string.Join(", ", state.Take(state.Count - 1))} and {state[^1]}";

        if (result == (current ?? ColourCorrection.None))
        {
            return $"{report.Name} is still {said}, and {result.Describe()} is as far as it goes";
        }

        return $"{report.Name} is {said}. Suggest {result.Describe()}";
    }

    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
