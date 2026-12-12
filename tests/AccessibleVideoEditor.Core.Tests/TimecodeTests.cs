namespace AccessibleVideoEditor.Core.Tests;

public class TimecodeTests
{
    [Theory]
    [InlineData(0, "00:00:00.000")]
    [InlineData(1.5, "00:00:01.500")]
    [InlineData(59.999, "00:00:59.999")]
    [InlineData(60, "00:01:00.000")]
    [InlineData(83.4, "00:01:23.400")]
    [InlineData(3600, "01:00:00.000")]
    [InlineData(3723.25, "01:02:03.250")]
    [InlineData(36000, "10:00:00.000")]
    [InlineData(90000, "25:00:00.000")]
    [InlineData(-1.5, "-00:00:01.500")]
    public void The_long_form_is_hours_minutes_seconds_and_milliseconds(double seconds, string expected)
    {
        Assert.Equal(expected, Timecode.Format(seconds));
    }

    [Theory]
    [InlineData(0, "0:00.0")]
    [InlineData(0.05, "0:00.0")]
    [InlineData(0.1, "0:00.1")]
    [InlineData(4.25, "0:04.2")]
    [InlineData(9.9, "0:09.9")]
    [InlineData(10, "0:10.0")]
    [InlineData(59, "0:59.0")]
    [InlineData(60, "1:00.0")]
    [InlineData(125.5, "2:05.5")]
    [InlineData(599, "9:59.0")]
    [InlineData(3599, "59:59.0")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3661, "1:01:01")]
    [InlineData(37230, "10:20:30")]
    [InlineData(-5, "0:00.0")]
    public void The_short_form_drops_what_speech_does_not_need(double seconds, string expected)
    {
        Assert.Equal(expected, Timecode.FormatShort(seconds));
    }

    [Theory]
    [InlineData(0, "0 seconds")]
    [InlineData(4.2, "4.2 seconds")]
    [InlineData(4, "4 seconds")]
    [InlineData(1, "1 second")]
    [InlineData(1.04, "1 second")]
    [InlineData(1.05, "1.1 seconds")]
    [InlineData(4.25, "4.3 seconds")]
    [InlineData(59, "59 seconds")]
    [InlineData(60, "1 minute")]
    [InlineData(61, "1 minute 1 second")]
    [InlineData(62, "1 minute 2 seconds")]
    [InlineData(120, "2 minutes")]
    [InlineData(185, "3 minutes 5 seconds")]
    [InlineData(3600, "60 minutes")]
    [InlineData(-4.2, "4.2 seconds")]
    [InlineData(-90, "1 minute 30 seconds")]
    public void Spoken_durations_pluralise_minutes_and_seconds(double seconds, string expected)
    {
        Assert.Equal(expected, Timecode.Speak(seconds));
    }

    [Theory]
    [InlineData("12.5", 12.5)]
    [InlineData("0", 0)]
    [InlineData("  7  ", 7)]
    [InlineData("1:23", 83)]
    [InlineData("1:23.4", 83.4)]
    [InlineData("00:01:23.400", 83.4)]
    [InlineData("1:00:00", 3600)]
    [InlineData("0:0:5", 5)]
    [InlineData("-12.5", -12.5)]
    [InlineData("-1:30", -90)]
    [InlineData("90", 90)]
    public void Timestamps_are_read_in_every_form_the_application_writes(string text, double expected)
    {
        Assert.True(Timecode.TryParse(text, out var seconds));
        Assert.Equal(expected, seconds, 6);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1:2:3:4")]
    [InlineData("1::2")]
    [InlineData(":30")]
    [InlineData("1:")]
    [InlineData("-")]
    [InlineData("1:xx")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("1:NaN")]
    [InlineData("1:-30")]
    [InlineData("--5")]
    [InlineData("0:-0")]
    public void Things_that_are_not_timestamps_are_refused_and_give_zero(string? text)
    {
        Assert.False(Timecode.TryParse(text, out var seconds));
        Assert.Equal(0, seconds);
    }

    [Fact]
    public void Parse_returns_the_time_and_throws_naming_what_it_could_not_read()
    {
        Assert.Equal(83.4, Timecode.Parse("1:23.4"), 6);

        var error = Assert.Throws<FormatException>(() => Timecode.Parse("later"));
        Assert.Equal("Not a timestamp: 'later'", error.Message);
    }

    [Fact]
    public void What_the_long_form_writes_the_parser_reads_back()
    {
        foreach (var seconds in new[] { 0, 0.001, 12.345, 83.4, 3723.25 })
        {
            Assert.Equal(seconds, Timecode.Parse(Timecode.Format(seconds)), 3);
        }
    }
}
