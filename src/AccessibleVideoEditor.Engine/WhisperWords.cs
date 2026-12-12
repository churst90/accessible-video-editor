using System.Text;
using System.Text.Json;

namespace AccessibleVideoEditor.Engine;

/// <summary>One decoded whisper.cpp token, already stripped of library types.</summary>
public readonly record struct WhisperPiece(string Text, double Start, double End, double Probability);

public sealed record TranscribedWord(string Text, double Start, double End, double Probability);

public sealed record TranscribedSegment(double Start, double End, string Text, IReadOnlyList<TranscribedWord> Words);

/// <summary>
/// Turns whisper.cpp tokens into words and writes the same JSON the Python
/// script did, so a transcript cached by either route loads the same way.
/// </summary>
public static class WhisperWords
{
    /// <summary>
    /// Whisper marks a new word by a leading space on its first token, and
    /// punctuation arrives as tokens with no space, so a token without one
    /// continues the previous word. Special tokens such as [_BEG_] or
    /// [_TT_150] carry no speech and are dropped.
    /// </summary>
    public static IReadOnlyList<TranscribedWord> Merge(IEnumerable<WhisperPiece> pieces)
    {
        var words = new List<TranscribedWord>();
        var text = new StringBuilder();
        double start = 0, end = 0, probabilitySum = 0;
        var count = 0;

        void Flush()
        {
            var word = text.ToString().Trim();

            if (count > 0 && word.Length > 0)
            {
                words.Add(new TranscribedWord(word, start, end, probabilitySum / count));
            }

            text.Clear();
            count = 0;
            probabilitySum = 0;
        }

        foreach (var piece in pieces)
        {
            if (IsSpecial(piece.Text)) continue;

            if (count == 0 || piece.Text.StartsWith(' '))
            {
                Flush();
                start = piece.Start;
            }

            text.Append(piece.Text);
            end = Math.Max(piece.End, piece.Start);
            probabilitySum += piece.Probability;
            count++;
        }

        Flush();
        return Repair(words);
    }

    /// <summary>
    /// Token timestamps from whisper.cpp are estimates and can overlap or run
    /// backwards by a frame; navigation by word needs them monotonic.
    /// </summary>
    private static List<TranscribedWord> Repair(List<TranscribedWord> words)
    {
        var previousEnd = 0.0;

        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            var s = Math.Max(w.Start, previousEnd);
            var e = Math.Max(w.End, s);
            words[i] = w with { Start = s, End = e };
            previousEnd = e;
        }

        return words;
    }

    private static bool IsSpecial(string text) =>
        text.Length == 0
        || text.StartsWith("[_", StringComparison.Ordinal)
        || text.StartsWith("<|", StringComparison.Ordinal);

    public static string ToJson(string source, string language, double duration, IReadOnlyList<TranscribedSegment> segments)
    {
        using var stream = new MemoryStream();

        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("source", source);
            w.WriteString("language", language);
            w.WriteNumber("duration", Math.Round(duration, 3));
            w.WriteStartArray("segments");

            foreach (var segment in segments)
            {
                w.WriteStartObject();
                w.WriteNumber("start", Math.Round(segment.Start, 3));
                w.WriteNumber("end", Math.Round(segment.End, 3));
                w.WriteString("text", segment.Text);
                w.WriteStartArray("words");

                foreach (var word in segment.Words)
                {
                    w.WriteStartObject();
                    // The leading space is whisper's own convention and the
                    // Python route kept it, so keep it for identical files.
                    w.WriteString("word", " " + word.Text);
                    w.WriteNumber("start", Math.Round(word.Start, 3));
                    w.WriteNumber("end", Math.Round(word.End, 3));
                    w.WriteNumber("probability", Math.Round(word.Probability, 4));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
