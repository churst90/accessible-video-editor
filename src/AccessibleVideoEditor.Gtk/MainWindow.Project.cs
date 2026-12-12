using AccessibleVideoEditor.Core;
using AccessibleVideoEditor.Core.Commands;
using AccessibleVideoEditor.Core.Edl;
using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Images;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Serialization;
using AccessibleVideoEditor.Core.Settings;
using AccessibleVideoEditor.Core.Streaming;
using AccessibleVideoEditor.Core.Timeline;
using AccessibleVideoEditor.Engine;
using Gtk_ = Gtk;

namespace AccessibleVideoEditor.Gtk;

/// <summary>
/// Files, markers, overlays and the whole-project questions. Split out because
/// the window was the only file in the tree that had grown too big to read.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>
    /// Markers, overlays, search and the two whole-project questions. The model
    /// had all of this; none of it had a key.
    /// </summary>
    private void RegisterReviewActions()
    {
        Action("edit.marker", () => Prompt("Marker label", string.Empty, "Add", label =>
            Apply("marker", p => OverlayOperations.AddMarker(p, _cursor.ProgrammeTime, label))));

        Action("marker.remove", () =>
            Apply("remove marker", p => OverlayOperations.RemoveMarker(p, _cursor.ProgrammeTime)));

        Action("marker.list", ShowMarkers);

        Action("overlay.title", () => Prompt("Title text", string.Empty, "Add", text =>
            Apply("title", p => OverlayOperations.AddTitle(p, _cursor.ProgrammeTime, text))));

        Action("overlay.graphic", () => ChooseSource(
            "Graphic",
            SourceKind.Image,
            source => Apply("graphic", p =>
                OverlayOperations.AddGraphic(p, _cursor.ProgrammeTime, source))));

        Action("overlay.broll", () => ChooseSource(
            "B-roll",
            SourceKind.Video,
            source => Prompt("How long, in seconds", "4", "Add", length =>
            {
                if (!double.TryParse(length, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
                {
                    Announce("say a number of seconds", urgent: true);
                    return;
                }

                Apply("b-roll", p =>
                    OverlayOperations.AddBroll(p, _cursor.ProgrammeTime, source, 0, seconds));
            })));

        Action("overlay.music", () => ChooseSource(
            "Music",
            SourceKind.Audio,
            source => Apply("music bed", p => OverlayOperations.AddMusic(p, _cursor.ProgrammeTime, source))));

        Action("music.duck", SetDucking);

        Action("review.issues", ShowIssues);
        Action("review.describeEdit", () => Announce(ProjectReview.Describe(Project), urgent: true));
        Action("transcript.find", FindInTranscript);
        Action("palette.open", ShowPalette);
        Action("file.reloadEdl", ReloadEdl);
    }

    /// <summary>
    /// A list of the sources of one kind. Overlays need a file, and typing a
    /// path when the media bin already knows them is work for its own sake.
    /// </summary>
    private void ChooseSource(string what, SourceKind kind, System.Action<SourceId> chosen)
    {
        var sources = Project.Sources.Where(s => s.Kind == kind).ToList();

        if (sources.Count == 0)
        {
            Announce($"import {what.ToLowerInvariant()} first with Control I", urgent: true);
            return;
        }

        _sourcePicked = chosen;

        var menu = Gio.Menu.New();

        foreach (var source in sources)
        {
            menu.Append(System.IO.Path.GetFileName(source.Path), $"win.pickSource::{source.Id.Value}");
        }

        PopUp(menu, $"{sources.Count} to choose from", () =>
        {
            if (_sourcePicked is null) return;

            _sourcePicked = null;
            Announce("nothing chosen", urgent: true);
        });
    }

    private System.Action<SourceId>? _sourcePicked;

    private void ShowMarkers()
    {
        var markers = OverlayOperations.MarkersInOrder(Project);

        if (markers.Count == 0)
        {
            Announce("no markers yet. M adds one", urgent: true);
            return;
        }

        ShowList(
            "Markers",
            markers.Select(m => ($"{Timecode.FormatShort(m.At)}, {m.Marker.Describe()}", m.At)).ToList(),
            $"{markers.Count} markers");
    }

    private void ShowIssues()
    {
        var issues = ProjectReview.Issues(Project);

        if (issues.Count == 0)
        {
            Announce("nothing outstanding", urgent: true);
            return;
        }

        ShowList(
            "To do",
            issues.Select(i => (i.Describe(), i.At)).ToList(),
            ProjectReview.DescribeIssues(Project));
    }

    private void FindInTranscript() =>
        Prompt("Find in the transcript", string.Empty, "Find", phrase =>
        {
            var found = ProjectReview.Find(Project, phrase);

            if (found.Count == 0)
            {
                Announce($"{phrase} is not in the transcript", urgent: true);
                return;
            }

            ShowList(
                $"Found {phrase}",
                found.Select(f => ($"{Timecode.FormatShort(f.At)}, {f.Text}", f.At)).ToList(),
                $"{found.Count} {(found.Count == 1 ? "result" : "results")}");
        });

    /// <summary>
    /// Anything with a time attached, as a list you can arrow through and press
    /// Enter on to go there. Markers, issues and search results are the same
    /// shape, so they are the same window.
    /// </summary>
    private void ShowList(string title, IReadOnlyList<(string Text, double At)> entries, string announce)
    {
        var dialog = Gtk_.Window.New();
        dialog.Title = title;
        dialog.Modal = true;
        dialog.TransientFor = _window;
        dialog.SetDefaultSize(640, 520);

        var list = Gtk_.ListBox.New();
        list.SelectionMode = Gtk_.SelectionMode.Single;

        foreach (var (text, _) in entries) list.Append(Row(text));

        void GoThere()
        {
            var index = list.GetSelectedRow()?.GetIndex() ?? -1;

            if (index < 0 || index >= entries.Count) return;

            dialog.Close();

            _cursor.MoveTo(entries[index].At);
            Refresh();
            Announce(entries[index].Text, urgent: true);
        }

        list.OnRowActivated += (_, _) => GoThere();

        var keys = Gtk_.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            switch (args.Keyval)
            {
                case Gdk.Constants.KEY_Escape: dialog.Close(); return true;
                case Gdk.Constants.KEY_Return or Gdk.Constants.KEY_KP_Enter: GoThere(); return true;
                default: return false;
            }
        };

        var scroller = Gtk_.ScrolledWindow.New();
        scroller.SetChild(list);
        scroller.Vexpand = true;
        scroller.AddCssClass("pane");

        dialog.AddController(keys);
        dialog.SetChild(scroller);
        dialog.Present();

        list.GrabFocus();
        Announce($"{announce}. Enter goes there, Escape closes", urgent: true);
    }

    /// <summary>Long enough for Orca to speak the returning focus first. Tune by ear.</summary>
    private const uint PaletteRunDelayMs = 200;

    /// <summary>
    /// Every command by name, filtered as you type. The registry already holds
    /// all of them with their keys, so this is a list over data that exists.
    /// </summary>
    private void ShowPalette()
    {
        var returnTo = _window.GetFocus();

        // The widget may be gone by the time the palette closes: a view that
        // rebuilt its list while the palette was open. The view is not.
        void ReturnFocus()
        {
            if (returnTo?.GetRoot() is not null && returnTo.GrabFocus()) return;
            FocusPane(_workspace.Focused, silent: true);
        }

        var dialog = Gtk_.Window.New();
        dialog.Title = "Commands";
        dialog.Modal = true;
        dialog.TransientFor = _window;
        dialog.SetDefaultSize(680, 560);

        var entry = Gtk_.Entry.New();
        entry.PlaceholderText = "Type to filter";

        var list = Gtk_.ListBox.New();
        list.SelectionMode = Gtk_.SelectionMode.Single;

        var all = CommandRegistry.All.OrderBy(c => c.Title).ToList();
        var shown = new List<CommandDefinition>();

        void Fill(string filter)
        {
            while (list.GetRowAtIndex(0) is { } row) list.Remove(row);

            shown.Clear();

            foreach (var command in all.Where(c =>
                         filter.Length == 0
                         || c.Title.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            {
                shown.Add(command);
                list.Append(Row($"{command.Title}: {command.Keys}"));
            }

            if (shown.Count == 0) list.Append(Row("nothing matches"));
        }

        Fill(string.Empty);

        entry.OnNotify += (_, args) =>
        {
            if (args.Pspec.GetName() == "text") Fill(entry.GetText());
        };

        var keys = Gtk_.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            switch (args.Keyval)
            {
                case Gdk.Constants.KEY_Escape:
                    dialog.Close();
                    ReturnFocus();
                    return true;

                case Gdk.Constants.KEY_Down:
                    list.GrabFocus();
                    return true;

                case Gdk.Constants.KEY_Return or Gdk.Constants.KEY_KP_Enter:
                    var index = list.GetSelectedRow()?.GetIndex() ?? 0;

                    if (index < 0 || index >= shown.Count) return true;

                    var chosen = shown[index];
                    dialog.Close();
                    ReturnFocus();

                    // Run it once the screen reader has finished saying where
                    // focus landed. Straight away, the command's own
                    // announcement is cut off by the window coming back.
                    GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, PaletteRunDelayMs, () =>
                    {
                        // Switched away meanwhile: running it unseen would be a surprise.
                        if (!_window.IsActive)
                        {
                            Announce($"{chosen.Title} cancelled, the window lost focus", urgent: false);
                            return false;
                        }

                        if (_commands.ContainsKey(chosen.Id)) Run(chosen.Id);
                        else Announce($"{chosen.Title} is {chosen.Keys} in its view", urgent: true);
                        return false;
                    });

                    return true;

                default:
                    return false;
            }
        };

        var box = Gtk_.Box.New(Gtk_.Orientation.Vertical, 8);
        box.MarginTop = 12; box.MarginBottom = 12; box.MarginStart = 12; box.MarginEnd = 12;
        box.Append(entry);

        var scroller = Gtk_.ScrolledWindow.New();
        scroller.SetChild(list);
        scroller.Vexpand = true;
        scroller.AddCssClass("pane");
        box.Append(scroller);

        dialog.AddController(keys);
        dialog.SetChild(box);
        dialog.Present();

        entry.GrabFocus();
        Announce($"{all.Count} commands. Type to filter, down arrow for the list", urgent: true);
    }

    /// <summary>
    /// Re-reads a hand-edited edit.md. Element ids survive the round trip, so
    /// overlays anchored to a segment stay attached to it.
    /// </summary>
    private void ReloadEdl()
    {
        if (Project.RootPath is not { Length: > 0 } root)
        {
            Announce("save the project first; there is nowhere to read from", urgent: true);
            return;
        }

        var path = System.IO.Path.Combine(root, "edit.md");

        if (!File.Exists(path))
        {
            Announce("there is no edit dot m d beside this project", urgent: true);
            return;
        }

        WithUnsavedWork(() =>
        {
            try
            {
                var before = _session.Map.Duration;
                var reloaded = EdlReader.Read(File.ReadAllText(path), Project);

                LoadInto(reloaded);

                _dirty = true;

                Announce(
                    $"reloaded, {reloaded.Spine.Count} segments, "
                    + $"{Timecode.Speak(_session.Map.Duration)}, was {Timecode.Speak(before)}",
                    urgent: true);
            }
            catch (Exception exception)
            {
                Announce($"could not read it: {exception.Message}", urgent: true);
            }
        });
    }

    /// <summary>
    /// New, open, save. Everything here guards unsaved work, because losing an
    /// afternoon's edit is the one failure no amount of announcing makes up for.
    /// </summary>
    private void RegisterFileActions()
    {
        Action("file.new", NewProject);
        Action("file.open", OpenProject);
        Action("file.save", () => _ = SaveProject(saveAs: false));
        Action("file.saveAs", () => _ = SaveProject(saveAs: true));
        Action("file.revert", RevertToSaved);
        Action("file.recent", OpenRecent);
    }

    private void NewProject() => WithUnsavedWork(() =>
        Prompt("Name for the new project", "Untitled", "Create", name =>
        {
            var project = Project.CreateDefault(name);

            // The preferences window's "what a new project starts from" section
            // arrives here. Without this the defaults were stored, saved and
            // read by nothing at all.
            Preferences.ApplyDefaults(_settings, project);

            LoadInto(project);

            _dirty = true;
            Announce(
                $"{name}, {project.Settings.CanvasWidth} by {project.Settings.CanvasHeight}. "
                + "Nothing is on disk until you save it with Control S",
                urgent: true);
        }));

    private void OpenProject() => WithUnsavedWork(() =>
        Prompt("Project folder", LastFolder(), "Open", path =>
        {
            var recovery = RecoveryFile.Check(path);

            if (!File.Exists(System.IO.Path.Combine(path, "project.json")) && !recovery.Available)
            {
                Announce("there is no project in that folder", urgent: true);
                return;
            }

            // The recovery question is asked before the project is opened, not
            // after, so answering it is a choice rather than an undo.
            if (recovery.Available)
            {
                ConfirmThen(
                    recovery.Question(),
                    () => _ = OpenFrom(path, RecoveryFile.PathFor(path), recovered: true),
                    otherwise: () => _ = OpenFrom(path, RecoveryFile.ProjectPathFor(path), recovered: false));

                return;
            }

            _ = OpenFrom(path, RecoveryFile.ProjectPathFor(path), recovered: false);
        }));

    private async Task OpenFrom(string folder, string file, bool recovered)
    {
        try
        {
            var project = await ProjectJson.LoadFromAsync(file, folder).ConfigureAwait(true);

            LoadInto(project);
            Remember(folder);

            // Recovered work is *not* on disk in the project yet, so it is
            // dirty by definition. Marking it clean would mean the one thing
            // you must not do here: let it be closed again without a prompt.
            _dirty = recovered;

            Announce(
                $"{(recovered ? "recovered work. " : string.Empty)}{project.Name}. "
                + $"{project.Spine.Count} segments, {Timecode.Speak(_session.Map.Duration)}"
                + MissingMediaNote()
                + (recovered ? ". Control S to keep it" : string.Empty),
                urgent: true);
        }
        catch (Exception exception)
        {
            Announce($"could not open it: {exception.Message}", urgent: true);
        }
    }

    /// <summary>
    /// Saves in place when the project has a home, and asks where when it does
    /// not. Silent success is deliberate elsewhere in this application; not
    /// here - a save you did not hear is a save you will not trust.
    /// </summary>
    private async Task SaveProject(bool saveAs)
    {
        if (!saveAs && Project.RootPath is { Length: > 0 } existing)
        {
            await WriteTo(existing).ConfigureAwait(true);
            return;
        }

        Prompt(
            "Folder to save the project in",
            Project.RootPath ?? System.IO.Path.Combine(LastFolder(), Sanitise(Project.Name)),
            "Save",
            path => _ = WriteTo(path));
    }

    /// <summary>
    /// Saves a project that already has a home, quietly, <b>beside</b> the
    /// project rather than over it. It never prompts: a project with nowhere to
    /// go is left alone rather than interrupting you to ask where, and an
    /// autosave you have to answer is one you start dismissing.
    ///
    /// It deliberately does not clear <c>_dirty</c>. The work is safe from a
    /// crash but it is not in the file of record, and those are different
    /// things - saying otherwise is what let an afternoon's abandoned
    /// experiment overwrite the last deliberate save.
    /// </summary>
    private async Task Autosave()
    {
        if (!_dirty || Project.RootPath is not { Length: > 0 } path) return;

        try
        {
            await ProjectJson.SaveToAsync(Project, RecoveryFile.PathFor(path)).ConfigureAwait(true);

            _autosaveFailed = false;
        }
        catch (Exception exception)
        {
            // Said once, then not again until one succeeds. A quiet save that
            // has been failing for an hour is worth interrupting for exactly
            // once; every three minutes is how a warning gets ignored.
            if (_autosaveFailed) return;

            _autosaveFailed = true;

            Announce($"autosave is failing: {exception.Message}", urgent: true);
        }
    }

    /// <summary>
    /// Throws away everything since the last explicit save.
    ///
    /// The counterpart of autosave no longer overwriting the project: there is
    /// now a saved state to go back to, so going back to it is a thing you can
    /// ask for. It confirms first, and says what it is about to cost.
    /// </summary>
    private void RevertToSaved()
    {
        if (Project.RootPath is not { Length: > 0 } path
            || !File.Exists(RecoveryFile.ProjectPathFor(path)))
        {
            Announce("this project has never been saved, so there is nothing to go back to", urgent: true);
            return;
        }

        if (!_dirty)
        {
            // The specific thing rather than reverting to what is already
            // loaded, which would look like it had worked and changed nothing.
            Announce("nothing has changed since the last save", urgent: true);
            return;
        }

        ConfirmThen(
            $"Throw away every change to {Project.Name} since the last save?",
            () =>
            {
                RecoveryFile.Clear(path);
                _ = OpenFrom(path, RecoveryFile.ProjectPathFor(path), recovered: false);
            });
    }

    private async Task WriteTo(string path)
    {
        try
        {
            await ProjectJson.SaveAsync(Project, path).ConfigureAwait(true);

            // The work is now in the file of record, so the autosave beside it
            // is stale. Left there, it would offer at the next open to replace
            // this save with something older, in a dialog that sounds helpful.
            RecoveryFile.Clear(path);

            Remember(path);

            _dirty = false;
            _window.Title = $"{Project.Name} - {AboutInfo.Name}";

            Announce($"saved to {System.IO.Path.GetFileName(path)}", urgent: true);
        }
        catch (Exception exception)
        {
            Announce($"could not save: {exception.Message}", urgent: true);
        }
    }

    private void OpenRecent()
    {
        var recent = _settings.Recent.Where(Directory.Exists).ToList();

        if (recent.Count == 0)
        {
            Announce("nothing recent yet", urgent: true);
            return;
        }

        var menu = Gio.Menu.New();

        foreach (var path in recent)
        {
            menu.Append(System.IO.Path.GetFileName(path), $"win.openRecent::{path}");
        }

        PopUp(menu, $"{recent.Count} recent");
    }

    /// <summary>
    /// Every change made through the session marks the project unsaved,
    /// undo and redo included. Done here rather than at each call site:
    /// fifteen of sixteen once forgot, so inserting, splitting or recording
    /// was never autosaved, and opening another project discarded it unasked.
    /// </summary>
    private EditSession NewSession(Project project)
    {
        var session = new EditSession(project);
        session.Applied += (_, _) => _dirty = true;
        return session;
    }

    /// <summary>
    /// Replaces everything the window is showing. The session is rebuilt rather
    /// than mutated so undo cannot reach back into a project you have closed.
    /// </summary>
    private void LoadInto(Project project)
    {
        _session = NewSession(project);
        _cursor.FocusedTrack = project.ProgrammeTrack.Id;
        _cursor.MoveTo(0);
        _cursor.ClearSelection();
        _viewStart = 0;

        _window.Title = $"{project.Name} - {AboutInfo.Name}";

        RebuildTrackRows();
        RebuildMediaRows();
        Refresh();
    }

    /// <summary>
    /// Asks before throwing work away, and only when there is work to throw.
    /// No is focused, because it is the answer you get by pressing Enter
    /// without having listened.
    /// </summary>
    private void WithUnsavedWork(System.Action then)
    {
        if (!_dirty)
        {
            then();
            return;
        }

        ConfirmThen($"{Project.Name} has unsaved changes. Discard them?", then);
    }

    private void Remember(string path)
    {
        _settings.Recent.Remove(path);
        _settings.Recent.Insert(0, path);

        while (_settings.Recent.Count > 10) _settings.Recent.RemoveAt(_settings.Recent.Count - 1);

        _settings.Save();
    }

    private string LastFolder() =>
        _settings.Recent.FirstOrDefault() is { Length: > 0 } recent
            ? System.IO.Path.GetDirectoryName(recent) ?? recent
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string Sanitise(string name) =>
        string.Concat(name.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));

    /// <summary>
    /// Transitions, track levels, and the handful of commands that were in the
    /// core with no way to reach them.
    /// </summary>
    private void RegisterTransitionActions()
    {
        Action("transition.set", ChooseTransition);
        Action("transition.audition", AuditionTransition);
        Action("transition.sound", ChooseTransitionSound);
        Action("transition.save", SaveCustomTransition);
        Action("customTransition", ChooseCustomTransition);

        Action("track.volume", SetTrackVolume);
        Action("track.pan", SetTrackPan);

        Action("edit.speed", SetSpeed);
        Action("colour.advise", AdviseOnColour);
        Action("colour.set", TypeColour);
        Action("edit.insertHole", InsertHole);
        Action("speech.verbosity", CycleVerbosity);

        Action("track.remove", () =>
        {
            if (Project.TrackOf(_cursor.FocusedTrack ?? default) is not { } track) return;

            ConfirmThen(
                $"Delete {track.Name} and everything on it?",
                () => Apply("delete track", p => EditOperations.RemoveTrack(p, track.Id)));
        });

        ParameterisedAction("pickTransition", name => ApplyTransition(name));
        ParameterisedAction("pickTransitionLength", name =>
        {
            if (double.TryParse(name, out var seconds)) SetTransitionLength(seconds);
        });
        ParameterisedAction("pickCustomTransition", name => UseCustomTransition(name));

        ParameterisedAction("pickSource", id =>
        {
            if (id.Length == 0 || _sourcePicked is not { } chosen) return;

            _sourcePicked = null;
            chosen(new SourceId(id));
        });

        ParameterisedAction("openRecent", path =>
        {
            if (path.Length == 0) return;

            WithUnsavedWork(async () =>
            {
                try
                {
                    LoadInto(await ProjectJson.LoadAsync(path).ConfigureAwait(true));
                    Remember(path);

                    _dirty = false;
                    Announce($"{Project.Name}{MissingMediaNote()}", urgent: true);
                }
                catch (Exception exception)
                {
                    Announce($"could not open it: {exception.Message}", urgent: true);
                }
            });
        });
    }

    /// <summary>
    /// The transition entering the segment under the cursor. Type first,
    /// because that is the decision; the length follows and has its own menu.
    /// </summary>
    private void ChooseTransition()
    {
        var menu = Gio.Menu.New();

        var common = Gio.Menu.New();
        foreach (var (name, _) in TransitionLibrary.Common)
        {
            common.Append(TitleCase(name), $"win.pickTransition::{name}");
        }

        menu.AppendSection(null, common);

        var more = Gio.Menu.New();
        foreach (var name in TransitionLibrary.More)
        {
            more.Append(name, $"win.pickTransition::{name}");
        }

        menu.AppendSubmenu("More", more);

        var lengths = Gio.Menu.New();
        foreach (var seconds in TransitionLibrary.Lengths)
        {
            lengths.Append(
                TransitionLibrary.DescribeLength(seconds),
                $"win.pickTransitionLength::{seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        menu.AppendSubmenu("Length", lengths);

        var extras = Gio.Menu.New();
        extras.Append("Sound On This Transition", "win.transition.sound");
        extras.Append("Audition It", "win.transition.audition");
        extras.Append("Save As My Own", "win.transition.save");
        extras.Append("Use One Of Mine", "win.customTransition");
        menu.AppendSection(null, extras);

        PopUp(menu, $"transition menu. {DescribeTransitionHere()}");
    }

    private Transition? TransitionHere()
    {
        var placed = _session.Map.Locate(_cursor.ProgrammeTime);

        return placed?.Element.TransitionIn;
    }

    private string DescribeTransitionHere() =>
        TransitionHere() is { } transition
            ? $"currently {transition.Describe()}"
            : "currently the project default";

    private void ApplyTransition(string name)
    {
        if (name.Length == 0) return;

        var existing = TransitionHere();

        var match = TransitionLibrary.Common.FirstOrDefault(t => t.Name == name);

        var transition = existing?.Copy() ?? new Transition();

        if (match.Name is not null)
        {
            transition.Type = match.Type;
            transition.CustomType = null;
            transition.Expression = null;
        }
        else
        {
            transition.Type = TransitionType.Custom;
            transition.CustomType = name;
            transition.Expression = null;
        }

        if (transition.Type == TransitionType.Cut) transition.Duration = 0;
        else if (transition.Duration <= 0) transition.Duration = 0.4;

        Apply("set transition", p => EditOperations.SetTransition(p, _cursor.ProgrammeTime, transition));
    }

    private void SetTransitionLength(double seconds)
    {
        var transition = TransitionHere()?.Copy() ?? new Transition();

        transition.Duration = seconds;

        if (transition.Type == TransitionType.Cut && seconds > 0) transition.Type = TransitionType.Fade;

        Apply(
            "transition length",
            p => EditOperations.SetTransition(p, _cursor.ProgrammeTime, transition));

        Announce(TransitionLibrary.DescribeLength(seconds), urgent: true);
    }

    /// <summary>
    /// A sound under the cut. It belongs to the boundary, so moving the cut
    /// moves the sound with it.
    /// </summary>
    private void ChooseTransitionSound() =>
        Prompt("Sound file for this transition", string.Empty, "Use", path =>
        {
            var transition = TransitionHere()?.Copy() ?? new Transition();

            transition.SoundPath = path;

            Apply(
                "transition sound",
                p => EditOperations.SetTransition(p, _cursor.ProgrammeTime, transition));

            Announce(
                "the programme is not ducked under it; set the track levels yourself with Shift+G",
                urgent: true);
        });

    /// <summary>Plays across the boundary, so the transition can be heard rather than imagined.</summary>
    private void AuditionTransition()
    {
        if (TransitionHere() is not { } transition)
        {
            Announce("there is no transition here", urgent: true);
            return;
        }

        var length = Math.Max(0.4, transition.Duration);
        var from = Math.Max(0, _cursor.ProgrammeTime - length);

        if (!_player.IsAvailable || !EnsureLoaded()) return;

        Announce($"auditioning {transition.Describe()}", urgent: true);

        _ = _player.PlayRangeAsync(from, Math.Min(_session.Map.Duration, _cursor.ProgrammeTime + length));
    }

    private void SaveCustomTransition() =>
        Prompt("Name for this transition", string.Empty, "Save", name =>
        {
            var here = TransitionHere();

            Prompt(
                "xfade name, or an expression",
                here?.Expression ?? here?.FfmpegName ?? "fade",
                "Save",
                definition =>
                {
                    var custom = new CustomTransition
                    {
                        Name = name,
                        Definition = definition,
                        IsExpression = definition.Contains('(') || definition.Contains("PROGRESS"),
                        Duration = here?.Duration ?? 0.4,
                        SoundPath = here?.SoundPath,
                    };

                    Project.CustomTransitions.RemoveAll(t => t.Name == name);
                    Project.CustomTransitions.Add(custom);

                    Announce($"saved {custom.Describe()}", urgent: true);
                });
        });

    private void ChooseCustomTransition()
    {
        if (Project.CustomTransitions.Count == 0)
        {
            Announce("you have not saved any yet; set one up and choose save as my own", urgent: true);
            return;
        }

        var menu = Gio.Menu.New();

        foreach (var custom in Project.CustomTransitions)
        {
            menu.Append(custom.Name, $"win.pickCustomTransition::{custom.Name}");
        }

        PopUp(menu, $"{Project.CustomTransitions.Count} of your own");
    }

    private void UseCustomTransition(string name)
    {
        if (Project.CustomTransitions.FirstOrDefault(t => t.Name == name) is not { } custom) return;

        Apply(
            "custom transition",
            p => EditOperations.SetTransition(p, _cursor.ProgrammeTime, custom.ToTransition()));
    }

    /// <summary>
    /// The level of one track, added to each item's own level in the render.
    /// A music bed also ducks under the programme by itself; this sets where
    /// it sits when nobody is speaking.
    /// </summary>
    private void SetTrackVolume()
    {
        if (FocusedTrackOrSay() is not { } track) return;

        Prompt(
            $"{track.Name} level in dB",
            track.GainDb.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture),
            "Set",
            text =>
            {
                // The same culture it was written in, so a comma locale cannot misread "-6.5".
                if (!double.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var db))
                {
                    Announce($"{text} is not a level. Say a number of decibels, like -12", urgent: true);
                    return;
                }

                Apply("track level", p =>
                {
                    var changed = p.TrackOf(track.Id)!;
                    if (changed.Locked) return EditResult.NoChange($"{changed.Name} is locked");
                    changed.GainDb = Math.Clamp(db, -60, 12);
                    return EditResult.Ok($"{changed.Name}, {changed.GainDb:0.#} dB");
                });

                RebuildTrackRows();
            });
    }

    /// <summary>The focused track, or says there is none, so a track key never ends in silence.</summary>
    private Track? FocusedTrackOrSay()
    {
        if (Project.TrackOf(_cursor.FocusedTrack ?? default) is { } track) return track;

        Announce("no track focused", urgent: true);
        return null;
    }

    /// <summary>Typed and said back as words, so the number heard is the one to type.</summary>
    private void SetTrackPan()
    {
        if (FocusedTrackOrSay() is not { } track) return;

        Prompt(
            $"{track.Name} pan, like centre, left 30 or right 45",
            Panning.Speak(track.Pan),
            "Set",
            text =>
            {
                if (Panning.Parse(text) is not { } pan)
                {
                    Announce($"{text} is not a pan. Say centre, or left or right and a percentage, like left 30",
                        urgent: true);
                    return;
                }

                Apply("track pan", p =>
                {
                    var changed = p.TrackOf(track.Id)!;
                    if (changed.Locked) return EditResult.NoChange($"{changed.Name} is locked");
                    changed.Pan = pan;
                    return EditResult.Ok($"{changed.Name}, {Panning.Speak(pan)}");
                });

                RebuildTrackRows();
            });
    }

    /// <summary>The prompt starts at the bed's current depth, so Enter keeps it.</summary>
    private void SetDucking()
    {
        if (OverlayOperations.MusicAt(Project, _cursor.ProgrammeTime) is not { } bed)
        {
            Announce("no music here", urgent: true);
            return;
        }

        Prompt(
            "Ducking in dB, 0 for none",
            bed.DuckDb.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture),
            "Set",
            text =>
            {
                if (!double.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var db))
                {
                    Announce($"{text} is not a depth. Say a number of decibels, like 9", urgent: true);
                    return;
                }

                Apply("ducking", p => OverlayOperations.SetDucking(p, _cursor.ProgrammeTime, db));
            });
    }

    private void SetSpeed() =>
        Prompt("Speed, where 1 is normal", "1", "Set", text =>
        {
            if (!double.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var speed) || speed <= 0)
            {
                Announce("say a number, like 0.5 for half speed", urgent: true);
                return;
            }

            Apply("speed", p => EditOperations.SetSpeed(p, _cursor.ProgrammeTime, speed));
        });

    /// <summary>
    /// Measures the picture under the cursor through whatever correction it
    /// already has, and offers the correction that would fix what is off. The
    /// measuring takes a second or two, so the segment is remembered and the
    /// advice is not applied to whatever the cursor has moved on to since.
    /// </summary>
    private void AdviseOnColour()
    {
        if (_measuring)
        {
            Announce("still measuring", urgent: true);
            return;
        }

        _ = AdviseOnColourAsync();
    }

    private async Task AdviseOnColourAsync()
    {
        var at = _cursor.ProgrammeTime;

        if (_session.Map.Locate(at) is not { Media: { } media } placed)
        {
            Announce("no footage under the cursor to correct", urgent: true);
            return;
        }

        if (Project.SourceOf(media.Source) is not { } source)
        {
            Announce("that segment's source is missing", urgent: true);
            return;
        }

        Announce("measuring the picture", urgent: true);

        QualityReport report;
        _measuring = true;

        try
        {
            report = await new QualityAnalyser()
                .AnalyseAsync(ResolvePath(source), media.In, Math.Max(1, Math.Min(10, placed.Duration)),
                    pictureFilter: ColourFilters.Build(placed.Element.Colour))
                .ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Announce($"could not measure it. {exception.Message}", urgent: true);
            return;
        }
        finally
        {
            _measuring = false;
        }

        var adjustment = ColourFilters.Suggest(report);
        var result = ColourFilters.Combine(placed.Element.Colour, adjustment);
        var advice = ColourFilters.Advise(report, adjustment, result, placed.Element.Colour);

        if (report.Brightness is null || adjustment.IsNeutral || result == (placed.Element.Colour ?? ColourCorrection.None))
        {
            Announce(advice, urgent: true);
            return;
        }

        ChooseFromList(advice, ["Apply this correction", "Leave as it is"], choice =>
        {
            if (choice != 0)
            {
                Announce("left as it was", urgent: true);
                return;
            }

            if (_session.Map.Locate(at)?.Element.Id != placed.Element.Id)
            {
                Announce("the timeline changed while measuring, nothing applied", urgent: true);
                return;
            }

            Apply("colour", p => EditOperations.SetColour(p, at, result));
        });
    }

    /// <summary>The correction in words, starting from what it is now, so it is edited rather than retyped.</summary>
    private void TypeColour()
    {
        var at = _cursor.ProgrammeTime;

        if (_session.Map.Locate(at) is not { Media: not null } placed)
        {
            Announce("no footage under the cursor to correct", urgent: true);
            return;
        }

        var current = placed.Element.Colour ?? ColourCorrection.None;
        var initial = current.IsNeutral ? string.Empty : current.Describe();

        Prompt("Colour correction, like exposure up 1", initial, "Set", text =>
        {
            if (ColourCorrection.Parse(text) is not { } colour)
            {
                Announce($"\"{text}\" is not a colour correction. Say for example exposure up 1, "
                         + "warmer 20, saturation 110, or none", urgent: true);
                return;
            }

            Apply("colour", p => EditOperations.SetColour(p, at, colour));
        });
    }

    private void InsertHole() =>
        Prompt("What is missing here", string.Empty, "Insert", note =>
            Apply("insert hole", p => EditOperations.InsertHole(p, _cursor.ProgrammeTime, 2, note)));

    private void CycleVerbosity()
    {
        Project.Settings.Verbosity = Project.Settings.Verbosity switch
        {
            Verbosity.Terse => Verbosity.Normal,
            Verbosity.Normal => Verbosity.Verbose,
            _ => Verbosity.Terse,
        };

        _settings.Behaviour.Verbosity = Project.Settings.Verbosity;
        _settings.Save();

        Refresh();
        Announce($"{Project.Settings.Verbosity.ToString().ToLowerInvariant()} speech", urgent: true);
    }
}
