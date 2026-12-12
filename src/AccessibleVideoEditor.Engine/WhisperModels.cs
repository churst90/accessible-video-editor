namespace AccessibleVideoEditor.Engine;

/// <summary>
/// Where ggml models live and how they get there. The first transcription
/// downloads the model so nothing has to be installed by hand.
/// </summary>
public sealed class WhisperModels
{
    /// <summary>
    /// large-v3-turbo quantised to 5 bits: close to full accuracy at about
    /// 574 MB instead of 1.6 GB.
    /// </summary>
    public const string DefaultModel = "large-v3-turbo-q5_0";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromHours(2) };

    public WhisperModels(string? directory = null, string? model = null)
    {
        Directory = string.IsNullOrWhiteSpace(directory) ? DefaultDirectory() : directory;
        Model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model;
    }

    public string Directory { get; }

    public string Model { get; }

    public string ModelPath => Path.Combine(Directory, $"ggml-{Model}.bin");

    public bool IsInstalled => File.Exists(ModelPath);

    /// <summary>
    /// The one place the platform data directory is decided, so it can be
    /// swapped for the shared application paths later.
    /// </summary>
    public static string DefaultDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "videoedit", "models");
        }

        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");

        if (string.IsNullOrWhiteSpace(data))
        {
            data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        return Path.Combine(data, "videoedit", "models");
    }

    /// <summary>
    /// Downloads the model if it is missing and returns its path. Progress is
    /// a fraction from 0 to 1. The file is written under a temporary name and
    /// moved into place, so an interrupted download is never mistaken for a
    /// model.
    /// </summary>
    public async Task<string> EnsureAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (IsInstalled) return ModelPath;

        System.IO.Directory.CreateDirectory(Directory);
        var url = $"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-{Model}.bin";
        var partial = ModelPath + ".part";

        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength;

        await using (var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var output = File.Create(partial))
        {
            var buffer = new byte[1 << 20];
            long done = 0;
            int read;

            while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                if (total is > 0) progress?.Report((double)done / total.Value);
            }
        }

        File.Move(partial, ModelPath, overwrite: true);
        progress?.Report(1);
        return ModelPath;
    }
}
