using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// A music bed could be rendered, ducked and described, and only came from the
/// edit format: there was no way to add one in the editor, or to say how far
/// it ducks.
/// </summary>
public class MusicBedTests
{
    private readonly Project _project;
    private readonly SourceId _bed;

    public MusicBedTests()
    {
        _project = Project.CreateDefault("music");
        _project.Settings.SpanPadIn = 0;
        _project.Settings.SpanPadOut = 0;
        _project.Settings.JumpCutDuration = 0;
        _project.Settings.SceneTransitionDuration = 0;

        var take = new Source { Id = Ids.NewSource(), Path = "take.mkv", Duration = 60 };
        var bed = new Source { Id = Ids.NewSource(), Path = "bed.m4a", Kind = SourceKind.Audio, Duration = 120 };
        _project.Sources.AddRange([take, bed]);
        _bed = bed.Id;

        _project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 0, SourceOut = 10 });
        _project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 20, SourceOut = 30 });
    }

    private (double Start, double End) Span(MusicItem bed)
    {
        var map = TimelineMap.Build(_project);
        return (map.ResolveAnchor(bed.Start)!.Value, map.ResolveAnchor(bed.End!.Value)!.Value);
    }

    [Fact]
    public void A_bed_runs_from_the_cursor_to_the_end_on_the_music_track()
    {
        var result = OverlayOperations.AddMusic(_project, 4, _bed);

        var bed = Assert.IsType<MusicItem>(Assert.Single(_project.Overlays));
        Assert.True(result.Changed);
        Assert.Equal(_project.Tracks.First(t => t.Kind == TrackKind.Audio).Id, bed.Track);
        Assert.Equal((4, 20), Span(bed));
        Assert.StartsWith("music bed, -20 dB, ducks 9 dB on ", result.Announce());
    }

    [Fact]
    public void The_end_moves_with_edits_before_the_last_clip()
    {
        OverlayOperations.AddMusic(_project, 0, _bed);
        var bed = (MusicItem)_project.Overlays[0];

        ((SpanElement)_project.Spine[0]).SourceOut = 6;

        Assert.Equal((0, 16), Span(bed));
    }

    [Fact]
    public void A_bed_ends_at_the_last_element_that_plays()
    {
        _project.Spine[^1].Enabled = false;

        OverlayOperations.AddMusic(_project, 0, _bed);

        Assert.Equal((0, 10), Span((MusicItem)_project.Overlays[0]));
    }

    [Fact]
    public void There_is_no_bed_without_a_programme_to_put_it_under()
    {
        _project.Spine.Clear();

        Assert.Equal("there is nothing to put music under", OverlayOperations.AddMusic(_project, 0, _bed).Announce());
        Assert.Empty(_project.Overlays);
    }

    [Fact]
    public void A_bed_is_not_added_to_a_locked_track()
    {
        _project.Tracks.First(t => t.Kind == TrackKind.Audio).Locked = true;

        Assert.False(OverlayOperations.AddMusic(_project, 0, _bed).Changed);
    }

    [Fact]
    public void The_bed_under_the_cursor_is_found_and_nothing_outside_it()
    {
        OverlayOperations.AddMusic(_project, 4, _bed);

        Assert.Null(OverlayOperations.MusicAt(_project, 3.9));
        Assert.NotNull(OverlayOperations.MusicAt(_project, 4));
        Assert.NotNull(OverlayOperations.MusicAt(_project, 19.9));
        Assert.Null(OverlayOperations.MusicAt(_project, 20));
    }

    [Fact]
    public void A_disabled_bed_is_not_under_the_cursor()
    {
        OverlayOperations.AddMusic(_project, 0, _bed);
        _project.Overlays[0].Enabled = false;

        Assert.Null(OverlayOperations.MusicAt(_project, 5));
    }

    [Fact]
    public void Ducking_is_set_on_the_bed_under_the_cursor_and_said()
    {
        OverlayOperations.AddMusic(_project, 0, _bed);
        var bed = (MusicItem)_project.Overlays[0];

        var result = OverlayOperations.SetDucking(_project, 5, 14);

        Assert.Equal(14, bed.DuckDb);
        Assert.Equal("music ducks 14 dB under the programme", result.Announce());
        Assert.Equal("music bed, -20 dB, ducks 14 dB", bed.Describe());
    }

    [Fact]
    public void Zero_stops_it_ducking()
    {
        OverlayOperations.AddMusic(_project, 0, _bed);

        Assert.Equal("music no longer ducks", OverlayOperations.SetDucking(_project, 5, 0).Announce());
        Assert.Equal("music bed, -20 dB, no ducking", _project.Overlays[0].Describe());
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(80, 30)]
    [InlineData(6.25, 6.3)]
    public void Ducking_stays_between_none_and_near_silence(double asked, double expected)
    {
        OverlayOperations.AddMusic(_project, 0, _bed);

        OverlayOperations.SetDucking(_project, 5, asked);

        Assert.Equal(expected, ((MusicItem)_project.Overlays[0]).DuckDb, 3);
    }

    [Fact]
    public void Setting_the_same_depth_is_no_change()
    {
        OverlayOperations.AddMusic(_project, 0, _bed);

        var result = OverlayOperations.SetDucking(_project, 5, 9);

        Assert.False(result.Changed);
        Assert.Equal("already music bed, -20 dB, ducks 9 dB", result.Announce());
    }

    [Fact]
    public void Ducking_with_no_music_here_says_so()
    {
        Assert.Equal("no music here", OverlayOperations.SetDucking(_project, 5, 9).Announce());
    }

    [Fact]
    public void Ducking_a_bed_on_a_locked_track_is_refused()
    {
        OverlayOperations.AddMusic(_project, 0, _bed);
        var track = _project.Tracks.First(t => t.Kind == TrackKind.Audio);
        track.Locked = true;

        Assert.Equal($"{track.Name} is locked", OverlayOperations.SetDucking(_project, 5, 3).Announce());
        Assert.Equal(9, ((MusicItem)_project.Overlays[0]).DuckDb);
    }
}
