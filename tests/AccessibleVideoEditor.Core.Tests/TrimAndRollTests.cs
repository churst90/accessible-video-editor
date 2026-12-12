using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// Trim, roll, split re-anchoring and track removal. Written from the first
/// mutation run, which found trim head and trim tail could be swapped, and the
/// overlay re-anchoring on split removed, without a single test failing.
/// </summary>
public class TrimAndRollTests
{
    private static Project TwoSpans()
    {
        var project = Project.CreateDefault("test");
        project.Settings.SpanPadIn = 0;
        project.Settings.SpanPadOut = 0;
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;

        var source = new Source { Id = Ids.NewSource(), Path = "take.mkv", Duration = 60 };
        project.Sources.Add(source);

        project.Spine.Add(new SpanElement
        {
            Id = Ids.NewElement(), Source = source.Id, SourceIn = 0, SourceOut = 10, Text = "first",
        });
        project.Spine.Add(new SpanElement
        {
            Id = Ids.NewElement(), Source = source.Id, SourceIn = 20, SourceOut = 30, Text = "second",
        });

        return project;
    }

    private static TitleItem TitleAt(Project project, int element, double offset) => new()
    {
        Id = Ids.NewItem(),
        Track = project.Tracks.First(t => t.Kind == TrackKind.Graphics).Id,
        Start = new TimeAnchor(project.Spine[element].Id, offset),
        Length = 1,
        Text = "title",
    };

    [Fact]
    public void Trim_head_moves_the_in_point_and_says_how_much_went()
    {
        var project = TwoSpans();

        var result = EditOperations.TrimHead(project, 3);

        var span = (SpanElement)project.Spine[0];
        Assert.True(result.Changed);
        Assert.Equal(3, span.SourceIn, 3);
        Assert.Equal(10, span.SourceOut, 3);
        Assert.StartsWith("trimmed head", result.Description);
        Assert.Contains("3", result.Description);
        Assert.Equal(17, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Trim_tail_moves_the_out_point_and_says_how_much_went()
    {
        var project = TwoSpans();

        var result = EditOperations.TrimTail(project, 3);

        var span = (SpanElement)project.Spine[0];
        Assert.True(result.Changed);
        Assert.Equal(0, span.SourceIn, 3);
        Assert.Equal(3, span.SourceOut, 3);
        Assert.StartsWith("trimmed tail", result.Description);
        Assert.Contains("7", result.Description);
        Assert.Equal(13, TimelineMap.Build(project).Duration, 3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void Trimming_at_an_edge_changes_nothing(double at)
    {
        var project = TwoSpans();

        Assert.False(EditOperations.TrimHead(project, at).Changed);
        Assert.False(EditOperations.TrimTail(project, at).Changed);
        Assert.Equal(20, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Trim_works_on_a_clip_as_well_as_a_span()
    {
        var project = TwoSpans();
        var source = project.Sources[0].Id;
        project.Spine[1] = new ClipElement { Id = Ids.NewElement(), Source = source, SourceIn = 20, SourceOut = 30 };

        Assert.True(EditOperations.TrimTail(project, 14).Changed);

        var clip = (ClipElement)project.Spine[1];
        Assert.Equal(20, clip.SourceIn, 3);
        Assert.Equal(24, clip.SourceOut, 3);
    }

    [Theory]
    [InlineData(2, "later")]
    [InlineData(-2, "earlier")]
    public void Roll_moves_the_boundary_without_changing_the_length(double delta, string direction)
    {
        var project = TwoSpans();

        var result = EditOperations.Roll(project, 10, delta);

        var first = (SpanElement)project.Spine[0];
        var second = (SpanElement)project.Spine[1];
        Assert.True(result.Changed);
        Assert.Equal(10 + delta, first.SourceOut, 3);
        Assert.Equal(20 + delta, second.SourceIn, 3);
        Assert.Equal(20, TimelineMap.Build(project).Duration, 3);
        Assert.EndsWith(direction, result.Description);
    }

    [Fact]
    public void Roll_at_the_start_of_the_programme_has_nothing_to_roll_into()
    {
        var project = TwoSpans();

        Assert.False(EditOperations.Roll(project, 0, 1).Changed);
        Assert.False(EditOperations.Roll(project, 5, 1).Changed);
    }

    [Fact]
    public void Split_moves_an_overlay_past_the_cut_onto_the_second_half()
    {
        var project = TwoSpans();
        var before = TitleAt(project, 0, 2);
        var after = TitleAt(project, 0, 7);
        project.Overlays.Add(before);
        project.Overlays.Add(after);

        var result = EditOperations.SplitAt(project, 4);

        Assert.True(result.Changed);
        Assert.Equal(project.Spine[0].Id, before.Start.Element);
        Assert.Equal(2, before.Start.Offset, 3);
        Assert.Equal(project.Spine[1].Id, after.Start.Element);
        Assert.Equal(3, after.Start.Offset, 3);
        Assert.Contains("an overlay moved to the second half", result.Warnings);

        // Where it plays has not moved, only what it is anchored to.
        Assert.Equal(7, TimelineMap.Build(project).ResolveAnchor(after.Start)!.Value, 3);
    }

    [Fact]
    public void Split_with_nothing_past_the_cut_warns_about_nothing()
    {
        var project = TwoSpans();
        project.Overlays.Add(TitleAt(project, 0, 1));

        var result = EditOperations.SplitAt(project, 4);

        Assert.True(result.Changed);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Removing_a_track_takes_its_items_and_counts_them()
    {
        var project = TwoSpans();
        var graphics = project.Tracks.First(t => t.Kind == TrackKind.Graphics);
        project.Overlays.Add(TitleAt(project, 0, 0));
        var tracks = project.Tracks.Count;

        var result = EditOperations.RemoveTrack(project, graphics.Id);

        Assert.True(result.Changed);
        Assert.Empty(project.Overlays);
        Assert.Equal(tracks - 1, project.Tracks.Count);
        Assert.EndsWith("and 1 item on it", result.Description);
    }

    [Fact]
    public void Removing_an_empty_track_does_not_mention_items()
    {
        var project = TwoSpans();
        var graphics = project.Tracks.First(t => t.Kind == TrackKind.Graphics);

        var result = EditOperations.RemoveTrack(project, graphics.Id);

        Assert.Equal($"deleted {graphics.Name}", result.Description);
    }

    [Fact]
    public void The_programme_track_cannot_be_removed()
    {
        var project = TwoSpans();
        var programme = project.Tracks.First(t => t.Kind == TrackKind.Programme);

        Assert.False(EditOperations.RemoveTrack(project, programme.Id).Changed);
        Assert.Contains(programme, project.Tracks);
    }
}
