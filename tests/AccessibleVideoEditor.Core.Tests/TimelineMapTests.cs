using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Navigation;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Core.Tests;

public class TimelineMapTests
{
    private static Project ThreeSpans()
    {
        var project = Project.CreateDefault("test");
        project.Settings.SpanPadIn = 0;
        project.Settings.SpanPadOut = 0;
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;

        var source = new Source { Id = Ids.NewSource(), Path = "take1.mkv", Duration = 60 };
        project.Sources.Add(source);

        for (var i = 0; i < 3; i++)
        {
            project.Spine.Add(new SpanElement
            {
                Id = Ids.NewElement(),
                Source = source.Id,
                SourceIn = i * 10,
                SourceOut = i * 10 + 5,
                Text = $"sentence {i}",
            });
        }

        return project;
    }

    [Fact]
    public void Programme_time_is_the_concatenation_of_enabled_elements()
    {
        var map = TimelineMap.Build(ThreeSpans());

        Assert.Equal(15, map.Duration, 3);
        Assert.Equal([0, 5, 10], map.Elements.Select(e => e.ProgrammeStart).ToArray());
    }

    [Fact]
    public void Disabled_elements_contribute_no_programme_time()
    {
        var project = ThreeSpans();
        project.Spine[1].Enabled = false;

        var map = TimelineMap.Build(project);

        Assert.Equal(10, map.Duration, 3);
        Assert.Null(map.ResolveAnchor(new TimeAnchor(project.Spine[1].Id)));
    }

    [Fact]
    public void Source_time_round_trips_through_programme_time()
    {
        var project = ThreeSpans();
        var map = TimelineMap.Build(project);
        var source = project.Sources[0].Id;

        // 12 seconds into take1 sits inside the second span, which starts at 10.
        var programme = map.FromSource(source, 12);

        Assert.NotNull(programme);
        Assert.Equal(7, programme!.Value, 3);

        var back = map.ToSource(programme.Value);
        Assert.Equal(12, back!.Value.Time, 3);
    }

    [Fact]
    public void A_moment_that_was_cut_has_no_programme_time()
    {
        // This is what the transcript pane must announce rather than silently
        // snapping the cursor somewhere plausible.
        var map = TimelineMap.Build(ThreeSpans());

        Assert.Null(map.FromSource(map.Elements[0].Media!.Value.Source, 7.5));
    }

    [Fact]
    public void Transitions_shorten_the_programme()
    {
        var project = ThreeSpans();
        project.Settings.SceneTransitionDuration = 0.4;
        project.Spine[1].TransitionIn = new Transition { Type = TransitionType.Fade, Duration = 1 };

        var map = TimelineMap.Build(project);

        // The one second dissolve overlaps, so total drops by one second.
        Assert.Equal(14, map.Duration, 3);
    }

    [Fact]
    public void Split_keeps_the_original_id_on_the_first_half()
    {
        var project = ThreeSpans();
        var originalId = project.Spine[0].Id;

        var result = EditOperations.SplitAt(project, 2);

        Assert.True(result.Changed);
        Assert.Equal(4, project.Spine.Count);
        Assert.Equal(originalId, project.Spine[0].Id);
        Assert.Equal(15, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Ripple_delete_closes_the_gap()
    {
        var project = ThreeSpans();

        var result = EditOperations.RippleDelete(project, new TimeSelection(2, 7));

        Assert.True(result.Changed);
        Assert.Equal(10, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Lift_preserves_downstream_timing()
    {
        var project = ThreeSpans();

        var result = EditOperations.Lift(project, new TimeSelection(2, 7));

        Assert.True(result.Changed);
        Assert.Equal(15, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Overlays_ride_along_when_the_spine_ripples()
    {
        var project = ThreeSpans();
        var third = project.Spine[2];

        project.Overlays.Add(new TitleItem
        {
            Id = Ids.NewItem(),
            Track = project.Tracks.First(t => t.Kind == TrackKind.Graphics).Id,
            Text = "hello",
            Start = new TimeAnchor(third.Id),
            Length = 2,
        });

        var before = TimelineMap.Build(project).ResolveAnchor(project.Overlays[0].Start);
        Assert.Equal(10, before!.Value, 3);

        EditOperations.RippleDelete(project, new TimeSelection(0, 5));

        // The title still sits on the same sentence, five seconds earlier.
        var after = TimelineMap.Build(project).ResolveAnchor(project.Overlays[0].Start);
        Assert.Equal(5, after!.Value, 3);
    }

    [Fact]
    public void Speed_changes_how_long_an_element_occupies_not_what_it_plays()
    {
        var project = ThreeSpans();
        project.Spine[0].Speed = 2;

        var map = TimelineMap.Build(project);

        Assert.Equal(2.5, map.Elements[0].Duration, 3);
        Assert.Equal(12.5, map.Duration, 3);
        Assert.Equal(0, map.Elements[0].Media!.Value.In, 3);
        Assert.Equal(5, map.Elements[0].Media!.Value.Out, 3);
    }

    [Fact]
    public void A_speed_of_zero_plays_at_normal_speed_rather_than_forever()
    {
        var project = ThreeSpans();
        project.Spine[0].Speed = 0;

        Assert.Equal(15, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Span_padding_widens_the_media_on_both_sides_but_not_below_zero()
    {
        var project = ThreeSpans();
        project.Settings.SpanPadIn = 0.2;
        project.Settings.SpanPadOut = 0.3;

        var map = TimelineMap.Build(project);

        // The first span starts at zero, so only its tail can pad.
        Assert.Equal(0, map.Elements[0].Media!.Value.In, 3);
        Assert.Equal(5.3, map.Elements[0].Media!.Value.Out, 3);
        Assert.Equal(9.8, map.Elements[1].Media!.Value.In, 3);
        Assert.Equal(15.3, map.Elements[1].Media!.Value.Out, 3);
        Assert.Equal(5.3 + 5.5 + 5.5, map.Duration, 3);
    }

    [Fact]
    public void Span_padding_applies_to_a_span_playing_a_take()
    {
        var project = ThreeSpans();
        project.Settings.SpanPadIn = 0.2;
        project.Settings.SpanPadOut = 0.3;
        var source = project.Sources[0].Id;
        project.Spine[1].Takes.Add(new Take { Id = Ids.NewTake(), Source = source, SourceIn = 30, SourceOut = 34 });
        project.Spine[1].TakeIndex = 0;

        var media = TimelineMap.Build(project).Elements[1].Media!.Value;

        Assert.Equal(29.8, media.In, 3);
        Assert.Equal(34.3, media.Out, 3);
    }

    [Fact]
    public void Clips_are_never_padded()
    {
        var project = ThreeSpans();
        project.Settings.SpanPadIn = 0.2;
        project.Settings.SpanPadOut = 0.3;
        project.Spine[1] = new ClipElement { Id = Ids.NewElement(), Source = project.Sources[0].Id, SourceIn = 10, SourceOut = 15 };

        var media = TimelineMap.Build(project).Elements[1].Media!.Value;

        Assert.Equal(10, media.In, 3);
        Assert.Equal(15, media.Out, 3);
    }

    [Fact]
    public void A_transition_is_never_longer_than_half_of_either_side()
    {
        var project = ThreeSpans();
        project.Spine[1].TransitionIn = new Transition { Type = TransitionType.Fade, Duration = 4 };

        var map = TimelineMap.Build(project);

        Assert.Equal(2.5, map.Elements[1].TransitionIn, 3);
        Assert.Equal(2.5, map.Elements[1].ProgrammeStart, 3);
        Assert.Equal(12.5, map.Duration, 3);
    }

    [Fact]
    public void Back_to_back_spans_from_one_shot_get_the_jump_cut_dissolve()
    {
        var project = ThreeSpans();
        project.Settings.JumpCutDuration = 0.2;
        project.Settings.SceneTransitionDuration = 1;

        var map = TimelineMap.Build(project);

        Assert.Equal(0, map.Elements[0].TransitionIn, 3);
        Assert.Equal(0.2, map.Elements[1].TransitionIn, 3);
        Assert.Equal(14.6, map.Duration, 3);
    }

    [Fact]
    public void A_change_of_source_gets_the_scene_transition()
    {
        var project = ThreeSpans();
        project.Settings.JumpCutDuration = 0.2;
        project.Settings.SceneTransitionDuration = 1;
        var other = new Source { Id = Ids.NewSource(), Path = "take2.mkv", Duration = 60 };
        project.Sources.Add(other);
        ((SpanElement)project.Spine[1]).Source = other.Id;

        var map = TimelineMap.Build(project);

        Assert.Equal(1, map.Elements[1].TransitionIn, 3);
        Assert.Equal(1, map.Elements[2].TransitionIn, 3);
    }

    [Fact]
    public void An_explicit_cut_overrides_the_default_transition()
    {
        var project = ThreeSpans();
        project.Settings.JumpCutDuration = 0.2;
        project.Spine[1].TransitionIn = new Transition { Type = TransitionType.Cut, Duration = 1 };

        Assert.Equal(0, TimelineMap.Build(project).Elements[1].TransitionIn, 3);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4.999, 0)]
    [InlineData(5, 1)]
    [InlineData(10, 2)]
    [InlineData(14.999, 2)]
    [InlineData(15, 2)]
    [InlineData(99, 2)]
    public void Locate_puts_a_boundary_in_the_element_that_starts_there(double at, int expected)
    {
        var project = ThreeSpans();

        var placed = TimelineMap.Build(project).Locate(at);

        Assert.Same(project.Spine[expected], placed!.Element);
    }

    [Fact]
    public void Contains_includes_the_start_and_excludes_the_end()
    {
        var placed = TimelineMap.Build(ThreeSpans()).Elements[1];

        Assert.True(placed.Contains(5));
        Assert.True(placed.Contains(9.999));
        Assert.False(placed.Contains(10));
        Assert.False(placed.Contains(4.999));
    }
}
