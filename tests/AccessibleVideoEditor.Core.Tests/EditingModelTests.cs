using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Navigation;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Core.Tests;

public class EditingModelTests
{
    private static Project ThreeSpans()
    {
        var project = Project.CreateDefault("editing");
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
                Words = [new Word($"sentence", i * 10, i * 10 + 2), new Word($"{i}", i * 10 + 2.5, i * 10 + 4)],
            });
        }

        return project;
    }

    // ---- heal ------------------------------------------------------------

    [Fact]
    public void Split_then_heal_returns_the_timeline_to_where_it_started()
    {
        var project = ThreeSpans();
        var before = TimelineMap.Build(project).Duration;

        EditOperations.SplitAt(project, 2);
        Assert.Equal(4, project.Spine.Count);

        var healed = EditOperations.Heal(project, 2);

        Assert.True(healed.Changed);
        Assert.Equal(3, project.Spine.Count);
        Assert.Equal(before, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Healing_across_a_real_edit_is_refused_with_a_reason()
    {
        // Two spans that are not contiguous in the source are an edit, not a
        // split, and joining them would silently reinstate cut material.
        var project = ThreeSpans();
        var result = EditOperations.Heal(project, 6);

        Assert.False(result.Changed);
        Assert.Contains("not two halves of one shot", result.Description);
    }

    [Fact]
    public void Healing_moves_overlays_from_the_absorbed_half_onto_the_survivor()
    {
        var project = ThreeSpans();
        EditOperations.SplitAt(project, 2);

        var secondHalf = project.Spine[1];
        project.Overlays.Add(new TitleItem
        {
            Id = Ids.NewItem(),
            Track = project.Tracks.First(t => t.Kind == TrackKind.Graphics).Id,
            Text = "hello",
            Start = new TimeAnchor(secondHalf.Id, 0.5),
            Length = 1,
        });

        var at = TimelineMap.Build(project).ResolveAnchor(project.Overlays[0].Start);
        EditOperations.Heal(project, 2);

        Assert.Equal(at!.Value, TimelineMap.Build(project).ResolveAnchor(project.Overlays[0].Start)!.Value, 3);
    }

    // ---- trim and roll ---------------------------------------------------

    [Fact]
    public void Trimming_the_head_shortens_the_element_and_ripples()
    {
        var project = ThreeSpans();
        var result = EditOperations.TrimHead(project, 2);

        Assert.True(result.Changed);
        Assert.Equal(13, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void Rolling_a_boundary_leaves_total_length_unchanged()
    {
        var project = ThreeSpans();
        var before = TimelineMap.Build(project).Duration;

        var result = EditOperations.Roll(project, 5, 1);

        Assert.True(result.Changed);
        Assert.Equal(before, TimelineMap.Build(project).Duration, 3);
    }

    // ---- retiming --------------------------------------------------------

    [Fact]
    public void Doubling_the_speed_halves_the_time_it_occupies()
    {
        var project = ThreeSpans();
        EditOperations.SetSpeed(project, 1, 2.0);

        var map = TimelineMap.Build(project);

        Assert.Equal(2.5, map.Elements[0].Duration, 3);
        Assert.Equal(12.5, map.Duration, 3);
    }

    [Fact]
    public void A_retimed_element_still_maps_to_the_right_source_frame()
    {
        // Splitting or trimming a retimed clip has to scale, not just offset,
        // or the cut lands somewhere other than where it was heard.
        var project = ThreeSpans();
        EditOperations.SetSpeed(project, 1, 2.0);

        var source = TimelineMap.Build(project).ToSource(1.0);

        Assert.NotNull(source);
        Assert.Equal(2.0, source!.Value.Time, 3);
    }

    // ---- mute ------------------------------------------------------------

    [Fact]
    public void Muting_an_element_keeps_it_on_the_timeline()
    {
        var project = ThreeSpans();
        var before = TimelineMap.Build(project).Duration;

        EditOperations.ToggleMute(project, 1);

        Assert.True(project.Spine[0].Muted);
        Assert.Equal(before, TimelineMap.Build(project).Duration, 3);
    }

    [Fact]
    public void A_muted_element_says_so_when_the_cursor_lands_on_it()
    {
        var project = ThreeSpans();
        EditOperations.ToggleMute(project, 1);

        var content = TrackProbe.At(project, TimelineMap.Build(project), project.ProgrammeTrack.Id, 1);

        Assert.Contains("muted", content.Word);
    }

    // ---- transitions -----------------------------------------------------

    [Fact]
    public void A_transition_is_reported_where_it_actually_sits()
    {
        var project = ThreeSpans();
        EditOperations.SetTransition(project, 5, new Transition
        {
            Type = TransitionType.WipeLeft,
            Duration = 1,
        });

        var map = TimelineMap.Build(project);
        var inside = TrackProbe.At(project, map, project.ProgrammeTrack.Id, 4.5);
        var after = TrackProbe.At(project, map, project.ProgrammeTrack.Id, 8);

        Assert.Equal(ContentKind.Transition, inside.Kind);
        Assert.Contains("wipeleft", inside.Label);
        Assert.NotEqual(ContentKind.Transition, after.Kind);
    }

    [Fact]
    public void The_first_element_cannot_take_an_incoming_transition()
    {
        var project = ThreeSpans();
        var result = EditOperations.SetTransition(project, 0, new Transition());

        Assert.False(result.Changed);
        Assert.Contains("no incoming boundary", result.Description);
    }

    // ---- context-aware delete --------------------------------------------

    [Fact]
    public void A_time_selection_wins_over_whatever_is_under_the_cursor()
    {
        var project = ThreeSpans();
        var cursor = new DocumentCursor { FocusedTrack = project.ProgrammeTrack.Id };
        cursor.MoveTo(2);
        cursor.SelectRange(0, 7);

        var target = EditTarget.Resolve(project, TimelineMap.Build(project), cursor);

        Assert.Equal(EditTargetKind.Selection, target.Kind);
    }

    [Fact]
    public void With_no_selection_the_target_is_the_element_under_the_cursor()
    {
        var project = ThreeSpans();
        var cursor = new DocumentCursor { FocusedTrack = project.ProgrammeTrack.Id };
        cursor.MoveTo(7);

        var target = EditTarget.Resolve(project, TimelineMap.Build(project), cursor);

        Assert.Equal(EditTargetKind.Element, target.Kind);
        Assert.Equal(project.Spine[1].Id, target.Element);
    }

    [Fact]
    public void A_locked_track_yields_no_target_at_all()
    {
        var project = ThreeSpans();
        project.ProgrammeTrack.Locked = true;

        var cursor = new DocumentCursor { FocusedTrack = project.ProgrammeTrack.Id };
        cursor.MoveTo(2);

        var target = EditTarget.Resolve(project, TimelineMap.Build(project), cursor);

        Assert.False(target.IsActionable);
        Assert.Contains("locked", target.Describe);
    }

    [Fact]
    public void An_empty_spot_on_a_track_yields_nothing_rather_than_guessing()
    {
        var project = ThreeSpans();
        var graphics = project.Tracks.First(t => t.Kind == TrackKind.Graphics);

        var cursor = new DocumentCursor { FocusedTrack = graphics.Id };
        cursor.MoveTo(2);

        var target = EditTarget.Resolve(project, TimelineMap.Build(project), cursor);

        Assert.False(target.IsActionable);
        Assert.Equal("nothing under the cursor", target.Describe);
    }

    // ---- what each verb says -----------------------------------------------
    //
    // The description is the output: a screen reader speaks it and nothing
    // else confirms the edit. So these assert the whole sentence.

    private static Source AddSource(
        Project project, string path, double duration, SourceKind kind = SourceKind.Video)
    {
        var source = new Source { Id = Ids.NewSource(), Path = path, Duration = duration, Kind = kind };
        project.Sources.Add(source);
        return source;
    }

    private static ClipElement AddClip(Project project, Source source, double from, double to)
    {
        var clip = new ClipElement
        {
            Id = Ids.NewElement(), Source = source.Id, SourceIn = from, SourceOut = to,
        };
        project.Spine.Add(clip);
        return clip;
    }

    private static double ProgrammeLength(Project project) => TimelineMap.Build(project).Duration;

    private static TitleItem Title(Project project, TimeAnchor start, string text = "Hello") =>
        Add(project, new TitleItem
        {
            Id = Ids.NewItem(), Track = project.Tracks[1].Id, Text = text, Start = start, Length = 2,
        });

    private static T Add<T>(Project project, T item) where T : OverlayItem
    {
        project.Overlays.Add(item);
        return item;
    }

    [Fact]
    public void Splitting_says_where_it_split()
    {
        var project = ThreeSpans();

        var result = EditOperations.SplitAt(project, 2);

        Assert.True(result.Changed);
        Assert.Equal("split at 0:02.0", result.Announce());
    }

    [Fact]
    public void Splitting_a_span_divides_its_words_text_and_source_range()
    {
        var project = ThreeSpans();

        EditOperations.SplitAt(project, 2);

        var first = Assert.IsType<SpanElement>(project.Spine[0]);
        var second = Assert.IsType<SpanElement>(project.Spine[1]);
        Assert.Equal((0, 2), (first.SourceIn, first.SourceOut));
        Assert.Equal((2, 5), (second.SourceIn, second.SourceOut));
        Assert.Equal("sentence", first.Text);
        Assert.Equal("0", second.Text);
        Assert.Single(first.Words);
        Assert.Single(second.Words);
        Assert.Equal(TransitionType.Cut, second.TransitionIn!.Type);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Splitting_a_retimed_clip_cuts_where_the_cursor_really_is()
    {
        var project = Project.CreateDefault("retimed");
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;
        var source = AddSource(project, "a.mkv", 60);
        var clip = AddClip(project, source, 10, 20);
        clip.Speed = 2;
        clip.AudioTrack = 3;
        clip.GainDb = -4;
        clip.Fit = FitMode.Fill;

        var result = EditOperations.SplitAt(project, 2);

        Assert.Equal("split at 0:02.0", result.Description);
        var second = Assert.IsType<ClipElement>(project.Spine[1]);
        Assert.Equal(14, clip.SourceOut);
        Assert.Equal((14, 20), (second.SourceIn, second.SourceOut));
        Assert.Equal((2.0, 3, -4.0, FitMode.Fill), (second.Speed, second.AudioTrack, second.GainDb, second.Fit));
    }

    [Fact]
    public void Splitting_a_hole_or_a_pause_shares_the_length_between_the_halves()
    {
        var project = Project.CreateDefault("blank");
        project.Settings.SceneTransitionDuration = 0;
        project.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 6, Note = "photo" });
        project.Spine.Add(new PauseElement { Id = Ids.NewElement(), Length = 4 });

        EditOperations.SplitAt(project, 2);
        EditOperations.SplitAt(project, 8);

        Assert.Equal(4, project.Spine.Count);
        var holes = project.Spine.OfType<HoleElement>().ToList();
        Assert.Equal(new[] { 2.0, 4.0 }, holes.Select(h => h.Length));
        Assert.All(holes, h => Assert.Equal("photo", h.Note));
        Assert.Equal(new[] { 2.0, 2.0 }, project.Spine.OfType<PauseElement>().Select(p => p.Length));
    }

    [Fact]
    public void Splitting_with_nothing_there_or_on_a_boundary_is_refused_with_the_reason()
    {
        var empty = Project.CreateDefault("empty");
        Assert.Equal("nothing to split", EditOperations.SplitAt(empty, 1).Announce());

        var project = ThreeSpans();
        Assert.Equal("already a boundary", EditOperations.SplitAt(project, 5).Announce());
        Assert.Equal("already a boundary", EditOperations.SplitAt(project, 0).Announce());
        Assert.Equal("already a boundary", EditOperations.SplitAt(project, 5.00005).Announce());
        Assert.Equal("already a boundary", EditOperations.SplitAt(project, 4.99995).Announce());
        Assert.Equal(3, project.Spine.Count);

        Assert.True(EditOperations.SplitAt(project, 5.0002).Changed);
    }

    [Fact]
    public void Splitting_exactly_one_epsilon_in_is_still_a_boundary()
    {
        var project = ThreeSpans();

        Assert.False(EditOperations.SplitAt(project, 1e-4).Changed);
        Assert.False(EditOperations.SplitAt(project, 5 - 1e-4).Changed);
    }

    [Fact]
    public void Splitting_past_the_end_says_so()
    {
        var project = ThreeSpans();
        var end = TimelineMap.Build(project).Duration;

        var result = EditOperations.SplitAt(project, end + 5);

        Assert.Equal("past the end, nothing to split", result.Announce());
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void Splitting_a_card_is_refused_and_changes_nothing()
    {
        var project = Project.CreateDefault("card");
        project.Spine.Add(new CardElement { Id = Ids.NewElement(), Length = 4 });

        var result = EditOperations.SplitAt(project, 2);

        Assert.False(result.Changed);
        Assert.Equal("a card cannot be split", result.Description);
        Assert.Single(project.Spine);
    }

    [Fact]
    public void Splitting_moves_an_overlay_anchored_past_the_cut_and_says_so()
    {
        var project = ThreeSpans();
        var title = Title(project, new TimeAnchor(project.Spine[0].Id, 4));
        var early = Title(project, new TimeAnchor(project.Spine[0].Id, 1), "Early");

        var result = EditOperations.SplitAt(project, 2);

        Assert.Equal("split at 0:02.0. an overlay moved to the second half", result.Announce());
        Assert.Equal(new TimeAnchor(project.Spine[1].Id, 2), title.Start);
        Assert.Equal(new TimeAnchor(project.Spine[0].Id, 1), early.Start);
    }

    [Fact]
    public void Splitting_past_a_marker_says_a_marker_moved_not_an_overlay()
    {
        var project = ThreeSpans();
        var marker = new Marker { Id = Ids.NewMarker(), At = new TimeAnchor(project.Spine[0].Id, 4) };
        project.Markers.Add(marker);

        var result = EditOperations.SplitAt(project, 2);

        Assert.Equal("split at 0:02.0. a marker moved to the second half", result.Announce());
        Assert.Equal(new TimeAnchor(project.Spine[1].Id, 2), marker.At);
    }

    [Fact]
    public void Splitting_with_an_overlay_and_a_marker_past_the_cut_reports_each_once()
    {
        var project = ThreeSpans();
        Title(project, new TimeAnchor(project.Spine[0].Id, 4));
        Title(project, new TimeAnchor(project.Spine[0].Id, 3), "Other");
        project.Markers.Add(new Marker { Id = Ids.NewMarker(), At = new TimeAnchor(project.Spine[0].Id, 4) });

        var result = EditOperations.SplitAt(project, 2);

        Assert.Equal(
            new[] { "an overlay moved to the second half", "a marker moved to the second half" },
            result.Warnings);
    }

    [Fact]
    public void Ripple_delete_says_what_went_and_what_is_left()
    {
        var project = ThreeSpans();

        var result = EditOperations.RippleDelete(project, new TimeSelection(2, 7));

        Assert.True(result.Changed);
        Assert.Equal("deleted 5 seconds, 10 seconds remaining", result.Announce());
        Assert.Equal(10, ProgrammeLength(project), 3);
    }

    [Fact]
    public void Ripple_delete_treats_a_backwards_selection_like_a_forwards_one()
    {
        var project = ThreeSpans();

        var result = EditOperations.RippleDelete(project, new TimeSelection(7, 2));

        Assert.Equal("deleted 5 seconds, 10 seconds remaining", result.Announce());
    }

    [Fact]
    public void Ripple_delete_of_a_whole_element_leaves_no_stub()
    {
        var project = ThreeSpans();
        var middle = project.Spine[1].Id;

        var result = EditOperations.RippleDelete(project, new TimeSelection(5, 10));

        Assert.Equal("deleted 5 seconds, 10 seconds remaining", result.Announce());
        Assert.Equal(2, project.Spine.Count);
        Assert.Null(project.Element(middle));
    }

    [Fact]
    public void Ripple_delete_refuses_an_empty_selection_and_a_range_past_the_end()
    {
        var project = ThreeSpans();

        Assert.Equal("nothing selected", EditOperations.RippleDelete(project, new TimeSelection(3, 3)).Announce());
        Assert.Equal("nothing to delete", EditOperations.RippleDelete(project, new TimeSelection(20, 30)).Announce());
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void Ripple_delete_shifts_later_anchors_and_collapses_ones_inside_the_cut()
    {
        var project = ThreeSpans();
        var before = Title(project, new TimeAnchor(project.Spine[0].Id, 1), "Before");
        var inside = Title(project, new TimeAnchor(project.Spine[0].Id, 4), "Inside");
        var after = Title(project, new TimeAnchor(project.Spine[2].Id, 2), "After");
        var marker = new Marker { Id = Ids.NewMarker(), At = new TimeAnchor(project.Spine[2].Id, 3) };
        project.Markers.Add(marker);
        after.End = new TimeAnchor(project.Spine[2].Id, 4);
        after.Length = null;

        var result = EditOperations.RippleDelete(project, new TimeSelection(2, 7));

        Assert.Empty(result.Warnings);
        var map = TimelineMap.Build(project);
        Assert.Equal(1, map.ResolveAnchor(before.Start)!.Value, 3);
        Assert.Equal(2, map.ResolveAnchor(inside.Start)!.Value, 3);
        Assert.Equal(7, map.ResolveAnchor(after.Start)!.Value, 3);
        Assert.Equal(9, map.ResolveAnchor(after.End!.Value)!.Value, 3);
        Assert.Equal(8, map.ResolveAnchor(marker.At)!.Value, 3);
    }

    [Fact]
    public void Deleting_everything_reports_each_anchor_that_has_nowhere_to_go()
    {
        var project = ThreeSpans();
        Title(project, new TimeAnchor(project.Spine[1].Id, 1));
        project.Markers.Add(new Marker
        {
            Id = Ids.NewMarker(), At = new TimeAnchor(project.Spine[1].Id, 1), Label = "check",
        });

        var result = EditOperations.RippleDelete(project, new TimeSelection(0, 15));

        Assert.Equal(
            "deleted 15 seconds, 0 seconds remaining. "
            + "title \"Hello\", bottom centre - x 50%, y 83% lost its anchor. "
            + "user marker, check lost its anchor",
            result.Announce());
    }

    [Fact]
    public void Lift_leaves_a_pause_of_the_same_length_and_says_timing_is_preserved()
    {
        var project = ThreeSpans();

        var result = EditOperations.Lift(project, new TimeSelection(2, 7));

        Assert.Equal("lifted 5 seconds, timing preserved", result.Announce());
        Assert.Equal(15, ProgrammeLength(project), 3);
        var pause = Assert.IsType<PauseElement>(project.Spine[1]);
        Assert.Equal(5, pause.Length);
        Assert.Equal(TransitionType.Cut, pause.TransitionIn!.Type);
        Assert.Equal(4, project.Spine.Count);
    }

    [Fact]
    public void Lift_refuses_an_empty_selection_and_a_range_past_the_end()
    {
        var project = ThreeSpans();

        Assert.Equal("nothing selected", EditOperations.Lift(project, new TimeSelection(4, 4)).Announce());
        Assert.Equal("nothing to lift", EditOperations.Lift(project, new TimeSelection(40, 50)).Announce());
        Assert.Empty(project.Spine.OfType<PauseElement>());
    }

    [Fact]
    public void Cutting_under_the_cursor_says_how_much_went_and_keeps_the_line()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;

        var result = EditOperations.ToggleDisable(project, 2);

        Assert.Equal("cut 5 seconds", result.Announce());
        Assert.False(project.Element(id)!.Enabled);
        Assert.Equal(10, ProgrammeLength(project), 3);
    }

    [Fact]
    public void Cutting_with_nothing_under_the_cursor_is_refused()
    {
        var project = Project.CreateDefault("empty");

        Assert.Equal("nothing under the cursor", EditOperations.ToggleDisable(project, 1).Announce());
    }

    [Fact]
    public void A_hole_says_its_length_and_its_note()
    {
        var project = ThreeSpans();

        var result = EditOperations.InsertHole(project, 2, 3, "interview clip");

        Assert.Equal("hole, 3 seconds, interview clip", result.Announce());
        var hole = Assert.IsType<HoleElement>(project.Spine[1]);
        Assert.Equal((3.0, "interview clip"), (hole.Length, hole.Note));
        Assert.Equal(TransitionType.Cut, hole.TransitionIn!.Type);
        Assert.Equal(4 + 1, project.Spine.Count);
        Assert.Equal(18, ProgrammeLength(project), 3);
    }

    [Fact]
    public void A_hole_without_a_note_does_not_trail_off_into_a_comma()
    {
        var project = ThreeSpans();

        Assert.Equal("hole, 3 seconds", EditOperations.InsertHole(project, 5, 3, string.Empty).Announce());
    }

    [Fact]
    public void A_hole_goes_at_the_start_the_end_and_on_a_boundary()
    {
        var project = ThreeSpans();

        EditOperations.InsertHole(project, 0, 1, "start");
        EditOperations.InsertHole(project, ProgrammeLength(project), 1, "end");

        Assert.Equal("start", Assert.IsType<HoleElement>(project.Spine[0]).Note);
        Assert.Equal("end", Assert.IsType<HoleElement>(project.Spine[^1]).Note);
        Assert.Equal(5, project.Spine.Count);

        EditOperations.InsertHole(project, 6, 2, "middle");
        Assert.Equal("middle", Assert.IsType<HoleElement>(project.Spine[2]).Note);
        Assert.Equal(6, project.Spine.Count);
    }

    [Fact]
    public void Healing_says_how_much_was_rejoined()
    {
        var project = ThreeSpans();
        EditOperations.SplitAt(project, 2);

        var result = EditOperations.Heal(project, 2);

        Assert.Equal("healed, 3 seconds rejoined", result.Announce());
        var span = Assert.IsType<SpanElement>(project.Spine[0]);
        Assert.Equal((0, 5), (span.SourceIn, span.SourceOut));
        Assert.Equal("sentence 0", span.Text);
        Assert.Equal(2, span.Words.Count);
    }

    [Fact]
    public void Healing_two_halves_of_a_clip_joins_the_source_range()
    {
        var project = Project.CreateDefault("clip");
        project.Settings.SceneTransitionDuration = 0;
        var clip = AddClip(project, AddSource(project, "b.mkv", 30), 4, 14);
        EditOperations.SplitAt(project, 3);

        var result = EditOperations.Heal(project, 3);

        Assert.Equal("healed, 7 seconds rejoined", result.Announce());
        Assert.Equal((4, 14), (clip.SourceIn, clip.SourceOut));
        Assert.Single(project.Spine);
    }

    [Fact]
    public void Healing_refuses_at_the_start_with_nothing_there_and_across_kinds()
    {
        var empty = Project.CreateDefault("empty");
        Assert.Equal("nothing under the cursor", EditOperations.Heal(empty, 1).Announce());

        var project = ThreeSpans();
        Assert.Equal("no boundary before this", EditOperations.Heal(project, 1).Announce());
        Assert.Equal(
            "cannot heal - not two halves of one shot",
            EditOperations.Heal(project, 6).Announce());

        var mixed = Project.CreateDefault("mixed");
        var source = AddSource(mixed, "c.mkv", 30);
        mixed.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = source.Id, SourceIn = 0, SourceOut = 5 });
        AddClip(mixed, source, 5, 9);
        Assert.False(EditOperations.Heal(mixed, 6).Changed);
        Assert.Equal(2, mixed.Spine.Count);
    }

    [Fact]
    public void Trimming_says_which_end_and_how_much_was_removed()
    {
        var head = ThreeSpans();
        var tail = ThreeSpans();

        Assert.Equal("trimmed head, 2 seconds removed", EditOperations.TrimHead(head, 2).Announce());
        Assert.Equal("trimmed tail, 3 seconds removed", EditOperations.TrimTail(tail, 2).Announce());

        var headSpan = Assert.IsType<SpanElement>(head.Spine[0]);
        var tailSpan = Assert.IsType<SpanElement>(tail.Spine[0]);
        Assert.Equal((2, 5), (headSpan.SourceIn, headSpan.SourceOut));
        Assert.Equal((0, 2), (tailSpan.SourceIn, tailSpan.SourceOut));
    }

    [Fact]
    public void Trimming_a_clip_moves_the_clip_points()
    {
        var project = Project.CreateDefault("clip");
        project.Settings.SceneTransitionDuration = 0;
        var clip = AddClip(project, AddSource(project, "d.mkv", 60), 10, 20);

        EditOperations.TrimHead(project, 3);
        Assert.Equal((13, 20), (clip.SourceIn, clip.SourceOut));

        EditOperations.TrimTail(project, 4);
        Assert.Equal((13, 17), (clip.SourceIn, clip.SourceOut));
    }

    [Fact]
    public void Trimming_a_retimed_element_trims_the_source_by_the_scaled_amount()
    {
        var project = ThreeSpans();
        project.Spine[0].Speed = 2;

        var result = EditOperations.TrimHead(project, 1);

        Assert.Equal("trimmed head, 1 second removed", result.Announce());
        Assert.Equal(2, ((SpanElement)project.Spine[0]).SourceIn);
    }

    [Fact]
    public void Trimming_at_an_edge_or_on_something_without_media_is_refused()
    {
        var project = ThreeSpans();

        Assert.Equal("already at the edge", EditOperations.TrimHead(project, 0).Announce());
        Assert.Equal("already at the edge", EditOperations.TrimHead(project, 1e-4).Announce());
        Assert.Equal("already at the edge", EditOperations.TrimTail(project, 5 - 1e-4).Announce());
        Assert.Equal("already at the edge", EditOperations.TrimTail(project, 4.99995).Announce());
        Assert.True(EditOperations.TrimTail(project, 4.9998).Changed);

        var holes = Project.CreateDefault("holes");
        holes.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 4 });
        Assert.Equal(
            "nothing trimmable under the cursor", EditOperations.TrimHead(holes, 2).Announce());
        Assert.Equal(
            "nothing trimmable under the cursor",
            EditOperations.TrimTail(Project.CreateDefault("none"), 2).Announce());
    }

    [Fact]
    public void Rolling_says_which_way_the_boundary_moved()
    {
        var project = ThreeSpans();

        var later = EditOperations.Roll(project, 5, 0.5);
        Assert.Equal("rolled 0.5 seconds later", later.Announce());
        Assert.Equal(5.5, ((SpanElement)project.Spine[0]).SourceOut);
        Assert.Equal(10.5, ((SpanElement)project.Spine[1]).SourceIn);

        var earlier = EditOperations.Roll(project, 5.5, -2);
        Assert.Equal("rolled 2 seconds earlier", earlier.Announce());
        Assert.Equal(3.5, ((SpanElement)project.Spine[0]).SourceOut);
        Assert.Equal(8.5, ((SpanElement)project.Spine[1]).SourceIn);
    }

    [Fact]
    public void Rolling_works_across_clips_holes_and_pauses()
    {
        var project = Project.CreateDefault("roll");
        project.Settings.SceneTransitionDuration = 0;
        var source = AddSource(project, "e.mkv", 60);
        var clip = AddClip(project, source, 0, 10);
        var hole = new HoleElement { Id = Ids.NewElement(), Length = 4 };
        var pause = new PauseElement { Id = Ids.NewElement(), Length = 4 };
        project.Spine.Add(hole);
        project.Spine.Add(pause);
        var second = AddClip(project, source, 20, 30);

        Assert.True(EditOperations.Roll(project, 10, 1).Changed);
        Assert.Equal(11, clip.SourceOut);
        Assert.Equal(3, hole.Length);

        Assert.True(EditOperations.Roll(project, 14, 1).Changed);
        Assert.Equal(4, hole.Length);
        Assert.Equal(3, pause.Length);

        Assert.True(EditOperations.Roll(project, 18, -2).Changed);
        Assert.Equal(1, pause.Length);
        Assert.Equal(18, second.SourceIn);
    }

    [Fact]
    public void Rolling_off_a_boundary_or_at_the_first_one_is_refused()
    {
        var project = ThreeSpans();

        Assert.Equal("not on a boundary", EditOperations.Roll(project, 3, 1).Announce());
        Assert.Equal("nothing before this boundary", EditOperations.Roll(project, 0, 1).Announce());
        Assert.True(EditOperations.Roll(project, 5.04, 0.5).Changed);
        Assert.Equal("not on a boundary", EditOperations.Roll(project, 5.6, 0.5).Announce());
    }

    [Fact]
    public void Rolling_into_a_card_changes_nothing_at_all()
    {
        var project = ThreeSpans();
        project.Spine.Add(new CardElement { Id = Ids.NewElement(), Length = 3 });

        var result = EditOperations.Roll(project, 15, 1);

        Assert.Equal("these elements cannot be rolled", result.Announce());
        Assert.False(result.Changed);
        var last = (SpanElement)project.Spine[2];
        Assert.Equal(25, last.SourceOut);
    }

    [Fact]
    public void Retiming_says_the_speed_and_the_new_length()
    {
        var project = ThreeSpans();

        Assert.Equal("speed 2 times, now 2.5 seconds", EditOperations.SetSpeed(project, 1, 2).Announce());
        Assert.Equal(2, project.Spine[0].Speed);
        Assert.Equal("speed 0.5 times, now 10 seconds", EditOperations.SetSpeed(project, 1, 0.5).Announce());
        Assert.Equal("speed 1.25 times, now 4 seconds", EditOperations.SetSpeed(project, 1, 1.25).Announce());
    }

    [Fact]
    public void Retiming_refuses_a_nonsense_speed_and_things_without_media()
    {
        var project = ThreeSpans();

        Assert.Equal(
            "speed must be greater than zero", EditOperations.SetSpeed(project, 1, 0).Announce());
        Assert.Equal(
            "speed must be greater than zero", EditOperations.SetSpeed(project, 1, -1).Announce());
        Assert.Equal(1, project.Spine[0].Speed);

        var holes = Project.CreateDefault("holes");
        holes.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 4 });
        Assert.Equal(
            "nothing retimeable under the cursor", EditOperations.SetSpeed(holes, 1, 2).Announce());
    }

    private static (Project Project, ClipElement Still) StillProject()
    {
        var project = Project.CreateDefault("stills");
        project.Settings.SceneTransitionDuration = 0;
        var still = AddSource(project, "photo.png", 0, SourceKind.Image);
        var clip = AddClip(project, still, 0, 3);
        return (project, clip);
    }

    [Fact]
    public void A_still_cycles_through_each_drift_in_order_and_says_each()
    {
        var (project, clip) = StillProject();

        var said = Enumerable.Range(0, 6)
            .Select(_ => EditOperations.CycleKenBurns(project, 1).Announce())
            .ToList();

        Assert.Equal(
            new[]
            {
                "slow zoom in", "slow zoom out", "slow pan left", "slow pan right",
                "no movement", "slow zoom in",
            },
            said);
        Assert.Equal(KenBurns.ZoomIn, clip.KenBurns);
    }

    [Fact]
    public void Drift_is_refused_on_footage_cards_and_silence()
    {
        var project = ThreeSpans();
        project.Spine.Add(new CardElement { Id = Ids.NewElement(), Length = 3 });

        const string notAStill = "this is not a still, so it has nothing to drift";
        Assert.Equal(notAStill, EditOperations.CycleKenBurns(project, 1).Announce());
        Assert.Equal(notAStill, EditOperations.CycleKenBurns(project, 16).Announce());
        Assert.Equal(
            "nothing under the cursor",
            EditOperations.CycleKenBurns(Project.CreateDefault("none"), 1).Announce());
        Assert.Equal(KenBurns.None, project.Spine[0].KenBurns);
    }

    [Fact]
    public void Setting_how_long_something_stays_says_it_in_seconds()
    {
        var (project, clip) = StillProject();
        var card = new CardElement { Id = Ids.NewElement(), Length = 2 };
        var hole = new HoleElement { Id = Ids.NewElement(), Length = 2 };
        var pause = new PauseElement { Id = Ids.NewElement(), Length = 2 };
        project.Spine.AddRange([card, hole, pause]);

        Assert.Equal("7 seconds on screen", EditOperations.SetDuration(project, 1, 7).Announce());
        Assert.Equal((0, 7), (clip.SourceIn, clip.SourceOut));
        Assert.Equal("4 seconds on screen", EditOperations.SetDuration(project, 7.5, 4).Announce());
        Assert.Equal(4, card.Length);
        Assert.Equal("5 seconds on screen", EditOperations.SetDuration(project, 11.5, 5).Announce());
        Assert.Equal(5, hole.Length);
        Assert.Equal("6 seconds on screen", EditOperations.SetDuration(project, 16.5, 6).Announce());
        Assert.Equal(6, pause.Length);
    }

    [Fact]
    public void Setting_a_length_refuses_media_backed_segments_and_silly_values()
    {
        var project = ThreeSpans();
        AddClip(project, project.Sources[0], 0, 5);

        const string fromMedia = "this segment's length comes from its media; trim it instead";
        Assert.Equal(fromMedia, EditOperations.SetDuration(project, 1, 4).Announce());
        Assert.Equal(fromMedia, EditOperations.SetDuration(project, 16, 4).Announce());
        Assert.Equal(
            "a duration has to be more than nothing", EditOperations.SetDuration(project, 1, 0).Announce());
        Assert.Equal(
            "a duration has to be more than nothing", EditOperations.SetDuration(project, 1, -2).Announce());
        Assert.Equal(
            "nothing under the cursor",
            EditOperations.SetDuration(Project.CreateDefault("none"), 1, 3).Announce());
    }

    [Fact]
    public void Nudging_a_length_never_goes_below_a_tenth_of_a_second()
    {
        var (project, clip) = StillProject();

        Assert.Equal("5 seconds on screen", EditOperations.AdjustDuration(project, 1, 2).Announce());
        Assert.Equal("4.5 seconds on screen", EditOperations.AdjustDuration(project, 1, -0.5).Announce());
        Assert.Equal("0.1 seconds on screen", EditOperations.AdjustDuration(project, 0.05, -40).Announce());
        Assert.Equal(0.1, clip.SourceOut);
        Assert.Equal(
            "nothing under the cursor",
            EditOperations.AdjustDuration(Project.CreateDefault("none"), 1, 1).Announce());
    }

    [Fact]
    public void Muting_says_which_way_it_went_and_refuses_an_empty_spot()
    {
        var project = ThreeSpans();

        Assert.Equal("item muted", EditOperations.ToggleMute(project, 1).Announce());
        Assert.True(project.Spine[0].Muted);
        Assert.Equal("item unmuted", EditOperations.ToggleMute(project, 1).Announce());
        Assert.False(project.Spine[0].Muted);
        Assert.Equal(
            "nothing under the cursor",
            EditOperations.ToggleMute(Project.CreateDefault("none"), 1).Announce());
    }

    [Fact]
    public void Deleting_a_track_says_how_much_went_with_it()
    {
        var project = ThreeSpans();
        var broll = project.Tracks[1];
        var music = project.Tracks[3];
        Title(project, new TimeAnchor(project.Spine[0].Id));

        Assert.Equal("deleted Music", EditOperations.RemoveTrack(project, music.Id).Announce());
        Assert.DoesNotContain(music, project.Tracks);

        Assert.Equal("deleted B-roll and 1 item on it", EditOperations.RemoveTrack(project, broll.Id).Announce());
        Assert.Empty(project.Overlays);
    }

    [Fact]
    public void Deleting_a_track_with_several_items_pluralises()
    {
        var project = ThreeSpans();
        Title(project, new TimeAnchor(project.Spine[0].Id));
        Title(project, new TimeAnchor(project.Spine[1].Id));

        Assert.Equal(
            "deleted B-roll and 2 items on it",
            EditOperations.RemoveTrack(project, project.Tracks[1].Id).Announce());
    }

    [Fact]
    public void Deleting_a_track_refuses_the_programme_and_the_unknown()
    {
        var project = ThreeSpans();

        Assert.Equal(
            "the programme track cannot be deleted",
            EditOperations.RemoveTrack(project, project.ProgrammeTrack.Id).Announce());
        Assert.Equal("no such track", EditOperations.RemoveTrack(project, Ids.NewTrack()).Announce());
        Assert.Equal(4, project.Tracks.Count);
    }

    [Fact]
    public void Setting_a_transition_says_what_it_is_and_what_it_enters()
    {
        var project = ThreeSpans();

        var result = EditOperations.SetTransition(
            project, 5, new Transition { Type = TransitionType.WipeLeft, Duration = 0.5 });

        Assert.Equal("wipeleft, 0.5 seconds entering sentence 1", result.Announce());
        Assert.Equal(TransitionType.WipeLeft, project.Spine[1].TransitionIn!.Type);
    }

    [Fact]
    public void Setting_a_transition_just_before_a_boundary_means_that_boundary()
    {
        var project = ThreeSpans();

        var result = EditOperations.SetTransition(project, 4.96, Transition.Cut);

        Assert.Equal("cut entering sentence 1", result.Announce());
        Assert.NotNull(project.Spine[1].TransitionIn);
        Assert.Null(project.Spine[0].TransitionIn);
        Assert.False(EditOperations.SetTransition(project, 4.9, Transition.Cut).Changed);
    }

    [Fact]
    public void Clearing_a_transition_says_it_is_back_to_the_default()
    {
        var project = ThreeSpans();
        EditOperations.SetTransition(project, 5, new Transition());

        var result = EditOperations.SetTransition(project, 5, null);

        Assert.Equal("transition cleared, back to the project default", result.Announce());
        Assert.Null(project.Spine[1].TransitionIn);
        Assert.Equal(
            "the first element has no incoming boundary",
            EditOperations.SetTransition(Project.CreateDefault("none"), 5, null).Announce());
    }

    [Fact]
    public void Deleting_a_segment_by_id_says_what_is_left()
    {
        var project = ThreeSpans();
        var id = project.Spine[1].Id;

        var result = EditOperations.DeleteSegment(project, id);

        Assert.Equal("deleted 5 seconds, 10 seconds remaining", result.Announce());
        Assert.Null(project.Element(id));
        Assert.Equal("no such segment", EditOperations.DeleteSegment(project, id).Announce());
    }

    [Fact]
    public void Deleting_a_cut_segment_by_id_says_so_and_reports_what_lost_its_anchor()
    {
        var project = ThreeSpans();
        var id = project.Spine[1].Id;
        project.Spine[1].Enabled = false;
        Title(project, new TimeAnchor(id, 1));

        var result = EditOperations.DeleteSegment(project, id);

        Assert.Equal(
            "deleted a cut segment. title \"Hello\", bottom centre - x 50%, y 83% lost its anchor",
            result.Announce());
        Assert.Equal(2, project.Spine.Count);
        Assert.Equal(10, ProgrammeLength(project), 3);
    }

    [Fact]
    public void Cutting_and_restoring_by_id_say_the_length_that_comes_and_goes()
    {
        var project = ThreeSpans();
        var id = project.Spine[1].Id;

        Assert.Equal("cut, 5 seconds", EditOperations.ToggleDisableSegment(project, id).Announce());
        Assert.False(project.Spine[1].Enabled);
        Assert.Equal("restored, 5 seconds", EditOperations.ToggleDisableSegment(project, id).Announce());
        Assert.True(project.Spine[1].Enabled);
        Assert.Equal(
            "no such segment", EditOperations.ToggleDisableSegment(project, Ids.NewElement()).Announce());
    }

    [Fact]
    public void Cutting_a_retimed_segment_says_the_time_it_actually_occupied()
    {
        var project = ThreeSpans();
        var id = project.Spine[1].Id;
        project.Spine[1].Speed = 2;

        var cut = EditOperations.ToggleDisableSegment(project, id);
        var restored = EditOperations.ToggleDisableSegment(project, id);

        Assert.Equal("cut, 2.5 seconds", cut.Announce());
        Assert.Equal("restored, 2.5 seconds", restored.Announce());
    }

    [Fact]
    public void Moving_a_segment_says_where_it_ended_up()
    {
        var project = ThreeSpans();
        var first = project.Spine[0].Id;
        var last = project.Spine[2].Id;

        Assert.Equal("moved later, now 2 of 3", EditOperations.MoveSegment(project, first, 1).Announce());
        Assert.Equal(first, project.Spine[1].Id);
        Assert.Equal("moved earlier, now 2 of 3", EditOperations.MoveSegment(project, last, -1).Announce());
        Assert.Equal(last, project.Spine[1].Id);
        Assert.Equal("moved earlier, now 1 of 3", EditOperations.MoveSegment(project, last, -1).Announce());
        Assert.Equal("moved later, now 3 of 3", EditOperations.MoveSegment(project, last, 2).Announce());
    }

    [Fact]
    public void Moving_a_segment_past_either_end_is_refused()
    {
        var project = ThreeSpans();
        var order = project.Spine.Select(e => e.Id).ToList();

        Assert.Equal("already first", EditOperations.MoveSegment(project, order[0], -1).Announce());
        Assert.Equal("already last", EditOperations.MoveSegment(project, order[2], 1).Announce());
        Assert.Equal("already last", EditOperations.MoveSegment(project, order[1], 2).Announce());
        Assert.Equal("already first", EditOperations.MoveSegment(project, order[1], -2).Announce());
        Assert.Equal("no such segment", EditOperations.MoveSegment(project, Ids.NewElement(), 1).Announce());
        Assert.Equal(order, project.Spine.Select(e => e.Id));
    }

    [Fact]
    public void Changing_a_caption_says_so_and_trims_it()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;

        var result = EditOperations.SetCaption(project, id, "  a new line  ");

        Assert.Equal("caption updated", result.Announce());
        Assert.Equal("a new line", project.Spine[0].Caption);
        Assert.Equal("caption unchanged", EditOperations.SetCaption(project, id, "a new line").Announce());
        Assert.Equal("no such segment", EditOperations.SetCaption(project, Ids.NewElement(), "x").Announce());
    }

    [Fact]
    public void Typing_the_transcript_back_in_clears_the_override_and_counts_as_a_change()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;
        project.Spine[0].Caption = "custom";

        var result = EditOperations.SetCaption(project, id, " sentence 0 ");

        Assert.True(result.Changed);
        Assert.Equal("caption updated", result.Announce());
        Assert.Null(project.Spine[0].Caption);
    }

    [Fact]
    public void Typing_the_transcript_when_there_was_no_override_changes_nothing()
    {
        var project = ThreeSpans();

        var result = EditOperations.SetCaption(project, project.Spine[0].Id, "sentence 0");

        Assert.False(result.Changed);
        Assert.Equal("caption unchanged", result.Announce());
    }

    [Fact]
    public void Clearing_a_caption_that_was_never_set_is_not_reported_as_an_update()
    {
        var project = ThreeSpans();
        var hole = new HoleElement { Id = Ids.NewElement(), Length = 2 };
        project.Spine.Add(hole);

        Assert.Equal("caption unchanged", EditOperations.SetCaption(project, hole.Id, "  ").Announce());
        Assert.Equal("caption unchanged", EditOperations.SetCaption(project, project.Spine[0].Id, "").Announce());
    }

    [Fact]
    public void Clearing_a_caption_that_was_set_removes_it_and_says_so()
    {
        var project = ThreeSpans();
        project.Spine[0].Caption = "custom";

        var result = EditOperations.SetCaption(project, project.Spine[0].Id, "");

        Assert.Equal("caption updated", result.Announce());
        Assert.Null(project.Spine[0].Caption);
    }

    [Fact]
    public void Toggling_the_caption_says_which_way_it_went()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;

        Assert.Equal("no caption", EditOperations.ToggleCaption(project, id).Announce());
        Assert.Equal("captioned", EditOperations.ToggleCaption(project, id).Announce());
        Assert.Equal("no such segment", EditOperations.ToggleCaption(project, Ids.NewElement()).Announce());
    }

    private static Take NewTake(Project project, double from, double to, string? label = null) => new()
    {
        Id = Ids.NewTake(), Source = project.Sources[0].Id, SourceIn = from, SourceOut = to, Label = label,
    };

    [Fact]
    public void Adding_a_take_keeps_the_original_as_take_one_and_says_which_is_live()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;

        var result = EditOperations.AddTake(project, id, NewTake(project, 30, 34, "retake"));

        Assert.Equal("take 2 of 2, 4 seconds, retake", result.Announce());
        var element = project.Spine[0];
        Assert.Equal(2, element.Takes.Count);
        Assert.Equal("original", element.Takes[0].Label);
        Assert.Equal((0, 5), (element.Takes[0].SourceIn, element.Takes[0].SourceOut));
        Assert.Equal(1, element.TakeIndex);

        var third = EditOperations.AddTake(project, id, NewTake(project, 40, 43));
        Assert.Equal("take 3 of 3, 3 seconds", third.Announce());
        Assert.Equal(3, element.Takes.Count);
        Assert.Equal("no such segment", EditOperations.AddTake(project, Ids.NewElement(), NewTake(project, 0, 1)).Announce());
    }

    [Fact]
    public void Adding_a_take_to_a_clip_captures_the_clip_as_the_original()
    {
        var project = Project.CreateDefault("clip");
        var clip = AddClip(project, AddSource(project, "f.mkv", 30), 3, 8);

        EditOperations.AddTake(project, clip.Id, NewTake(project, 10, 12));

        Assert.Equal((3, 8), (clip.Takes[0].SourceIn, clip.Takes[0].SourceOut));
        Assert.Equal("original", clip.Takes[0].Label);
    }

    [Fact]
    public void Adding_a_take_to_something_with_no_media_starts_at_take_one()
    {
        var project = Project.CreateDefault("hole");
        var hole = new HoleElement { Id = Ids.NewElement(), Length = 3 };
        project.Spine.Add(hole);
        AddSource(project, "g.mkv", 30);

        var result = EditOperations.AddTake(project, hole.Id, NewTake(project, 0, 3));

        Assert.Equal("take 1 of 1, 3 seconds", result.Announce());
        Assert.Single(hole.Takes);
    }

    [Fact]
    public void Cycling_takes_wraps_both_ways_and_says_which_take_it_landed_on()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;
        EditOperations.AddTake(project, id, NewTake(project, 30, 34, "second"));
        EditOperations.AddTake(project, id, NewTake(project, 40, 43));

        Assert.Equal("take 1 of 3, 5 seconds, original", EditOperations.CycleTake(project, id, 1).Announce());
        Assert.Equal("take 3 of 3, 3 seconds", EditOperations.CycleTake(project, id, -1).Announce());
        Assert.Equal("take 2 of 3, 4 seconds, second", EditOperations.CycleTake(project, id, -1).Announce());
        Assert.Equal(1, project.Spine[0].TakeIndex);
    }

    [Fact]
    public void Cycling_takes_refuses_when_there_is_nothing_to_cycle_to()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;

        Assert.Equal("this segment has no takes", EditOperations.CycleTake(project, id, 1).Announce());
        project.Spine[0].Takes.Add(NewTake(project, 0, 1));
        Assert.Equal("only one take", EditOperations.CycleTake(project, id, 1).Announce());
        Assert.Equal("no such segment", EditOperations.CycleTake(project, Ids.NewElement(), 1).Announce());
    }

    [Fact]
    public void Deleting_a_take_says_which_one_you_are_on_now()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;
        EditOperations.AddTake(project, id, NewTake(project, 30, 34));

        var result = EditOperations.DeleteTake(project, id);

        Assert.Equal("take deleted. Now take 1 of 1, 5 seconds, original", result.Announce());
        Assert.Equal(0, project.Spine[0].TakeIndex);
        Assert.Equal("cannot delete the only take", EditOperations.DeleteTake(project, id).Announce());
        Assert.Equal("no such segment", EditOperations.DeleteTake(project, Ids.NewElement()).Announce());
    }

    [Fact]
    public void Deleting_a_take_with_none_recorded_is_refused()
    {
        var project = ThreeSpans();

        Assert.Equal(
            "this segment has no takes", EditOperations.DeleteTake(project, project.Spine[0].Id).Announce());
    }

    [Fact]
    public void Deleting_a_middle_take_leaves_the_next_one_active()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;
        EditOperations.AddTake(project, id, NewTake(project, 30, 34, "b"));
        EditOperations.AddTake(project, id, NewTake(project, 40, 43, "c"));
        project.Spine[0].TakeIndex = 1;

        var result = EditOperations.DeleteTake(project, id);

        Assert.Equal("take deleted. Now take 2 of 2, 3 seconds, c", result.Announce());
    }

    [Fact]
    public void Splitting_an_overlay_item_says_where_and_hands_the_rest_to_a_second_item()
    {
        var project = ThreeSpans();
        var track = project.Tracks[1].Id;
        var source = project.Sources[0].Id;
        var broll = Add(project, new BrollItem
        {
            Id = Ids.NewItem(), Track = track, Source = source, SourceIn = 10,
            Start = new TimeAnchor(project.Spine[0].Id, 1), Length = 6,
        });

        var result = EditOperations.SplitItemAt(project, track, 4);

        Assert.Equal("split at 0:04.0", result.Announce());
        Assert.Equal(2, project.Overlays.Count);
        var second = Assert.IsType<BrollItem>(project.Overlays[1]);
        Assert.Equal(3, broll.Length);
        Assert.Null(broll.End);
        Assert.Equal(3, second.Length);
        Assert.Equal(13, second.SourceIn);
        Assert.Equal(new TimeAnchor(project.Spine[0].Id, 4), second.Start);
        Assert.NotEqual(broll.Id, second.Id);
    }

    [Fact]
    public void Splitting_an_item_that_ends_at_an_anchor_keeps_that_end_on_the_second_half()
    {
        var project = ThreeSpans();
        var track = project.Tracks[1].Id;
        var end = new TimeAnchor(project.Spine[1].Id, 2);
        var title = Add(project, new TitleItem
        {
            Id = Ids.NewItem(), Track = track, Text = "T",
            Start = new TimeAnchor(project.Spine[0].Id, 1), End = end,
        });

        var result = EditOperations.SplitItemAt(project, track, 3);

        Assert.True(result.Changed);
        var second = project.Overlays[1];
        Assert.Equal(end, second.End);
        Assert.Null(second.Length);
        Assert.Null(title.End);
        Assert.Equal(2, title.Length);
    }

    [Fact]
    public void Splitting_an_item_copies_titles_graphics_audio_and_cards()
    {
        var project = ThreeSpans();
        var source = project.Sources[0].Id;
        var anchor = new TimeAnchor(project.Spine[0].Id);
        var gfx = project.Tracks[2].Id;
        var music = project.Tracks[3].Id;

        Add(project, new GraphicItem { Id = Ids.NewItem(), Track = gfx, Source = source, Start = anchor, Length = 4, Scale = 0.5, Opacity = 0.7 });
        Add(project, new AudioItem { Id = Ids.NewItem(), Track = music, Source = source, Start = anchor, Length = 4, GainDb = -3, SourceIn = 1 });

        Assert.True(EditOperations.SplitItemAt(project, gfx, 2).Changed);
        Assert.True(EditOperations.SplitItemAt(project, music, 2).Changed);

        var graphics = project.Overlays.OfType<GraphicItem>().ToList();
        Assert.Equal(2, graphics.Count);
        Assert.Equal((0.5, 0.7), (graphics[1].Scale, graphics[1].Opacity));
        Assert.Equal(2, project.Overlays.OfType<AudioItem>().Count());
        Assert.Equal(-3, project.Overlays.OfType<AudioItem>().Last().GainDb);

        var title = Title(project, anchor);
        Assert.True(EditOperations.SplitItemAt(project, title.Track, 1).Changed);
        Assert.Equal(2, project.Overlays.OfType<TitleItem>().Count());

        var extra = new Track { Id = Ids.NewTrack(), Name = "Extra", Kind = TrackKind.Overlay };
        project.Tracks.Add(extra);
        Add(project, new CardItem { Id = Ids.NewItem(), Track = extra.Id, Start = anchor, Length = 4 });
        Assert.True(EditOperations.SplitItemAt(project, extra.Id, 1).Changed);
        Assert.Equal(2, project.Overlays.OfType<CardItem>().Count());
    }

    [Fact]
    public void Splitting_an_item_refuses_edges_other_tracks_and_kinds_it_cannot_copy()
    {
        var project = ThreeSpans();
        var track = project.Tracks[1].Id;
        Add(project, new BrollItem
        {
            Id = Ids.NewItem(), Track = track, Source = project.Sources[0].Id,
            Start = new TimeAnchor(project.Spine[0].Id, 1), Length = 4,
        });

        Assert.Equal("nothing to split on this track", EditOperations.SplitItemAt(project, track, 1).Announce());
        Assert.Equal("nothing to split on this track", EditOperations.SplitItemAt(project, track, 5).Announce());
        Assert.Equal("nothing to split on this track", EditOperations.SplitItemAt(project, project.Tracks[2].Id, 2).Announce());

        var music = Add(project, new MusicItem
        {
            Id = Ids.NewItem(), Track = project.Tracks[3].Id, Source = project.Sources[0].Id,
            Start = new TimeAnchor(project.Spine[0].Id), Length = 4,
        });
        Assert.Equal(
            "this segment cannot be split",
            EditOperations.SplitItemAt(project, music.Track, 2).Announce());
    }

    [Fact]
    public void Splitting_an_item_skips_disabled_ones_and_ones_anchored_to_a_cut_line()
    {
        var project = ThreeSpans();
        var track = project.Tracks[1].Id;
        var source = project.Sources[0].Id;
        Add(project, new BrollItem
        {
            Id = Ids.NewItem(), Track = track, Source = source, Enabled = false,
            Start = new TimeAnchor(project.Spine[0].Id), Length = 4,
        });
        project.Spine[2].Enabled = false;
        Add(project, new BrollItem
        {
            Id = Ids.NewItem(), Track = track, Source = source,
            Start = new TimeAnchor(project.Spine[2].Id), Length = 4,
        });
        Add(project, new BrollItem
        {
            Id = Ids.NewItem(), Track = track, Source = source,
            Start = new TimeAnchor(project.Spine[0].Id), End = new TimeAnchor(project.Spine[2].Id, 1),
        });

        Assert.Equal("nothing to split on this track", EditOperations.SplitItemAt(project, track, 2).Announce());
        Assert.Equal(3, project.Overlays.Count);
    }

    [Fact]
    public void Inserting_a_source_says_what_and_how_long()
    {
        var project = ThreeSpans();
        var source = AddSource(project, "/media/take two.mkv", 90);

        var result = EditOperations.InsertSource(project, source.Id, 7);

        Assert.Equal("inserted take two.mkv, 1 minute 30 seconds", result.Announce());
        Assert.Equal(105, ProgrammeLength(project), 3);
        Assert.Equal(5, project.Spine.Count);
        var clip = Assert.IsType<ClipElement>(project.Spine[2]);
        Assert.Equal((0, 90), (clip.SourceIn, clip.SourceOut));
        Assert.Equal(TransitionType.Cut, clip.TransitionIn!.Type);
        Assert.Equal(KenBurns.None, clip.KenBurns);
    }

    [Fact]
    public void Inserting_a_given_length_uses_that_length()
    {
        var project = ThreeSpans();
        var source = AddSource(project, "long.mkv", 90);

        var result = EditOperations.InsertSource(project, source.Id, 5, 4);

        Assert.Equal("inserted long.mkv, 4 seconds", result.Announce());
        Assert.Equal(19, ProgrammeLength(project), 3);
        Assert.Equal(3 + 1, project.Spine.Count);
    }

    [Fact]
    public void Inserting_a_still_uses_the_project_still_length_and_says_it_is_a_still()
    {
        var project = ThreeSpans();
        project.Settings.StillDuration = 6;
        var photo = AddSource(project, "photo.png", 0, SourceKind.Image);

        var result = EditOperations.InsertSource(project, photo.Id, 0);

        Assert.Equal("inserted photo.png, 6 seconds as a still", result.Announce());
        Assert.Equal(KenBurns.None, ((ClipElement)project.Spine[0]).KenBurns);

        project.Settings.KenBurnsByDefault = true;
        EditOperations.InsertSource(project, photo.Id, 0, 2);
        Assert.Equal(KenBurns.ZoomIn, ((ClipElement)project.Spine[0]).KenBurns);
        Assert.Equal(2, ((ClipElement)project.Spine[0]).SourceOut);
    }

    [Fact]
    public void Inserting_at_the_start_the_end_and_a_boundary_never_splits_anything()
    {
        var project = ThreeSpans();
        var source = AddSource(project, "h.mkv", 2);

        EditOperations.InsertSource(project, source.Id, 0);
        Assert.IsType<ClipElement>(project.Spine[0]);
        EditOperations.InsertSource(project, source.Id, ProgrammeLength(project));
        Assert.IsType<ClipElement>(project.Spine[^1]);
        EditOperations.InsertSource(project, source.Id, 7);
        Assert.IsType<ClipElement>(project.Spine[2]);

        Assert.Equal(6, project.Spine.Count);
    }

    [Fact]
    public void Inserting_refuses_an_unknown_source_and_one_with_no_length()
    {
        var project = ThreeSpans();
        var empty = AddSource(project, "/x/silent.mkv", 0);

        Assert.Equal("no such source", EditOperations.InsertSource(project, Ids.NewSource(), 1).Announce());
        Assert.Equal("silent.mkv has no duration", EditOperations.InsertSource(project, empty.Id, 1).Announce());
        Assert.Equal("silent.mkv has no duration", EditOperations.InsertSource(project, empty.Id, 1, -2).Announce());
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void Overwriting_replaces_the_range_and_nothing_after_it_moves()
    {
        var project = ThreeSpans();
        var source = AddSource(project, "over.mkv", 4);

        var result = EditOperations.OverwriteSource(project, source.Id, 6);

        Assert.Equal("overwrote 4 seconds with over.mkv", result.Announce());
        Assert.Equal(15, ProgrammeLength(project), 3);
        var map = TimelineMap.Build(project);
        var clip = map.Elements.Single(p => p.Element is ClipElement);
        Assert.Equal(6, clip.ProgrammeStart, 3);
        Assert.Equal(10, clip.ProgrammeEnd, 3);
    }

    [Fact]
    public void Overwriting_past_the_end_extends_the_programme_by_only_the_overhang()
    {
        var project = ThreeSpans();
        var source = AddSource(project, "tail.mkv", 6);

        var result = EditOperations.OverwriteSource(project, source.Id, 12);

        Assert.Equal("overwrote 6 seconds with tail.mkv", result.Announce());
        Assert.Equal(18, ProgrammeLength(project), 3);
    }

    [Fact]
    public void Overwriting_with_a_given_length_uses_that_length()
    {
        var project = ThreeSpans();
        var source = AddSource(project, "any.mkv", 60);

        var result = EditOperations.OverwriteSource(project, source.Id, 0, 5);

        Assert.Equal("overwrote 5 seconds with any.mkv", result.Announce());
        Assert.Equal(15, ProgrammeLength(project), 3);
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void Overwriting_with_a_still_uses_the_project_still_length_as_inserting_does()
    {
        var project = ThreeSpans();
        project.Settings.StillDuration = 3;
        var photo = AddSource(project, "photo.png", 0, SourceKind.Image);

        var result = EditOperations.OverwriteSource(project, photo.Id, 5);

        Assert.Equal("overwrote 3 seconds with photo.png", result.Announce());
        Assert.Equal(15, ProgrammeLength(project), 3);
    }

    [Fact]
    public void Overwriting_refuses_an_unknown_source_and_one_with_no_length()
    {
        var project = ThreeSpans();
        var empty = AddSource(project, "none.mkv", 0);

        Assert.Equal("no such source", EditOperations.OverwriteSource(project, Ids.NewSource(), 1).Announce());
        Assert.Equal("none.mkv has no duration", EditOperations.OverwriteSource(project, empty.Id, 1).Announce());
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void Detaching_audio_says_where_it_went_and_that_the_picture_stays()
    {
        var project = ThreeSpans();
        var id = project.Spine[1].Id;
        var music = project.Tracks[3];

        var result = EditOperations.DetachAudio(project, id, music.Id);

        Assert.Equal(
            "audio detached onto Music, 5 seconds. The picture keeps its place", result.Announce());
        Assert.True(project.Spine[1].Muted);
        var item = Assert.IsType<AudioItem>(Assert.Single(project.Overlays));
        Assert.Equal(id, item.LinkedTo);
        Assert.Equal(new TimeAnchor(id), item.Start);
        Assert.Equal(5, item.Length);
        Assert.Equal(10, item.SourceIn);
        Assert.Equal(music.Id, item.Track);
    }

    [Fact]
    public void Detaching_audio_from_a_clip_takes_the_clip_in_point()
    {
        var project = Project.CreateDefault("detach");
        var clip = AddClip(project, AddSource(project, "i.mkv", 30), 7, 12);

        EditOperations.DetachAudio(project, clip.Id, project.Tracks[3].Id);

        Assert.Equal(7, Assert.IsType<AudioItem>(project.Overlays[0]).SourceIn);
    }

    [Fact]
    public void Detaching_audio_refuses_each_thing_that_could_go_wrong_in_its_own_words()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;
        var music = project.Tracks[3].Id;
        var hole = new HoleElement { Id = Ids.NewElement(), Length = 2 };
        project.Spine.Add(hole);

        Assert.Equal("no such segment", EditOperations.DetachAudio(project, Ids.NewElement(), music).Announce());
        Assert.Equal(
            "pick an audio track to detach onto",
            EditOperations.DetachAudio(project, id, project.Tracks[1].Id).Announce());
        Assert.Equal(
            "pick an audio track to detach onto",
            EditOperations.DetachAudio(project, id, Ids.NewTrack()).Announce());
        Assert.Equal(
            "this segment has no sound to detach", EditOperations.DetachAudio(project, hole.Id, music).Announce());

        project.Spine[1].Enabled = false;
        Assert.Equal(
            "this segment is not in the programme",
            EditOperations.DetachAudio(project, project.Spine[1].Id, music).Announce());

        project.Spine[0].Muted = true;
        Assert.Equal(
            "this segment's audio is already detached or muted",
            EditOperations.DetachAudio(project, id, music).Announce());
        Assert.Empty(project.Overlays);
    }

    [Fact]
    public void Reattaching_audio_puts_it_back_and_unmutes()
    {
        var project = ThreeSpans();
        var id = project.Spine[0].Id;
        EditOperations.DetachAudio(project, id, project.Tracks[3].Id);

        var result = EditOperations.ReattachAudio(project, id);

        Assert.Equal("audio reattached", result.Announce());
        Assert.False(project.Spine[0].Muted);
        Assert.Empty(project.Overlays);
        Assert.Equal(
            "nothing was detached from this segment", EditOperations.ReattachAudio(project, id).Announce());
        Assert.Equal("no such segment", EditOperations.ReattachAudio(project, Ids.NewElement()).Announce());
    }
}

/// <summary>
/// Which of the two possible things a destructive key acts on. Asking "did you
/// mean the range or the segment?" every time would be safer and unusable, so
/// the last thing you were working with wins.
/// </summary>
public class EditIntentTests
{
    private static Project ThreeSegments()
    {
        var project = Project.CreateDefault("intent");
        project.Settings.SpanPadIn = 0;
        project.Settings.SpanPadOut = 0;
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;

        var source = new Source { Id = Ids.NewSource(), Path = "a.mkv", Duration = 60 };
        project.Sources.Add(source);

        for (var i = 0; i < 3; i++)
        {
            project.Spine.Add(new SpanElement
            {
                Id = Ids.NewElement(), Source = source.Id,
                SourceIn = i * 10, SourceOut = i * 10 + 5, Text = $"line {i}",
            });
        }

        return project;
    }

    [Fact]
    public void Marking_a_range_means_you_mean_the_range()
    {
        var project = ThreeSegments();
        var cursor = new DocumentCursor { FocusedTrack = project.ProgrammeTrack.Id };
        cursor.MoveTo(7);
        cursor.SetSelectionStart(2);
        cursor.SetSelectionEnd(8);

        var target = EditTarget.Resolve(project, TimelineMap.Build(project), cursor);

        Assert.Equal(EditTargetKind.Selection, target.Kind);
    }

    [Fact]
    public void Stepping_by_segment_afterwards_means_you_mean_the_segment()
    {
        // The complaint this answers: a range marked earlier quietly capturing
        // a delete meant for the segment you have since moved to.
        var project = ThreeSegments();
        var cursor = new DocumentCursor { FocusedTrack = project.ProgrammeTrack.Id };
        cursor.SetSelectionStart(2);
        cursor.SetSelectionEnd(4);

        cursor.Intend(EditIntent.Segment);
        cursor.MoveTo(7);

        var target = EditTarget.Resolve(project, TimelineMap.Build(project), cursor);

        Assert.Equal(EditTargetKind.Element, target.Kind);
        Assert.Equal(project.Spine[1].Id, target.Element);
    }

    [Fact]
    public void Clearing_the_selection_returns_to_meaning_the_segment()
    {
        var project = ThreeSegments();
        var cursor = new DocumentCursor { FocusedTrack = project.ProgrammeTrack.Id };
        cursor.MoveTo(7);
        cursor.SelectRange(0, 3);
        cursor.ClearSelection();

        Assert.Equal(EditIntent.Segment, cursor.Intent);
        Assert.Equal(EditTargetKind.Element,
            EditTarget.Resolve(project, TimelineMap.Build(project), cursor).Kind);
    }

    [Fact]
    public void A_half_made_selection_reports_its_in_point_rather_than_nothing()
    {
        // Setting the in point and not yet the out is a legitimate state;
        // calling it "no selection" makes the key look broken.
        var cursor = new DocumentCursor();
        cursor.MoveTo(0);
        cursor.SetSelectionStart(0);

        var spoken = cursor.Selection!.Value.DescribeMark(isStart: true);

        Assert.Contains("in point", spoken);
        Assert.DoesNotContain("no selection", spoken);
    }

    [Fact]
    public void A_completed_selection_describes_its_length()
    {
        var cursor = new DocumentCursor();
        cursor.SetSelectionStart(2);
        cursor.SetSelectionEnd(6);

        Assert.Contains("4 seconds", cursor.Selection!.Value.DescribeMark(isStart: false));
    }
}
