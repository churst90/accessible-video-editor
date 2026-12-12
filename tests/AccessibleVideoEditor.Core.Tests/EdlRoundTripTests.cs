using AccessibleVideoEditor.Core.Edl;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Serialization;

namespace AccessibleVideoEditor.Core.Tests;

public class EdlRoundTripTests
{
    private const string Sample = """
        # ATT v1.4 walkthrough

        !music bed.mp3 gain=-22 duck=9

        ## source: take1.mkv

        !title "Cody Hurst" style=lower-third dur=4 cell=2
        [00:00:02.100 -> 00:00:05.400] Hey everybody, welcome back.
        x [00:00:05.900 -> 00:00:12.100] Today I want to show you... sorry.
        [00:00:12.400 -> 00:00:19.200] Today I want to walk through version 1.4.
        !hole dur=5 "explain the order panel here"
        !pause dur=0.7
        """;

    [Fact]
    public void Reads_spans_directives_and_the_disabled_prefix()
    {
        var project = EdlReader.Read(Sample);

        Assert.Equal("ATT v1.4 walkthrough", project.Name);
        Assert.Equal(3, project.Spine.OfType<SpanElement>().Count());
        Assert.Single(project.Spine.OfType<HoleElement>());
        Assert.Single(project.Spine.OfType<PauseElement>());
        Assert.Single(project.Overlays.OfType<MusicItem>());

        var disabled = project.Spine.OfType<SpanElement>().Single(s => !s.Enabled);
        Assert.Contains("sorry", disabled.Text);
    }

    [Fact]
    public void Title_attaches_to_the_span_that_follows_it()
    {
        var project = EdlReader.Read(Sample);

        var title = project.Overlays.OfType<TitleItem>().Single();
        var firstSpan = project.Spine.OfType<SpanElement>().First();

        Assert.Equal(firstSpan.Id, title.Start.Element);
        Assert.Equal("Cody Hurst", title.Text);
        Assert.Equal(2, title.Placement.Cell);
    }

    [Fact]
    public void Export_then_import_preserves_the_cut()
    {
        var original = EdlReader.Read(Sample);
        var reimported = EdlReader.Read(EdlWriter.Write(original), original);

        Assert.Equal(original.Spine.Count, reimported.Spine.Count);
        Assert.Equal(
            original.Spine.Select(e => e.Enabled),
            reimported.Spine.Select(e => e.Enabled));
    }

    [Fact]
    public void Reconciling_a_hand_edit_keeps_element_ids()
    {
        // This is the requirement that makes edit.md a live second face of the
        // document rather than a one-way export. Without it, editing in pluma
        // would orphan every overlay, marker and undo entry.
        var original = EdlReader.Read(Sample);
        var originalIds = original.Spine.OfType<SpanElement>().Select(s => s.Id).ToList();

        var handEdited = EdlWriter.Write(original).Replace("welcome back", "welcome back everyone");
        var reconciled = EdlReader.Read(handEdited, original);

        Assert.Equal(originalIds, reconciled.Spine.OfType<SpanElement>().Select(s => s.Id).ToList());
        Assert.Contains("welcome back everyone", reconciled.Spine.OfType<SpanElement>().First().Text);
    }

    [Fact]
    public void Project_json_survives_a_serialisation_round_trip()
    {
        var original = EdlReader.Read(Sample);
        var restored = ProjectJson.Deserialise(ProjectJson.Serialise(original));

        Assert.Equal(original.Spine.Count, restored.Spine.Count);
        Assert.Equal(original.Spine[0].Id, restored.Spine[0].Id);
        Assert.IsType<HoleElement>(restored.Spine.First(e => e is HoleElement));
    }

    // ---- reading -----------------------------------------------------------

    private static Project Small(string path = "take1.mkv")
    {
        var project = Project.CreateDefault("Small");
        var source = new Source { Id = Ids.NewSource(), Path = path, Duration = 60 };
        project.Sources.Add(source);
        return project;
    }

    private static SpanElement Span(Project project, double from, double to, string text) => new()
    {
        Id = Ids.NewElement(),
        Source = project.Sources[0].Id,
        SourceIn = from,
        SourceOut = to,
        Text = text,
    };

    [Fact]
    public void A_span_reads_its_times_text_and_source()
    {
        var project = EdlReader.Read("## source: take1.mkv\n[0:01.5 -> 0:04] Hello there\n");

        var span = Assert.IsType<SpanElement>(Assert.Single(project.Spine));
        Assert.Equal(1.5, span.SourceIn, 6);
        Assert.Equal(4, span.SourceOut, 6);
        Assert.Equal("Hello there", span.Text);
        Assert.Equal("take1.mkv", project.SourceOf(span.Source)!.Path);
        Assert.True(span.Enabled);
        Assert.Null(span.TransitionIn);
    }

    [Fact]
    public void A_project_with_no_title_is_untitled_and_an_existing_name_is_kept()
    {
        Assert.Equal("Untitled", EdlReader.Read("").Name);
        Assert.Equal("Small", EdlReader.Read("", Small()).Name);
        Assert.Equal("Named", EdlReader.Read("# Named\n", Small()).Name);
    }

    [Fact]
    public void Blank_lines_comments_and_stray_prose_are_ignored()
    {
        var text = "\n// a comment\n## source: a.mkv\n\njust some words\n[0 -> 1] kept\n";

        var project = EdlReader.Read(text);

        Assert.Equal("kept", Assert.IsType<SpanElement>(Assert.Single(project.Spine)).Text);
    }

    [Fact]
    public void A_span_before_any_source_header_has_nothing_to_belong_to_and_is_skipped()
    {
        var project = EdlReader.Read("[0 -> 1] orphan\n## source: a.mkv\n[2 -> 3] kept\n");

        Assert.Equal("kept", Assert.IsType<SpanElement>(Assert.Single(project.Spine)).Text);
    }

    [Fact]
    public void Windows_line_endings_read_the_same()
    {
        var project = EdlReader.Read("# Win\r\n## source: a.mkv\r\n[0 -> 1] one\r\n!pause dur=1\r\n");

        Assert.Equal("Win", project.Name);
        Assert.Equal(2, project.Spine.Count);
        Assert.Equal("one", ((SpanElement)project.Spine[0]).Text);
    }

    [Fact]
    public void The_same_file_named_in_a_different_case_is_one_source()
    {
        var project = EdlReader.Read("## source: A.mkv\n[0 -> 1] a\n## source: a.MKV\n[2 -> 3] b\n");

        Assert.Single(project.Sources);
        Assert.Equal(((SpanElement)project.Spine[0]).Source, ((SpanElement)project.Spine[1]).Source);
    }

    [Fact]
    public void A_clip_reads_its_range_audio_track_and_gain()
    {
        var project = EdlReader.Read("!clip b.mkv from=1 to=0:04.5 atrack=2 gain=-3\n");

        var clip = Assert.IsType<ClipElement>(Assert.Single(project.Spine));
        Assert.Equal(1, clip.SourceIn, 6);
        Assert.Equal(4.5, clip.SourceOut, 6);
        Assert.Equal(2, clip.AudioTrack);
        Assert.Equal(-3, clip.GainDb, 6);
        Assert.Equal("b.mkv", project.SourceOf(clip.Source)!.Path);
    }

    [Fact]
    public void A_clip_with_a_length_instead_of_an_end_ends_that_far_in()
    {
        var project = EdlReader.Read("!clip b.mkv from=10 dur=2.5\n");

        var clip = Assert.IsType<ClipElement>(Assert.Single(project.Spine));
        Assert.Equal(12.5, clip.SourceOut, 6);
        Assert.Equal(0, clip.AudioTrack);
        Assert.Equal(0, clip.GainDb, 6);
    }

    [Fact]
    public void A_clip_path_with_a_space_can_be_quoted()
    {
        var project = EdlReader.Read("!clip \"my take.mkv\" from=0 to=2\n");

        var clip = Assert.IsType<ClipElement>(Assert.Single(project.Spine));
        Assert.Equal("my take.mkv", project.SourceOf(clip.Source)!.Path);
    }

    [Fact]
    public void Holes_and_pauses_read_their_lengths_and_fall_back_to_their_defaults()
    {
        var project = EdlReader.Read("!hole dur=2 \"fill me\"\n!hole\n!pause dur=1.5\n!pause\n");

        var first = Assert.IsType<HoleElement>(project.Spine[0]);
        Assert.Equal(2, first.Length, 6);
        Assert.Equal("fill me", first.Note);

        var second = Assert.IsType<HoleElement>(project.Spine[1]);
        Assert.Equal(5, second.Length, 6);
        Assert.Equal(string.Empty, second.Note);

        Assert.Equal(1.5, Assert.IsType<PauseElement>(project.Spine[2]).Length, 6);
        Assert.Equal(0.8, Assert.IsType<PauseElement>(project.Spine[3]).Length, 6);
    }

    [Fact]
    public void The_disabled_prefix_works_on_every_kind_of_element()
    {
        var project = EdlReader.Read("x !hole dur=1\nx !pause dur=1\nx !clip a.mkv from=0 to=1\n!pause dur=1\n");

        Assert.Equal([false, false, false, true], project.Spine.Select(e => e.Enabled).ToArray());
    }

    [Fact]
    public void A_cut_directive_applies_to_the_next_element_only()
    {
        var project = EdlReader.Read("!cut\n!pause dur=1\n!pause dur=1\n");

        Assert.Equal(TransitionType.Cut, project.Spine[0].TransitionIn!.Type);
        Assert.Null(project.Spine[1].TransitionIn);
    }

    [Fact]
    public void A_crossfade_reads_its_length_and_name_and_applies_to_the_next_element_only()
    {
        var project = EdlReader.Read("!xfade dur=0.6 type=wipeleft\n!hole dur=1\n!hole dur=1\n");

        var transition = project.Spine[0].TransitionIn!;
        Assert.Equal(0.6, transition.Duration, 6);
        Assert.Equal("wipeleft", transition.FfmpegName);
        Assert.Null(project.Spine[1].TransitionIn);
    }

    [Fact]
    public void A_crossfade_with_no_details_is_a_short_fade()
    {
        var project = EdlReader.Read("!xfade\n!hole dur=1\n");

        var transition = project.Spine[0].TransitionIn!;
        Assert.Equal(0.4, transition.Duration, 6);
        Assert.Equal("fade", transition.FfmpegName);
    }

    [Fact]
    public void A_transition_before_a_span_and_a_clip_lands_on_them()
    {
        var project = EdlReader.Read("## source: a.mkv\n!cut\n[0 -> 1] one\n!xfade dur=1\n!clip a.mkv from=0 to=1\n");

        Assert.Equal(TransitionType.Cut, project.Spine[0].TransitionIn!.Type);
        Assert.Equal(1, project.Spine[1].TransitionIn!.Duration, 6);
    }

    [Fact]
    public void A_music_bed_reads_its_levels_and_spans_the_whole_programme()
    {
        var project = EdlReader.Read(
            "!music bed.mp3 gain=-22 duck=6 fadein=1 fadeout=3\n!pause dur=2\n!pause dur=3\n");

        var music = Assert.IsType<MusicItem>(Assert.Single(project.Overlays));
        Assert.Equal(-22, music.GainDb, 6);
        Assert.Equal(6, music.DuckDb, 6);
        Assert.Equal(1, music.FadeIn, 6);
        Assert.Equal(3, music.FadeOut, 6);
        Assert.Equal(project.Spine[0].Id, music.Start.Element);
        Assert.Equal(project.Spine[1].Id, music.End!.Value.Element);
        Assert.Equal(3, music.End.Value.Offset, 6);
        Assert.Null(music.Length);
        Assert.Equal("bed.mp3", project.SourceOf(music.Source)!.Path);
    }

    [Fact]
    public void A_music_bed_with_no_levels_gets_the_usual_ones()
    {
        var project = EdlReader.Read("!music bed.mp3\n!pause dur=2\n");

        var music = Assert.IsType<MusicItem>(Assert.Single(project.Overlays));
        Assert.Equal(-20, music.GainDb, 6);
        Assert.Equal(9, music.DuckDb, 6);
        Assert.Equal(2, music.FadeIn, 6);
        Assert.Equal(4, music.FadeOut, 6);
    }

    [Fact]
    public void A_music_bed_with_nothing_under_it_stays_unanchored()
    {
        var project = EdlReader.Read("!music bed.mp3\n");

        Assert.True(Assert.Single(project.Overlays).Start.Element.IsUnset);
    }

    [Fact]
    public void B_roll_attaches_to_the_element_after_it_and_covers_that_element()
    {
        var project = EdlReader.Read(
            "!broll cutaway.mp4 from=3 gain=-6 atrack=1\n!pause dur=2\n");

        var broll = Assert.IsType<BrollItem>(Assert.Single(project.Overlays));
        Assert.Equal(3, broll.SourceIn, 6);
        Assert.Equal(-6, broll.GainDb!.Value, 6);
        Assert.Equal(1, broll.AudioTrack);
        Assert.Equal(project.Spine[0].Id, broll.Start.Element);
        Assert.Equal(2, broll.End!.Value.Offset, 6);
        Assert.Equal(project.Tracks.First(t => t.Kind == TrackKind.Overlay).Id, broll.Track);
    }

    [Fact]
    public void B_roll_gain_of_mute_is_no_gain_at_all()
    {
        var project = EdlReader.Read("!broll cutaway.mp4 gain=mute\n!pause dur=2\n!broll c2.mp4\n!pause dur=2\n");

        Assert.Null(project.Overlays.OfType<BrollItem>().First().GainDb);
        Assert.Null(project.Overlays.OfType<BrollItem>().Last().GainDb);
    }

    [Fact]
    public void A_title_reads_its_text_style_cell_delay_and_length()
    {
        var project = EdlReader.Read(
            "!title \"Hello you\" style=full cell=8 sub=3 delay=1.5 dur=2\n!pause dur=5\n");

        var title = Assert.IsType<TitleItem>(Assert.Single(project.Overlays));
        Assert.Equal("Hello you", title.Text);
        Assert.Equal(TitleStyle.Full, title.Style);
        Assert.Equal(8, title.Placement.Cell);
        Assert.Equal(3, title.Placement.SubCell);
        Assert.Equal(1.5, title.Start.Offset, 6);
        Assert.Equal(2, title.Length!.Value, 6);
        Assert.Equal(project.Spine[0].Id, title.Start.Element);
        Assert.Equal(project.Tracks.First(t => t.Kind == TrackKind.Graphics).Id, title.Track);
    }

    [Fact]
    public void A_title_with_no_details_is_a_lower_third_for_three_seconds()
    {
        var project = EdlReader.Read("!title \"Plain\"\n!pause dur=5\n");

        var title = Assert.IsType<TitleItem>(Assert.Single(project.Overlays));
        Assert.Equal(TitleStyle.LowerThird, title.Style);
        Assert.Equal(2, title.Placement.Cell);
        Assert.Equal(0, title.Start.Offset, 6);
        Assert.Equal(3, title.Length!.Value, 6);
    }

    [Theory]
    [InlineData("lower-third", TitleStyle.LowerThird)]
    [InlineData("LowerThird", TitleStyle.LowerThird)]
    [InlineData("corner", TitleStyle.Corner)]
    [InlineData("full", TitleStyle.Full)]
    [InlineData("sparkly", TitleStyle.LowerThird)]
    public void Title_styles_are_read_loosely_and_an_unknown_one_is_a_lower_third(string text, TitleStyle expected)
    {
        var project = EdlReader.Read($"!title \"T\" style={text}\n!pause dur=5\n");

        Assert.Equal(expected, project.Overlays.OfType<TitleItem>().Single().Style);
    }

    [Fact]
    public void A_graphic_reads_its_file_placement_scale_and_timing()
    {
        var project = EdlReader.Read(
            "!graphic logo.png cell=9 sub=1 scale=0.5 delay=1 dur=2\n!pause dur=5\n");

        var graphic = Assert.IsType<GraphicItem>(Assert.Single(project.Overlays));
        Assert.Equal("logo.png", project.SourceOf(graphic.Source)!.Path);
        Assert.Equal(9, graphic.Placement.Cell);
        Assert.Equal(1, graphic.Placement.SubCell);
        Assert.Equal(0.5, graphic.Scale, 6);
        Assert.Equal(1, graphic.Start.Offset, 6);
        Assert.Equal(2, graphic.Length!.Value, 6);
    }

    [Fact]
    public void A_graphic_with_no_details_is_centred_a_quarter_wide_for_three_seconds()
    {
        var project = EdlReader.Read("!graphic logo.png\n!pause dur=5\n");

        var graphic = Assert.IsType<GraphicItem>(Assert.Single(project.Overlays));
        Assert.Equal(5, graphic.Placement.Cell);
        Assert.Equal(0.25, graphic.Scale, 6);
        Assert.Equal(3, graphic.Length!.Value, 6);
    }

    [Fact]
    public void An_overlay_with_nothing_after_it_has_nothing_to_attach_to_and_is_dropped()
    {
        var project = EdlReader.Read("!pause dur=1\n!title \"Late\"\n");

        Assert.Empty(project.Overlays);
    }

    [Fact]
    public void An_overlay_attaches_once_and_does_not_leak_onto_later_elements()
    {
        var project = EdlReader.Read("!title \"Once\"\n!pause dur=1\n!pause dur=1\n");

        Assert.Single(project.Overlays);
    }

    [Fact]
    public void An_unknown_directive_is_ignored_without_stopping_the_read()
    {
        var project = EdlReader.Read("!sparkle\n!pause dur=1\n");

        Assert.Single(project.Spine);
        Assert.Empty(project.Overlays);
    }

    [Fact]
    public void Reading_against_an_existing_project_keeps_its_settings_tracks_and_sources()
    {
        var existing = Small();
        existing.Settings.StillDuration = 9;
        existing.RootPath = "/projects/walkthrough";

        var project = EdlReader.Read("## source: take1.mkv\n[0 -> 1] x\n", existing);

        Assert.Equal(9, project.Settings.StillDuration);
        Assert.Equal(existing.Tracks.Select(t => t.Id), project.Tracks.Select(t => t.Id));
        Assert.Equal("/projects/walkthrough", project.RootPath);
        Assert.Single(project.Sources);
        Assert.Equal(existing.Sources[0].Id, ((SpanElement)project.Spine[0]).Source);
    }

    [Fact]
    public void A_span_is_matched_to_an_existing_one_only_when_it_starts_within_a_quarter_second()
    {
        var existing = Small();
        var near = Span(existing, 10, 12, "near");
        existing.Spine.Add(near);
        var other = Small();
        var also = Span(other, 10, 12, "near");
        other.Spine.Add(also);

        var close = EdlReader.Read("## source: take1.mkv\n[10.2 -> 12] edited\n", existing);
        var far = EdlReader.Read("## source: take1.mkv\n[10.3 -> 12] edited\n", other);

        Assert.Equal(near.Id, close.Spine[0].Id);
        Assert.Equal(10.2, ((SpanElement)close.Spine[0]).SourceIn, 6);
        Assert.NotEqual(also.Id, far.Spine[0].Id);
    }

    [Fact]
    public void A_span_from_another_source_is_never_matched()
    {
        var existing = Small();
        existing.Spine.Add(Span(existing, 10, 12, "near"));

        var project = EdlReader.Read("## source: other.mkv\n[10 -> 12] same times\n", existing);

        Assert.NotEqual(existing.Spine[0].Id, project.Spine[0].Id);
    }

    [Fact]
    public async Task A_file_reads_the_same_as_its_text()
    {
        var path = Path.GetTempFileName();

        try
        {
            await File.WriteAllTextAsync(path, "# From disk\n!pause dur=1\n");

            var project = await EdlReader.ReadFileAsync(path);

            Assert.Equal("From disk", project.Name);
            Assert.Single(project.Spine);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- writing -----------------------------------------------------------

    [Fact]
    public void An_empty_project_writes_just_its_title_and_the_warning()
    {
        var text = EdlWriter.Write(Project.CreateDefault("Empty")).Replace("\r\n", "\n");

        Assert.Equal(
            "# Empty\n\n"
            + "// Exported by AccessibleVideoEditor. project.json is canonical; edits here are\n"
            + "// reconciled back in on the next open.\n\n\n",
            text);
    }

    [Fact]
    public void A_span_is_written_under_its_source_with_millisecond_times()
    {
        var project = Small();
        project.Spine.Add(Span(project, 1.5, 83.4, "Hello there"));

        var lines = EdlWriter.Write(project).Replace("\r\n", "\n").Split('\n');

        Assert.Contains("## source: take1.mkv", lines);
        Assert.Contains("[00:00:01.500 -> 00:01:23.400] Hello there", lines);
    }

    [Fact]
    public void The_source_header_is_written_once_per_run_and_again_when_the_source_changes()
    {
        var project = Small();
        var other = new Source { Id = Ids.NewSource(), Path = "take2.mkv", Duration = 10 };
        project.Sources.Add(other);
        project.Spine.Add(Span(project, 0, 1, "a"));
        project.Spine.Add(Span(project, 2, 3, "b"));
        project.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 1 });
        project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = other.Id, SourceIn = 0, SourceOut = 1, Text = "c" });
        project.Spine.Add(Span(project, 4, 5, "d"));

        var headers = EdlWriter.Write(project).Split('\n').Where(l => l.StartsWith("## source:")).Select(l => l.Trim()).ToArray();

        Assert.Equal(["## source: take1.mkv", "## source: take2.mkv", "## source: take1.mkv"], headers);
    }

    [Fact]
    public void A_disabled_element_is_written_with_the_x_prefix()
    {
        var project = Small();
        var span = Span(project, 0, 1, "gone");
        span.Enabled = false;
        project.Spine.Add(span);
        project.Spine.Add(new PauseElement { Id = Ids.NewElement(), Length = 1, Enabled = false });

        var lines = EdlWriter.Write(project).Split('\n').Select(l => l.Trim()).ToArray();

        Assert.Contains("x [00:00:00.000 -> 00:00:01.000] gone", lines);
        Assert.Contains("x !pause dur=1", lines);
    }

    [Fact]
    public void Clips_holes_and_pauses_are_written_with_trimmed_numbers()
    {
        var project = Small();
        project.Spine.Add(new ClipElement
        {
            Id = Ids.NewElement(), Source = project.Sources[0].Id, SourceIn = 1, SourceOut = 2.5, AudioTrack = 1,
        });
        project.Spine.Add(new ClipElement
        {
            Id = Ids.NewElement(), Source = project.Sources[0].Id, SourceIn = 0, SourceOut = 1, GainDb = -3.25,
        });
        project.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 2.5, Note = "fill" });
        project.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 1 });
        project.Spine.Add(new PauseElement { Id = Ids.NewElement(), Length = 0.8 });

        var lines = EdlWriter.Write(project).Split('\n').Select(l => l.Trim()).ToArray();

        Assert.Contains("!clip take1.mkv from=00:00:01.000 to=00:00:02.500 atrack=1", lines);
        Assert.Contains("!clip take1.mkv from=00:00:00.000 to=00:00:01.000 atrack=0 gain=-3.25", lines);
        Assert.Contains("!hole dur=2.5 \"fill\"", lines);
        Assert.Contains("!hole dur=1", lines);
        Assert.Contains("!pause dur=0.8", lines);
    }

    [Fact]
    public void A_card_has_no_text_form_and_says_so_in_a_comment()
    {
        var project = Small();
        var card = new CardElement { Id = Ids.NewElement(), Length = 2 };
        project.Spine.Add(card);

        Assert.Contains($"// unsupported element {card.Id}", EdlWriter.Write(project));
    }

    [Fact]
    public void Transitions_are_written_before_the_element_they_lead_into()
    {
        var project = Small();
        var first = Span(project, 0, 1, "a");
        first.TransitionIn = Transition.Cut;
        var second = Span(project, 2, 3, "b");
        second.TransitionIn = new Transition { Type = TransitionType.WipeLeft, Duration = 0.75 };
        project.Spine.Add(first);
        project.Spine.Add(second);

        var lines = EdlWriter.Write(project).Split('\n').Select(l => l.Trim()).ToList();

        Assert.Equal("!cut", lines[lines.IndexOf("[00:00:00.000 -> 00:00:01.000] a") - 1]);
        Assert.Equal(
            "!xfade dur=0.75 type=wipeleft",
            lines[lines.IndexOf("[00:00:02.000 -> 00:00:03.000] b") - 1]);
    }

    [Fact]
    public void Music_is_written_at_the_top_with_its_levels()
    {
        var project = Small();
        var bed = new Source { Id = Ids.NewSource(), Path = "bed.mp3" };
        project.Sources.Add(bed);
        project.Spine.Add(Span(project, 0, 1, "a"));
        project.Overlays.Add(new MusicItem
        {
            Id = Ids.NewItem(),
            Track = project.Tracks.First(t => t.Kind == TrackKind.Audio).Id,
            Source = bed.Id,
            Start = new TimeAnchor(project.Spine[0].Id),
            GainDb = -22.5,
            DuckDb = 6,
            FadeIn = 1,
            FadeOut = 3.333,
        });
        project.Overlays.Add(new MusicItem
        {
            Id = Ids.NewItem(),
            Track = project.Tracks.First(t => t.Kind == TrackKind.Audio).Id,
            Source = bed.Id,
            Start = new TimeAnchor(project.Spine[0].Id),
            Enabled = false,
        });

        var lines = EdlWriter.Write(project).Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("!music")).ToArray();

        Assert.Equal(["!music bed.mp3 gain=-22.5 duck=6 fadein=1 fadeout=3.333"], lines);
    }

    [Fact]
    public void Overlays_are_written_just_ahead_of_the_element_they_are_anchored_to()
    {
        var project = Small();
        var broll = new Source { Id = Ids.NewSource(), Path = "cut.mp4" };
        var logo = new Source { Id = Ids.NewSource(), Path = "logo.png" };
        project.Sources.Add(broll);
        project.Sources.Add(logo);
        var span = Span(project, 0, 4, "a");
        project.Spine.Add(span);
        var overlay = project.Tracks.First(t => t.Kind == TrackKind.Overlay).Id;
        var graphics = project.Tracks.First(t => t.Kind == TrackKind.Graphics).Id;

        project.Overlays.Add(new BrollItem
        {
            Id = Ids.NewItem(), Track = overlay, Source = broll.Id, SourceIn = 3, Fit = FitMode.Fill,
            Start = new TimeAnchor(span.Id),
        });
        project.Overlays.Add(new BrollItem
        {
            Id = Ids.NewItem(), Track = overlay, Source = broll.Id, GainDb = -6, Start = new TimeAnchor(span.Id),
        });
        project.Overlays.Add(new TitleItem
        {
            Id = Ids.NewItem(), Track = graphics, Text = "Hi", Style = TitleStyle.Corner,
            Placement = new Placement(9), Start = new TimeAnchor(span.Id), Length = 2.5,
        });
        project.Overlays.Add(new TitleItem
        {
            Id = Ids.NewItem(), Track = graphics, Text = "Until", Start = new TimeAnchor(span.Id),
            End = new TimeAnchor(span.Id, 3),
        });
        project.Overlays.Add(new GraphicItem
        {
            Id = Ids.NewItem(), Track = graphics, Source = logo.Id, Placement = new Placement(7, 2), Scale = 0.5,
            Start = new TimeAnchor(span.Id), Length = 1,
        });
        project.Overlays.Add(new GraphicItem
        {
            Id = Ids.NewItem(), Track = graphics, Source = logo.Id, Start = new TimeAnchor(span.Id), End = new TimeAnchor(span.Id, 1),
        });
        project.Overlays.Add(new TitleItem
        {
            Id = Ids.NewItem(), Track = graphics, Text = "Off", Enabled = false, Start = new TimeAnchor(span.Id), Length = 1,
        });

        var lines = EdlWriter.Write(project).Split('\n').Select(l => l.Trim()).ToList();
        var at = lines.IndexOf("[00:00:00.000 -> 00:00:04.000] a");

        Assert.Equal(
            [
                "!broll cut.mp4 from=00:00:03.000 gain=mute fit=fill",
                "!broll cut.mp4 from=00:00:00.000 gain=-6 fit=auto",
                "!title \"Hi\" style=corner cell=9 dur=2.5",
                "!title \"Until\" style=lowerthird cell=2",
                "!graphic logo.png cell=7 sub=2 scale=0.5 dur=1",
                "!graphic logo.png cell=5 sub=0 scale=0.25",
            ],
            lines.GetRange(at - 6, 6));
        Assert.DoesNotContain(lines, l => l.Contains("Off"));
    }

    [Fact]
    public void An_unknown_source_is_written_as_its_id_rather_than_failing()
    {
        var project = Small();
        var lost = Ids.NewSource();
        project.Spine.Add(new ClipElement { Id = Ids.NewElement(), Source = lost, SourceIn = 0, SourceOut = 1 });

        Assert.Contains($"!clip {lost} from=", EdlWriter.Write(project));
    }

    [Fact]
    public async Task Exporting_writes_edit_md_into_the_folder_creating_it()
    {
        var directory = Path.Combine(Path.GetTempPath(), "edl-" + Guid.NewGuid().ToString("N"), "nested");
        var project = Small();
        project.Spine.Add(Span(project, 0, 1, "hi"));

        try
        {
            await EdlWriter.ExportAsync(project, directory);

            Assert.Equal(EdlWriter.Write(project), await File.ReadAllTextAsync(Path.Combine(directory, "edit.md")));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(directory)!, recursive: true);
        }
    }

    // ---- round trips -------------------------------------------------------

    private static Project Rich()
    {
        var project = Small("my take.mkv");
        var logo = new Source { Id = Ids.NewSource(), Path = "my logo.png" };
        project.Sources.Add(logo);

        var first = Span(project, 1, 4, "First sentence.");
        first.TransitionIn = Transition.Cut;
        var second = Span(project, 10, 14, "Second sentence.");
        second.Enabled = false;
        project.Spine.Add(first);
        project.Spine.Add(second);
        project.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 2, Note = "b-roll here" });
        project.Spine.Add(new PauseElement { Id = Ids.NewElement(), Length = 0.5 });
        project.Spine.Add(new ClipElement
        {
            Id = Ids.NewElement(), Source = project.Sources[0].Id, SourceIn = 20, SourceOut = 22, GainDb = -4,
        });

        var graphics = project.Tracks.First(t => t.Kind == TrackKind.Graphics).Id;
        project.Overlays.Add(new TitleItem
        {
            Id = Ids.NewItem(), Track = graphics, Text = "Welcome", Placement = new Placement(8, 4),
            Style = TitleStyle.Full, Start = new TimeAnchor(first.Id, 1.25), Length = 2,
        });
        project.Overlays.Add(new GraphicItem
        {
            Id = Ids.NewItem(), Track = graphics, Source = logo.Id, Placement = new Placement(9, 3), Scale = 0.4,
            Start = new TimeAnchor(project.Spine[4].Id, 0.5), Length = 1.5,
        });

        return project;
    }

    [Fact]
    public void Writing_what_was_read_gives_back_the_same_text()
    {
        var once = EdlWriter.Write(Rich());
        var twice = EdlWriter.Write(EdlReader.Read(once));

        Assert.Equal(once, twice);
    }

    [Fact]
    public void A_path_with_a_space_survives_the_round_trip()
    {
        var back = EdlReader.Read(EdlWriter.Write(Rich()));

        var clip = back.Spine.OfType<ClipElement>().Single();
        Assert.Equal("my take.mkv", back.SourceOf(clip.Source)!.Path);

        var graphic = back.Overlays.OfType<GraphicItem>().Single();
        Assert.Equal("my logo.png", back.SourceOf(graphic.Source)!.Path);
    }

    [Fact]
    public void An_overlay_keeps_how_far_into_its_element_it_starts()
    {
        var back = EdlReader.Read(EdlWriter.Write(Rich()));

        Assert.Equal(1.25, back.Overlays.OfType<TitleItem>().Single().Start.Offset, 3);
        Assert.Equal(0.5, back.Overlays.OfType<GraphicItem>().Single().Start.Offset, 3);
    }

    [Fact]
    public void Every_kind_of_element_comes_back_with_its_length_and_state()
    {
        var back = EdlReader.Read(EdlWriter.Write(Rich()));

        Assert.Equal(5, back.Spine.Count);
        Assert.Equal([true, false, true, true, true], back.Spine.Select(e => e.Enabled).ToArray());
        Assert.Equal(TransitionType.Cut, back.Spine[0].TransitionIn!.Type);
        Assert.Equal(2, ((HoleElement)back.Spine[2]).Length, 6);
        Assert.Equal("b-roll here", ((HoleElement)back.Spine[2]).Note);
        Assert.Equal(0.5, ((PauseElement)back.Spine[3]).Length, 6);
        Assert.Equal(-4, ((ClipElement)back.Spine[4]).GainDb, 6);
        Assert.Equal(1, ((SpanElement)back.Spine[0]).SourceIn, 6);
        Assert.Equal("Second sentence.", ((SpanElement)back.Spine[1]).Text);
    }

    [Fact]
    public void Title_text_style_cell_and_length_survive()
    {
        var back = EdlReader.Read(EdlWriter.Write(Rich()));

        var title = back.Overlays.OfType<TitleItem>().Single();
        Assert.Equal("Welcome", title.Text);
        Assert.Equal(TitleStyle.Full, title.Style);
        Assert.Equal(8, title.Placement.Cell);
        Assert.Equal(4, title.Placement.SubCell);
        Assert.Equal(2, title.Length!.Value, 6);
        Assert.Equal(back.Spine[0].Id, title.Start.Element);
    }

    [Fact]
    public void B_roll_fit_survives_the_round_trip()
    {
        var project = Small();
        var span = Span(project, 0, 4, "a");
        project.Spine.Add(span);
        var cut = new Source { Id = Ids.NewSource(), Path = "cut.mp4" };
        project.Sources.Add(cut);
        project.Overlays.Add(new BrollItem
        {
            Id = Ids.NewItem(), Track = project.Tracks.First(t => t.Kind == TrackKind.Overlay).Id,
            Source = cut.Id, Fit = FitMode.Fill, Start = new TimeAnchor(span.Id),
        });

        var back = EdlReader.Read(EdlWriter.Write(project));

        Assert.Equal(FitMode.Fill, back.Overlays.OfType<BrollItem>().Single().Fit);
    }

    [Fact]
    public void A_bad_time_names_its_line_and_leaves_the_open_project_alone()
    {
        var open = EdlReader.Read(Sample);
        var before = ProjectJson.Serialise(open);
        var broken = EdlWriter.Write(open).Replace("[00:00:12.400 ->", "[soon ->");

        var error = Assert.Throws<FormatException>(() => EdlReader.Read(broken, open));

        Assert.Matches(@"^line \d+: soon is not a time$", error.Message);
        Assert.Equal(before, ProjectJson.Serialise(open));
    }

    [Fact]
    public void Reading_over_a_project_does_not_change_it()
    {
        var open = EdlReader.Read(Sample);
        var span = open.Spine.OfType<SpanElement>().First();
        var edited = EdlWriter.Write(open).Replace("Hey everybody", "Hi everybody");

        var reread = EdlReader.Read(edited, open);

        Assert.StartsWith("Hey", span.Text);
        Assert.StartsWith("Hi", reread.Spine.OfType<SpanElement>().First().Text);
        Assert.Equal(span.Id, reread.Spine.OfType<SpanElement>().First().Id);
    }

    [Fact]
    public void A_line_pasted_twice_gets_its_own_id()
    {
        var open = EdlReader.Read(Sample);
        var text = EdlWriter.Write(open);
        var line = text.Split('\n').First(l => l.Contains("Hey everybody"));

        var reread = EdlReader.Read(text.Replace(line, line + "\n" + line), open);

        var ids = reread.Spine.Select(e => e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void A_quote_inside_a_title_or_note_survives_the_round_trip()
    {
        var project = EdlReader.Read(Sample);
        project.Overlays.OfType<TitleItem>().Single().Text = "The \"quick\" fix";
        project.Spine.OfType<HoleElement>().Single().Note = "say \"hello\"";

        var back = EdlReader.Read(EdlWriter.Write(project));

        Assert.Equal("The \"quick\" fix", back.Overlays.OfType<TitleItem>().Single().Text);
        Assert.Equal("say \"hello\"", back.Spine.OfType<HoleElement>().Single().Note);
    }
}
