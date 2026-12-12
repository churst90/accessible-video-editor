using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Timeline;
using AccessibleVideoEditor.Engine;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// The last pass. Everything here used to be placed, spoken and saved, and
/// then left out of the render: b-roll, graphics, detached audio, and every
/// track's level, mute, solo and effects.
/// </summary>
public class FinalCompositeTests
{
    private const string Loud = "loudnorm=I=-14:TP=-1.5:LRA=11";

    private readonly Project _project;

    public FinalCompositeTests()
    {
        _project = Project.CreateDefault("composite");
        _project.Settings.SpanPadIn = 0;
        _project.Settings.SpanPadOut = 0;
        _project.Settings.JumpCutDuration = 0;
        _project.Settings.SceneTransitionDuration = 0;

        var take = Media("/media/take.mkv");
        _project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 0, SourceOut = 10, Text = "one" });
        _project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 20, SourceOut = 30, Text = "two" });
    }

    private Source Media(string path, SourceKind kind = SourceKind.Video, bool sound = true)
    {
        var source = new Source { Id = Ids.NewSource(), Path = path, Kind = kind, Duration = 60 };
        if (sound) source.AudioTracks.Add(new AudioTrackInfo { Index = 0, Channels = 2 });
        _project.Sources.Add(source);
        return source;
    }

    private Track Track(TrackKind kind) => _project.Tracks.First(t => t.Kind == kind);

    private TimeAnchor At(int element, double offset = 0) => new(_project.Spine[element].Id, offset);

    private Composite? Build(string? drawn = null, string? loudness = null, bool audioOnly = false) =>
        FinalComposite.Build(_project, TimelineMap.Build(_project), 1920, 1080, drawn, loudness, audioOnly);

    private BrollItem Broll(double? gainDb = null)
    {
        var item = new BrollItem
        {
            Id = Ids.NewItem(), Track = Track(TrackKind.Overlay).Id, Source = Media("/media/broll.mp4").Id,
            SourceIn = 5, GainDb = gainDb, Start = At(0, 2), Length = 4,
        };
        _project.Overlays.Add(item);
        return item;
    }

    private MusicItem Music()
    {
        var item = new MusicItem
        {
            Id = Ids.NewItem(), Track = Track(TrackKind.Audio).Id, Source = Media("/media/bed.mp3", SourceKind.Audio).Id,
            Start = At(0), End = At(1, 10),
        };
        _project.Overlays.Add(item);
        return item;
    }

    [Fact]
    public void A_programme_with_nothing_over_it_needs_no_pass()
    {
        Assert.Null(Build());
    }

    [Fact]
    public void Loudness_alone_is_one_filter_on_the_programme_sound()
    {
        var composite = Build(loudness: Loud)!;

        Assert.Empty(composite.Inputs);
        Assert.Null(composite.Video);
        Assert.Equal($"[0:a]anull[prog];[prog]{Loud}[aout]", composite.Graph);
    }

    [Fact]
    public void Broll_covers_the_picture_for_its_stretch_only()
    {
        Broll();

        var composite = Build()!;

        Assert.Equal(["-stream_loop", "-1", "-ss", "5", "-i", "/media/broll.mp4"], composite.Inputs);
        Assert.Contains("[1:v]trim=duration=4,setpts=PTS-STARTPTS+2/TB,scale=1920:1080:force_original_aspect_ratio=decrease", composite.Graph);
        Assert.Contains("[0:v][v1]overlay=enable='between(t,2,6)':eof_action=pass[o1]", composite.Graph);
        Assert.Contains("[o1]null[vout]", composite.Graph);
        Assert.Equal("[vout]", composite.Video);
    }

    [Fact]
    public void Broll_sound_is_left_out_unless_it_was_given_a_level()
    {
        Broll();
        Assert.DoesNotContain("[1:a", Build()!.Graph);

        _project.Overlays.Clear();
        Broll(gainDb: -6);
        var graph = Build()!.Graph;

        Assert.Contains("[1:a:0]atrim=duration=4,asetpts=PTS-STARTPTS,volume=-6dB,adelay=delays=2000:all=1", graph);
        Assert.Contains("[prog][a1]amix=inputs=2:duration=first:normalize=0[aout]", graph);
    }

    [Fact]
    public void Hidden_broll_and_an_audio_only_render_draw_nothing()
    {
        Broll().Hidden = true;
        Assert.Null(Build());

        _project.Overlays.Clear();
        Broll();
        var composite = Build(audioOnly: true);

        Assert.Null(composite);
    }

    [Fact]
    public void Fill_crops_rather_than_letterboxing()
    {
        Broll().Fit = FitMode.Fill;

        Assert.Contains("force_original_aspect_ratio=increase,crop=1920:1080", Build()!.Graph);
    }

    [Fact]
    public void A_graphic_is_scaled_placed_and_faded_by_its_opacity()
    {
        _project.Overlays.Add(new GraphicItem
        {
            Id = Ids.NewItem(), Track = Track(TrackKind.Graphics).Id, Source = Media("/media/logo.png", SourceKind.Image, sound: false).Id,
            Placement = Placement.Centre, Scale = 0.25, Opacity = 0.5, Start = At(1), Length = 3,
        });

        var composite = Build()!;

        Assert.Equal(["-loop", "1", "-i", "/media/logo.png"], composite.Inputs);
        Assert.Contains("setpts=PTS-STARTPTS+10/TB,scale=480:-2,format=rgba,colorchannelmixer=aa=0.5", composite.Graph);
        Assert.Contains("overlay=x='main_w*0.5-overlay_w/2':y='main_h*0.5-overlay_h/2':enable='between(t,10,13)'", composite.Graph);
    }

    [Fact]
    public void Higher_tracks_are_drawn_over_lower_ones_whatever_order_they_were_added()
    {
        _project.Overlays.Add(new GraphicItem
        {
            Id = Ids.NewItem(), Track = Track(TrackKind.Graphics).Id, Source = Media("/media/logo.png", SourceKind.Image, sound: false).Id,
            Start = At(0), Length = 3,
        });
        Broll();

        var composite = Build()!;

        // The b-roll was added second and is still input 1: inputs are taken in drawing order.
        Assert.Equal("/media/broll.mp4", composite.Inputs[5]);
        Assert.Contains("[0:v][v1]overlay", composite.Graph);
        Assert.Contains("[o1][v2]overlay", composite.Graph);
    }

    [Fact]
    public void Detached_audio_takes_its_tracks_level_and_effects()
    {
        var music = Track(TrackKind.Audio);
        music.GainDb = -6;
        music.Effects.Add(new AudioEffect { Kind = AudioEffectKind.HighPass });

        _project.Overlays.Add(new AudioItem
        {
            Id = Ids.NewItem(), Track = music.Id, Source = Media("/media/sfx.wav", SourceKind.Audio).Id,
            SourceIn = 1, GainDb = -3, Start = At(1, 1), Length = 2,
        });

        var composite = Build()!;

        Assert.Equal(["-ss", "1", "-i", "/media/sfx.wav"], composite.Inputs);
        Assert.Contains("highpass=", composite.Graph);
        Assert.Contains("volume=-9dB,adelay=delays=11000:all=1", composite.Graph);
    }

    [Fact]
    public void A_panned_track_turns_its_far_side_down_after_it_is_made_stereo()
    {
        var sfx = Track(TrackKind.Audio);
        sfx.Pan = -0.25;

        _project.Overlays.Add(new AudioItem
        {
            Id = Ids.NewItem(), Track = sfx.Id, Source = Media("/media/sfx.wav", SourceKind.Audio).Id,
            Start = At(1, 0), Length = 2,
        });

        Assert.Contains("channel_layouts=stereo,pan=stereo|c0=1*c0|c1=0.75*c1[a1]", Build()!.Graph);
    }

    [Fact]
    public void A_panned_programme_is_panned_and_a_centred_one_is_left_alone()
    {
        _project.ProgrammeTrack.Pan = 1;
        Assert.Equal("[0:a]aformat=channel_layouts=stereo,pan=stereo|c0=0*c0|c1=1*c1[prog];[prog]anull[aout]",
            Build()!.Graph);

        _project.ProgrammeTrack.Pan = 0.001;
        Assert.Null(Build());
    }

    [Fact]
    public void A_muted_track_is_not_heard()
    {
        Music();
        Track(TrackKind.Audio).Muted = true;

        Assert.Null(Build());
    }

    [Fact]
    public void Soloing_one_track_silences_the_rest_including_the_programme()
    {
        Music();
        Track(TrackKind.Audio).Soloed = true;

        var graph = Build()!.Graph;

        Assert.StartsWith("[1:a:0]", graph);
        Assert.Contains("[0:a]volume=0", graph);
    }

    [Fact]
    public void The_programme_tracks_level_is_applied()
    {
        _project.ProgrammeTrack.GainDb = 3;

        Assert.Equal("[0:a]volume=3dB[prog];[prog]anull[aout]", Build()!.Graph);
    }

    [Fact]
    public void Music_runs_from_its_start_to_its_end_fading_both_ways_and_ducked()
    {
        Music();

        var composite = Build()!;

        Assert.Equal(["-stream_loop", "-1", "-i", "/media/bed.mp3"], composite.Inputs);
        Assert.Contains("[1:a:0]atrim=duration=20,asetpts=PTS-STARTPTS,volume=-20dB,afade=t=in:st=0:d=2,afade=t=out:st=16:d=4", composite.Graph);
        Assert.Contains("[0:a]anull,asplit=2[prog][key0]", composite.Graph);
        Assert.Contains("[a1][key0]sidechaincompress=threshold=0.05:ratio=4:attack=20:release=400[d0]", composite.Graph);
        Assert.Contains("[prog][d0]amix=inputs=2:duration=first:normalize=0[aout]", composite.Graph);
    }

    [Fact]
    public void A_master_with_music_is_still_normalised()
    {
        // The old last pass only added loudnorm when there was no music bed.
        Music();

        Assert.EndsWith($"amix=inputs=2:duration=first:normalize=0,{Loud}[aout]", Build(loudness: Loud)!.Graph);
    }

    [Fact]
    public void Music_set_not_to_duck_is_mixed_as_it_is()
    {
        Music().DuckDb = 0;

        var graph = Build()!.Graph;

        Assert.DoesNotContain("sidechaincompress", graph);
        Assert.Contains("[prog][a1]amix", graph);
    }

    [Fact]
    public void Titles_are_drawn_over_everything_else()
    {
        Broll();

        Assert.Contains("[o1]drawtext=x[vout]", Build(drawn: "drawtext=x")!.Graph);
    }

    [Fact]
    public void An_item_anchored_to_a_cut_element_is_left_out()
    {
        var broll = Broll();
        _project.Spine[0].Enabled = false;

        Assert.Null(Build());
        Assert.False(broll.Hidden);
    }
}
