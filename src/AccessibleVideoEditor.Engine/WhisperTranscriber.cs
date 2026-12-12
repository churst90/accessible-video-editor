using System.Text.Json;
using AccessibleVideoEditor.Core;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Platform;
using Whisper.net;

namespace AccessibleVideoEditor.Engine;

/// <summary>
/// Transcribes with whisper.cpp through Whisper.net, so the only things to
/// fetch are ffmpeg and a ggml model, and the model downloads itself on first
/// use. The Python route that predates this is kept as an explicit opt-in for
/// anyone who already has a venv they prefer.
/// </summary>
public sealed class WhisperTranscriber
{
    private readonly string? _pythonPath;
    private readonly string? _scriptPath;
    private readonly WhisperModels _models;
    private readonly string _ffmpeg;
    private readonly IProcessRunner _runner;

    /// <param name="pythonPath">
    /// Opt-in Python route. Used only when this and <paramref name="scriptPath"/>
    /// are both set and both exist; otherwise Whisper.net is used.
    /// </param>
    public WhisperTranscriber(
        string? pythonPath = null,
        string? scriptPath = null,
        WhisperModels? models = null,
        string ffmpeg = "ffmpeg",
        IProcessRunner? runner = null)
    {
        _runner = runner ?? SystemProcessRunner.Default;
        _pythonPath = string.IsNullOrWhiteSpace(pythonPath) ? null : pythonPath;
        _scriptPath = string.IsNullOrWhiteSpace(scriptPath) ? null : scriptPath;
        _models = models ?? new WhisperModels();
        _ffmpeg = ffmpeg;
    }

    public bool UsesPython =>
        _pythonPath is not null && _scriptPath is not null && File.Exists(_pythonPath) && File.Exists(_scriptPath);

    public WhisperModels Models => _models;

    /// <summary>
    /// Produces word-level spans. Words are what make word-granularity
    /// navigation and split-on-word-boundary possible, so the word timings are
    /// kept rather than only the sentence ranges. <paramref name="modelProgress"/>
    /// reports the one-off model download, <paramref name="progress"/> the
    /// transcription itself, both as fractions. <paramref name="mediaPath"/>
    /// is where the file is now, from <see cref="MediaPaths.Resolve(Project, Source)"/>;
    /// without it, the source's own path is used as it stands.
    /// </summary>
    public async Task<IReadOnlyList<SpanElement>> TranscribeAsync(
        Source source,
        string workDirectory,
        CancellationToken ct = default,
        IProgress<double>? progress = null,
        IProgress<double>? modelProgress = null,
        string? prompt = null,
        string? mediaPath = null)
    {
        var media = mediaPath ?? source.Path;
        Directory.CreateDirectory(workDirectory);
        var outputPath = Path.Combine(workDirectory, Path.GetFileNameWithoutExtension(media) + ".words.json");

        if (UsesPython)
        {
            await RunPythonAsync(media, outputPath, ct).ConfigureAwait(false);
        }
        else
        {
            await RunEmbeddedAsync(media, outputPath, workDirectory, prompt, progress, modelProgress, ct)
                .ConfigureAwait(false);
        }

        source.TranscriptPath = outputPath;
        return Parse(await File.ReadAllTextAsync(outputPath, ct).ConfigureAwait(false), source.Id);
    }

    /// <summary>
    /// The sentences from an earlier transcription of this source, or null if
    /// it has none on disk. Transcribing a long take is minutes of work, so
    /// doing it again to insert the same take twice would be a waste.
    /// </summary>
    public static IReadOnlyList<SpanElement>? ReadExisting(Source source)
    {
        if (source.TranscriptPath is not { Length: > 0 } path || !File.Exists(path)) return null;

        try
        {
            return Parse(File.ReadAllText(path), source.Id);
        }
        catch (JsonException)
        {
            // Half-written by a run that was stopped: transcribe again.
            return null;
        }
    }

    private async Task RunEmbeddedAsync(
        string mediaPath,
        string outputPath,
        string workDirectory,
        string? prompt,
        IProgress<double>? progress,
        IProgress<double>? modelProgress,
        CancellationToken ct)
    {
        var modelPath = await _models.EnsureAsync(modelProgress, ct).ConfigureAwait(false);
        var wav = Path.Combine(workDirectory, Path.GetFileNameWithoutExtension(mediaPath) + ".16k.wav");

        try
        {
            await ExtractAudioAsync(mediaPath, wav, ct).ConfigureAwait(false);

            using var factory = WhisperFactory.FromPath(modelPath);

            var builder = factory.CreateBuilder()
                .WithLanguage("en")
                .WithTokenTimestamps()
                .WithProbabilities()
                // The Python route ran with condition_on_previous_text=False:
                // carrying context between windows is what lets one wrong word
                // repeat for the rest of a take.
                .WithNoContext();

            if (!string.IsNullOrWhiteSpace(prompt)) builder = builder.WithPrompt(prompt);

            if (progress is not null) builder = builder.WithProgressHandler(p => progress.Report(p / 100.0));

            await using var processor = builder.Build();
            var segments = new List<TranscribedSegment>();
            double duration = 0;

            await using (var stream = File.OpenRead(wav))
            {
                duration = (stream.Length - 44) / 32000.0;

                await foreach (var data in processor.ProcessAsync(stream, ct).ConfigureAwait(false))
                {
                    var pieces = data.Tokens.Select(t => new WhisperPiece(
                        t.Text ?? string.Empty, t.Start / 100.0, t.End / 100.0, t.Probability));

                    segments.Add(new TranscribedSegment(
                        data.Start.TotalSeconds,
                        data.End.TotalSeconds,
                        data.Text.Trim(),
                        WhisperWords.Merge(pieces)));
                }
            }

            progress?.Report(1);
            await File.WriteAllTextAsync(
                outputPath,
                WhisperWords.ToJson(mediaPath, "en", duration, segments),
                ct).ConfigureAwait(false);
        }
        finally
        {
            try { File.Delete(wav); } catch (IOException) { }
        }
    }

    /// <summary>16 kHz mono, which is what whisper wants and all Whisper.net reads.</summary>
    private async Task ExtractAudioAsync(string mediaPath, string wavPath, CancellationToken ct)
    {
        var result = await _runner.RunAsync(
            new ProcessRequest(_ffmpeg,
            [
                "-hide_banner", "-loglevel", "error", "-nostdin", "-y",
                "-i", mediaPath, "-vn", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", wavPath,
            ]),
            ct).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"ffmpeg could not read the audio: {result.StandardError.Trim()}");
        }
    }

    /// <summary>
    /// Output is read while it runs. This used to wait for the exit first, and
    /// Whisper's progress on a long file fills the pipe, after which both
    /// sides wait for ever.
    /// </summary>
    private async Task RunPythonAsync(string mediaPath, string outputPath, CancellationToken ct)
    {
        var result = await _runner.RunAsync(
            new ProcessRequest(_pythonPath!, [_scriptPath!, mediaPath, "--out", outputPath]),
            ct).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Whisper failed: {result.StandardError.Trim()}");
        }
    }

    internal static IReadOnlyList<SpanElement> Parse(string json, SourceId source)
    {
        using var document = JsonDocument.Parse(json);
        var spans = new List<SpanElement>();

        if (!document.RootElement.TryGetProperty("segments", out var segments)) return spans;

        foreach (var segment in segments.EnumerateArray())
        {
            var words = new List<Word>();

            if (segment.TryGetProperty("words", out var wordArray))
            {
                words.AddRange(wordArray.EnumerateArray().Select(w => new Word(
                    w.TryGetProperty("word", out var text) ? (text.GetString() ?? string.Empty).Trim() : string.Empty,
                    w.TryGetProperty("start", out var start) ? start.GetDouble() : 0,
                    w.TryGetProperty("end", out var end) ? end.GetDouble() : 0)));
            }

            spans.Add(new SpanElement
            {
                Id = Ids.NewElement(),
                Source = source,
                SourceIn = segment.TryGetProperty("start", out var s) ? s.GetDouble() : 0,
                SourceOut = segment.TryGetProperty("end", out var e) ? e.GetDouble() : 0,
                Text = segment.TryGetProperty("text", out var t) ? (t.GetString() ?? string.Empty).Trim() : string.Empty,
                Words = words,
            });
        }

        return spans;
    }
}
