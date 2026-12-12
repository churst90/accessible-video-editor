using AccessibleVideoEditor.Core.Images;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Platform;
using AccessibleVideoEditor.Core.Streaming;
using AccessibleVideoEditor.Core.Timeline;
using AccessibleVideoEditor.Engine;
using AccessibleVideoEditor.Vision;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// The real runner, against programs every machine running these tests has.
/// Everything else in this file uses the fake; this is the one place the
/// actual process handling is exercised.
/// </summary>
public class SystemProcessRunnerTests
{
    /// <summary>The same script for sh and for PowerShell, whichever this machine has.</summary>
    private static ProcessRequest Shell(string sh, string powershell) =>
        OperatingSystem.IsWindows()
            ? new("powershell", ["-NoProfile", "-NonInteractive", "-Command", powershell])
            : new("/bin/sh", ["-c", sh]);

    [Fact]
    public async Task Output_and_errors_come_back_separately_with_the_exit_code()
    {
        var result = await SystemProcessRunner.Default.RunAsync(Shell(
            "echo out; echo oops >&2; exit 3",
            "[Console]::Out.WriteLine('out'); [Console]::Error.WriteLine('oops'); exit 3"));

        Assert.Equal(3, result.ExitCode);
        Assert.False(result.Succeeded);
        Assert.Equal("out", result.StandardOutput.Trim());
        Assert.Equal("oops", result.StandardError.Trim());
    }

    [Fact]
    public async Task Output_is_bytes_not_text_so_pixels_survive()
    {
        var result = await SystemProcessRunner.Default.RunAsync(Shell(
            "printf '\\377\\000\\200'",
            "$o = [Console]::OpenStandardOutput(); $o.Write([byte[]](255, 0, 128), 0, 3); $o.Flush()"));

        Assert.Equal(new byte[] { 0xFF, 0x00, 0x80 }, result.Output);
    }

    [Fact]
    public async Task A_program_that_is_not_installed_throws_rather_than_returning_a_code()
    {
        await Assert.ThrowsAnyAsync<Exception>(() =>
            SystemProcessRunner.Default.RunAsync(new ProcessRequest("/no/such/program", [])));
    }

    [Fact]
    public async Task Cancelling_stops_the_program_instead_of_leaving_it_running()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var started = DateTime.UtcNow;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SystemProcessRunner.Default.RunAsync(Shell("sleep 30", "Start-Sleep 30"), cancel.Token));

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_long_running_process_can_be_told_to_finish_through_its_input()
    {
        using var process = SystemProcessRunner.Default.Start(
            Shell("read line; echo got $line", "'got ' + [Console]::In.ReadLine()") with { RedirectInput = true });

        await process.StandardInput.WriteLineAsync("q");
        await process.StandardInput.FlushAsync();
        await process.WaitForExitAsync();

        Assert.True(process.HasExited);
        Assert.Equal(0, process.ExitCode);
        Assert.Contains("got q", await new StreamReader(process.StandardOutput).ReadToEndAsync());
    }

    [Fact]
    public void Killing_a_running_process_ends_it_and_killing_it_again_is_harmless()
    {
        using var process = SystemProcessRunner.Default.Start(Shell("sleep 30", "Start-Sleep 30"));

        process.Kill();

        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(5)));

        process.Kill();
    }
}

public class FfmpegProbeTests
{
    private const string ThreeTrackFile = """
        {
          "streams": [
            { "codec_type": "video", "width": 1920, "height": 1080, "r_frame_rate": "30000/1001" },
            { "codec_type": "audio", "channels": 2 },
            { "codec_type": "audio", "channels": 1 },
            { "codec_type": "audio", "channels": 2 }
          ],
          "format": { "duration": "62.5" }
        }
        """;

    [Fact]
    public async Task A_recording_is_read_back_with_its_size_rate_and_named_audio_tracks()
    {
        var runner = new FakeProcessRunner().Printing(ThreeTrackFile);

        var source = await new FfmpegProbe(runner: runner).ProbeAsync("/media/take 1.mkv");

        Assert.Equal(62.5, source.Duration);
        Assert.Equal(1920, source.Width);
        Assert.Equal(1080, source.Height);
        Assert.Equal(29.97, source.Fps, 2);

        // record-screen.sh's order is what lets the UI say "microphone".
        Assert.Equal(["mix", "microphone", "system audio"], source.AudioTracks.Select(t => t.Label));
        Assert.Equal([2, 1, 2], source.AudioTracks.Select(t => t.Channels));
    }

    [Fact]
    public async Task The_path_goes_to_ffprobe_as_one_argument_even_with_a_space_in_it()
    {
        var runner = new FakeProcessRunner().Printing(ThreeTrackFile);

        await new FfmpegProbe("/opt/ffprobe", runner).ProbeAsync("/media/take 1.mkv");

        var request = runner.Single;

        Assert.Equal("/opt/ffprobe", request.FileName);
        Assert.Equal("/media/take 1.mkv", request.Arguments[^1]);
        Assert.Equal("json", FakeProcessRunner.ValueOf(request, "-print_format"));
        Assert.Contains("-show_streams", request.Arguments);
    }

    [Fact]
    public async Task A_single_audio_track_is_not_labelled_as_a_mix_of_anything()
    {
        var runner = new FakeProcessRunner().Printing(
            """{ "streams": [ { "codec_type": "audio", "channels": 2 } ], "format": { "duration": "3" } }""");

        var source = await new FfmpegProbe(runner: runner).ProbeAsync("voice.wav");

        Assert.Null(Assert.Single(source.AudioTracks).Label);
        Assert.Equal(0, source.Width);
    }

    [Fact]
    public async Task A_file_ffprobe_rejects_is_reported_with_its_reason()
    {
        var runner = new FakeProcessRunner().Printing(
            standardError: "  moov atom not found  \n", exitCode: 1);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new FfmpegProbe(runner: runner).ProbeAsync("broken.mp4"));

        Assert.Equal("ffprobe failed: moov atom not found", error.Message);
    }
}

public class QualityAnalyserProcessTests
{
    private const string Measurements =
        "lavfi.signalstats.YAVG=40\nlavfi.signalstats.YLOW=40\nlavfi.signalstats.YHIGH=200\n"
        + "lavfi.signalstats.UAVG=128\nlavfi.signalstats.VAVG=128\nlavfi.signalstats.SATAVG=40\n"
        + "I:         -18 LUFS\nPeak_level: -6\nNoise_floor: -60\n";

    [Fact]
    public async Task The_measurement_window_is_passed_to_ffmpeg_and_its_stderr_is_judged()
    {
        // ffmpeg prints its measurements on stderr; reading stdout would find nothing.
        var runner = new FakeProcessRunner().Printing(standardError: Measurements);

        var report = await new QualityAnalyser(runner: runner).AnalyseAsync("/media/take1.mkv", 12.5, 3);

        var request = runner.Single;

        Assert.Equal("ffmpeg", request.FileName);
        Assert.Equal("12.5", FakeProcessRunner.ValueOf(request, "-ss"));
        Assert.Equal("3", FakeProcessRunner.ValueOf(request, "-t"));
        Assert.Equal("/media/take1.mkv", FakeProcessRunner.ValueOf(request, "-i"));

        Assert.Equal("take1.mkv", report.Name);
        Assert.Contains(report.Findings, f => f.StartsWith("under-exposed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_file_ffmpeg_cannot_read_is_an_error_not_a_clean_bill_of_health()
    {
        // With no measurements there are no findings, and no findings reads as
        // "looks and sounds fine". That is the wrong thing to say about a file
        // that never opened.
        var runner = new FakeProcessRunner().Printing(
            standardError: "missing.mkv: No such file or directory\n", exitCode: 1);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new QualityAnalyser(runner: runner).AnalyseAsync("missing.mkv"));

        Assert.Contains("No such file or directory", error.Message);
    }
}

public class LevelReaderProcessTests
{
    private static byte[] Window(short sample)
    {
        // Twenty readings a second at 48 kHz mono: 2400 samples, two bytes each.
        var bytes = new byte[2400 * 2];

        for (var i = 0; i < 2400; i++)
        {
            bytes[i * 2] = (byte)(sample & 0xFF);
            bytes[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        return bytes;
    }

    private static List<double> Collect(FakeRunningProcess process, out string? error)
    {
        var runner = new FakeProcessRunner();
        runner.ToStart.Enqueue(process);

        var levels = new List<double>();
        string? failure = null;

        using var reader = new LevelReader(runner);
        reader.Start("alsa_input.usb", level => { lock (levels) levels.Add(level); }, e => failure = e);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            lock (levels) if (levels.Count >= 2) break;
            Thread.Sleep(10);
        }

        Assert.Equal("parec", runner.Single.FileName);
        Assert.Equal("alsa_input.usb", FakeProcessRunner.ValueOf(runner.Single, "--device"));
        Assert.Equal("s16le", FakeProcessRunner.ValueOf(runner.Single, "--format"));

        error = failure;

        lock (levels) return [.. levels];
    }

    [Fact]
    public void Loud_and_silent_blocks_read_as_loud_and_silent()
    {
        var process = new FakeRunningProcess([.. Window(16384), .. Window(0)]);

        var levels = Collect(process, out var error);

        Assert.Null(error);
        Assert.Equal(-6.02, levels[0], 1);
        Assert.Equal(-100, levels[1]);
    }

    [Fact]
    public void Stopping_ends_the_capture_so_the_microphone_is_not_left_open()
    {
        var process = new FakeRunningProcess([]);
        var runner = new FakeProcessRunner();
        runner.ToStart.Enqueue(process);

        using var reader = new LevelReader(runner);
        reader.Start("mic", _ => { }, _ => { });

        Assert.True(reader.IsRunning || process.HasExited);

        reader.Stop();

        Assert.True(process.WasKilled || process.HasExited);
        Assert.False(reader.IsRunning);
    }

    [Fact]
    public void A_missing_parec_is_reported_instead_of_throwing()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new FileNotFoundException("parec not found") };
        string? error = null;

        using var reader = new LevelReader(runner);
        reader.Start("mic", _ => { }, e => error = e);

        Assert.Equal("could not open the input: parec not found", error);
        Assert.False(reader.IsRunning);
    }
}

public class FrameDescriberProcessTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-frames-{Guid.NewGuid():N}");

    public FrameDescriberProcessTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>A file standing in for the claude executable, so IsAvailable is satisfied.</summary>
    private string Claude()
    {
        var path = Path.Combine(_directory, "claude");
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private string Frame()
    {
        var path = Path.Combine(_directory, "frame.jpg");
        File.WriteAllText(path, "jpeg");
        return path;
    }

    [Fact]
    public async Task The_frame_is_described_by_asking_claude_to_read_that_exact_file()
    {
        var runner = new FakeProcessRunner().Printing("- Slightly off-centre.\n\n- Window behind you is blown out.\n");
        var frame = Frame();
        var claude = Claude();

        var text = await new FrameDescriber(claudePath: claude, runner: runner).DescribeAsync(frame);

        var request = runner.Single;

        Assert.Equal(claude, request.FileName);
        Assert.Equal("-p", request.Arguments[0]);
        Assert.StartsWith($"Read the image at {frame}.", request.Arguments[1], StringComparison.Ordinal);
        Assert.Equal("Slightly off-centre. Window behind you is blown out.", text);
    }

    [Fact]
    public async Task A_failing_claude_is_spoken_with_its_reason_not_swallowed()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "not logged in\n", exitCode: 1);

        var text = await new FrameDescriber(claudePath: Claude(), runner: runner).DescribeAsync(Frame());

        Assert.Equal("describing the frame failed: not logged in", text);
    }

    [Fact]
    public async Task A_reply_with_nothing_in_it_says_so()
    {
        var runner = new FakeProcessRunner().Printing("\n  \n");

        var text = await new FrameDescriber(claudePath: Claude(), runner: runner).DescribeAsync(Frame());

        Assert.Equal("nothing came back", text);
    }

    [Fact]
    public async Task A_command_that_cannot_be_started_is_reported_not_thrown()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new InvalidOperationException("permission denied") };

        var text = await new FrameDescriber(claudePath: Claude(), runner: runner).DescribeAsync(Frame());

        Assert.Equal("describing the frame failed: permission denied", text);
    }

    [Fact]
    public async Task Nothing_is_launched_for_a_frame_that_does_not_exist()
    {
        var runner = new FakeProcessRunner();

        var text = await new FrameDescriber(claudePath: Claude(), runner: runner)
            .DescribeAsync(Path.Combine(_directory, "gone.jpg"));

        Assert.Equal("there is no frame to describe", text);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task Extracting_a_frame_seeks_before_opening_and_returns_the_new_file()
    {
        var output = Path.Combine(_directory, "new.jpg");

        var runner = new FakeProcessRunner().Returning(request =>
        {
            File.WriteAllText(request.Arguments[^1], "jpeg");
            return new ProcessResult(0);
        });

        var extracted = await new FrameDescriber(runner: runner).ExtractFrameAsync("/media/a.mkv", 12.3456, output);

        var request = runner.Single;

        Assert.Equal(output, extracted);
        Assert.Equal("12.346", FakeProcessRunner.ValueOf(request, "-ss"));

        // -ss before -i is what makes the seek fast.
        Assert.True(request.Arguments.ToList().IndexOf("-ss") < request.Arguments.ToList().IndexOf("-i"));
    }

    [Fact]
    public async Task A_failed_extraction_does_not_hand_back_the_stale_frame_that_was_already_there()
    {
        var output = Frame();

        var runner = new FakeProcessRunner().Printing(standardError: "Invalid data found", exitCode: 1);

        var extracted = await new FrameDescriber(runner: runner).ExtractFrameAsync("/media/a.mkv", 1, output);

        Assert.Null(extracted);
    }
}

public class ShotDescriberProcessTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-shots-{Guid.NewGuid():N}");

    public ShotDescriberProcessTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Claude()
    {
        var path = Path.Combine(_directory, "claude");
        File.WriteAllText(path, string.Empty);
        return path;
    }

    [Fact]
    public async Task Cuts_come_from_ffmpegs_scene_score_and_always_include_the_opening()
    {
        var runner = new FakeProcessRunner().Printing(standardError:
            "[Parsed_showinfo_1] n:0 pts:1 pts_time:0.2 pos:1\n"        // too close to the start
            + "[Parsed_showinfo_1] n:1 pts:2 pts_time:8.5 pos:2\n"
            + "[Parsed_showinfo_1] n:2 pts:3 pts_time:3.25 pos:3\n"       // out of order
            + "[Parsed_showinfo_1] n:3 pts:4 pts_time:8.5 pos:4\n");      // reported twice

        var times = await new ShotDescriber(_directory, runner: runner).DetectShotsAsync("/media/a.mkv", 0.4);

        Assert.Equal([0, 3.25, 8.5], times);
        Assert.Contains("gt(scene,0.4)", FakeProcessRunner.ValueOf(runner.Single, "-filter:v"));
    }

    [Fact]
    public async Task With_no_ffmpeg_an_unbroken_take_is_one_shot_rather_than_an_error()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new FileNotFoundException() };

        var times = await new ShotDescriber(_directory, runner: runner).DetectShotsAsync("/media/a.mkv");

        Assert.Equal([0.0], times);
    }

    [Fact]
    public async Task Each_shot_is_framed_then_described_and_split_into_label_and_detail()
    {
        var runner = new FakeProcessRunner().Returning(request =>
        {
            if (request.FileName == "ffmpeg")
            {
                File.WriteAllText(request.Arguments[^1], "jpeg");
                return new ProcessResult(0);
            }

            return new ProcessResult(0, "LABEL: Host, close-up\nThey are smiling at the camera.\n");
        });

        var progress = new List<(int, int)>();

        var shots = await new ShotDescriber(_directory, claudePath: Claude(), runner: runner)
            .DescribeShotsAsync("/media/a.mkv", [0, 10], 20, (done, total) => progress.Add((done, total)));

        Assert.Equal(2, shots.Count);
        Assert.Equal("Host, close-up", shots[0].Label);
        Assert.Equal("They are smiling at the camera.", shots[0].Detail);
        Assert.Equal(10, shots[0].Until);
        Assert.Equal(20, shots[1].Until);
        Assert.Equal([(1, 2), (2, 2)], progress);

        // The frame is taken just inside the shot, not on the cut.
        var framing = runner.Requests.Where(r => r.FileName == "ffmpeg").ToList();
        Assert.Equal("0.25", FakeProcessRunner.ValueOf(framing[0], "-ss"));
        Assert.Equal("10.25", FakeProcessRunner.ValueOf(framing[1], "-ss"));

        // And claude was pointed at the frame ffmpeg wrote.
        var asked = runner.Requests.First(r => r.FileName != "ffmpeg");
        Assert.Contains(framing[0].Arguments[^1], asked.Arguments[1], StringComparison.Ordinal);

        // Temporary frames are cleaned up.
        Assert.All(framing, r => Assert.False(File.Exists(r.Arguments[^1])));
    }

    [Fact]
    public async Task A_shot_claude_fails_on_still_gets_a_label_so_the_announcement_is_never_blank()
    {
        var runner = new FakeProcessRunner().Returning(request =>
        {
            if (request.FileName == "ffmpeg")
            {
                File.WriteAllText(request.Arguments[^1], "jpeg");
                return new ProcessResult(0);
            }

            return new ProcessResult(1, standardError: "rate limited");
        });

        var shots = await new ShotDescriber(_directory, claudePath: Claude(), runner: runner)
            .DescribeShotsAsync("/media/a.mkv", [0], 5);

        var shot = Assert.Single(shots);

        Assert.Contains("not described", shot.Label, StringComparison.Ordinal);
        Assert.Equal(string.Empty, shot.Detail);
    }
}

public class FfmpegRenderEngineProcessTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ave-render-{Guid.NewGuid():N}");

    public FfmpegRenderEngineProcessTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private Project OneSegment()
    {
        var project = Project.CreateDefault("render");
        project.RootPath = _root;
        project.Settings.SpanPadIn = 0;
        project.Settings.SpanPadOut = 0;
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;

        var source = new Source { Id = Ids.NewSource(), Path = "take1.mkv", Duration = 60 };
        project.Sources.Add(source);

        project.Spine.Add(new SpanElement
        {
            Id = Ids.NewElement(),
            Source = source.Id,
            SourceIn = 10,
            SourceOut = 15,
            Text = "hello there",
        });

        return project;
    }

    /// <summary>An ffmpeg that succeeds and writes whatever it was asked to write.</summary>
    private static FakeProcessRunner WorkingFfmpeg() =>
        new FakeProcessRunner().Returning(request =>
        {
            var output = request.Arguments[^1];

            if (Path.IsPathRooted(output) && !output.EndsWith(".txt", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllText(output, "media");
            }

            return new ProcessResult(0);
        });

    [Fact]
    public async Task A_draft_cuts_each_segment_from_its_source_then_joins_and_copies_it_into_place()
    {
        var runner = WorkingFfmpeg();

        var output = await new FfmpegRenderEngine("/opt/ffmpeg", runner)
            .RenderAsync(OneSegment(), RenderQuality.Draft);

        Assert.All(runner.Requests, r => Assert.Equal("/opt/ffmpeg", r.FileName));
        Assert.Equal(2, runner.Requests.Count);

        // The relative source path is resolved against the project root.
        var segment = runner.Requests[0];
        Assert.Contains(Path.Combine(_root, "take1.mkv"), segment.Arguments);
        Assert.StartsWith(Path.Combine(_root, "work", "cache", "draft"), segment.Arguments[^1], StringComparison.Ordinal);

        var join = runner.Requests.First(r => r.Arguments.Contains("concat"));
        Assert.Equal("copy", FakeProcessRunner.ValueOf(join, "-c"));

        // With no overlays, music or loudness to add the joined file is simply
        // copied into place, so there is no third ffmpeg run.
        Assert.Equal(Path.Combine(_root, "out", "draft.mp4"), output.Path);
        Assert.True(File.Exists(output.Path));
    }

    [Fact]
    public async Task A_second_render_of_an_unchanged_project_does_not_run_the_segment_again()
    {
        var runner = WorkingFfmpeg();
        var engine = new FfmpegRenderEngine(runner: runner);
        var project = OneSegment();

        await engine.RenderAsync(project, RenderQuality.Draft);
        var first = runner.Requests.Count;

        runner.Requests.Clear();
        await engine.RenderAsync(project, RenderQuality.Draft);

        // The cache is what makes changing one line re-render one line.
        Assert.Equal(first - 1, runner.Requests.Count);
        Assert.DoesNotContain(runner.Requests, r => r.Arguments.Contains("take1.mkv")
            || r.Arguments.Contains(Path.Combine(_root, "take1.mkv")));
    }

    [Fact]
    public async Task A_failing_ffmpeg_stops_the_render_and_says_why_in_its_last_line()
    {
        var runner = new FakeProcessRunner().Printing(
            standardError: "Input #0, matroska\nUnknown encoder 'libx264'\n\n", exitCode: 1);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new FfmpegRenderEngine(runner: runner).RenderAsync(OneSegment(), RenderQuality.Draft));

        Assert.Equal("ffmpeg failed: Unknown encoder 'libx264'", error.Message);

        // Nothing after the failed segment was attempted.
        Assert.Single(runner.Requests);
    }

    [Fact]
    public async Task An_empty_project_is_refused_before_ffmpeg_is_started()
    {
        var runner = new FakeProcessRunner();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new FfmpegRenderEngine(runner: runner).RenderAsync(Project.CreateDefault("empty"), RenderQuality.Draft));

        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task Review_frames_are_taken_from_the_middle_of_each_segment_of_the_draft()
    {
        var runner = WorkingFfmpeg();
        var engine = new FfmpegRenderEngine(runner: runner);
        var project = OneSegment();

        var draft = await engine.RenderAsync(project, RenderQuality.Draft);
        runner.Requests.Clear();

        var frames = await engine.ExtractFramesAsync(project, draft);

        var frame = Assert.Single(frames);
        var request = runner.Single;

        Assert.Equal(draft.Path, FakeProcessRunner.ValueOf(request, "-i"));
        Assert.Equal("2.5", FakeProcessRunner.ValueOf(request, "-ss"));
        Assert.Equal(frame.Path, request.Arguments[^1]);
        Assert.Equal(2.5, frame.ProgrammeTime);
    }

    [Fact]
    public async Task An_audio_render_drops_the_picture_and_writes_an_m4a_beside_the_draft()
    {
        var runner = WorkingFfmpeg();

        var output = await new FfmpegRenderEngine(runner: runner).RenderAudioAsync(OneSegment());

        var last = runner.Requests[^1];

        Assert.EndsWith("draft.m4a", output.Path, StringComparison.Ordinal);
        Assert.Contains("-vn", last.Arguments);
        Assert.Equal(output.Path, last.Arguments[^1]);
    }
}

public class WaveformExtractorProcessTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-wave-{Guid.NewGuid():N}");

    public WaveformExtractorProcessTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private Source Media()
    {
        var path = Path.Combine(_directory, "take1.mkv");
        File.WriteAllText(path, "media");

        return new Source { Id = Ids.NewSource(), Path = path };
    }

    /// <summary>One second at 8 kHz: half of it loud, half of it silent.</summary>
    private static byte[] OneSecond()
    {
        var samples = new short[8000];

        for (var i = 0; i < 4000; i++) samples[i] = 20000;

        var bytes = new byte[samples.Length * 2];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    [Fact]
    public async Task Peaks_are_built_from_the_decoded_samples_and_ffmpeg_is_asked_for_mono_8k()
    {
        var runner = new FakeProcessRunner().Returning(new ProcessResult(0, OneSecond(), string.Empty));
        var source = Media();

        var data = await new WaveformExtractor(_directory, runner: runner).LoadAsync(source);

        Assert.NotNull(data);
        Assert.Equal(1.0, data.Duration);
        Assert.True(data.Peaks[10] > 0.5f);
        Assert.Equal(0f, data.Peaks[^1]);

        var request = runner.Single;

        Assert.Equal("1", FakeProcessRunner.ValueOf(request, "-ac"));
        Assert.Equal("8000", FakeProcessRunner.ValueOf(request, "-ar"));
        Assert.Equal("s16le", FakeProcessRunner.ValueOf(request, "-f"));
        Assert.Equal(source.Path, FakeProcessRunner.ValueOf(request, "-i"));
    }

    [Fact]
    public async Task A_second_load_comes_from_disk_and_does_not_run_ffmpeg_again()
    {
        var first = new FakeProcessRunner().Returning(new ProcessResult(0, OneSecond(), string.Empty));
        var source = Media();

        var drawn = await new WaveformExtractor(_directory, runner: first).LoadAsync(source);

        // A new extractor, as after restarting the application.
        var second = new FakeProcessRunner();
        var reloaded = await new WaveformExtractor(_directory, runner: second).LoadAsync(source);

        Assert.Empty(second.Requests);
        Assert.NotNull(reloaded);
        Assert.Equal(drawn!.Peaks.Count, reloaded.Peaks.Count);
    }

    [Fact]
    public async Task A_failed_decode_draws_nothing_and_caches_nothing()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "no audio", exitCode: 1);

        var data = await new WaveformExtractor(_directory, runner: runner).LoadAsync(Media());

        Assert.Null(data);
        Assert.Empty(Directory.GetFiles(_directory, "*.peaks"));
    }

    [Fact]
    public async Task A_missing_ffmpeg_is_not_an_error_the_editor_has_to_hear_about()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new FileNotFoundException() };

        Assert.Null(await new WaveformExtractor(_directory, runner: runner).LoadAsync(Media()));
    }
}

public class ImageIoProcessTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-imageio-{Guid.NewGuid():N}");

    public ImageIoProcessTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Picture()
    {
        var path = Path.Combine(_directory, "scan.png");
        File.WriteAllText(path, "png");
        return path;
    }

    [Fact]
    public async Task A_grey_copy_takes_its_height_from_how_much_data_came_back()
    {
        // 4 wide, scaled to keep the aspect ratio: 12 bytes is 3 rows.
        var runner = new FakeProcessRunner().Returning(new ProcessResult(0, new byte[12], string.Empty));

        var raster = await new ImageIo(runner: runner).DecodeAsync(Picture(), width: 4);

        Assert.NotNull(raster);
        Assert.Equal(4, raster.Width);
        Assert.Equal(3, raster.Height);
        Assert.Contains("scale=4:-1", FakeProcessRunner.ValueOf(runner.Single, "-vf"));
    }

    [Fact]
    public async Task A_picture_ffmpeg_could_not_decode_is_no_raster()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "Invalid data", exitCode: 1);

        Assert.Null(await new ImageIo(runner: runner).DecodeAsync(Picture()));
        Assert.Null(await new ImageIo(runner: runner).DecodeColourAsync(Picture()));
    }

    [Fact]
    public async Task A_picture_that_is_not_on_disk_never_starts_a_process()
    {
        var runner = new FakeProcessRunner();

        Assert.Null(await new ImageIo(runner: runner).DecodeAsync(Path.Combine(_directory, "gone.png")));
        Assert.Null(await new ImageIo(runner: runner).ProbeAsync(Path.Combine(_directory, "gone.png")));
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task A_colour_sample_is_one_pixel_of_the_real_image()
    {
        var runner = new FakeProcessRunner().Returning(new ProcessResult(0, [200, 100, 50], string.Empty));

        var colour = await new ImageIo(runner: runner).SampleAsync(Picture(), 17, 23);

        Assert.Equal(((byte)200, (byte)100, (byte)50), colour);
        Assert.Equal("crop=1:1:17:23", FakeProcessRunner.ValueOf(runner.Single, "-vf"));
    }

    [Fact]
    public async Task A_sample_that_comes_back_short_is_no_colour()
    {
        var runner = new FakeProcessRunner().Returning(new ProcessResult(0, [200], string.Empty));

        Assert.Null(await new ImageIo(runner: runner).SampleAsync(Picture(), 0, 0));
    }

    [Fact]
    public async Task A_probe_reads_the_size_from_ffprobes_json()
    {
        var runner = new FakeProcessRunner().Printing("""{ "streams": [ { "width": 3000, "height": 2000 } ] }""");

        var facts = await new ImageIo(ffprobePath: "/opt/ffprobe", runner: runner).ProbeAsync(Picture());

        Assert.Equal(3000, facts?.Width);
        Assert.Equal(2000, facts?.Height);
        Assert.Equal("/opt/ffprobe", runner.Single.FileName);
    }

    [Fact]
    public async Task A_probe_of_something_that_is_not_a_picture_is_null_not_a_crash()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "Invalid data", exitCode: 1);

        Assert.Null(await new ImageIo(runner: runner).ProbeAsync(Picture()));
    }

    [Fact]
    public async Task A_failed_export_reports_the_first_line_ffmpeg_said()
    {
        var runner = new FakeProcessRunner().Printing(
            standardError: "\nUnable to open the output\nsecond line\n", exitCode: 1);

        var message = await new ImageIo(runner: runner).ExportAsync(
            ImageDocument.Open(Picture(), 100, 100), Path.Combine(_directory, "out.png"));

        Assert.Equal("export failed: Unable to open the output", message);
    }

    [Fact]
    public async Task An_export_that_cannot_start_ffmpeg_says_so_and_leaves_no_overlay_behind()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new FileNotFoundException("ffmpeg not found") };

        var document = ImageDocument.Open(Picture(), 100, 100);
        document.Shapes.Add(ShapeLanguage.Parse("fill navy")!);

        var message = await new ImageIo(runner: runner).ExportAsync(document, Path.Combine(_directory, "out.png"));

        Assert.Equal("export failed: ffmpeg not found", message);

        // This export's own overlay, not every overlay in the temp folder:
        // other image tests running alongside make and delete theirs there.
        var overlay = Assert.Single(runner.Single.Arguments, a => a.Contains("videoedit-overlay-", StringComparison.Ordinal));
        Assert.False(File.Exists(overlay), $"{overlay} was left behind");
    }
}

public class RecorderProcessTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-record-{Guid.NewGuid():N}");

    public RecorderProcessTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static readonly CaptureDevice Microphone =
        new("alsa_input.usb", "USB microphone", CaptureDeviceKind.Microphone);

    private static readonly CaptureDevice Camera =
        new("/dev/video0", "Webcam", CaptureDeviceKind.Camera);

    [Fact]
    public async Task A_healthy_microphone_passes_the_signal_check_with_its_level()
    {
        var runner = new FakeProcessRunner().Printing(
            standardError: "[Parsed_volumedetect_0] mean_volume: -21.4 dB\n[Parsed_volumedetect_0] max_volume: -6.0 dB\n");

        var check = await new Recorder(runner: runner).CheckSignalAsync(Microphone);

        Assert.True(check.Ok);
        Assert.Equal(-21.4, check.LevelDb);
        Assert.Equal(Recorder.MicrophoneProbeArguments(Microphone.Id), runner.Single.Arguments);
    }

    [Fact]
    public async Task A_muted_microphone_fails_the_check_so_an_hour_of_silence_is_not_recorded()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "mean_volume: -91.0 dB\nmax_volume: -80.0 dB\n");

        var check = await new Recorder(runner: runner).CheckSignalAsync(Microphone);

        Assert.False(check.Ok);
        Assert.Contains("silent", check.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_camera_is_probed_with_the_camera_arguments_not_the_microphone_ones()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "frame=1");

        var check = await new Recorder(runner: runner).CheckSignalAsync(Camera);

        Assert.True(check.Ok);
        Assert.Equal(Recorder.CameraProbeArguments(Camera.Id), runner.Single.Arguments);
    }

    [Fact]
    public async Task A_device_ffmpeg_could_not_open_fails_with_ffmpegs_last_word_on_it()
    {
        var runner = new FakeProcessRunner().Printing(
            standardError: "Opening input\n/dev/video0: Device or resource busy\n", exitCode: 1);

        var check = await new Recorder(runner: runner).CheckSignalAsync(Camera);

        Assert.False(check.Ok);
        Assert.Equal("Webcam could not be opened: /dev/video0: Device or resource busy", check.Message);
    }

    [Fact]
    public async Task A_missing_ffmpeg_fails_the_check_rather_than_throwing()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new FileNotFoundException("ffmpeg not found") };

        var check = await new Recorder(runner: runner).CheckSignalAsync(Microphone);

        Assert.False(check.Ok);
        Assert.Contains("ffmpeg not found", check.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stopping_a_recording_asks_ffmpeg_to_quit_rather_than_killing_it()
    {
        var output = Path.Combine(_directory, "sub", "take.m4a");
        var runner = new FakeProcessRunner();

        var session = new Recorder(runner: runner).Start(Microphone, output, null);

        var request = runner.Single;

        // Standard input is how ffmpeg is told to close the container properly.
        Assert.True(request.RedirectInput);
        Assert.Equal(Recorder.MicrophoneArguments(Microphone.Id, output), request.Arguments);
        Assert.True(Directory.Exists(Path.GetDirectoryName(output)));
        Assert.True(session.IsRunning);

        File.WriteAllText(output, "audio");

        var finished = await session.StopAsync();

        var process = Assert.Single(runner.Started);

        Assert.Equal("q", process.Written);
        Assert.False(process.WasKilled);
        Assert.Equal(output, finished);
    }

    [Fact]
    public async Task A_take_that_wrote_nothing_is_reported_as_no_file()
    {
        var output = Path.Combine(_directory, "take.m4a");
        var runner = new FakeProcessRunner();

        var session = new Recorder(runner: runner).Start(Microphone, output, null);

        Assert.Null(await session.StopAsync());
    }
}

public class StreamEncoderProcessTests
{
    private static EncoderSettings Settings => new(1280, 720, 30, 3000, 128, 2, "test");

    [Fact]
    public async Task An_encoder_that_dies_at_once_says_why_and_never_goes_live()
    {
        var runner = new FakeProcessRunner();
        var dead = new FakeRunningProcess("rtmp://live.example/app: Connection refused\n");
        dead.Finish(1);
        runner.ToStart.Enqueue(dead);

        var setup = StreamSetup.Starter();

        var message = await new StreamEncoder(runner: runner).StartAsync(setup, setup.Live!, Settings);

        Assert.Equal("the stream did not start: rtmp://live.example/app: Connection refused", message);
        Assert.False(setup.IsLive);
    }

    [Fact]
    public async Task A_running_encoder_is_live_reports_its_statistics_and_is_killed_to_stop()
    {
        var runner = new FakeProcessRunner();

        var running = new FakeRunningProcess(
            "frame=  300 fps= 30 q=28.0 size=1024kB time=00:00:10.00 bitrate=3000.0kbits/s dup=0 drop=4 speed=1x\n");
        runner.ToStart.Enqueue(running);

        var setup = StreamSetup.Starter();
        var encoder = new StreamEncoder(runner: runner);

        var seen = new TaskCompletionSource<StreamStats>();
        encoder.Progress += stats => seen.TrySetResult(stats);

        var message = await encoder.StartAsync(setup, setup.Live!, Settings);

        Assert.StartsWith("going live to", message, StringComparison.Ordinal);
        Assert.True(setup.IsLive);
        Assert.True(encoder.IsRunning);

        var stats = await seen.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(4, stats.Dropped);
        Assert.Equal(300, stats.Frames);

        Assert.Equal("stopped streaming", encoder.Stop(setup));
        Assert.True(running.WasKilled);
        Assert.False(setup.IsLive);
    }

    [Fact]
    public async Task Starting_while_already_streaming_does_not_launch_a_second_encoder()
    {
        var runner = new FakeProcessRunner();
        runner.ToStart.Enqueue(new FakeRunningProcess(string.Empty));

        var setup = StreamSetup.Starter();
        var encoder = new StreamEncoder(runner: runner);

        await encoder.StartAsync(setup, setup.Live!, Settings);

        Assert.Equal("already streaming", await encoder.StartAsync(setup, setup.Live!, Settings));
        Assert.Single(runner.Started);

        encoder.Stop(setup);
    }

    [Fact]
    public async Task An_encoder_that_cannot_be_launched_is_a_sentence_not_an_exception()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new FileNotFoundException("ffmpeg not found") };
        var setup = StreamSetup.Starter();

        var message = await new StreamEncoder(runner: runner).StartAsync(setup, setup.Live!, Settings);

        Assert.Equal("the stream did not start: ffmpeg not found", message);
    }
}

public class ViewfinderProcessTests
{
    private static byte[] Frame(byte value) => Enumerable.Repeat(value, ViewfinderCamera.Width * ViewfinderCamera.Height * 3).ToArray();

    [Fact]
    public async Task Whole_frames_are_delivered_in_order_and_the_latest_is_kept()
    {
        var runner = new FakeProcessRunner();
        runner.ToStart.Enqueue(new FakeRunningProcess([.. Frame(1), .. Frame(2)]));

        var frames = new List<byte[]>();
        var both = new TaskCompletionSource();

        using var camera = new ViewfinderCamera(runner: runner);
        camera.Frame += frame =>
        {
            lock (frames)
            {
                frames.Add(frame);
                if (frames.Count == 2) both.TrySetResult();
            }
        };

        Assert.Equal("viewfinder open on /dev/video2", camera.Start("/dev/video2"));

        await both.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, frames[0][0]);
        Assert.Equal(2, frames[1][0]);
        Assert.Equal(2, camera.Latest![0]);
        Assert.Equal("/dev/video2", FakeProcessRunner.ValueOf(runner.Single, "-i"));
    }

    [Fact]
    public async Task A_frame_cut_short_is_dropped_rather_than_shown_misaligned()
    {
        var runner = new FakeProcessRunner();
        runner.ToStart.Enqueue(new FakeRunningProcess([.. Frame(1), .. Frame(2).Take(100)]));

        var count = 0;

        using var camera = new ViewfinderCamera(runner: runner);
        camera.Frame += _ => Interlocked.Increment(ref count);
        camera.Start("");

        await Task.Delay(300);

        Assert.Equal(1, count);

        // And an empty device name falls back to the first camera.
        Assert.Equal("/dev/video0", FakeProcessRunner.ValueOf(runner.Single, "-i"));
    }

    [Fact]
    public async Task A_camera_that_exits_with_an_error_reports_its_first_line()
    {
        var runner = new FakeProcessRunner();
        var process = new FakeRunningProcess("/dev/video0: Permission denied\nsecond line\n");
        process.Finish(1);
        runner.ToStart.Enqueue(process);

        var failed = new TaskCompletionSource<string>();

        using var camera = new ViewfinderCamera(runner: runner);
        camera.Failed += message => failed.TrySetResult(message);
        camera.Start("/dev/video0");

        Assert.Equal("/dev/video0: Permission denied", await failed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Closing_the_viewfinder_kills_the_capture_so_the_camera_light_goes_off()
    {
        var runner = new FakeProcessRunner();
        var process = new FakeRunningProcess([]);
        runner.ToStart.Enqueue(process);

        using var camera = new ViewfinderCamera(runner: runner);
        camera.Start("/dev/video0");

        Assert.Contains("camera is off", camera.Stop(), StringComparison.Ordinal);
        Assert.True(process.WasKilled || process.HasExited);
        Assert.Null(camera.Latest);
    }

    [Fact]
    public void A_camera_that_cannot_be_launched_is_a_sentence_not_an_exception()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new FileNotFoundException("ffmpeg not found") };

        using var camera = new ViewfinderCamera(runner: runner);

        Assert.Equal("could not open the camera: ffmpeg not found", camera.Start("/dev/video0"));
        Assert.False(camera.IsRunning);
    }
}

public class LinuxCaptureDevicesProcessTests
{
    // The order pactl really prints: Description comes before Sample Specification.
    private const string Sources = """
        Source #1
        	State: SUSPENDED
        	Name: alsa_input.usb-Blue_Yeti-00.analog-stereo
        	Description: Yeti Stereo Microphone
        	Driver: PipeWire
        	Sample Specification: s16le 2ch 48000Hz
        Source #2
        	Name: alsa_output.pci-0000_00_1f.3.analog-stereo.monitor
        	Description: Monitor of Built-in Audio
        	Driver: PipeWire
        	Sample Specification: s16le 2ch 44100Hz
        Source #3
        	Name: alsa_input.pci-0000_c1_00.6.HiFi__Mic1__source
        	Description:
        	Driver: PipeWire
        	Sample Specification: s16le 1ch 48000Hz
        """;

    [Fact]
    public async Task Microphones_and_system_audio_are_told_apart_by_the_monitor_suffix()
    {
        var runner = new FakeProcessRunner().Printing(Sources);
        var devices = new LinuxCaptureDevices(runner);

        var microphones = await devices.EnumerateAsync(CaptureDeviceKind.Microphone);
        var system = await devices.EnumerateAsync(CaptureDeviceKind.SystemAudio);

        Assert.Equal(["Yeti Stereo Microphone", "6 HiFi  Mic1  source"], microphones.Select(d => d.Name));
        Assert.Equal([2, 1], microphones.Select(d => d.Channels));
        Assert.All(microphones, d => Assert.Equal(CaptureDeviceKind.Microphone, d.Kind));

        var monitor = Assert.Single(system);
        Assert.Equal("Monitor of Built-in Audio", monitor.Name);
        Assert.Equal(2, monitor.Channels);
        Assert.Equal(CaptureDeviceKind.SystemAudio, monitor.Kind);

        Assert.All(runner.Requests, r =>
        {
            Assert.Equal("pactl", r.FileName);
            Assert.Equal(["list", "sources"], r.Arguments);
        });
    }

    [Fact]
    public async Task Outputs_come_from_the_sink_listing()
    {
        var runner = new FakeProcessRunner().Printing(
            "Sink #0\n\tName: alsa_output.usb.analog-stereo\n\tDescription: Headphones\n");

        var sinks = await new LinuxCaptureDevices(runner).EnumerateAsync(CaptureDeviceKind.Output);

        var headphones = Assert.Single(sinks);
        Assert.Equal("Headphones", headphones.Name);
        Assert.Equal(CaptureDeviceKind.Output, headphones.Kind);
        Assert.Equal(["list", "sinks"], runner.Single.Arguments);
    }

    [Fact]
    public async Task With_no_pactl_there_is_nothing_to_offer_rather_than_a_crash()
    {
        var runner = new FakeProcessRunner { FailToLaunch = new System.ComponentModel.Win32Exception("not found") };

        Assert.Empty(await new LinuxCaptureDevices(runner).EnumerateAsync(CaptureDeviceKind.Microphone));
    }

    [Fact]
    public async Task A_pactl_that_fails_offers_nothing()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "Connection refused", exitCode: 1);

        Assert.Empty(await new LinuxCaptureDevices(runner).EnumerateAsync(CaptureDeviceKind.Output));
    }
}

public class WhisperProcessTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-whisper-{Guid.NewGuid():N}");

    public WhisperProcessTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private Source Take() => new() { Id = Ids.NewSource(), Path = Path.Combine(_directory, "take 1.mkv"), Duration = 10 };

    /// <summary>A model file that is already there, so nothing is downloaded.</summary>
    private WhisperModels InstalledModel()
    {
        var models = new WhisperModels(Path.Combine(_directory, "models"), "tiny");
        Directory.CreateDirectory(models.Directory);
        File.WriteAllText(models.ModelPath, "not a real model");
        return models;
    }

    [Fact]
    public async Task Audio_for_whisper_is_16k_mono_from_the_take_and_a_failure_says_why()
    {
        var runner = new FakeProcessRunner().Printing(standardError: "take 1.mkv: Invalid data found\n", exitCode: 1);
        var work = Path.Combine(_directory, "work");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WhisperTranscriber(models: InstalledModel(), ffmpeg: "/opt/ffmpeg", runner: runner)
                .TranscribeAsync(Take(), work));

        Assert.Equal("ffmpeg could not read the audio: take 1.mkv: Invalid data found", error.Message);

        var request = runner.Single;
        Assert.Equal("/opt/ffmpeg", request.FileName);
        Assert.Equal(Path.Combine(_directory, "take 1.mkv"), FakeProcessRunner.ValueOf(request, "-i"));
        Assert.Equal("1", FakeProcessRunner.ValueOf(request, "-ac"));
        Assert.Equal("16000", FakeProcessRunner.ValueOf(request, "-ar"));
        Assert.Contains("-vn", request.Arguments);
        Assert.Equal(Path.Combine(work, "take 1.16k.wav"), request.Arguments[^1]);
        Assert.False(File.Exists(request.Arguments[^1]));
    }

    [Fact]
    public async Task The_python_route_runs_the_script_and_reads_the_words_it_wrote()
    {
        var python = Path.Combine(_directory, "python");
        var script = Path.Combine(_directory, "whisper_words.py");
        File.WriteAllText(python, "");
        File.WriteAllText(script, "");

        var runner = new FakeProcessRunner().Returning(request =>
        {
            File.WriteAllText(FakeProcessRunner.ValueOf(request, "--out")!,
                """{"segments":[{"start":1.5,"end":2.5,"text":" Hello there","words":[{"word":" Hello","start":1.5,"end":2.0}]}]}""");
            return new ProcessResult(0);
        });

        var take = Take();
        var spans = await new WhisperTranscriber(python, script, InstalledModel(), runner: runner)
            .TranscribeAsync(take, Path.Combine(_directory, "work"));

        var request = runner.Single;
        Assert.Equal(python, request.FileName);
        Assert.Equal([script, take.Path, "--out", Path.Combine(_directory, "work", "take 1.words.json")], request.Arguments);

        var span = Assert.Single(spans);
        Assert.Equal("Hello there", span.Text);
        Assert.Equal(1.5, span.SourceIn);
        Assert.Equal("Hello", Assert.Single(span.Words).Text);
        Assert.Equal(Path.Combine(_directory, "work", "take 1.words.json"), take.TranscriptPath);
    }

    [Fact]
    public async Task A_python_failure_reports_what_whisper_printed()
    {
        var python = Path.Combine(_directory, "python");
        var script = Path.Combine(_directory, "whisper_words.py");
        File.WriteAllText(python, "");
        File.WriteAllText(script, "");

        var runner = new FakeProcessRunner().Printing(standardError: "CUDA out of memory\n", exitCode: 1);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WhisperTranscriber(python, script, runner: runner).TranscribeAsync(Take(), Path.Combine(_directory, "work")));

        Assert.Equal("Whisper failed: CUDA out of memory", error.Message);
    }
}

public class ExistingTranscriptTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-words-{Guid.NewGuid():N}");

    public ExistingTranscriptTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_saved_transcript_is_read_back_instead_of_transcribing_again()
    {
        var path = Path.Combine(_directory, "take.words.json");
        File.WriteAllText(path, """{"segments":[{"start":0,"end":1,"text":"Hi.","words":[]}]}""");
        var source = new Source { Id = Ids.NewSource(), Path = "take.mkv", TranscriptPath = path };

        var spans = WhisperTranscriber.ReadExisting(source);

        Assert.Equal("Hi.", Assert.Single(spans!).Text);
        Assert.Equal(source.Id, spans![0].Source);
    }

    [Fact]
    public void No_transcript_or_a_half_written_one_means_transcribe()
    {
        Assert.Null(WhisperTranscriber.ReadExisting(new Source { Id = Ids.NewSource(), Path = "a.mkv" }));
        Assert.Null(WhisperTranscriber.ReadExisting(
            new Source { Id = Ids.NewSource(), Path = "a.mkv", TranscriptPath = Path.Combine(_directory, "gone.json") }));

        var broken = Path.Combine(_directory, "broken.words.json");
        File.WriteAllText(broken, """{"segments":[{"start":0,""");
        Assert.Null(WhisperTranscriber.ReadExisting(
            new Source { Id = Ids.NewSource(), Path = "a.mkv", TranscriptPath = broken }));
    }
}
