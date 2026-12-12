using System.Diagnostics;
using AccessibleVideoEditor.Core;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Engine;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// Runs the real model on synthesised speech. Passes without asserting when
/// there is no espeak-ng or ffmpeg, or the small model cannot be downloaded,
/// so an offline machine still gets a green run.
/// </summary>
public sealed class WhisperIntegrationTests
{
    [Fact]
    public async Task Synthesised_speech_comes_back_as_timed_words()
    {
        if (Dependencies.FindOnPath("espeak-ng") is null || Dependencies.FindOnPath("ffmpeg") is null) return;

        var directory = Path.Combine(Path.GetTempPath(), "ave-whisper-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var models = new WhisperModels(Path.Combine(Path.GetTempPath(), "ave-test-models"), "tiny.en");

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                await models.EnsureAsync(null, timeout.Token);
            }
            catch (Exception)
            {
                return;
            }

            var wav = Path.Combine(directory, "speech.wav");

            using (var speak = Process.Start("espeak-ng", ["-w", wav, "Hello there. This is a short test of the transcription system. The quick brown fox jumps over the lazy dog."]))
            {
                await speak!.WaitForExitAsync();
            }

            var source = new Source { Id = Ids.NewSource(), Path = wav };
            var spans = await new WhisperTranscriber(models: models).TranscribeAsync(source, directory);

            var words = spans.SelectMany(s => s.Words).ToList();

            // The tiny model mishears a synthetic voice, so check the shape of
            // the result rather than the exact words.
            Assert.True(words.Count >= 10);
            Assert.All(words, w => Assert.True(w.End >= w.Start && w.End < 15));

            for (var i = 1; i < words.Count; i++)
            {
                Assert.True(words[i].Start >= words[i - 1].End);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
