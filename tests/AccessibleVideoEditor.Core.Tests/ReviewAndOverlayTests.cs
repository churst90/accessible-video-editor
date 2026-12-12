using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Core.Tests;

public class ReviewAndOverlayTests : IDisposable
{
    private readonly string _media = Path.GetTempFileName();

    public void Dispose() => File.Delete(_media);

    private Project Edit(int spans = 3)
    {
        var project = Project.CreateDefault("Review");
        project.Settings.SpanPadIn = 0;
        project.Settings.SpanPadOut = 0;
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;

        var source = new Source { Id = Ids.NewSource(), Path = _media, Duration = 60 };
        project.Sources.Add(source);

        for (var i = 0; i < spans; i++)
        {
            project.Spine.Add(new SpanElement
            {
                Id = Ids.NewElement(),
                Source = source.Id,
                SourceIn = i * 10,
                SourceOut = i * 10 + 5,
                Text = $"sentence {i} about Apples",
                Words = [new Word("sentence", i * 10, i * 10 + 2), new Word($"{i}", i * 10 + 2.5, i * 10 + 4)],
            });
        }

        return project;
    }

    private static HoleElement Hole(double length, string note = "") =>
        new() { Id = Ids.NewElement(), Length = length, Note = note };

    private static CardElement EmptyCard(double length) =>
        new() { Id = Ids.NewElement(), Length = length };

    // ---- issues ----------------------------------------------------------

    [Fact]
    public void A_finished_project_has_no_issues()
    {
        var project = Edit();

        Assert.Empty(ProjectReview.Issues(project));
        Assert.Equal("nothing outstanding", ProjectReview.DescribeIssues(project));
    }

    [Fact]
    public void A_hole_is_an_issue_at_the_time_it_starts()
    {
        var project = Edit();
        project.Spine.Insert(1, Hole(2, "interview b-roll"));

        var issue = Assert.Single(ProjectReview.Issues(project));

        Assert.Equal(5, issue.At, 3);
        Assert.Equal(IssueKind.Hole, issue.Kind);
        Assert.Equal("hole: interview b-roll", issue.Text);
        Assert.Equal("0:05.0, hole: interview b-roll", issue.Describe());
    }

    [Fact]
    public void A_hole_without_a_note_is_just_a_hole()
    {
        var project = Edit();
        project.Spine.Insert(1, Hole(2));

        Assert.Equal("hole", Assert.Single(ProjectReview.Issues(project)).Text);
    }

    [Fact]
    public void A_missing_media_file_is_an_issue_for_each_clip_that_uses_it()
    {
        var project = Edit(2);
        project.Sources[0].Path = "/nowhere/gone-away.mkv";

        var issues = ProjectReview.Issues(project);

        Assert.Equal(2, issues.Count);
        Assert.All(issues, i => Assert.Equal(IssueKind.MissingMedia, i.Kind));
        Assert.Equal("missing: gone-away.mkv", issues[0].Text);
        Assert.Equal(0, issues[0].At, 3);
        Assert.Equal(5, issues[1].At, 3);
    }

    [Fact]
    public void A_card_with_nothing_written_on_it_is_an_issue()
    {
        var project = Edit(1);
        project.Spine.Add(EmptyCard(3));

        var issue = Assert.Single(ProjectReview.Issues(project));

        Assert.Equal(IssueKind.EmptyCard, issue.Kind);
        Assert.Equal("a card with no words on it", issue.Text);
        Assert.Equal(5, issue.At, 3);
    }

    [Fact]
    public void Only_issue_markers_are_issues_and_a_label_is_used_when_there_is_one()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 1, "chapter one", MarkerKind.Chapter);
        OverlayOperations.AddMarker(project, 2, "", MarkerKind.User);
        OverlayOperations.AddMarker(project, 3, "fix the audio", MarkerKind.Issue);
        OverlayOperations.AddMarker(project, 4, "", MarkerKind.Issue);

        var issues = ProjectReview.Issues(project);

        Assert.Equal(2, issues.Count);
        Assert.All(issues, i => Assert.Equal(IssueKind.Marked, i.Kind));
        Assert.Equal("fix the audio", issues[0].Text);
        Assert.Equal("marked", issues[1].Text);
    }

    [Fact]
    public void Issues_come_back_in_programme_order_whatever_found_them()
    {
        var project = Edit();
        project.Spine.Insert(2, EmptyCard(1));
        project.Spine.Insert(1, Hole(1));
        OverlayOperations.AddMarker(project, 0.5, "early", MarkerKind.Issue);

        var kinds = ProjectReview.Issues(project).Select(i => i.Kind).ToArray();

        Assert.Equal([IssueKind.Marked, IssueKind.Hole, IssueKind.EmptyCard], kinds);
    }

    [Fact]
    public void Counting_issues_names_holes_and_missing_files_with_the_right_plural()
    {
        var project = Edit();
        project.Spine.Insert(1, Hole(1));

        Assert.Equal("1 to fix, 1 hole", ProjectReview.DescribeIssues(project));

        project.Spine.Insert(1, Hole(1));
        Assert.Equal("2 to fix, 2 holes", ProjectReview.DescribeIssues(project));

        project.Sources[0].Path = "/nowhere/gone.mkv";
        Assert.Equal("5 to fix, 2 holes, 3 missing files", ProjectReview.DescribeIssues(project));
    }

    [Fact]
    public void One_missing_file_is_singular()
    {
        var project = Edit(1);
        project.Sources[0].Path = "/nowhere/gone.mkv";

        Assert.Equal("1 to fix, 1 missing file", ProjectReview.DescribeIssues(project));
    }

    [Fact]
    public void Other_issues_count_towards_the_total_without_being_named()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 1, "check", MarkerKind.Issue);

        Assert.Equal("1 to fix", ProjectReview.DescribeIssues(project));
    }

    // ---- describe --------------------------------------------------------

    [Fact]
    public void An_empty_timeline_says_so()
    {
        Assert.Equal("the timeline is empty", ProjectReview.Describe(Project.CreateDefault("Nothing")));
    }

    [Fact]
    public void A_plain_edit_reads_back_its_length_and_segments()
    {
        Assert.Equal(
            "Review, 15 seconds, 3 segments. 3 spoken. nothing outstanding",
            ProjectReview.Describe(Edit()));
    }

    [Fact]
    public void The_description_names_every_kind_of_thing_that_is_there()
    {
        var project = Edit();
        project.Spine.Insert(1, Hole(1));
        project.Spine.Add(new CardElement { Id = Ids.NewElement(), Length = 2, Composition = Written("The end") });
        project.Spine[0].Muted = true;
        project.Spine[2].Hidden = true;
        project.Spine[3].Enabled = false;
        OverlayOperations.AddTitle(project, 1, "Hello");
        OverlayOperations.AddMarker(project, 1, "one");

        var text = ProjectReview.Describe(project);

        Assert.Equal(
            "Review, 13 seconds, 4 segments. 2 spoken, 1 card, 1 hole. "
            + "1 muted, 1 hidden, 1 disabled. Graphics: 1 item. 1 marker. 1 to fix, 1 hole",
            text);
    }

    private static CardComposition Written(string text)
    {
        var card = new CardComposition();
        card.Layers.Add(new TextLayer { Text = text });
        return card;
    }

    [Fact]
    public void Several_cards_holes_items_and_markers_are_plural()
    {
        var project = Edit();
        project.Spine.Add(new CardElement { Id = Ids.NewElement(), Length = 1, Composition = Written("a") });
        project.Spine.Add(new CardElement { Id = Ids.NewElement(), Length = 1, Composition = Written("b") });
        project.Spine.Add(Hole(1));
        project.Spine.Add(Hole(1));
        OverlayOperations.AddTitle(project, 1, "One");
        OverlayOperations.AddTitle(project, 2, "Two");
        OverlayOperations.AddMarker(project, 1, "x");
        OverlayOperations.AddMarker(project, 2, "y");

        var text = ProjectReview.Describe(project);

        Assert.Contains("3 spoken, 2 cards, 2 holes", text);
        Assert.Contains("Graphics: 2 items", text);
        Assert.Contains("2 markers", text);
    }

    [Fact]
    public void Transitions_are_counted_where_they_come_in()
    {
        var project = Edit();
        project.Spine[1].TransitionIn = new Transition { Type = TransitionType.Fade, Duration = 0.5 };

        Assert.Contains("1 with transitions", ProjectReview.Describe(project));
    }

    // ---- find ------------------------------------------------------------

    [Fact]
    public void Finding_a_phrase_says_where_it_is_spoken_ignoring_case()
    {
        var project = Edit();

        var found = ProjectReview.Find(project, "SENTENCE 1");

        var hit = Assert.Single(found);
        Assert.Equal(5, hit.At, 3);
        Assert.Equal("sentence 1 about Apples", hit.Text);
    }

    [Fact]
    public void A_phrase_in_every_span_finds_every_span()
    {
        Assert.Equal(3, ProjectReview.Find(Edit(), "apples").Count);
    }

    [Fact]
    public void A_blank_search_finds_nothing_and_so_does_a_phrase_nobody_said()
    {
        var project = Edit();

        Assert.Empty(ProjectReview.Find(project, "   "));
        Assert.Empty(ProjectReview.Find(project, ""));
        Assert.Empty(ProjectReview.Find(project, "pears"));
    }

    [Fact]
    public void Find_ignores_a_cut_segment_and_a_card_that_says_the_phrase()
    {
        var project = Edit();
        project.Spine[0].Enabled = false;
        project.Spine.Add(new CardElement { Id = Ids.NewElement(), Length = 1, Composition = Written("apples") });

        Assert.Equal(2, ProjectReview.Find(project, "apples").Count);
    }

    // ---- markers ---------------------------------------------------------

    [Fact]
    public void Adding_a_marker_with_a_label_numbers_and_places_it()
    {
        var project = Edit();

        var result = OverlayOperations.AddMarker(project, 7, "intro");

        Assert.True(result.Changed);
        Assert.Equal("marker 1, intro, at 0:07.0", result.Announce());
        Assert.Single(project.Markers);
        Assert.Equal(MarkerKind.User, project.Markers[0].Kind);
    }

    [Fact]
    public void Adding_a_marker_without_a_label_just_numbers_it()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 1, "first");

        var result = OverlayOperations.AddMarker(project, 9, "");

        Assert.Equal("marker 2 at 0:09.0", result.Announce());
    }

    [Fact]
    public void A_marker_cannot_be_added_to_an_empty_timeline()
    {
        var project = Project.CreateDefault("Nothing");

        var result = OverlayOperations.AddMarker(project, 0, "x");

        Assert.False(result.Changed);
        Assert.Equal("there is nothing here to anchor a marker to", result.Announce());
        Assert.Empty(project.Markers);
    }

    [Fact]
    public void A_marker_remembers_its_kind()
    {
        var project = Edit();

        OverlayOperations.AddMarker(project, 1, "ch", MarkerKind.Chapter);

        Assert.Equal(MarkerKind.Chapter, project.Markers[0].Kind);
    }

    [Fact]
    public void Markers_come_back_in_programme_order_not_the_order_they_were_added()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 12, "late");
        OverlayOperations.AddMarker(project, 2, "early");
        OverlayOperations.AddMarker(project, 7, "middle");

        var ordered = OverlayOperations.MarkersInOrder(project);

        Assert.Equal(["early", "middle", "late"], ordered.Select(m => m.Marker.Label).ToArray());
        Assert.Equal(2, ordered[0].At, 3);
        Assert.Equal(7, ordered[1].At, 3);
        Assert.Equal(12, ordered[2].At, 3);
    }

    [Fact]
    public void A_marker_whose_anchor_has_gone_is_left_out_of_the_list()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 7, "doomed");
        project.Spine[1].Enabled = false;

        Assert.Empty(OverlayOperations.MarkersInOrder(project));
    }

    [Fact]
    public void Removing_a_marker_takes_the_nearest_one_within_half_a_second()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "near");
        OverlayOperations.AddMarker(project, 2.4, "nearer");

        var result = OverlayOperations.RemoveMarker(project, 2.3);

        Assert.True(result.Changed);
        Assert.Equal("removed user marker, nearer", result.Announce());
        Assert.Equal("near", Assert.Single(project.Markers).Label);
    }

    [Fact]
    public void Removing_a_marker_at_exactly_the_edge_of_the_window_still_works()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "edge");

        Assert.True(OverlayOperations.RemoveMarker(project, 2.5).Changed);
    }

    [Fact]
    public void Removing_a_marker_with_none_close_says_so_and_removes_nothing()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "far");

        var result = OverlayOperations.RemoveMarker(project, 2.6);

        Assert.False(result.Changed);
        Assert.Equal("no marker here", result.Announce());
        Assert.Single(project.Markers);
    }

    [Fact]
    public void The_window_for_removing_can_be_widened()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "far");

        Assert.True(OverlayOperations.RemoveMarker(project, 4, within: 3).Changed);
    }

    [Fact]
    public void Removing_an_unlabelled_marker_calls_it_a_marker()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "");

        Assert.Equal("removed marker", OverlayOperations.RemoveMarker(project, 2).Announce());
    }

    [Fact]
    public void Renaming_a_marker_changes_the_closest_one()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "old");
        OverlayOperations.AddMarker(project, 8, "other");

        var result = OverlayOperations.RenameMarker(project, 2.2, "new");

        Assert.True(result.Changed);
        Assert.Equal("renamed to new", result.Announce());
        Assert.Equal("new", project.Markers[0].Label);
        Assert.Equal("other", project.Markers[1].Label);
    }

    [Fact]
    public void Renaming_picks_the_nearer_of_two_markers()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "a");
        OverlayOperations.AddMarker(project, 2.4, "b");

        OverlayOperations.RenameMarker(project, 2.35, "z");

        Assert.Equal("a", project.Markers[0].Label);
        Assert.Equal("z", project.Markers[1].Label);
    }

    [Fact]
    public void Renaming_with_no_marker_close_says_so()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "a");

        var result = OverlayOperations.RenameMarker(project, 3, "z");

        Assert.False(result.Changed);
        Assert.Equal("no marker here", result.Announce());
        Assert.Equal("a", project.Markers[0].Label);
    }

    [Fact]
    public void Renaming_reaches_a_marker_half_a_second_away()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 2, "a");

        Assert.True(OverlayOperations.RenameMarker(project, 2.5, "z").Changed);
    }

    // ---- overlay items ---------------------------------------------------

    [Fact]
    public void A_title_lands_on_the_graphics_track_for_four_seconds_by_default()
    {
        var project = Edit();

        var result = OverlayOperations.AddTitle(project, 3, "Hello");

        Assert.True(result.Changed);
        Assert.Equal("title \"Hello\", bottom centre - x 50%, y 83% on Graphics, 4 seconds", result.Announce());

        var title = Assert.IsType<TitleItem>(Assert.Single(project.Overlays));
        Assert.Equal(4, title.Length!.Value, 3);
        Assert.Equal(Placement.LowerThird, title.Placement);
        Assert.Equal(project.Tracks.First(t => t.Kind == TrackKind.Graphics).Id, title.Track);
    }

    [Fact]
    public void A_title_can_be_placed_and_timed()
    {
        var project = Edit();

        var result = OverlayOperations.AddTitle(project, 3, "Top", Placement.Centre, 2.5);

        var title = Assert.IsType<TitleItem>(Assert.Single(project.Overlays));
        Assert.Equal(Placement.Centre, title.Placement);
        Assert.Equal(2.5, title.Length!.Value, 3);
        Assert.EndsWith("on Graphics, 2.5 seconds", result.Announce());
    }

    [Fact]
    public void A_graphic_defaults_to_the_centre()
    {
        var project = Edit();
        var image = new Source { Id = Ids.NewSource(), Path = _media, Kind = SourceKind.Image };
        project.Sources.Add(image);

        var result = OverlayOperations.AddGraphic(project, 1, image.Id);

        Assert.True(result.Changed);
        var graphic = Assert.IsType<GraphicItem>(Assert.Single(project.Overlays));
        Assert.Equal(Placement.Centre, graphic.Placement);
        Assert.Equal(image.Id, graphic.Source);
        Assert.Equal(4, graphic.Length!.Value, 3);
        Assert.StartsWith("graphic, ", result.Announce());
        Assert.EndsWith("on Graphics, 4 seconds", result.Announce());
    }

    [Fact]
    public void A_graphic_takes_the_placement_and_length_it_is_given()
    {
        var project = Edit();
        var image = new Source { Id = Ids.NewSource(), Path = _media, Kind = SourceKind.Image };
        project.Sources.Add(image);

        OverlayOperations.AddGraphic(project, 1, image.Id, Placement.LowerThird, 1);

        var graphic = Assert.IsType<GraphicItem>(Assert.Single(project.Overlays));
        Assert.Equal(Placement.LowerThird, graphic.Placement);
        Assert.Equal(1, graphic.Length!.Value, 3);
    }

    [Fact]
    public void B_roll_goes_on_the_overlay_track_with_its_source_point()
    {
        var project = Edit();
        var source = project.Sources[0];

        var result = OverlayOperations.AddBroll(project, 6, source.Id, 12, 3);

        Assert.Equal("b-roll on B-roll, 3 seconds", result.Announce());
        var broll = Assert.IsType<BrollItem>(Assert.Single(project.Overlays));
        Assert.Equal(12, broll.SourceIn, 3);
        Assert.Equal(3, broll.Length!.Value, 3);
        Assert.Equal(source.Id, broll.Source);
        Assert.Equal(project.Tracks.First(t => t.Kind == TrackKind.Overlay).Id, broll.Track);
    }

    [Fact]
    public void An_item_is_anchored_to_the_place_it_was_put()
    {
        var project = Edit();

        OverlayOperations.AddTitle(project, 7, "x");

        var map = TimelineMap.Build(project);
        Assert.Equal(7, map.ResolveAnchor(project.Overlays[0].Start)!.Value, 3);
    }

    [Fact]
    public void An_item_with_no_length_is_refused()
    {
        var project = Edit();

        Assert.Equal("that would have no length", OverlayOperations.AddTitle(project, 1, "x", length: 0).Announce());
        Assert.False(OverlayOperations.AddTitle(project, 1, "x", length: -1).Changed);
        Assert.Empty(project.Overlays);
    }

    [Fact]
    public void A_locked_track_refuses_the_item()
    {
        var project = Edit();
        project.Tracks.First(t => t.Kind == TrackKind.Graphics).Locked = true;

        var result = OverlayOperations.AddTitle(project, 1, "x");

        Assert.False(result.Changed);
        Assert.Equal("Graphics is locked", result.Announce());
        Assert.Empty(project.Overlays);
    }

    [Fact]
    public void A_missing_track_is_named_in_the_refusal()
    {
        var project = Edit();
        project.Tracks.RemoveAll(t => t.Kind == TrackKind.Overlay);

        var result = OverlayOperations.AddBroll(project, 1, project.Sources[0].Id, 0, 2);

        Assert.False(result.Changed);
        Assert.Equal("there is no overlay track", result.Announce());
    }

    [Fact]
    public void An_item_cannot_be_put_on_an_empty_timeline()
    {
        var project = Project.CreateDefault("Nothing");

        var result = OverlayOperations.AddTitle(project, 0, "x");

        Assert.False(result.Changed);
        Assert.Equal("there is nothing here to anchor it to", result.Announce());
        Assert.Empty(project.Overlays);
    }

    // ---- granularity -----------------------------------------------------

    [Theory]
    [InlineData(Granularity.Frame, "frame")]
    [InlineData(Granularity.Tenth, "tenth of a second")]
    [InlineData(Granularity.Second, "second")]
    [InlineData(Granularity.Word, "word")]
    [InlineData(Granularity.Element, "element")]
    [InlineData(Granularity.Boundary, "boundary")]
    [InlineData(Granularity.Marker, "marker")]
    public void Each_granularity_has_its_own_spoken_name(Granularity granularity, string spoken)
    {
        Assert.Equal(spoken, granularity.Describe());
    }

    [Fact]
    public void An_unknown_granularity_falls_back_to_its_lowercase_name()
    {
        Assert.Equal("9", ((Granularity)9).Describe());
    }

    [Fact]
    public void Coarser_steps_up_the_ladder_and_stops_at_the_top()
    {
        Assert.Equal(Granularity.Tenth, Granularity.Frame.Coarser());
        Assert.Equal(Granularity.Word, Granularity.Second.Coarser());
        Assert.Equal(Granularity.Marker, Granularity.Boundary.Coarser());
        Assert.Equal(Granularity.Marker, Granularity.Marker.Coarser());
    }

    [Fact]
    public void Finer_steps_down_the_ladder_and_stops_at_the_bottom()
    {
        Assert.Equal(Granularity.Boundary, Granularity.Marker.Finer());
        Assert.Equal(Granularity.Frame, Granularity.Tenth.Finer());
        Assert.Equal(Granularity.Frame, Granularity.Frame.Finer());
    }

    private static TimelineNavigator Navigator(Project project) =>
        new(project, TimelineMap.Build(project));

    [Fact]
    public void A_frame_step_is_one_frame_at_the_project_rate()
    {
        var project = Edit();
        project.Settings.Fps = 25;
        var navigator = Navigator(project);

        Assert.Equal(5.04, navigator.Move(5, Granularity.Frame, 1), 6);
        Assert.Equal(4.96, navigator.Move(5, Granularity.Frame, -1), 6);
    }

    [Fact]
    public void A_frame_step_survives_a_nonsense_frame_rate()
    {
        var project = Edit();
        project.Settings.Fps = 0;

        Assert.Equal(6, Navigator(project).Move(5, Granularity.Frame, 1), 6);
    }

    [Fact]
    public void Tenths_and_seconds_step_by_a_fixed_amount_either_way()
    {
        var navigator = Navigator(Edit());

        Assert.Equal(5.1, navigator.Move(5, Granularity.Tenth, 1), 6);
        Assert.Equal(4.9, navigator.Move(5, Granularity.Tenth, -1), 6);
        Assert.Equal(6, navigator.Move(5, Granularity.Second, 1), 6);
        Assert.Equal(4, navigator.Move(5, Granularity.Second, -1), 6);
    }

    [Fact]
    public void Fixed_steps_stop_at_the_start_and_end_of_the_programme()
    {
        var navigator = Navigator(Edit());

        Assert.Equal(0, navigator.Move(0.5, Granularity.Second, -1), 6);
        Assert.Equal(15, navigator.Move(14.5, Granularity.Second, 1), 6);
        Assert.Equal(15, navigator.Move(15, Granularity.Tenth, 1), 6);
    }

    [Fact]
    public void Word_candidates_are_where_each_word_starts_in_the_programme()
    {
        var candidates = Navigator(Edit()).CandidatePositions(Granularity.Word);

        Assert.Equal([0, 2.5, 5, 7.5, 10, 12.5], candidates.ToArray());
    }

    [Fact]
    public void Element_candidates_are_the_start_of_each_segment_and_boundaries_skip_the_first()
    {
        var navigator = Navigator(Edit());

        Assert.Equal([0, 5, 10], navigator.CandidatePositions(Granularity.Element).ToArray());
        Assert.Equal([5, 10], navigator.CandidatePositions(Granularity.Boundary).ToArray());
    }

    [Fact]
    public void Marker_candidates_are_sorted_and_the_fixed_steps_have_none()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 12, "b");
        OverlayOperations.AddMarker(project, 3, "a");
        var navigator = Navigator(project);

        Assert.Equal([3, 12], navigator.CandidatePositions(Granularity.Marker).ToArray());
        Assert.Empty(navigator.CandidatePositions(Granularity.Frame));
        Assert.Empty(navigator.CandidatePositions(Granularity.Second));
    }

    [Fact]
    public void Words_in_a_cut_segment_are_not_places_to_stop()
    {
        var project = Edit();
        project.Spine[1].Enabled = false;

        Assert.Equal([0, 2.5, 5, 7.5], Navigator(project).CandidatePositions(Granularity.Word).ToArray());
    }

    [Fact]
    public void Moving_by_word_goes_to_the_next_word_and_the_previous_one()
    {
        var navigator = Navigator(Edit());

        Assert.Equal(2.5, navigator.Move(0, Granularity.Word, 1), 6);
        Assert.Equal(5, navigator.Move(2.5, Granularity.Word, 1), 6);
        Assert.Equal(2.5, navigator.Move(5, Granularity.Word, -1), 6);
    }

    [Fact]
    public void A_position_a_hair_past_a_word_does_not_count_as_still_on_it()
    {
        var navigator = Navigator(Edit());

        // Within the epsilon of a candidate counts as being on it, so the
        // next press goes on to the following one.
        Assert.Equal(5, navigator.Move(2.50005, Granularity.Word, 1), 6);
        Assert.Equal(2.5, navigator.Move(2.6, Granularity.Word, -1), 6);
        Assert.Equal(0, navigator.Move(2.50005, Granularity.Word, -1), 6);
    }

    [Fact]
    public void Moving_past_the_last_candidate_stays_on_it_and_before_the_first_stays_on_it()
    {
        var navigator = Navigator(Edit());

        Assert.Equal(12.5, navigator.Move(12.5, Granularity.Word, 1), 6);
        Assert.Equal(12.5, navigator.Move(14, Granularity.Word, 1), 6);
        Assert.Equal(0, navigator.Move(0, Granularity.Word, -1), 6);
    }

    [Fact]
    public void Moving_by_marker_with_no_markers_stays_put_within_the_programme()
    {
        var navigator = Navigator(Edit());

        Assert.Equal(4, navigator.Move(4, Granularity.Marker, 1), 6);
        Assert.Equal(15, navigator.Move(99, Granularity.Marker, 1), 6);
        Assert.Equal(0, navigator.Move(-3, Granularity.Marker, -1), 6);
    }

    [Fact]
    public void Moving_by_marker_jumps_between_them()
    {
        var project = Edit();
        OverlayOperations.AddMarker(project, 3, "a");
        OverlayOperations.AddMarker(project, 12, "b");
        var navigator = Navigator(project);

        Assert.Equal(3, navigator.Move(0, Granularity.Marker, 1), 6);
        Assert.Equal(12, navigator.Move(3, Granularity.Marker, 1), 6);
        Assert.Equal(3, navigator.Move(12, Granularity.Marker, -1), 6);
    }

    [Fact]
    public void Moving_by_element_walks_the_segment_starts()
    {
        var navigator = Navigator(Edit());

        Assert.Equal(5, navigator.Move(0, Granularity.Element, 1), 6);
        Assert.Equal(0, navigator.Move(5, Granularity.Element, -1), 6);
        Assert.Equal(5, navigator.Move(7, Granularity.Element, -1), 6);
    }
}
