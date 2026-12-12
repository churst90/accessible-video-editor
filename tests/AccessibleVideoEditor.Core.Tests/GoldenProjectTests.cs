using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Serialization;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// A version 1 project, committed as a file and never regenerated.
///
/// Every other round-trip test saves with today's code and loads with today's
/// code, so a change that breaks old files passes them all. This one reads
/// bytes written by an earlier build, which is the only way to notice that a
/// renamed property or a changed enum has orphaned somebody's project. If one
/// of these fails, add a migration; do not edit the fixture.
/// </summary>
public class GoldenProjectTests : IDisposable
{
    private static readonly string FixturePath = Path.Combine(
        AppContext.BaseDirectory, "Fixtures", "project-v1.json");

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "ave-golden-" + Guid.NewGuid().ToString("n")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    private static Project Load() => ProjectJson.Deserialise(File.ReadAllText(FixturePath));

    private static string Normalised(string text) => text.Replace("\r\n", "\n").TrimEnd();

    [Fact]
    public void The_fixture_is_schema_version_one()
    {
        Assert.Contains("\"schemaVersion\": 1,", File.ReadAllText(FixturePath));
        Assert.Equal(1, Load().SchemaVersion);
    }

    [Fact]
    public void Settings_and_tracks_are_read()
    {
        var project = Load();

        Assert.Equal("Golden version one", project.Name);
        Assert.Equal(1280, project.Settings.CanvasWidth);
        Assert.Equal(720, project.Settings.CanvasHeight);
        Assert.Equal(25, project.Settings.Fps);
        Assert.Equal(RippleMode.FocusedTrack, project.Settings.RippleMode);
        Assert.Equal(Verbosity.Verbose, project.Settings.Verbosity);
        Assert.False(project.Settings.AudioScrub);
        Assert.True(project.Settings.KenBurnsByDefault);
        Assert.Equal(-16, project.Settings.TargetLoudnessLufs);
        Assert.Equal("HDMI 1", project.Settings.MonitorOutputName);

        Assert.Equal(
            [TrackKind.Programme, TrackKind.Overlay, TrackKind.Graphics, TrackKind.Audio],
            project.Tracks.Select(t => t.Kind));
        Assert.True(project.Tracks.First(t => t.Kind == TrackKind.Overlay).Muted);

        var audio = project.Tracks.First(t => t.Kind == TrackKind.Audio);
        Assert.Equal(-14, audio.GainDb);
        Assert.NotEmpty(audio.Effects);
    }

    [Fact]
    public void Sources_keep_their_kind_streams_and_capture_issues()
    {
        var project = Load();

        Assert.Equal(4, project.Sources.Count);

        var camera = project.SourceOf(new SourceId("srcCam"))!;
        Assert.Equal("media/take1.mkv", camera.Path);
        Assert.Equal(SourceKind.Video, camera.Kind);
        Assert.Equal(120, camera.Duration);
        Assert.Equal(2, camera.AudioTracks.Count);
        Assert.Equal("desktop", camera.AudioTracks[1].Label);
        Assert.Equal(2, camera.AudioTracks[1].Channels);
        Assert.Equal("media/take1.json", camera.TranscriptPath);

        var issue = Assert.Single(camera.CaptureIssues);
        Assert.Equal(CaptureIssueKind.Clipping, issue.Kind);
        Assert.Equal(4.25, issue.End);

        Assert.Equal(SourceKind.Audio, project.SourceOf(new SourceId("srcMus"))!.Kind);
        Assert.Equal(SourceKind.Image, project.SourceOf(new SourceId("srcImg"))!.Kind);
    }

    [Fact]
    public void The_spine_keeps_every_kind_of_element_in_order()
    {
        var project = Load();

        Assert.Equal(
            [typeof(SpanElement), typeof(SpanElement), typeof(ClipElement), typeof(CardElement),
             typeof(HoleElement), typeof(PauseElement), typeof(SpanElement)],
            project.Spine.Select(e => e.GetType()));

        Assert.Equal(
            ["elSpan1", "elSpan2", "elClip1", "elCard1", "elHole1", "elPause1", "elSpan3"],
            project.Spine.Select(e => e.Id.Value));

        Assert.False(project.Spine[4].Enabled);
        Assert.True(project.Spine[5].Hidden);
    }

    [Fact]
    public void Spans_keep_their_words_takes_fades_and_effects()
    {
        var span = (SpanElement)Load().Spine[0];

        Assert.Equal("Welcome back to the channel.", span.Text);
        Assert.Equal(5, span.Words.Count);
        Assert.Equal(new Word("channel.", 2.3, 3.0), span.Words[4]);
        Assert.Equal("Welcome back!", span.Caption);
        Assert.Equal(new ColourCorrection { Exposure = 0.5, Warmth = -20, Saturation = 110 }, span.Colour);
        Assert.Equal(0.3, span.FadeIn);
        Assert.Equal(FadeTarget.Video, span.FadeTarget);
        Assert.Equal(1.25, span.Speed);

        Assert.Equal(2, span.Takes.Count);
        Assert.Equal(1, span.TakeIndex);
        Assert.Equal("no stumble", span.ActiveTake!.Label);
        Assert.Equal(20, span.ActiveTake.SourceIn);
        Assert.Single(span.ActiveTake.Issues);

        Assert.Equal(AudioEffectKind.DeEss, Assert.Single(span.Effects).Kind);

        var duck = Assert.Single(span.Automation);
        Assert.Equal(AutomationTarget.Volume, duck.Target);
        Assert.Equal(AutomationShape.Dip, duck.Shape);
        Assert.Equal(-18, duck.To);
    }

    [Fact]
    public void Clips_cards_holes_and_pauses_keep_their_own_fields()
    {
        var project = Load();

        var clip = (ClipElement)project.Spine[2];
        Assert.Equal(1, clip.AudioTrack);
        Assert.Equal(-3, clip.GainDb);
        Assert.Equal(15, clip.Duration);

        var card = (CardElement)project.Spine[3];
        Assert.Equal(3, card.Length);
        Assert.Equal(KenBurns.ZoomIn, card.KenBurns);
        Assert.NotEmpty(card.Composition.Layers);

        var hole = (HoleElement)project.Spine[4];
        Assert.Equal("record the pickup here", hole.Note);

        Assert.Equal(0.75, ((PauseElement)project.Spine[5]).Length);
    }

    [Fact]
    public void Transitions_keep_their_type_sound_and_custom_name()
    {
        var project = Load();

        var wipe = project.Spine[1].TransitionIn!;
        Assert.Equal(TransitionType.WipeLeft, wipe.Type);
        Assert.Equal(0.6, wipe.Duration);
        Assert.Equal("media/whoosh.wav", wipe.SoundPath);
        Assert.Equal(-9, wipe.SoundGainDb);
        Assert.Equal(4, wipe.DuckDb);

        var custom = project.Spine[2].TransitionIn!;
        Assert.Equal(TransitionType.Custom, custom.Type);
        Assert.Equal("circleopen", custom.CustomType);

        Assert.Equal(TransitionType.Cut, project.Spine[6].TransitionIn!.Type);

        var named = Assert.Single(project.CustomTransitions);
        Assert.Equal("my wipe", named.Name);
        Assert.Equal("wiperight", named.Definition);
    }

    [Fact]
    public void Overlays_are_anchored_to_segments_and_keep_their_automation()
    {
        var project = Load();

        Assert.Equal(
            [typeof(TitleItem), typeof(BrollItem), typeof(GraphicItem), typeof(CardItem),
             typeof(AudioItem), typeof(MusicItem)],
            project.Overlays.Select(o => o.GetType()));

        var title = project.Overlays.OfType<TitleItem>().Single();
        Assert.Equal(new TimeAnchor(new ElementId("elSpan1"), 0.5), title.Start);
        Assert.Equal("Cody Hurst", title.Text);
        Assert.Equal(TitleStyle.Corner, title.Style);
        Assert.Equal(new Placement(9, 1, 0.5, -0.25), title.Placement);
        Assert.Equal(
            [AutomationTarget.PositionX, AutomationTarget.Opacity],
            title.Automation.Select(a => a.Target));
        Assert.Equal(AutomationShape.EaseOut, title.Automation[0].Shape);
        Assert.Equal(0.1, title.Automation[1].Delay);

        var broll = project.Overlays.OfType<BrollItem>().Single();
        Assert.Equal(new TimeAnchor(new ElementId("elSpan2"), 4), broll.End);
        Assert.False(broll.Loop);
        Assert.Equal(-12, broll.GainDb);

        var graphic = project.Overlays.OfType<GraphicItem>().Single();
        Assert.Equal(0.8, graphic.Opacity);
        Assert.Equal(0.1, graphic.Scale);

        Assert.True(project.Overlays.OfType<CardItem>().Single().Hidden);
        Assert.Equal(new ElementId("elSpan2"), project.Overlays.OfType<AudioItem>().Single().LinkedTo);

        var music = project.Overlays.OfType<MusicItem>().Single();
        Assert.Equal(-22, music.GainDb);
        Assert.Equal(10, music.DuckDb);
        Assert.Equal(AutomationShape.Steady, Assert.Single(music.Automation).Shape);

        // Every anchor and track still names something that exists.
        Assert.All(project.Overlays, o => Assert.NotNull(project.Element(o.Start.Element)));
        Assert.All(project.Overlays, o => Assert.NotNull(project.TrackOf(o.Track)));
    }

    [Fact]
    public void Groups_subclips_multicam_and_markers_resolve_to_real_things()
    {
        var project = Load();

        var group = Assert.Single(project.Groups);
        Assert.Equal("the intro", group.Name);
        Assert.False(group.Collapsed);
        Assert.Equal(["elSpan1", "elSpan2"], group.Members.Select(m => m.Value));
        Assert.All(group.Members, id => Assert.NotNull(project.Element(id)));

        var subclip = Assert.Single(project.Subclips);
        Assert.Equal("the demo", subclip.Name);
        Assert.Equal(15, subclip.Duration);
        Assert.NotNull(project.SourceOf(subclip.Source));

        var multicam = Assert.Single(project.Multicams);
        Assert.Equal(1, multicam.ActiveAngle);
        Assert.Equal(2.5, multicam.Angles[1].Offset);

        Assert.Equal(
            [MarkerKind.Chapter, MarkerKind.Issue, MarkerKind.User],
            project.Markers.Select(m => m.Kind));
        Assert.Equal("Introduction", project.Markers[0].Label);
        Assert.All(project.Markers, m => Assert.NotNull(project.Element(m.At.Element)));
    }

    [Fact]
    public void Saving_what_was_loaded_reproduces_the_committed_file()
    {
        // Catches a field that loads but is silently dropped on the way out.
        var again = ProjectJson.Serialise(Load());

        Assert.Equal(Normalised(File.ReadAllText(FixturePath)), Normalised(again));
    }

    [Fact]
    public async Task Load_save_load_gives_the_same_project()
    {
        var first = Load();

        await ProjectJson.SaveAsync(first, _directory);
        var second = await ProjectJson.LoadAsync(_directory);

        Assert.Equal(ProjectJson.Serialise(first), ProjectJson.Serialise(second));
        Assert.Equal(first.Spine.Count, second.Spine.Count);
        Assert.Equal(first.Overlays.Count, second.Overlays.Count);
    }
}
