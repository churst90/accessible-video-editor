using AccessibleVideoEditor.Core;
using AccessibleVideoEditor.Core.Commands;
using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Images;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Navigation;
using AccessibleVideoEditor.Core.Serialization;
using AccessibleVideoEditor.Core.Settings;
using AccessibleVideoEditor.Core.Streaming;
using AccessibleVideoEditor.Core.Timeline;
using AccessibleVideoEditor.Audio;
using AccessibleVideoEditor.Engine;
using AccessibleVideoEditor.Playback;
using AccessibleVideoEditor.Vision;
using AccessibleVideoEditor.Speech;
using Gtk_ = Gtk;

namespace AccessibleVideoEditor.Gtk;

/// <summary>
/// Where every command is given its implementation.
///
/// One registration per command, reached by the key, the menu item and the
/// palette alike - which is what stops a menu entry doing something subtly
/// different from the key that shares its name. A registry entry with no
/// handler here is a key that lies, and a test reads these sources as text
/// to make sure there are none.
/// </summary>
public sealed partial class MainWindow
{
    private void RegisterActions()
    {
        Action("edit.heal", () => Apply("heal", p => EditOperations.Heal(p, _session.Cursor.ProgrammeTime)));
        Action("edit.rippleDelete", DeleteTarget);
        Action("edit.disable", () => Apply("disable", p => EditOperations.ToggleDisable(p, _session.Cursor.ProgrammeTime)));
        Action("edit.mute", () => Apply("mute", p => EditOperations.ToggleMute(p, _session.Cursor.ProgrammeTime)));
        Action("edit.trimHead", () => Apply("trim head", p => EditOperations.TrimHead(p, _session.Cursor.ProgrammeTime)));
        Action("edit.trimTail", () => Apply("trim tail", p => EditOperations.TrimTail(p, _session.Cursor.ProgrammeTime)));
        // Undo acts on whatever you are editing. One key, and it always means
        // "take back the last thing I did here" rather than "take back the last
        // thing I did to the video, wherever I happen to be standing".
        Action("edit.undo", () =>
        {
            if (_session.Workspace.Focused == Pane.Images)
            {
                _images.Undo();
                return;
            }

            Announce(_narrator.Undone(_session.Undo()), true);
            Refresh();
        });

        Action("edit.redo", () =>
        {
            if (_session.Workspace.Focused == Pane.Images)
            {
                _images.Redo();
                return;
            }

            Announce(_narrator.Redone(_session.Redo()), true);
            Refresh();
        });

        Action("track.rename", RenameTrack);
        Action("track.add", AddTrack);
        Action("track.arm", ToggleArm);
        Action("capture.device", ChooseDevice);
        Action("track.type", ChangeTrackType);
        Action("capture.output", ChooseOutput);
        Action("capture.channel", ChooseChannel);
        Action("capture.monitor", ToggleMonitoring);
        Action("card.edit", EditCard);
        Action("edit.duration", SetDuration);
        Action("edit.kenBurns", () => Apply("movement",
            p => EditOperations.CycleKenBurns(p, _session.Cursor.ProgrammeTime)));
        Action("review.describeFrame", DescribeFrame);
        Action("file.importMedia", ImportMedia);
        Action("edit.insert", () => AssembleFromBin(overwrite: false));
        Action("edit.overwrite", () => AssembleFromBin(overwrite: true));
        Action("media.transcribe", () => _ = TranscribeFromBin());
        Action("file.relink", FindMissingMedia);
        Action("edit.detachAudio", DetachAudio);
        Action("cleanup.fillers", () => Apply("remove fillers", p => TranscriptCleanup.RemoveFillers(p)));
        Action("cleanup.silences", () => Apply("remove silences", p => TranscriptCleanup.RemoveSilences(p)));
        Action("review.pace", () => Announce(
            TranscriptCleanup.PaceReport(Project, _session.Map), urgent: true));
        Action("review.quality", () => AnalyseQuality(wholeProject: false));
        Action("review.qualityAll", () => AnalyseQuality(wholeProject: true));
        Action("render.master", () => Render(RenderQuality.Master));
        Action("render.draft", () => Render(RenderQuality.Draft));
        Action("edit.fade", EditFades);
        Action("insert.segment", InsertSegment);
        Action("capture.record", ToggleRecording);

        // Menu items must reach the same implementations the keys do. These
        // existed as key handlers only, so choosing them from a menu silently
        // did nothing at all.
        Action("edit.copy", () =>
        {
            if (_session.Cursor.Selection is not { IsEmpty: false } selection)
            {
                Announce("mark a range first with bracket left and bracket right", urgent: true);
                return;
            }

            Announce(_session.Clipboard.Copy(Project, _session.Map, _session.Cursor.FocusedTrack!.Value, selection)
                .Announce(), urgent: true);
        });

        Action("edit.cut", () => Apply("cut", _ => _session.Clipboard.Cut(
            Project, _session.Map, _session.Cursor.FocusedTrack!.Value, Selection())));

        Action("edit.paste", () => Apply("paste", p => _session.Clipboard.Paste(
            p, _session.Cursor.FocusedTrack!.Value, _session.Cursor.ProgrammeTime)));

        Action("edit.splitAll", SplitEveryTrack);
        Action("edit.split", SplitFocusedTrack);
        Action("edit.lift", LiftTarget);
        Action("overlay.card", () => InsertCardAtCursor());
        Action("select.clear", () =>
        {
            _session.Cursor.ClearSelection();
            Announce("selection cleared", urgent: true);
        });
        Action("select.segment", () => Select(Selections.Segment(Project, _session.Map, _session.Cursor)));
        Action("select.track", () => Select(Selections.Track(Project, _session.Map, _session.Cursor)));

        // Modes rather than edits, so they change the settings directly and
        // stay off the undo stack - see EditModes.
        Action("edit.snap", () =>
        {
            Announce(EditModes.ToggleSnap(Project.Settings), urgent: true);
            _session.Dirty = true;
        });

        Action("edit.rippleMode", () =>
        {
            Announce(EditModes.CycleRipple(Project.Settings), urgent: true);
            _session.Dirty = true;
        });
        Action("capture.viewfinder", EnterViewfinder);
        Action("capture.describeShot", DescribeShot);
        Action("track.mute", () => ToggleTrack("mute track", t => t.Muted = !t.Muted));
        Action("track.solo", () => ToggleTrack("solo track", t => t.Soloed = !t.Soloed));
        Action("track.lock", () => ToggleTrack("lock track", t => t.Locked = !t.Locked));

        Action("play.toggle", TogglePlay);
        Action("play.audition", Audition);

        Action("view.next", () => FocusPane(_session.Workspace.Next()));
        Action("view.previous", () => FocusPane(_session.Workspace.Previous()));
        Action("cursor.where", () => Announce(WhereAmI(), true));
        Action("granularity.coarser", () => Step(coarser: true));
        Action("granularity.finer", () => Step(coarser: false));
        Action("cursor.previousSegment", () => JumpItem(forward: false));
        Action("cursor.nextSegment", () => JumpItem(forward: true));
        Action("cursor.segmentStart", () => JumpEdge(forward: false));
        Action("cursor.segmentEnd", () => JumpEdge(forward: true));
        Action("help.context", SpeakContextHelp);
        Action("help.about", ShowAbout);
        Action("help.dependencies", ShowDependencies);
        Action("help.keymap", ReadKeymap);
        Action("file.exit", () => _window.Close());

        Action("app.preferences", ShowPreferences);

        RegisterStreamActions();
        RegisterImageActions();
        RegisterShotActions();
        RegisterTransitionActions();
        RegisterFileActions();
        RegisterReviewActions();
        RegisterLibraryActions();
    }

    /// <summary>
    /// The streamer view's commands. Registered here with everything else so
    /// the menu, the popovers and the keys all go through one implementation -
    /// which is how a menu item ends up doing exactly what its key does.
    /// </summary>
    private void RegisterStreamActions()
    {
        Action("stream.starter", () => _stream.UseStarterSetup());
        Action("stream.newScene", () => Prompt("New scene", string.Empty, "Add", n => _stream.AddScene(n)));
        Action("stream.preflight", () => _stream.Preflight());
        Action("stream.golive", () => _stream.ToggleLive());
        Action("stream.connectChat", () =>
            Prompt("Twitch channel", string.Empty, "Connect", c => _stream.ConnectTwitch(c)));

        Action("stream.youtube", () =>
            Prompt("YouTube live video id", _settings.Streaming.YouTubeVideoId, "Connect",
                id => _stream.ConnectYouTube(id)));

        Action("stream.facebook", () =>
            Prompt("Facebook live video id", _settings.Streaming.FacebookLiveVideoId, "Connect",
                id => _stream.ConnectFacebook(id)));

        Action("stream.capabilities", () => _stream.DescribeCapabilities());
        Action("stream.health", () => _stream.ReportHealth());
        Action("stream.meter", () => _stream.ToggleMonitoring());
        Action("stream.secrets", () => _stream.DescribeSecrets());

        Action("stream.music", () => _stream.PlayMusic());
        Action("stream.musicNext", () => _stream.NextTrack());
        Action("stream.musicPrevious", () => _stream.PreviousTrack());
        Action("stream.musicStop", () => _stream.StopMusic());
        Action("stream.musicShuffle", () => _stream.ShuffleMusic());
        Action("stream.addMusic", () =>
            Prompt("Music file", string.Empty, "Add", path => _stream.AddMusic(path)));

        Action("stream.deleteMessage", () => _stream.Moderate(ChatAction.Delete));
        Action("stream.timeout", () => _stream.Moderate(ChatAction.Timeout, 600));
        Action("stream.ban", () => ConfirmThen(
            "Ban this person from your chat?",
            () => _stream.Moderate(ChatAction.Ban)));
        Action("stream.announce", () => _stream.Moderate(ChatAction.Announce));

        Action("twitchToken", () =>
            Prompt("Twitch token", string.Empty, "Save", t => _stream.SetSecret("twitch.token", t)));
        Action("twitchClientId", () =>
            Prompt("Twitch client id", string.Empty, "Save", t => _stream.SetSecret("twitch.clientId", t)));
        Action("youtubeApiKey", () =>
            Prompt("YouTube API key", string.Empty, "Save", t => _stream.SetSecret("youtube.apiKey", t)));
        Action("youtubeOAuth", () =>
            Prompt("YouTube sign-in token", string.Empty, "Save", t => _stream.SetSecret("youtube.oauth", t)));
        Action("facebookToken", () =>
            Prompt("Facebook page token", string.Empty, "Save", t => _stream.SetSecret("facebook.token", t)));

        Action("addCamera", () => AddDeviceSource("Camera", StreamSourceKind.Camera));
        Action("addScreen", () => AddDeviceSource("Screen", StreamSourceKind.Screen));
        Action("addMicrophone", () => AddDeviceSource("Microphone", StreamSourceKind.Microphone));
        Action("addImage", () => AddFileSource("Image", StreamSourceKind.Image, loop: false));
        Action("addVideo", () => AddFileSource("Video", StreamSourceKind.Video, loop: false));
        Action("addMusic", () => AddFileSource("Music", StreamSourceKind.Music, loop: true));

        Action("stream.key", () => AskForKey(StreamPlatform.Twitch));
        Action("keyYouTube", () => AskForKey(StreamPlatform.YouTube));
        Action("keyFacebook", () => AskForKey(StreamPlatform.Facebook));
    }

    /// <summary>
    /// The image editor's commands, registered with everything else so the
    /// menu, the popovers and the keys are one implementation.
    /// </summary>
    private void RegisterImageActions()
    {
        Action("image.open", () => Prompt("Open a picture", string.Empty, "Open", p => _images.Open(p)));
        Action("image.describe", () => _images.Describe());
        Action("image.fixScan", () => _images.Apply("fixing the scan", ImageEdits.FixScan));
        Action("image.straighten", () => _images.Apply("straightening", ImageEdits.Straighten));
        Action("image.cropContent", () => _images.Apply("cropping to the picture", ImageEdits.CropToContent));
        Action("image.resetCrop", () => _images.Apply("resetting the crop", ImageEdits.ResetCrop));
        Action("image.lock", () => _images.Apply("the shape lock", ImageEdits.ToggleAspectLock));
        Action("image.colours", () => _images.DescribeColours());
        Action("image.sample", SampleAPoint);
        Action("image.history", () => _images.DescribeHistory());
        Action("image.sweep", () => _images.ToggleSweep());
        Action("image.advise", () => _images.AdviseColour());
        Action("image.card", EditImageCard);
        Action("image.toProject", SendImageToProject);

        Action("image.histogram", () => _images.ReadHistogram());
        Action("image.cast", () => _images.ReadCast());
        Action("image.colourLevels", ChooseColourLevels);
        Action("image.batch", RunBatch);

        ParameterisedAction("image.correct", preset =>
        {
            if (preset.Length > 0) _images.Correct(preset);
        });

        ParameterisedAction("image.levels", preset =>
        {
            if (preset.Length > 0) _images.Level(preset);
        });

        ParameterisedAction("imageColourLevel", preset =>
        {
            if (preset.Length > 0) _images.ColourLevel(preset);
        });
        Action("image.draw", () => Prompt("Draw", string.Empty, "Draw", s => _images.AddShape(s)));
        Action("image.export", () =>
            Prompt("Save as", SuggestedImageName(), "Save", path => _images.Export(path)));
        Action("image.split", () =>
            Prompt("Split into folder", System.IO.Path.GetTempPath(), "Split", d => _images.Split(d)));

        // The two menus that carry a value rather than being one command each.
        ParameterisedAction("imageSize", name =>
            _images.Apply("resizing", document => ImageEdits.ApplyPreset(document, name)));

        ParameterisedAction("imageCrop", name =>
        {
            var ratio = CropRatios.FirstOrDefault(r => r.Name == name).Ratio;

            if (ratio <= 0) return;

            Prompt("Anchor on which cell, 1 to 9", "5", "Crop", cell =>
            {
                var number = int.TryParse(cell, out var value) && value is >= 1 and <= 9 ? value : 5;

                _images.Apply("cropping to a shape", document =>
                    ImageEdits.CropToRatio(document, ratio, new Placement(number)));
            });
        });
    }

    /// <summary>
    /// An action that carries a string, for menus where every item is the same
    /// command with a different value. Without this each preset would need its
    /// own handler and they would drift apart.
    /// </summary>
    private void ParameterisedAction(string name, System.Action<string> handler)
    {
        _commands[name] = () => handler(string.Empty);

        var action = Gio.SimpleAction.New(name, GLib.VariantType.New("s"));
        // Named rather than discarded: inside this lambda a bare underscore is
        // the sender parameter, not a discard, and `out _` would bind to it.
        action.OnActivate += (sender, args) =>
        {
            if (args.Parameter is not { } parameter)
            {
                handler(string.Empty);
                return;
            }

            handler(parameter.GetString(out var length) ?? string.Empty);
        };

        _window.AddAction(action);
    }
    private void Action(string name, System.Action handler)
    {
        _commands[name] = handler;

        var action = Gio.SimpleAction.New(name, null);
        action.OnActivate += (_, _) => Run(name);
        _window.AddAction(action);
    }

    /// <summary>Invokes a command by name. The single path for every entry point.</summary>
    private void Run(string name)
    {
        if (_commands.TryGetValue(name, out var handler)) handler();
        else Announce($"{name} is not wired yet", urgent: true);
    }
}
