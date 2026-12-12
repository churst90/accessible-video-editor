using AccessibleVideoEditor.Core.Model;

namespace AccessibleVideoEditor.Core.Tests;

public class PanningTests
{
    [Theory]
    [InlineData(0, "centre")]
    [InlineData(-0.3, "30 percent left")]
    [InlineData(0.45, "45 percent right")]
    [InlineData(1, "fully right")]
    [InlineData(-1, "fully left")]
    [InlineData(0.004, "centre")]
    public void Pan_is_said_as_a_side_and_a_percentage(double pan, string expected)
    {
        Assert.Equal(expected, Panning.Speak(pan));
    }

    [Theory]
    [InlineData("centre", 0)]
    [InlineData("Center", 0)]
    [InlineData("0", 0)]
    [InlineData("left 30", -0.3)]
    [InlineData("30 left", -0.3)]
    [InlineData("30 percent left", -0.3)]
    [InlineData("L30", -0.3)]
    [InlineData("-30", -0.3)]
    [InlineData("30", 0.3)]
    [InlineData("right 45", 0.45)]
    [InlineData("right", 1)]
    [InlineData("left", -1)]
    [InlineData("right 100", 1)]
    [InlineData("fully left", -1)]
    [InlineData("hard right", 1)]
    [InlineData("right 12.5", 0.125)]
    public void Pan_is_read_the_way_it_is_said(string text, double expected)
    {
        Assert.Equal(expected, Panning.Parse(text)!.Value, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("up")]
    [InlineData("left 130")]
    [InlineData("left right")]
    [InlineData("fully")]
    [InlineData("-")]
    public void Nonsense_is_refused_rather_than_guessed(string text)
    {
        Assert.Null(Panning.Parse(text));
    }

    [Fact]
    public void What_is_said_can_be_typed_back()
    {
        foreach (var pan in new[] { -1, -0.3, 0, 0.45, 1 })
        {
            Assert.Equal(pan, Panning.Parse(Panning.Speak(pan))!.Value, 3);
        }
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(0.25, 0.75, 1)]
    [InlineData(-1, 1, 0)]
    public void Balance_turns_the_far_side_down_and_never_boosts(double pan, double left, double right)
    {
        Assert.Equal((left, right), Panning.Gains(pan));
    }

    [Fact]
    public void A_panned_track_says_so()
    {
        var track = Project.CreateDefault("p").Tracks[3];
        track.Pan = -0.3;

        Assert.EndsWith("panned 30 percent left", track.Describe());
    }
}
