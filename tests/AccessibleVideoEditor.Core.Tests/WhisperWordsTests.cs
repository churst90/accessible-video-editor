using System.Text.Json;
using AccessibleVideoEditor.Core;
using AccessibleVideoEditor.Engine;

namespace AccessibleVideoEditor.Core.Tests;

public sealed class WhisperWordsTests
{
    private static WhisperPiece P(string text, double start, double end, double probability = 0.9) =>
        new(text, start, end, probability);

    [Fact]
    public void A_leading_space_starts_a_word_and_none_continues_it()
    {
        var words = WhisperWords.Merge(
        [
            P(" trans", 0.0, 0.2),
            P("cription", 0.2, 0.6),
            P(" works", 0.7, 1.0),
        ]);

        Assert.Equal(["transcription", "works"], words.Select(w => w.Text));
        Assert.Equal(0.0, words[0].Start);
        Assert.Equal(0.6, words[0].End);
    }

    [Fact]
    public void Punctuation_stays_with_the_word_it_follows()
    {
        var words = WhisperWords.Merge([P(" Hello", 0, 0.4), P(",", 0.4, 0.45), P(" you", 0.5, 0.8), P("!", 0.8, 0.85)]);

        Assert.Equal(["Hello,", "you!"], words.Select(w => w.Text));
        Assert.Equal(0.45, words[0].End);
    }

    [Fact]
    public void Special_tokens_carry_no_speech_and_are_dropped()
    {
        var words = WhisperWords.Merge(
            [P("[_BEG_]", 0, 0), P(" Hi", 0.1, 0.3), P("[_TT_50]", 0.5, 0.5), P("<|endoftext|>", 0.5, 0.5)]);

        Assert.Equal(["Hi"], words.Select(w => w.Text));
    }

    [Fact]
    public void Timestamps_that_overlap_are_made_monotonic()
    {
        var words = WhisperWords.Merge([P(" one", 0.0, 0.5), P(" two", 0.4, 0.45), P(" three", 0.3, 0.9)]);

        for (var i = 1; i < words.Count; i++)
        {
            Assert.True(words[i].Start >= words[i - 1].End);
            Assert.True(words[i].End >= words[i].Start);
        }
    }

    [Fact]
    public void Probability_is_the_mean_of_the_pieces()
    {
        var words = WhisperWords.Merge([P(" a", 0, 0.1, 0.5), P("b", 0.1, 0.2, 1.0)]);

        Assert.Equal(0.75, words[0].Probability, 3);
    }

    [Fact]
    public void Written_json_is_read_back_by_the_existing_parser()
    {
        var segment = new TranscribedSegment(0, 1.2, "Hello there.",
        [
            new TranscribedWord("Hello", 0.05, 0.4, 0.9),
            new TranscribedWord("there.", 0.45, 1.1, 0.8),
        ]);

        var json = WhisperWords.ToJson("clip.wav", "en", 1.2, [segment]);
        var spans = WhisperTranscriber.Parse(json, Ids.NewSource());

        var span = Assert.Single(spans);
        Assert.Equal("Hello there.", span.Text);
        Assert.Equal(["Hello", "there."], span.Words.Select(w => w.Text));
        Assert.Equal(0.45, span.Words[1].Start, 3);
    }

    [Fact]
    public void Written_json_has_the_fields_the_python_script_wrote()
    {
        var json = WhisperWords.ToJson(
            "clip.wav", "en", 2, [new TranscribedSegment(0, 1, "Hi", [new TranscribedWord("Hi", 0, 1, 0.5)])]);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("en", root.GetProperty("language").GetString());
        var word = root.GetProperty("segments")[0].GetProperty("words")[0];
        Assert.Equal(" Hi", word.GetProperty("word").GetString());
        Assert.True(word.TryGetProperty("probability", out _));
    }
}
