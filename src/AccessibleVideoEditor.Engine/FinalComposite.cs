using System.Globalization;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Engine;

/// <summary>
/// The last pass as one filter graph: everything on the overlay tracks laid
/// over the joined programme at its own time, and every sound mixed under it.
///
/// Before this, the last pass drew titles and cards and mixed the first music
/// bed from time zero, and nothing else. B-roll, graphics and detached audio
/// were placed, described and saved, and never reached the file; a track's
/// level, mute, solo and effects were said back and ignored. Nobody would have
/// heard that until a render was watched by someone who could see it.
///
/// Pure: it returns the extra inputs and the graph, so a test can read exactly
/// what ffmpeg will be asked to do.
/// </summary>
public static class FinalComposite
{
    /// <param name="drawn">Text drawn over the composite picture, then any reshape; null for none.</param>
    /// <param name="loudness">The loudness filter for the final mix; null for none.</param>
    /// <returns>Null when the joined file needs nothing done to it.</returns>
    public static Composite? Build(
        Project project,
        TimelineMap map,
        int width,
        int height,
        string? drawn,
        string? loudness,
        bool audioOnly)
    {
        var inputs = new List<string>();
        var graph = new List<string>();
        var sounds = new List<(string Label, bool Ducked, double DuckDb)>();
        var anySoloed = project.Tracks.Any(t => t.Soloed);
        var video = "[0:v]";
        var next = 1;

        // Lower tracks first, so a higher one is drawn over it.
        var placed = project.Overlays
            .Where(o => o.Enabled)
            .Select(o => (Item: o, Track: project.TrackOf(o.Track), Span: Span(o, map)))
            .Where(x => x.Track is not null && x.Span is { } s && s.End > s.Start)
            .Select(x => (x.Item, Track: x.Track!, Span: x.Span!.Value))
            .OrderBy(x => x.Track.Order)
            .ToList();

        foreach (var (item, track, (start, end)) in placed)
        {
            var length = end - start;
            var audible = !item.Muted && track.IsAudible(anySoloed);

            switch (item)
            {
                case BrollItem broll when project.SourceOf(broll.Source) is { } source:
                {
                    var picture = !audioOnly && !broll.Hidden;
                    var sound = audible && broll.GainDb is not null && source.AudioTracks.Count > 0;
                    if (!picture && !sound) break;

                    var index = next++;
                    if (broll.Loop) inputs.AddRange(["-stream_loop", "-1"]);
                    inputs.AddRange(["-ss", N(broll.SourceIn), "-i", MediaPaths.Resolve(project, source)]);

                    if (picture)
                    {
                        graph.Add($"[{index}:v]trim=duration={N(length)},setpts=PTS-STARTPTS+{N(start)}/TB,"
                                  + $"{Fit(broll.Fit, width, height)}[v{index}]");
                        graph.Add($"{video}[v{index}]overlay=enable='between(t,{N(start)},{N(end)})'"
                                  + $":eof_action=pass[o{index}]");
                        video = $"[o{index}]";
                    }

                    if (sound)
                    {
                        graph.Add(Sound(index, broll.AudioTrack, length, start, broll.GainDb!.Value, track, item));
                        sounds.Add(($"[a{index}]", false, 0));
                    }

                    break;
                }

                case GraphicItem graphic when !audioOnly && !graphic.Hidden
                                              && project.SourceOf(graphic.Source) is { } source:
                {
                    var index = next++;
                    if (source.Kind == SourceKind.Image) inputs.AddRange(["-loop", "1"]);
                    inputs.AddRange(["-i", MediaPaths.Resolve(project, source)]);

                    var (x, y) = graphic.Placement.Resolve();
                    var scaled = Math.Max(2, (int)Math.Round(width * graphic.Scale / 2) * 2);

                    graph.Add($"[{index}:v]trim=duration={N(length)},setpts=PTS-STARTPTS+{N(start)}/TB,"
                              + $"scale={scaled}:-2,format=rgba,colorchannelmixer=aa={N(Math.Clamp(graphic.Opacity, 0, 1))}"
                              + $"[v{index}]");
                    graph.Add($"{video}[v{index}]overlay=x='main_w*{N(x)}-overlay_w/2':y='main_h*{N(y)}-overlay_h/2'"
                              + $":enable='between(t,{N(start)},{N(end)})':eof_action=pass[o{index}]");
                    video = $"[o{index}]";
                    break;
                }

                case AudioItem audio when audible && project.SourceOf(audio.Source) is { AudioTracks.Count: > 0 } source:
                {
                    var index = next++;
                    inputs.AddRange(["-ss", N(audio.SourceIn), "-i", MediaPaths.Resolve(project, source)]);
                    graph.Add(Sound(index, audio.AudioTrack, length, start, audio.GainDb, track, item));
                    sounds.Add(($"[a{index}]", false, 0));
                    break;
                }

                case MusicItem music when audible && project.SourceOf(music.Source) is { } source:
                {
                    var index = next++;
                    inputs.AddRange(["-stream_loop", "-1", "-i", MediaPaths.Resolve(project, source)]);

                    var fades = new List<string>();
                    if (music.FadeIn > 0) fades.Add($"afade=t=in:st=0:d={N(music.FadeIn)}");
                    if (music.FadeOut > 0)
                    {
                        fades.Add($"afade=t=out:st={N(Math.Max(0, length - music.FadeOut))}:d={N(music.FadeOut)}");
                    }

                    graph.Add(Sound(index, 0, length, start, music.GainDb, track, item, fades));
                    sounds.Add(($"[a{index}]", music.DuckDb > 0, music.DuckDb));
                    break;
                }
            }
        }

        // The programme's own track: level, mute and solo. Its effects are
        // already in every segment.
        var programmeTrack = project.ProgrammeTrack;
        var programme = new List<string>();
        if (!programmeTrack.IsAudible(anySoloed)) programme.Add("volume=0");
        else if (programmeTrack.GainDb != 0) programme.Add($"volume={N(programmeTrack.GainDb)}dB");
        if (Balance(programmeTrack.Pan) is { } balance)
        {
            programme.Add("aformat=channel_layouts=stereo");
            programme.Add(balance);
        }

        var touched = video != "[0:v]" || sounds.Count > 0 || programme.Count > 0;
        if (!touched && drawn is null && loudness is null) return null;

        // Video out.
        string? videoOut = null;
        if (!audioOnly && (video != "[0:v]" || drawn is not null))
        {
            graph.Add($"{video}{drawn ?? "null"}[vout]");
            videoOut = "[vout]";
        }

        // Audio out: the programme, each sound, music ducked under the
        // programme, then loudness on the whole mix, so a master with a music
        // bed is normalised like one without.
        var ducked = sounds.Count(s => s.Ducked);
        graph.Add($"[0:a]{(programme.Count > 0 ? string.Join(',', programme) : "anull")}"
                  + (ducked > 0
                      ? $",asplit={ducked + 1}[prog]{string.Concat(Enumerable.Range(0, ducked).Select(k => $"[key{k}]"))}"
                      : "[prog]"));

        var mix = new List<string> { "[prog]" };
        var key = 0;

        foreach (var (label, isDucked, duckDb) in sounds)
        {
            if (!isDucked)
            {
                mix.Add(label);
                continue;
            }

            var under = $"[d{key}]";
            graph.Add($"{label}[key{key}]sidechaincompress=threshold=0.05:ratio={N(1 + duckDb / 3)}"
                      + $":attack=20:release=400{under}");
            mix.Add(under);
            key++;
        }

        var mixed = mix.Count == 1
            ? "[prog]"
            : $"{string.Concat(mix)}amix=inputs={mix.Count}:duration=first:normalize=0";

        graph.Add(mix.Count == 1
            ? $"[prog]{loudness ?? "anull"}[aout]"
            : $"{mixed}{(loudness is null ? string.Empty : $",{loudness}")}[aout]");

        return new Composite(inputs, string.Join(';', graph), videoOut, "[aout]");
    }

    /// <summary>
    /// One sound, cut to its length, treated by its track, and delayed to
    /// where it starts in the programme.
    /// </summary>
    private static string Sound(
        int index,
        int stream,
        double length,
        double start,
        double gainDb,
        Track track,
        OverlayItem item,
        IReadOnlyList<string>? fades = null)
    {
        var steps = new List<string> { $"atrim=duration={N(length)}", "asetpts=PTS-STARTPTS" };

        if (AudioEffectFilters.Build(track.Effects) is { Length: > 0 } effects) steps.Add(effects);
        if (AutomationFilters.Volume(item.Automation, length) is { Length: > 0 } automated) steps.Add(automated);

        var level = gainDb + track.GainDb;
        if (level != 0) steps.Add($"volume={N(level)}dB");

        if (fades is not null) steps.AddRange(fades);

        var delay = (long)Math.Round(start * 1000);
        if (delay > 0) steps.Add($"adelay=delays={delay}:all=1");

        // Mono or stereo in, stereo out, so every input to the mix agrees.
        steps.Add("aformat=sample_rates=48000:channel_layouts=stereo");
        if (Balance(track.Pan) is { } balance) steps.Add(balance);

        return $"[{index}:a:{stream}]{string.Join(',', steps)}[a{index}]";
    }

    /// <summary>The far side turned down, nothing boosted; null at centre.</summary>
    private static string? Balance(double pan)
    {
        if (Math.Abs(pan) < 0.005) return null;

        var (left, right) = Panning.Gains(Math.Clamp(pan, -1, 1));
        return $"pan=stereo|c0={N(left)}*c0|c1={N(right)}*c1";
    }

    /// <summary>Where an item sits in the programme; an unanchored one covers all of it.</summary>
    private static (double Start, double End)? Span(OverlayItem item, TimelineMap map)
    {
        if (item.Start.Element.IsUnset) return (0, map.Duration);

        if (map.ResolveAnchor(item.Start) is not { } start) return null;

        var end = item.End is { } anchor ? map.ResolveAnchor(anchor) : start + (item.Length ?? 0);

        return end is { } e ? (start, Math.Min(e, map.Duration)) : null;
    }

    /// <summary>B-roll fills the frame or fits inside it, like a segment does.</summary>
    private static string Fit(FitMode fit, int width, int height) => fit == FitMode.Fill
        ? $"scale={width}:{height}:force_original_aspect_ratio=increase,crop={width}:{height},setsar=1"
        : $"scale={width}:{height}:force_original_aspect_ratio=decrease,"
          + $"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:color=black,setsar=1";

    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <param name="Inputs">Arguments to add after the joined file's <c>-i</c>.</param>
/// <param name="Video">The label to map for picture, or null to map the joined picture as it is.</param>
public sealed record Composite(IReadOnlyList<string> Inputs, string Graph, string? Video, string Audio);
