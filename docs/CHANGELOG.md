# Changelog

All notable changes to this project are listed here. The format follows
[Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/). Releases before 0.16.0 were not numbered and are listed by date.

## [Unreleased]

### Added
- GitHub Actions CI: Linux build and test with warnings as errors; Windows job that builds the WPF spike and runs Core tests, non-blocking.
- Weekly and on-demand Stryker.NET mutation testing workflow.
- Stryker.NET as a local dotnet tool: `dotnet tool restore`, then `dotnet stryker` in tests/AccessibleVideoEditor.Core.Tests.
- 30 tests for trim, roll, split re-anchoring, track removal, speed, span padding and transition clamping, found by the first mutation run (873 tests).
- Whisper runs inside the application through whisper.cpp and fetches its own model; `T` in the media bin transcribes, and `Escape` stops it from any view.
- `videocli doctor` says what is installed and what is missing; `--install` runs winget on Windows.
- Config, data, cache and model paths per operating system.
- Project files migrate from older versions through a version chain; version 1 is pinned by a committed golden file.
- Media paths are stored relative to the project folder, with the last known absolute path as a fallback.
- `Ctrl+Alt+M` finds missing media by name anywhere under a chosen folder. Opening a project says what is missing.
- `Shift+B` pans a track, typed and said in words.
- `Ctrl+Alt+B` adds a music bed from the cursor to the end; `Shift+D` sets how far it ducks.
- Colour correction per segment: exposure, warmth, saturation and contrast, said and typed in words. `Ctrl+Alt+C` measures the picture and suggests one; `Ctrl+Alt+Shift+C` types one.
- Every external program launches through one process runner, so tests can stand in for ffmpeg.
- Mutation-driven tests for edit verbs, clipboard, timecode, review, placement, multicam and the edit.md reader and writer. `EditOperations` 58 to 89 percent, `EdlReader` 34 to 80, `EdlWriter` 18 to 95 (1517 tests).

### Changed
- Documentation consolidated: README, CHANGELOG, docs/TODO.md, docs/WHATS_NEW.md, docs/MANUAL.md, docs/ARCHITECTURE.md, docs/SETTINGS.md. ROADMAP.md and AUDIT.md replaced by TODO.md; CLIENTS.md folded into ARCHITECTURE.md.
- Licensed under MIT.
- A new App project holds the open project, undo history, cursor, clipboard, unsaved flag, autosave and the shared sentences, with no toolkit in it. Every timer goes through a clock that tests can move by hand (1588 tests).
- Keys are resolved through the key map: a view's own key wins, and the palette runs what you choose.
- Durations are said "1 second", with a point in every language.

### Fixed
- The render now includes b-roll, graphics, detached audio and track level, mute, solo and effects. Before, only titles, cards and the first music bed reached the file.
- A rendered segment was reused after its fades, speed, effects, mute or volume shape changed, so the render kept the old version. The cache is now keyed on the exact filters used.
- Track mute, solo, lock, rename and level can be undone, and mark the project unsaved.
- Every edit marks the project unsaved.
- Escape in a list dialog closed it silently; it now says "cancelled". The question is also written above the list, not only in the title.
- Measuring sound or picture twice at once opened two answers over each other.
- Save As to a new folder no longer loses media paths.
- Cutting b-roll or a title no longer deletes the programme under it. Cut refuses a locked track.
- Reloading `edit.md` with a mistyped time changed the open project partway. It now reads into a copy and names the bad line. A reload also kept the project folder, so relative media paths still resolve.
- A double quote in a title or hole note no longer cuts it short in `edit.md`.
- `edit.md` lost quoted paths, title sub-cells, overlay delays and b-roll fit, and moved overlays after holes and pauses.
- Five edits were wrong or half done: roll, split, disable, caption and overwrite from a source.
- Group delete and subclip overwrite say which anchored items they lost.
- The timecode parser accepted NaN and negative parts.
- Every text prompt labels its field, says "nothing entered" when accepted empty, and says "cancelled" on Escape. Pan, level and ducking repeat what was refused.
- Dismissing the media chooser says "nothing chosen".

## [0.17.0] - 2026-08-16

843 tests.

### Added
- Shot descriptions: `Ctrl+F8` finds where the picture changes in the take under the cursor and has each shot described once.
- Moving the cursor announces a short shot label when the shot changes.
- `Ctrl+Alt+F8` gives the full description of the shot under the cursor.
- `Ctrl+Shift+Left` and `Ctrl+Shift+Right` move to the previous and next shot change.
- Shot descriptions are cached by file size and modification time, so footage is never described twice.
- Preferences window on `Ctrl+Comma`, built from ordinary form controls.
- Saving preferences says what changed, or that nothing did.
- Preferences correct invalid values out loud, such as a zero frame rate or an odd canvas width.
- `Ctrl+Shift+R` reverts to the last save, after asking.
- Opening a project with a newer autosave beside it offers the recovered work and says how much newer it is.
- Windows WPF spike in spikes/AccessibleVideoEditor.WpfSpike (outside the solution, never run); its README is the test script.

### Changed
- Autosave writes to `project.autosave.json` beside the project instead of over `project.json`.
- Recovered work opens unsaved.
- An explicit save clears the autosave file.
- Stream keys are deliberately not shown in preferences.
- `AppSettings.Defaults` and `AppSettings.Devices` now reach new projects and newly armed tracks; a track using a default input says "from preferences".
- `MainWindow` split into partial classes, from 4,452 lines to 1,174. No behaviour change.

### Fixed
- Autosave no longer overwrites `project.json` or clears the unsaved flag, so a deliberate save can always be returned to.
- A failing autosave now says so once instead of silently.
- MANUAL.md claimed `Ctrl+5` was a record view; it is the stream view.

## [0.16.0] - 2026-08-15

796 tests. The minor version equals the highest roadmap phase built.

### Added
- `Ctrl+Alt+A` on an overlay shapes position and opacity as named movements: slide in, fade up, rise into place.
- A slide ends where the placement says the layer sits.
- Overlay animation time is offset by the overlay's start on the timeline.
- WPF and AppKit front-end sketches.

### Fixed
- Overlay titles animated at the start of the video instead of at their own start.

## 2026-08-15 (audit gaps built)

Features the previous audit found missing. 787 tests.

### Added
- `U` in the bin names the marked range of a source as a subclip (a reference, not a copy). Duplicate names are refused.
- `Ctrl+Shift+G` names a run of segments as a group; `Ctrl+Alt+G` lists groups. Members stay individually reachable.
- Audio effects by name, such as room tone removal, rumble filter and levelling, on tracks and on segments, run in a fixed order.
- `Ctrl+F4` measures audio and suggests an effect and setting.
- `Ctrl+Alt+A` volume over time as named shapes: duck, fade up, fade down, ease in, hold quieter.
- Multicam sync by sound, with spoken confidence and angles that matched badly named.
- A digit cuts to that angle; cutting to an unsynced angle is refused.
- `Ctrl+F2` export presets, each saying what it will cost before it runs.
- Windows and Mac client options framed.

### Changed
- `Ctrl+F2` no longer starts a master render.

## 2026-08-15 (documentation and code agree)

Documentation and application brought into agreement. 695 tests.

### Added
- `N` toggles snapping and `Ctrl+Alt+R` ripple mode; both say what the mode now does and are not undoable.
- `Ctrl+A` selects the current segment and `Ctrl+Shift+A` the current track; refusals name the reason and keep the selection.
- WiringTests check that every menu item reaches a handler, every command exists, no two titles collide and reserved keys stay unclaimed.

### Changed
- Five commands with keys but no handler were removed from the registry: workflows, nudge by a frame, move to track above, export presets (later built).
- `review.describe` and `review.describeEdit` merged into one entry, with `Ctrl+Alt+D` as alternate.
- MANUAL, ROADMAP, ARCHITECTURE and AUDIT corrected to match the code.

### Fixed
- Any modified `R` (such as `Ctrl+R`) started a recording; only bare `R` does now.
- `Ctrl+F2` started a master render.
- The view list was wrong: `Ctrl+5` is the stream view, `Ctrl+6` the image editor, and there is no record view.
- `F5` arms a track; it is not "render draft".

## 2026-08-14 (first audit)

Everything the first audit found.

### Added
- Markers: add, remove, list and go to.
- Create titles, graphics and b-roll.
- Transcript search, to-do list, read me the edit, command palette, reload a hand-edited `edit.md`.
- Autosave every three minutes for a project that has a home, never prompting.
- `Ctrl+Shift+B` adds Ken Burns to a still.

### Changed
- Ken Burns is off by default.
- Twelve `async void` entry points guard their bodies and announce failures.
- Image editor decodes the raster once instead of twice.
- `MainWindow` split into two partials.

## 2026-08-14 (viewfinder, save and open)

### Added
- Project renamed to Accessible Video Editor.
- Viewfinder: face detection with spoken guidance, a panned and pitched tone that goes silent when you are framed, and guidance repeated only on change or after six seconds.
- `F8` in the viewfinder says what is in shot.
- The camera opens only on an explicit key and closes on Escape.
- `Ctrl+S`, `Ctrl+Shift+S`, `Ctrl+O`, `Ctrl+N` and a recent list.
- Opening or starting a new project while unsaved asks first, with No focused.
- `Ctrl+F1` About with version, credits and donation details.
- `Shift+F1` shows the whole keymap, grouped.
- Transition type, length, sound, audition and saved custom transitions.
- `Shift+G` sets any track's level.
- Wired six commands that had no way to be reached: set and audition transition, speed, insert hole, delete track, verbosity.

### Fixed
- Project round trip preserves mute, hide and disable, transition sound and length, track levels, custom transitions and element ids.

## 2026-08-14 (image editor)

### Added
- Image editor view on `Ctrl+6`; edits are non-destructive until export.
- Scanner-bed handling: find photographs, straighten and crop with `Shift+F`, split into files with `Shift+S`.
- Resize announcing the new size on every press; crop by name then by nudge.
- Shape language for drawing; every shape is a listed layer.
- Text shapes drawn at export by ffmpeg.
- Undo for pictures; `U` asks what would be undone; `Ctrl+Z` undoes the picture here and the video elsewhere.
- Colour correction by name; `Shift+V` measures and suggests.
- Levels (`;`), auto levels, histogram readout (`'`), per-channel levels (`:`), colour cast direction (`"`), auto colour levels.
- `W` while sweeping balances white on the pointer.
- `G` sweeps the picture with a pointer you can hear.
- `B` runs corrections over a folder, refusing to overwrite originals.
- `Shift+A` puts a card on a photograph; `I` sends the picture to the project.

### Fixed
- Skew estimator returned an arbitrary angle for a picture with no tilt.
- Rotation filter negated its angle, tilting scans the wrong way.
- Per-channel levels filter was missing an equals sign and ffmpeg rejected it.
- `Shift+;` and `Shift+'` were unreachable because they send a colon and a quote.
- A shape read back with the placement description instead of the cell name.

## 2026-08-14 (streaming)

### Added
- Streamer view with scenes, sources, preview and one chat area per platform; `Ctrl+Backtick` and `Ctrl+Shift+Backtick` cycle chat.
- Several services at once from one encode, with the strictest limit applied and named; one failing service does not drop the others.
- A digit cuts to that scene, announcing what is live and warning about missing video or audio.
- Chat for Twitch (anonymous IRC), YouTube (Data API) and Facebook (Graph API), with categories, earcons and rate limiting.
- Moderation over Twitch Helix; capabilities per platform read with `Shift+C`; banning confirms with No focused.
- Music playlists with shuffle and repeat modes.
- Stream health from encoder statistics: `H` asks; `Shift+F9` meters the live mix.
- `P` reads the preflight list; `Ctrl+Shift+L` goes live.
- Application settings in `~/.config/video/` and a separate owner-only secret store; stream keys are never spoken or read back; `Shift+K` lists which keys are saved.

### Fixed
- `HasAudio` claimed screen captures carry sound, producing a filtergraph that failed at go-live.
- Two View menu items were silently missing because their command ids did not exist.

## 2026-08-14 (visual timeline)

### Added
- Drawn timeline with track headers, lanes, ruler and playhead.
- Waveforms extracted in the background and cached by path, size and modification time.
- The marked range shown as a band; transitions hatched across their join; fades drawn as wedges.
- Mute, hide and disable look different without relying on colour.
- Zoom follows the cursor step size.
- One palette shared by CSS and drawing, text above 7:1 contrast, visible focus ring.
- Status line with its own surface and monospaced digits.

## 2026-08-13

### Added
- Recording: `R` or `Shift+F5` runs signal check, countdown, record and stop; the result becomes a take.
- Takes: recording again gives take 2; `T` and `Shift+T` cycle.
- Per-track input with `Ctrl+F5`; armed tracks announce their input; `F5` arms and disarms.
- Monitoring output with `Ctrl+Shift+F5`; per-track channel with `Ctrl+Alt+F5`.
- Every armed track records at once to its own file.
- Device listing that never opens a device.
- `Ctrl+T` adds a track; `Ctrl+Shift+Y` changes its type.
- `F9` viewfinder mode.
- Playback through mpv `edl://`: `Space`, `J`/`K`/`L`, `Ctrl+Space` audition.
- Segments announce themselves on boundary crossings.
- Audio scrub on cursor movement.
- `Shift+F9` VU meter with pitch for level and zone names on change; stopping reports the peak.
- Cards: five templates; `Ctrl+Shift+;` summarises a card.
- Transcript editing: `Ctrl+Shift+K` delete, `Ctrl+Shift+E` cut or restore, `Alt+Up` and `Alt+Down` reorder, `Ctrl+Enter` split.
- Cut and paste with `Ctrl+C`, `Ctrl+X`, `Ctrl+V`; a mismatched medium is refused out loud.
- Insert menu for track, segment, card, lower third, graphic, b-roll, hole, marker, import.
- Five views, switched with `Ctrl+1` to `Ctrl+4` and `F6`, announced by name.
- `Tab` moves to the next edit point on any track.
- `N` renames a track in the track editor.
- `Ctrl+M` as alternate for render on `F2`.
- `Ctrl+;` works in every view as the alternate to `F12`.

### Changed
- Menus, context menus and keys all invoke through one command table.
- Unbuilt commands say what they will do and when.
- Function keys restructured: `F1` help, `F2` render, `F3` find, `F4` quality, `F5` arm, `F6` views, `F7` to-do, `F8` describe, `F9` viewfinder, `F12` where am I.
- Programme time and playback time are translated rather than assumed equal.
- Both players are audio only.
- Device names come from PipeWire descriptions.

### Fixed
- Seeks were wrong by the length of any leading card.
- A seek right after `loadfile` was silently ignored.
- An mpv window opened and stole focus.
- mpv number parsing broke under comma-decimal locales.
- Transcript first line was blank for cards.
- Card text was missing from the cursor readout.
- `Ctrl+Left` and `Ctrl+Right` on an empty track claimed first or last segment.
- Context menu could open off-screen and be dismissed instantly.
- `Shift+,` and `Shift+.` interleaved segment starts and ends.
- Menu, context menu and key paths disagreed (Rename said "not wired").
- `F3`, `F4`, `F7`, `F8` and `F9` had registry entries but no handler.

### Removed
- The separate record view; recording happens on the track and timeline.
- Automatic ducking.

## 2026-08-12

### Added
- Core model, timeline mapping, edit operations, `edit.md` round trip, keymap registry with provenance.
- GTK4 via GirCore interface with full accessibility tree and announcements through `gtk_accessible_announce`.

### Removed
- Avalonia, abandoned because Orca could not see the window.
- The speech-dispatcher announcer.
