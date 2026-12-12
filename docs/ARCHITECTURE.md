# Accessible Video Editor: architecture

A blind-first video editor. It grew out of the `video-edit` Claude skill
(`~/scripts/vid`), which stays alive as a client of the same core. The
architecture exists to protect the interaction model.

## Layers today

Project references, as built:

- Core: references nothing
- Speech: Core
- Vision: Core
- Playback: Core
- Audio: Core, Speech
- Engine: Core, Vision
- App: Core
- Gtk: all of the above, plus GirCore
- Cli: everything except Gtk and App
- Tests: Core, Vision, Audio, Playback, Engine, App (not Gtk)
- WpfSpike: Core only

Everything below Gtk is UI-agnostic, so a second front end is a leaf change
in principle. In practice a lot of behaviour still lives in Gtk; see "Known
weaknesses and direction".

App is where that behaviour moves to. It holds:

- `EditorSession`: the project, its undo history, the cursor, clipboard,
  workspace and unsaved flag. Opening a project replaces the history and keeps
  the cursor, so a view never holds a stale one.
- `Autosaver`: the minute tick, the interval read on every tick, the recovery
  file, and saying a failure once.
- `Narrator`: the sentences every command shares, so far edit results, undo,
  redo and where am I.
- `IUiDispatcher`, `IClock` and `IClockTimer`, with `InlineDispatcher` and
  `ManualClock` for tests. Gtk's `GLibScheduler` is the only code that calls
  GLib timers, and a test enforces it.

## Principles

- **The application never synthesises speech.** `IAnnouncer` has one speaking
  implementation, and it calls `gtk_accessible_announce` (GTK 4.14+), which
  hands the text to the running screen reader with a priority. A
  speech-dispatcher announcer was tried and deleted: it talked over Orca, and
  its "interrupt" killed a process that had already exited.
- **Fast feedback is not speech.** Earcons, the sonified viewfinder and the
  audible meter are faster than any voice and do not compete with Orca. Words
  are for things that need words. `Progress` priority never queues; only the
  newest position is worth hearing.
- **Silence is the failure mode.** Nothing may snap, skip or fail quietly.
- **Structure is changed by commands, not typed syntax.** Nothing to get
  syntactically wrong, so no syntax checker.

## Document model

- One ordered **spine** of elements (speech spans, clips, holes, pauses).
  Order is the edit and defines programme time.
- Everything else (b-roll, titles, graphics, music, markers) stores a
  `TimeAnchor` (element ID plus offset), never an absolute time. Overlays then
  survive ripple edits; absolute times would break silently on every ripple.

### JSON is canonical; edit.md is a round-trip export

- The text format cannot hold stable IDs, and IDs carry undo ("element e7f2
  changed", not "line 14"), overlay anchoring, and cache keys of
  `(element, content)`.
- `EdlReader.Read(text, existing)` matches spans by source and timestamp and
  reuses IDs, so hand edits in pluma and edits by the Claude skill reconcile.
  `edit.md` syntax is validated on import, where a bad line is reported once.

### Two clocks

- Source time is a position in `take1.mkv`. Programme time is where it lands in
  the finished video. `TimelineMap` maps both ways; F6 between panes with the
  cursor intact is this map.
- Span padding is folded into the map, so programme time, source time and
  split points agree.
- A cut moment has no programme time: `FromSource` returns null and the UI says
  "cut, not in programme" rather than snapping somewhere plausible.

## Interaction model

- **The cursor belongs to the document**, not a pane. Panes render
  `DocumentCursor`; F6 changes the lens, not the position.
- **The transcript pane is a text editor over words.** Free text can only
  affect caption wording, so you get normal typing and selection at no risk.
  A text selection is a time selection: one object, two renderings.
- **Every cursor move announces what is under it** (`"0:12.4, blank"`,
  `"0:12.4, title, Cody Hurst"`). `TrackProbe` computes it; verbosity decides
  how much is spoken. Left/Right announces only what changed.
- **Navigation is structural.** Up/Down change track, Left/Right step by
  granularity, Ctrl+Up/Down change granularity, Ctrl+; reads full position.
  Granularity: frame, tenth, second, word, element, boundary, marker.
- **Audio scrub** plays a blip of the real audio at the cursor; at word
  granularity you hear the word.
- **Three deletes**, never collapsed:
  - Delete: ripple, closes the gap
  - Shift+Delete: lift, replaces the range with equal silence (needed for
    music and synced demos)
  - Ctrl+D: disable, non-destructive
- **Split before selection.** S splits at the cursor (Shift+S all tracks);
  `[` and `]` set a selection as a secondary tool. A split leaves a boundary
  you can navigate back to; an invisible range leaves nothing.
- **Holes** (`!hole dur=5 "explain the order panel"`) reserve space and block
  the master render as a lint error.
- **Cards** are one concept: a full screen on the programme track, a lower
  third on the graphics track with a transparent background. Layout defaults to
  a stack, and templates matter because there is no nudge-until-it-looks-right
  loop without sight.
- **Placement is a 3x3 numpad grid**: an even grid has no centre cell, 3x3 is
  the rule of thirds, the numpad maps 1:1. A second key picks a sub-cell, and
  the anchor derives from the cell so corner graphics do not drift off-canvas.

### Panes

- Order: Media bin, Tracks, Timeline, Transcript. Tab moves right, Shift+Tab
  back, matching the direction work flows.
- Tracks (headers) and Timeline (lanes) are separate so Delete is unambiguous
  and plain letters can be reused (M is mute on a header, marker on a lane).
- Pane order, names and empty states live in Core. An empty pane that says
  nothing looks broken; with no project every pane says "no project loaded".

### The drawn timeline

- `TimelineLayout` (Core) turns project, map and cursor into plain numbers;
  `TimelineCanvas` (Gtk) only paints them. The accessible model came first, so
  the picture never becomes the source of truth. The canvas takes no focus.
- Zoom is the step size (`TimelineZoom` uses the same `Granularity` as the
  arrow keys), and lane geometry comes from measured header rows.

## Preview and render

- **Live**: mpv plays the decision list via `edl://`. No encode, which is what
  makes the transcript editor feel alive.
- **Draft**: background re-render of dirty segments at 540p, because
  transitions, titles and ducking cannot be faked in playback.
- **Master**: 1080p plus `captions.srt`, on demand.
- Segment renders are content-hash cached; one changed line re-renders one
  segment.

## Recording

- `ViewfinderSonifier.Evaluate` is a pure function from framing error to tone:
  pan (double-encoded into pitch, since pan is unreliable on laptop speakers),
  pitch for vertical offset, beep tempo for distance.
- Target is the eyeline at the upper third. On target the tone stops with a
  "locked" chime; a tone through the whole take is unusable.
- Arming a track sets the record target, binds the device, and runs the signal
  check (live mic, non-black frames, disk space). `DriftMonitor` logs framing
  and exposure problems during a take.

## Decisions and their cost

- **GTK4 through GirCore, not Avalonia.** Avalonia was spiked first and Orca
  could not see the window at all (Insert+T: "could not find current
  location") while AT-SPI was verified healthy. The Avalonia head was deleted.
  Cost: GTK does not map to UIA or NSAccessibility, so this is Linux-first.
- **No Qt.** GTK was working and Orca reads it; no case was made for a second
  Linux toolkit.
- **Transcript-first editing.** The spoken words are the content, and a text
  editor is the interface a screen reader user already has the best skills for.
- **Personal-use build, Linux first.** No installers; device access sits
  behind interfaces so other platforms are a leaf change.
- **Torch Whisper venv kept.** Not portable, but about 20x realtime and zero
  packaging work.
- **System ffmpeg via shell-out.** Keeps the x264 GPL question closed until
  something is distributed.
- **`double` seconds, not rational frame time.** Matches ffmpeg and Whisper;
  can drift at boundaries on non-integer frame rates.
- **Snapshot undo, not inverse commands.** More memory; cannot drift from the
  model.
- **mpv in its own window.** No embedded video surface; costs the primary user
  nothing and removes the fiddliest toolkit problem.

## Known weaknesses and direction

Findings from a code review, each checked against the code.

1. **No application layer.**
   - Commands are a `Dictionary<string, Action>` of closures registered in
     `MainWindow.Commands.cs` (`RegisterActions`).
   - Each view still has its own key switch in `MainWindow.Keys.cs`, though
     Control and Alt chords and the fallback now resolve through `KeyMap`.
   - Navigation logic such as `JumpEditPoint` and the announcement wording are
     in Gtk (about 285 `Announce` call sites). A WPF client would redo all of
     it.
   - Direction: `EditorSession` exposing `Execute(commandId)` returning an
     announcement, refresh flags and prompt requests, with the narrator
     building all announcement text. The session, autosave and a first
     narrator exist; commands and most sentences are still in Gtk.
2. **GTK news up concrete services.** `PreviewPlayer`, `FfmpegRenderEngine`,
   `FrameDescriber`, `ShotDescriber`, `FfmpegProbe` are constructed directly.
   `IRenderEngine` and `IPreviewPlayer` exist, but `PreviewPlayer` does not yet
   implement `IPreviewPlayer`, and the other three have no interface.
3. **`IAnnouncer` is the right seam** for Windows and macOS (`Say` with
   priority, `Earcon`), but lacks `Stop`/`Interrupt`.

Done since the review:
- `IProcessRunner` is behind every program launched: ffmpeg, ffprobe,
  Whisper, winget, `parec` and `claude`. `FakeProcessRunner` stands in for
  them in tests.
- `IAppPaths` is the one place that knows XDG or `%APPDATA%`.
- `ProjectMigrations` upgrades older `project.json` files step by step, with a
  golden v1 fixture.
- `KeyMap` resolves a `KeyGesture` in a view to a command, with no GTK in it.
- `MediaPaths` is the one place a source's file is found.
- The App layer: `EditorSession`, `Autosaver`, `Narrator`, and the dispatcher
  and clock seams behind all 18 GLib timer and idle sites.

Target layering:

- Front ends: Gtk, Wpf, later Mac, Cli
  - App (`EditorSession`, key map, narrator)
    - Services: Engine, Playback, Audio, Vision, all through `IProcessRunner`
      - Core: pure, with `IAppPaths`
- Speech holds `IAnnouncer`, used by the front ends and App.

## What in Gtk is generic

The Gtk project is about 11,000 lines. Roughly 4,000 of them are behaviour a
second head would otherwise write again. The rest is genuinely toolkit work.

- **Behaviour with almost no toolkit calls.** These move to App nearly as
  they stand, once the seams below exist.
  - `MainWindow.Library.cs`: subclips, groups, multicam, effects, sound
    advice, automation, export presets. No GTK calls at all.
  - `MainWindow.Playback.cs`: transport, shuttle, audition, scrub, missing
    media before play.
  - `MainWindow.Commands.cs`: the command table itself, id to handler.
  - `MainWindow.ImageCommands.cs` and `MainWindow.Shots.cs`.
  - Most of `MainWindow.Project.cs`: new, open, save, recent, autosave,
    recovery, the dirty flag and asking before discarding work.
  - Most of `MainWindow.Media.cs` and `MainWindow.Capture.cs`: import,
    transcribe, relink, quality, the recording state machine and takes.
  - The caret-to-segment mapping and caption commit in
    `MainWindow.Transcript.cs`.
  - Every announcement sentence, which becomes the narrator.
  - The view key switches in `MainWindow.Keys.cs`, which become `KeyMap`
    entries with handlers.
- **Seams needed to move them.**
  - `IUiDispatcher` and `IClock`, which exist.
  - `IPrompter`: choose from a list, ask for text, confirm, choose a file,
    choose a folder. Every chooser in Library and Media is one of these five.
  - `IAnnouncer`, which exists.
  - `IPreviewPlayer`, which exists; `PreviewPlayer` has to implement it.
  - Refresh flags: a command says which views changed, and the head redraws
    them.
- **Toolkit work, which stays in each head.**
  - The window, panes and menu bar. `Menus.cs` builds menus from registry
    ids; the table is generic, `Gio.Menu` is not.
  - `TimelineCanvas` drawing and its accessible tree, and `Theme`.
  - Widget layout in `CardEditor`, `ImageView`, `StreamView`,
    `MainWindow.Dialogs.cs`, `MainWindow.Preferences.cs`. Their models are
    already in Core.
  - `GtkAnnouncer`, `KeyEvents` (Gdk key to `KeyGesture`) and
    `ViewfinderSession`'s timer glue.

## Other platforms

GTK stays the Linux client. This is about a second head for Windows and
possibly macOS over the same Core.

### What ports

- Core: yes, pure C#.
- Engine: yes, once ffmpeg and ffprobe are located rather than assumed on PATH.
- Audio: yes, SDL2 exists everywhere.
- Playback: yes, libmpv exists everywhere.
- Speech: the interface ports, the implementation does not.
- Vision: capture is behind an interface; the X11 grab and `/dev/video0` are
  not portable. `Fonts.cs` looks in Linux font directories.
- Gtk: no. This is the whole job, and see the weaknesses above for how much
  logic it currently holds.

### The deciding question

Can a custom-drawn timeline expose itself to a screen reader, and can the
application push an announcement with a priority? A toolkit that cannot do
both is not a candidate.

### Options

- **.NET MAUI: no.** Windows is WinUI 3 (UIA, sound), but macOS is Mac Catalyst,
  its least-exercised target. `SemanticScreenReader.Announce` has no priority or
  interrupt, and a custom timeline needs per-platform peers anyway, so the
  one-codebase saving vanishes where the difficulty is.
- **WPF on Windows, native AppKit on macOS: recommended.** WPF has the most
  mature UIA, `AutomationPeer` is well trodden, NVDA and JAWS handle custom
  WPF controls, and `RaiseNotificationEvent` matches `gtk_accessible_announce`
  including priority. On macOS only a real `NSAccessibilityElement` tree gets
  VoiceOver to read a custom timeline, and `NSAccessibilityPriorityLevel` is the
  only macOS route with priority. Cost: two heads.
- **Avalonia, Windows only: credible but cautioned.** Its UIA backend is its
  strongest, but the Linux failure shows accessibility quality varies sharply
  by platform.
- **Web or Electron: no.** ARIA is excellent, but the viewfinder tone, audible
  meter and audio scrub need low-latency continuous audio, which Web Audio
  handles badly.

### Plan

- Windows first: it has the larger NVDA and JAWS audience, WPF is the closest
  match to GTK, and it is C# so everything below the UI comes free. macOS is
  deferred, not guessed at.
- **Spike before anything else.** `spikes/AccessibleVideoEditor.WpfSpike` is a
  four-track drawn scrubber with an `AutomationPeer` tree and an announcer at
  priorities, referencing Core only. It compiles on Linux with
  `dotnet build -p:EnableWindowsTargeting=true`, which proves API validity and
  nothing about screen readers.
  - Status: written, never run. Run it under NVDA and JAWS and record the
    result and versions here; its README is the test script.
  - Both read it: build the head. Neither: use native Win32/UIA or WinUI.
  - Nothing else is built until the spike is run.
- Head shape: a UIA announcer over `AutomationPeer.RaiseNotificationEvent`
  (`MostRecent` for urgent, `All` for normal), a `TimelineCanvas` with its peer,
  a key router, then views in order of use. macOS is either Swift/AppKit over a
  JSON-RPC-over-stdio server (not yet written) or AppKit in C# bindings, with
  one `NSAccessibilityElement` per track.
- Also to solve: locating ffmpeg and Whisper (bundling reopens the x264 GPL
  question), and platform capture behind the existing interface.

## Risks

The scrubber's feel is unproven. The granularity model and announcement design
have no prior art and decide whether this is a joy or unusable. Prototype early
and expect to throw the first version away.
