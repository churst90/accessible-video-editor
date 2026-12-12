using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Navigation;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Core.Tests;

public class ClipboardTests
{
    private static Project ThreeSpans()
    {
        var project = Project.CreateDefault("clipboard");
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
    public void Copying_the_programme_track_captures_the_elements_in_range()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        var result = clipboard.Copy(
            project, TimelineMap.Build(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));

        Assert.True(result.Changed);
        Assert.Single(clipboard.Contents!.Elements);
    }

    [Fact]
    public void Pasting_mints_fresh_ids_so_two_pastes_are_independent()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var programme = project.ProgrammeTrack.Id;

        clipboard.Copy(project, TimelineMap.Build(project), programme, new TimeSelection(0, 5));
        clipboard.Paste(project, programme, 15);
        clipboard.Paste(project, programme, 15);

        Assert.Equal(5, project.Spine.Count);
        Assert.Equal(project.Spine.Count, project.Spine.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void Pasting_video_onto_an_audio_track_is_refused_out_loud()
    {
        // A wrong paste is obvious the moment you see it on a visual timeline.
        // Here the refusal has to be spoken, or it is a silent surprise.
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var broll = project.Tracks.First(t => t.Kind == TrackKind.Overlay);
        var music = project.Tracks.First(t => t.Kind == TrackKind.Audio);

        project.Overlays.Add(new BrollItem
        {
            Id = Ids.NewItem(),
            Track = broll.Id,
            Source = project.Sources[0].Id,
            Start = new TimeAnchor(project.Spine[0].Id),
            Length = 3,
        });

        clipboard.Copy(project, TimelineMap.Build(project), broll.Id, new TimeSelection(0, 5));
        var result = clipboard.Paste(project, music.Id, 0);

        Assert.False(result.Changed);
        Assert.Contains("cannot paste video", result.Description);
        Assert.Contains("Music", result.Description);
    }

    [Fact]
    public void Pasting_onto_a_locked_track_is_refused()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var programme = project.ProgrammeTrack;

        clipboard.Copy(project, TimelineMap.Build(project), programme.Id, new TimeSelection(0, 5));
        programme.Locked = true;

        var result = clipboard.Paste(project, programme.Id, 10);

        Assert.False(result.Changed);
        Assert.Contains("locked", result.Description);
    }

    [Fact]
    public void Cut_removes_the_range_and_keeps_it_on_the_clipboard()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        var result = clipboard.Cut(
            project, TimelineMap.Build(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));

        Assert.True(result.Changed);
        Assert.Equal(10, TimelineMap.Build(project).Duration, 3);
        Assert.False(clipboard.IsEmpty);
    }

    [Fact]
    public void Pasting_an_empty_clipboard_changes_nothing()
    {
        var project = ThreeSpans();
        var result = new EditClipboard().Paste(project, project.ProgrammeTrack.Id, 0);

        Assert.False(result.Changed);
        Assert.Equal("clipboard is empty", result.Description);
    }

    // ---- what each clipboard verb says and does ----------------------------

    private static TimelineMap MapOf(Project project) => TimelineMap.Build(project);

    private static TrackId Track(Project project, TrackKind kind) =>
        project.Tracks.First(t => t.Kind == kind).Id;

    private static BrollItem Broll(Project project, double length = 3, int onSpan = 0) => new()
    {
        Id = Ids.NewItem(),
        Track = Track(project, TrackKind.Overlay),
        Source = project.Sources[0].Id,
        Start = new TimeAnchor(project.Spine[onSpan].Id),
        Length = length,
    };

    [Fact]
    public void Copying_with_no_selection_or_no_track_says_why()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        var empty = clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(2, 2));
        var nowhere = clipboard.Copy(project, MapOf(project), Ids.NewTrack(), new TimeSelection(0, 5));

        Assert.False(empty.Changed);
        Assert.Equal("nothing selected", empty.Announce());
        Assert.False(nowhere.Changed);
        Assert.Equal("no track focused", nowhere.Announce());
        Assert.True(clipboard.IsEmpty);
    }

    [Fact]
    public void Copying_a_range_with_nothing_in_it_says_so_and_keeps_the_old_contents()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));

        var result = clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(20, 30));

        Assert.False(result.Changed);
        Assert.Equal("nothing to copy", result.Announce());
        Assert.Single(clipboard.Contents!.Elements);
    }

    [Fact]
    public void Copying_announces_how_many_elements_and_how_long()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        var one = clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));
        var two = clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(1, 9));

        Assert.Equal("copied 1 element, 5 seconds", one.Announce());
        Assert.Equal("copied 2 elements, 8 seconds", two.Announce());
        Assert.Equal(2, clipboard.Contents!.Elements.Count);
        Assert.Equal(8, clipboard.Contents.Length, 3);
        Assert.Equal(TrackMedia.Mixed, clipboard.Contents.Media);
    }

    [Fact]
    public void A_selection_that_only_touches_an_element_does_not_take_it()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(5, 10));

        var only = Assert.Single(clipboard.Contents!.Elements);
        Assert.Equal("sentence 1", ((SpanElement)only).Text);
    }

    [Fact]
    public void A_copy_is_independent_of_the_original()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));
        ((SpanElement)project.Spine[0]).Text = "changed";

        Assert.Equal("sentence 0", ((SpanElement)clipboard.Contents!.Elements[0]).Text);
        Assert.NotEqual(project.Spine[0].Id, clipboard.Contents.Elements[0].Id);
    }

    [Fact]
    public void Copying_overlay_items_takes_those_that_overlap_the_selection()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        project.Overlays.Add(Broll(project, 3, 0));
        project.Overlays.Add(Broll(project, 3, 2));

        var result = clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(1, 4));

        Assert.Equal("copied 1 item", result.Announce());
        Assert.Single(clipboard.Contents!.Items);
        Assert.Empty(clipboard.Contents.Elements);
        Assert.Equal(TrackMedia.Video, clipboard.Contents.Media);
        Assert.Equal(3, clipboard.Contents.Length, 3);

        var both = clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(0, 15));
        Assert.Equal("copied 2 items", both.Announce());
    }

    [Fact]
    public void An_item_that_ends_where_the_selection_starts_is_not_in_it()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        project.Overlays.Add(Broll(project, 3, 0));

        var result = clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(3, 6));

        Assert.False(result.Changed);
        Assert.Equal("nothing to copy", result.Announce());
    }

    [Fact]
    public void An_item_that_starts_where_the_selection_ends_is_not_in_it()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        project.Overlays.Add(Broll(project, 3, 1));

        Assert.False(clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(2, 5)).Changed);
    }

    [Fact]
    public void An_item_with_an_end_anchor_overlaps_by_that_anchor()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var item = Broll(project, 3, 0);
        item.Length = null;
        item.End = new TimeAnchor(project.Spine[1].Id, 2);
        project.Overlays.Add(item);

        var result = clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(6, 7));

        Assert.True(result.Changed);
    }

    [Fact]
    public void An_item_whose_anchor_has_gone_cannot_be_copied()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        project.Overlays.Add(Broll(project, 3, 0));
        project.Spine[0].Enabled = false;

        Assert.False(clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(0, 5)).Changed);
    }

    [Fact]
    public void Cut_says_how_much_it_took_and_removes_it_from_the_programme()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        project.Overlays.Add(Broll(project, 3, 1));

        var result = clipboard.Cut(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(5, 10));

        Assert.True(result.Changed);
        Assert.StartsWith("cut 5 seconds", result.Announce());
        Assert.Equal(2, project.Spine.Count);
    }

    [Fact]
    public void Cutting_broll_removes_the_broll_and_leaves_the_programme_alone()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var broll = Broll(project, 3, 1);
        project.Overlays.Add(broll);

        var result = clipboard.Cut(project, MapOf(project), broll.Track, new TimeSelection(5, 10));

        Assert.Equal("cut 1 item", result.Announce());
        Assert.Equal(3, project.Spine.Count);
        Assert.DoesNotContain(broll, project.Overlays);
        Assert.Single(clipboard.Contents!.Items);
    }

    [Fact]
    public void Cutting_from_a_locked_track_is_refused()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        project.ProgrammeTrack.Locked = true;

        var result = clipboard.Cut(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(5, 10));

        Assert.Equal($"{project.ProgrammeTrack.Name} is locked", result.Announce());
        Assert.Equal(3, project.Spine.Count);
        Assert.True(clipboard.IsEmpty);
    }

    [Fact]
    public void Cut_with_nothing_to_cut_changes_nothing()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        var result = clipboard.Cut(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(20, 30));

        Assert.False(result.Changed);
        Assert.Equal("nothing to copy", result.Announce());
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void Pasting_in_the_middle_of_an_element_splits_it_and_puts_the_copy_between()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(10, 15));

        var result = clipboard.Paste(project, project.ProgrammeTrack.Id, 2);

        Assert.Equal("pasted 1 element into Programme", result.Announce());
        Assert.Equal(5, project.Spine.Count);
        Assert.Equal(20, MapOf(project).Duration, 3);

        var texts = project.Spine.Select(e => ((SpanElement)e).Text).ToArray();
        Assert.Equal("sentence 2", texts[1]);
        Assert.Equal(2, ((SpanElement)project.Spine[0]).SourceOut - ((SpanElement)project.Spine[0]).SourceIn, 3);
    }

    [Fact]
    public void Pasting_exactly_on_a_boundary_does_not_split_anything()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(10, 15));

        clipboard.Paste(project, project.ProgrammeTrack.Id, 5);

        Assert.Equal(4, project.Spine.Count);
        Assert.Equal("sentence 2", ((SpanElement)project.Spine[1]).Text);
        Assert.Equal("sentence 1", ((SpanElement)project.Spine[2]).Text);
    }

    [Fact]
    public void Pasting_at_the_start_goes_in_front_and_at_the_end_goes_after()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(5, 10));

        clipboard.Paste(project, project.ProgrammeTrack.Id, 0);
        Assert.Equal("sentence 1", ((SpanElement)project.Spine[0]).Text);
        Assert.Equal("sentence 0", ((SpanElement)project.Spine[1]).Text);

        clipboard.Paste(project, project.ProgrammeTrack.Id, 20);
        Assert.Equal(5, project.Spine.Count);
        Assert.Equal("sentence 1", ((SpanElement)project.Spine[^1]).Text);
        Assert.Equal("sentence 2", ((SpanElement)project.Spine[^2]).Text);
    }

    [Fact]
    public void Pasting_several_elements_says_how_many_and_keeps_their_order()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 10));

        var result = clipboard.Paste(project, project.ProgrammeTrack.Id, 15);

        Assert.Equal("pasted 2 elements into Programme", result.Announce());
        Assert.Equal(
            ["sentence 0", "sentence 1", "sentence 2", "sentence 0", "sentence 1"],
            project.Spine.Select(e => ((SpanElement)e).Text).ToArray());
    }

    [Fact]
    public void The_clipboard_survives_a_paste_so_it_can_be_pasted_again()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));

        clipboard.Paste(project, project.ProgrammeTrack.Id, 15);

        Assert.False(clipboard.IsEmpty);

        clipboard.Clear();

        Assert.True(clipboard.IsEmpty);
        Assert.Null(clipboard.Contents);
    }

    [Fact]
    public void Pasting_with_no_track_says_so()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));

        var result = clipboard.Paste(project, Ids.NewTrack(), 0);

        Assert.False(result.Changed);
        Assert.Equal("no track focused", result.Announce());
    }

    [Fact]
    public void A_locked_track_is_named_in_the_refusal()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));
        project.ProgrammeTrack.Locked = true;

        Assert.Equal("Programme is locked", clipboard.Paste(project, project.ProgrammeTrack.Id, 0).Announce());
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void Each_kind_of_media_is_named_in_a_refused_paste()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var broll = Track(project, TrackKind.Overlay);
        var graphics = Track(project, TrackKind.Graphics);
        var music = Track(project, TrackKind.Audio);
        project.Overlays.Add(Broll(project));
        clipboard.Copy(project, MapOf(project), broll, new TimeSelection(0, 5));

        Assert.Equal(
            "cannot paste video onto Graphics, which is an image",
            clipboard.Paste(project, graphics, 0).Announce());
        Assert.Equal(
            "cannot paste video onto Music, which is audio",
            clipboard.Paste(project, music, 0).Announce());
    }

    [Fact]
    public void An_image_cannot_go_on_a_video_track_and_is_named_as_an_image()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var graphics = Track(project, TrackKind.Graphics);
        OverlayOperations.AddTitle(project, 1, "Hello");
        clipboard.Copy(project, MapOf(project), graphics, new TimeSelection(0, 3));

        Assert.Equal(
            "cannot paste an image onto B-roll, which is video",
            clipboard.Paste(project, Track(project, TrackKind.Overlay), 0).Announce());
    }

    [Fact]
    public void Mixed_media_goes_anywhere_that_holds_it()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        project.Tracks.First(t => t.Kind == TrackKind.Audio).Media = TrackMedia.Mixed;
        project.Overlays.Add(Broll(project));
        clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(0, 5));

        Assert.True(clipboard.Paste(project, Track(project, TrackKind.Audio), 0).Changed);
    }

    [Fact]
    public void Programme_elements_cannot_be_pasted_onto_an_overlay_track()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));

        var result = clipboard.Paste(project, Track(project, TrackKind.Graphics), 0);

        Assert.False(result.Changed);
        Assert.Equal("Graphics does not hold programme elements", result.Announce());
        Assert.Equal(3, project.Spine.Count);
    }

    [Fact]
    public void A_pasted_item_is_anchored_at_the_cursor_with_its_own_length_and_a_new_id()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var broll = Track(project, TrackKind.Overlay);
        project.Overlays.Add(Broll(project, 2.5, 0));
        clipboard.Copy(project, MapOf(project), broll, new TimeSelection(0, 5));

        var result = clipboard.Paste(project, broll, 12);

        Assert.Equal("pasted 1 item into B-roll", result.Announce());
        Assert.Equal(2, project.Overlays.Count);

        var pasted = project.Overlays[1];
        Assert.NotEqual(project.Overlays[0].Id, pasted.Id);
        Assert.Equal(broll, pasted.Track);
        Assert.Equal(12, MapOf(project).ResolveAnchor(pasted.Start)!.Value, 3);
        Assert.Equal(2.5, pasted.Length!.Value, 3);
        Assert.Null(pasted.End);
    }

    [Fact]
    public void An_item_that_ran_to_an_end_anchor_is_pasted_with_the_length_of_the_selection()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var broll = Track(project, TrackKind.Overlay);
        var item = Broll(project, 3, 0);
        item.Length = null;
        item.End = new TimeAnchor(project.Spine[0].Id, 4);
        project.Overlays.Add(item);
        clipboard.Copy(project, MapOf(project), broll, new TimeSelection(0, 4));

        clipboard.Paste(project, broll, 10);

        var pasted = project.Overlays[1];
        Assert.Null(pasted.End);
        Assert.Equal(4, pasted.Length!.Value, 3);
    }

    [Fact]
    public void Pasting_several_items_says_how_many()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var broll = Track(project, TrackKind.Overlay);
        project.Overlays.Add(Broll(project, 2, 0));
        project.Overlays.Add(Broll(project, 2, 0));
        clipboard.Copy(project, MapOf(project), broll, new TimeSelection(0, 5));

        Assert.Equal("pasted 2 items into B-roll", clipboard.Paste(project, broll, 10).Announce());
        Assert.Equal(4, project.Overlays.Count);
    }

    [Fact]
    public void An_item_cannot_be_pasted_where_there_is_nothing_to_anchor_it_to()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();
        var broll = Track(project, TrackKind.Overlay);
        project.Overlays.Add(Broll(project));
        clipboard.Copy(project, MapOf(project), broll, new TimeSelection(0, 5));
        project.Spine.Clear();

        var result = clipboard.Paste(project, broll, 0);

        Assert.False(result.Changed);
        Assert.Equal("nowhere to anchor the paste", result.Announce());
        Assert.Single(project.Overlays);
    }

    [Fact]
    public void The_contents_describe_themselves_for_the_status_line()
    {
        var project = ThreeSpans();
        var clipboard = new EditClipboard();

        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 5));
        Assert.Equal("1 element, 5 seconds", clipboard.Contents!.Describe());

        clipboard.Copy(project, MapOf(project), project.ProgrammeTrack.Id, new TimeSelection(0, 10));
        Assert.Equal("2 elements, 10 seconds", clipboard.Contents!.Describe());

        project.Overlays.Add(Broll(project));
        clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(0, 5));
        Assert.Equal("1 item", clipboard.Contents!.Describe());

        project.Overlays.Add(Broll(project));
        clipboard.Copy(project, MapOf(project), Track(project, TrackKind.Overlay), new TimeSelection(0, 5));
        Assert.Equal("2 items", clipboard.Contents!.Describe());
    }
}
