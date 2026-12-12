# To do

Everything open, in priority order within each section. Sizes: S is an
afternoon, M a few days, L a week or more. Done items leave this file and go to
[CHANGELOG.md](CHANGELOG.md).

## Before using it for real

1. **Exercise crash recovery.** Kill the process hard mid-edit, reopen the folder, confirm the autosave is offered. Built and unit-tested, never done for real. S
2. **Two-pass loudness and a loudness report.** Master render uses single-pass `loudnorm` to -14 LUFS. Measure first, then normalise, and say the integrated LUFS and true peak before and after. S
3. **A sighted check of one render.** The measurements are good; they are not a substitute for someone confirming the picture is right. B-roll, graphics and their placement reach the render only since this branch, and have never been watched. S
4. **Try the new key dispatch by ear.** Keys now go through `KeyMap`: a view's own key wins, Control and Alt chords mean what the registry says, and the palette runs what you choose. Check with Orca: that a text field keeps its keys, that menu items still read their shortcut, that the palette's 200 ms delay before running (`PaletteRunDelayMs`) lets the focus announcement finish, and that `Ctrl+M` and `Ctrl+Shift+P` doing something else in the Timeline and Stream views is acceptable. S
5. **Wire the last unwired keys.** `Shift+Space` loop, `Shift+F3` find previous, `Alt+Arrows` nudge placement. Listed in "Keys that do not work yet" in the manual. S
6. **Hear transcription through once.** `T` in the media bin, on a machine without the model: the download and transcription progress, `Escape` stopping it from another view, and that the startup summary is heard after Orca reads the window title. Check the startup summary on NVDA too: a polite announcement before the window has focus can be dropped. S
7. **Make ripple mode do what it says, or remove it.** `Ctrl+Alt+R` announces "ripple this track" and "ripple off", and no edit reads the setting: every edit ripples all tracks. An announcement that is false is worse than none. M
8. **Hear the mix in preview.** Preview plays the programme clips only. Music beds, detached audio, b-roll sound, ducking, and each track's level, pan, mute and solo are heard only in a render. M
9. **Cut and publish one real video.** The deciding criterion for 1.0.

## Tests and tooling

1. **Test that every registry key reaches a handler.** `KeyMap` now resolves every key, and `WiringTests` checks menu items and actions match ids. Still missing: a check that a key resolving to a command a view handles in its own switch actually has a case there. S
2. **Key matching on non-US layouts.** Keys go through `gdk_key_event_get_match`, which finds the Latin key on layouts like Russian. Shifted symbols are still normalised for US only, and AZERTY digits are untested. Add a fallback that scans the keycode's keyvals for a Latin one. S
3. **Pin the manual to the registry.** Extract the key tables from `docs/MANUAL.md` and check every key against `CommandRegistry`. The manual has drifted twice. S
4. **Raise the mutation score on the rest of Core.** All of Core was 55 percent before this branch. Since then `EditOperations` is at 89, `EdlReader` 80, `EdlWriter` 95, with clipboard, timecode, review, placement and multicam tested by their spoken sentences. Not yet run: `Card`, `TimelineLayout`, `TrackProbe`, `Preferences`, `Playlist`, `StreamAreas`. Rerun the whole of Core for a new baseline. M
5. **Assert spoken output everywhere else.** Done for the edit verbs. Every other announcement can still change to anything with no test failing. M
6. **Engine, Playback and Vision coverage** (44, 20 and 30 percent). Every program they launch now goes through `IProcessRunner`, so `FakeProcessRunner` can stand in for ffmpeg; the tests are unwritten. M

## Architecture

The reasons are in [ARCHITECTURE.md](ARCHITECTURE.md). Do these before the Windows head, or the Windows head re-implements the GTK one.

1. **An application layer.** New `AccessibleVideoEditor.App` project with an `EditorSession` that owns the edit session, workspace, cursor, clipboard, dirty flag and autosave, and runs commands by id. Move handlers out of `MainWindow.Commands.cs` one at a time. L
2. **Dispatcher and clock.** `IUiDispatcher` in place of `GLib.Functions.IdleAdd`, `IClock` and `ITimer` in place of `GLib.TimeoutAdd`, so autosave and playback ticks are testable. M
3. **Announcement text out of GTK.** A narrator in App builds every sentence, so a second client speaks the same words. M
4. **Move the views' key switches into the key map.** Each view still has a switch in `MainWindow.Keys.cs` for its own keys. Moving them to commands with handlers removes the last place a key can mean something the registry does not say. M

## Known bugs

Found by the mutation-testing pass and not yet fixed.

- An overlay anchored to the end of a segment reads back from `edit.md` with a fixed 3 second length. S
- A transition from the library reads back from `edit.md` as a custom one. S
- A placement cell outside 1 to 9 is accepted from `edit.md`. S
- Roll does not stop at a zero-length segment. S
- Overwrite from a source past the end of the programme, and range delete leaving cut elements behind, need a look. S
- A music bed ends where the last segment ended when it was added. Lengthening that segment, or adding segments after it, leaves the music short. S

## Editing

- Nudge by a frame, `Alt+Left` and `Alt+Right` (reserved). S
- Slip a clip's media inside its in and out points without moving it. S
- Move a segment to another track, `Alt+Up` and `Alt+Down` (reserved). Turning a spine element into an overlay is a design decision first. M
- Split edits (J and L cuts): audio leads or trails the picture. M
- Speed ramps as a named shape, like volume and position. M
- Keymap remapping in preferences. `CommandRegistry.Conflicts()` exists; overrides have nowhere to persist. M
- Workflows: record and run named command sequences, `Ctrl+Alt+K` and `Ctrl+Alt+Shift+K` (reserved; model built). M

## Audio

- Ducking from the transcript's word timings, so the music drops before the first word rather than after it. M
- Pan per segment. Pan per track is built. S
- An effect chain per track rather than per-segment presets only. M
- Submix or bus for music versus voice. M

## Picture

- Colour correction is built per segment: exposure, warmth, saturation and contrast, with measured advice. Still to do: LUTs via `lut3d`, correction per track, and colour in preview. S each
- Warmth correction is weak on dark footage with a strong cast: a cast of 15 on a dark clip still reads 16 after exposure up 1 and cooler 100. A tint control, green to magenta, or `colorbalance` would reach further. S
- Stabilisation via `vidstab`. M

## Output and publishing

- Chapters from markers, written as YouTube timestamps beside the render. S
- WebVTT alongside SRT, and burned-in captions for Shorts. S to M
- Thumbnail export: a frame grab or a card, through the image editor. S
- Render queue: several jobs, cancel, keep editing while it runs. M
- YouTube upload with title, description, tags, chapters and privacy. M

## Media

- Proxy media for 4K and long projects. M
- Hardware decode for preview where the machine has it. S
- Collect and archive: copy a project and only the media it uses into one folder. M
- Performance check on a one-hour project with a few hundred cuts. S

## Windows

Decided: a WPF head over the same Core. The spike in `spikes/AccessibleVideoEditor.WpfSpike` compiles and has never been run.

1. **Run the spike with NVDA and JAWS.** Its README is the test script. Decides whether there is a Windows head at all. S
2. Replace Linux-only pieces:
   - `libmpv.so.2` and `setlocale` from libc in `Playback/MpvClient.cs`; `pulse/` sink ids in `PreviewPlayer.cs`
   - `libSDL2-2.0.so.0` in `Audio/SdlAudioOutput.cs`
   - `v4l2`, `pulse` and `x11grab` capture in `Engine/Recorder.cs`, `Engine/SceneComposer.cs`, `Vision/ViewfinderCamera.cs`; Windows uses `dshow`, `gdigrab` or `ddagrab`
   - `/sys/class/video4linux` and `pactl` device discovery in `Vision/LinuxCaptureDevices.cs`
   - `parec` level metering in `Engine/LevelReader.cs`
   - font paths under `/usr/share/fonts` in `Engine/Fonts.cs`
   - `~/voice/venv/bin/python` in `Engine/WhisperTranscriber.cs`; Windows venvs use `Scripts\python.exe`
   - `File.SetUnixFileMode` in `Core/Settings/SecretStore.cs` throws on Windows; use DPAPI or an ACL
3. The CI Windows job builds the spike and runs Core tests without blocking a merge. Make it blocking once those tests pass.

## Streaming

- Saved stream setups, so scenes survive between sessions. S
- Twitch EventSub for follows and raids. M

## Small

- Toolbar for sighted collaborators. S
- The Media menu's transcribe item should read "Stop transcribing" while one runs. S
- Guard destructive commands against key auto-repeat. GTK4 does not say whether a press is a repeat, so holding Delete deletes many segments. Ignore a second press of the same destructive key within the repeat interval. S

## Deliberately not doing

| | Why |
|---|---|
| Modal tools (razor, slip, slide modes) | You cannot hear which mode you are in. Every tool is a verb instead. |
| Arbitrary keyframe points | Named shapes carry the decision; points do not. |
| Nested compound clips | Groups give the benefit without computing programme time through a tree. |
| One cross-platform UI toolkit | GTK does not map to UI Automation. Each platform gets a native head over Core. |
| Bundling ffmpeg, installers | Personal build. Whisper is built in and fetches its own model; ffmpeg is a package-manager install, and `videocli doctor --install` runs winget on Windows. Revisit if it is ever distributed. |
| GL Transitions and frei0r | Needs an ffmpeg rebuild; xfade's 58 transitions are plenty. |
