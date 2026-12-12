# Accessible Video Editor: manual

Keyboard-driven, screen-reader-first video editing. Every action is spoken. Design reasons are in [ARCHITECTURE.md](ARCHITECTURE.md).

Keys are checked against `CommandRegistry.cs` and the key handlers in `MainWindow.Keys.cs`. `AccessibleVideoEditor.Cli keys` prints the registry. F1 lists the keys valid where you are; Shift+F1 reads the whole keymap.

## Getting started

Build and run: see [README.md](README.md). A couple of seconds after start, the editor says what is missing, if anything; `Ctrl+Shift+F1` reads how to install it.

1. `Ctrl+N` new project, or `Ctrl+O` open one. A project is a folder holding `project.json`.
2. `Ctrl+4` media bin, then `Ctrl+I` to import video, audio or images.
3. `T` on a source transcribes it and inserts it at the cursor, one segment per sentence.
4. `Ctrl+1` timeline: move, split, delete, add transitions.
5. `F2` renders the master.

Every command is in the menu bar and the command palette (`Ctrl+Shift+P`, except in the Stream view, where that key announces to chat). Choosing one in the palette runs it once focus is back where you were. A few keys are not wired yet; see "Keys that do not work yet".

## Concepts

- **Segment**: one piece of content on one track: a sentence, clip, card, image, music bed or hole. Splitting one gives two. It is what you select, delete, trim, mute and move.
- **Programme track**: the spine and the story, in order. It is a sequence, not a ruler: deleting a segment closes the gap, and everything anchored to it on other tracks moves with it.
- **B-roll track**: picture replaces the programme picture while the programme audio keeps playing. The same clip on the Programme track is a cut: its picture and sound both take over. B-roll is a placement, not a kind of file.
- **Graphics track**: titles, cards, images and logos composited on top. **Music track**: beds and extra audio. Higher tracks composite over lower ones.
- **Mute** silences audio and keeps picture ("audio muted"). **Hide** removes picture and keeps audio ("picture hidden"). **Disable** removes the segment from the programme but keeps it in the document and restorable ("cut").
- **Card**: a composed screen of a background plus text and image layers. On the Programme track it is full screen and narration stops. On the Graphics track with a transparent background it composites over video; a lower third is exactly this. Inserting a card adds a new segment with its own duration.
- **Hole**: reserved blank space with a note. It appears in the to-do list and blocks the master render until filled.

## Keys that work in every view

| Key | Action |
|---|---|
| `Ctrl+1` | Timeline |
| `Ctrl+2` | Tracks |
| `Ctrl+3` | Transcript |
| `Ctrl+4` | Media bin |
| `Ctrl+5` | Stream |
| `Ctrl+6` | Images |
| `F6` / `Shift+F6` | Next / previous view |
| `F1` | What can I do here |
| `Shift+F1` | Read the whole keymap |
| `Ctrl+F1` | About |
| `Ctrl+Shift+F1` | What is installed, and how to install what is missing |
| `F12` or `Ctrl+;` | Where am I: view, track, segment, time, state |
| `Ctrl+Shift+P` | Command palette |
| `Ctrl+Comma` | Preferences |
| `Applications` or `Shift+F10` | Context menu for what is focused |
| `Ctrl+N` / `Ctrl+O` | New / open project |
| `Ctrl+S` / `Ctrl+Shift+S` | Save / save as |
| `Ctrl+Shift+R` | Revert to the last save (asks first) |
| `Ctrl+I` | Import video, audio or images |
| `Ctrl+Alt+M` | Find missing media |
| `Ctrl+Q` | Exit |
| `Ctrl+Z` | Undo (the picture in the Images view, otherwise the video) |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Copy / cut / paste |
| `Ctrl+T` | New track |
| `F2` | Render master |
| `Shift+F2` | Render draft (540p) |
| `Ctrl+F2` | Export presets |
| `F3` | Find in the transcript |
| `F4` | Picture and sound quality of this segment |
| `Shift+F4` | Quality across the whole project |
| `Ctrl+F4` | What is wrong with this sound |
| `F5` | Arm or disarm the focused track |
| `Shift+F5` | Start or stop recording |
| `Ctrl+F5` | Choose this track's input |
| `Ctrl+Alt+F5` | Choose this track's input channel |
| `Ctrl+Shift+F5` | Choose the monitoring output |
| `F7` | To-do list: holes, missing files, empty cards, issue markers |
| `F8` | Describe the frame under the cursor |
| `Shift+F8` | Read me the edit |
| `Ctrl+F8` | Describe every shot in the take under the cursor |
| `Ctrl+Alt+F8` | Full description of the shot you are in |
| `F9` | Viewfinder |
| `Shift+F9` | Audible level meter |

Views are announced by name. Switching says what is in the view: "timeline editor. 6 segments, 28 seconds, 1 hole outstanding." A status line shows position, duration, step size and focused track in every view.

Unsaved changes: opening or creating a project asks first, with No focused.

## Timeline (Ctrl+1)

One header row per track, each saying what is under the cursor on that track. Up and Down move between rows at a fixed time, which reads the vertical slice of the edit. The drawn timeline is output only: it takes no focus and is built from the same model as the speech.

### Moving

| Key | Action |
|---|---|
| `Up` / `Down` | Focus track above / below |
| `Left` / `Right` | Move by the step size |
| `Ctrl+Left` / `Ctrl+Right` | Previous / next segment start on this track |
| `Shift+,` / `Shift+.` | Start / end of the current segment; press again to walk back or on |
| `Ctrl+Shift+Left` / `Ctrl+Shift+Right` | Previous / next shot change |
| `Tab` / `Shift+Tab` | Next / previous edit point on any track |
| `-` / `=` | Zoom out / in |
| `Home` / `End` | Start / end of the programme |
| `Ctrl+;` | Where am I |

Zoom and step size are one control. Ladder, coarse to fine: marker, boundary, segment, word, second, tenth, frame. Moving into a new segment announces its text; moving within one stays terse. Moving plays a short blip of the real audio at that point (scrub; turn off with `AudioScrub` in project settings).

### Selecting

| Key | Action |
|---|---|
| `I` or `[` | Mark in |
| `O` or `]` | Mark out |
| `Ctrl+A` | Select the segment under the cursor |
| `Ctrl+Shift+A` | Select everything on this track |
| `Ctrl+Shift+Semicolon` | Speak the selection; with nothing selected, describe the card under the cursor |
| `Escape` | Clear the selection |

A marked range wins over the segment under the cursor. With neither, a verb says "nothing under the cursor".

### Editing

| Key | Action |
|---|---|
| `S` | Split at cursor |
| `Shift+S` | Split every track at cursor |
| `Ctrl+J` | Heal a split: rejoin two halves of one shot |
| `Delete` | Ripple delete: remove and close the gap |
| `Shift+Delete` | Lift: remove, leave silence of the same length |
| `Shift+E` | Disable or restore the segment |
| `Alt+[` / `Alt+]` | Trim head / tail to the cursor |
| `Ctrl+C` | Copy the marked range (mark a range first) |
| `Ctrl+X` / `Ctrl+V` | Cut / paste at cursor, also between tracks |
| `M` | Add a marker |
| `Shift+M` | Remove the marker here |
| `Ctrl+M` | List the markers; Enter goes there |
| `N` | Snapping on or off |
| `Ctrl+Alt+R` | Cycle ripple mode: off, this track, all tracks |
| `Ctrl+Shift+G` | Group the marked segments under a name |
| `Ctrl+Alt+G` | Group list: go to, collapse, expand, rename, ungroup, delete |
| `Ctrl+E` | Edit the card under the cursor |
| `Ctrl+Shift+F` | Fades for this segment |
| `Ctrl+Shift+D` | Detach or reattach this segment's audio |
| `Ctrl+Alt+E` | Audio effects, on this track or this segment |
| `Ctrl+Alt+A` | Change over time: volume on a segment, position and opacity on an overlay |
| `Shift+G` | Set this track's level |
| `Shift+B` | Pan this track: centre, or left or right and a percentage, like left 30 |
| `Shift+D` | How far the music bed here ducks under speech, in dB; 0 for none |
| `Ctrl+Alt+C` | Measure this segment's picture and suggest a colour correction to apply or leave |
| `Ctrl+Alt+Shift+C` | Type this segment's colour correction, like exposure up 1, warmer 20, saturation 110 |
| `X` | Set the transition at this boundary |
| `Shift+X` | Audition the transition |
| `1` to `9` | Cut to that multicam angle at the cursor |
| `Ctrl+Alt+F` | Remove filler words (marked cut, not deleted) |
| `Ctrl+Alt+S` | Remove long silences |
| `Ctrl+Alt+P` | Report speaking pace |
| `Ctrl+Alt+D` | Read me the edit |
| `Ctrl+F` | Find |

Delete is ripple here and lift on `Shift+Delete`; Premiere has them the other way round. Ripple mode and snapping are announced when changed and are not undoable. Ripple mode is not yet obeyed: every edit ripples all tracks whatever it says. Pasting onto a track of the wrong medium is refused aloud.

Colour correction belongs to a segment and has four controls: exposure in stops, warmth, saturation and contrast in percent. `Ctrl+Alt+C` measures the picture through any correction it already has and suggests the whole correction, for example "take1.mkv is dark and warm. Suggest exposure up 1.25 stops, cooler 60 percent". Pressing it again after applying refines it, and it says when a correction is as far as it goes. `Ctrl+Alt+Shift+C` opens the correction in words for you to edit; "none" removes it. Both can be undone. Preview does not show colour; a draft render does.

### Playback

| Key | Action |
|---|---|
| `Space` | Play / pause |
| `J` `K` `L` | Shuttle back / stop / forward |
| `Ctrl+Space` | Audition 1.5 seconds either side of the cursor |
| `T` / `Shift+T` | Next / previous take of this segment |

Playback is audio only, through mpv's `edl://` of the decision list: nothing is encoded, so an edit is audible at once. Segments announce themselves at boundary crossings: sentence text, transitions, "b-roll", cards. The cursor follows playback and playback stops at the end. Cards, holes and pauses have nothing to preview and are skipped with a spoken note. Missing media is reported ("cannot play: take1.mkv not found on disk"). Verbosity (`Ctrl+Alt+V` cycles it) is off, boundaries only (default) or everything.

### Transitions

A transition belongs to the boundary entering a segment on the Programme track and occupies the head of that segment. Landing in one says "0:04.5, transition, wipeleft, 1 second". `X` offers type, length, sound, audition and your own saved transitions (an xfade name or expression, kept by name). Sound belongs to the boundary and moves with it. 58 transitions exist; fade, the four wipes and fadeblack are the safe ones.

### Stills

An image has no length of its own: four seconds by default. `Ctrl+Shift+U` sets the duration and `Ctrl+Shift+B` cycles movement (zoom in, zoom out, pan left, pan right, off). A still does not move unless asked.

## Tracks (Ctrl+2)

One row per track, announcing name, medium and any state that is on. Plain letters are safe because nothing here is a text field.

| Key | Action |
|---|---|
| `Up` / `Down` | Focus track above / below |
| `M` | Mute or unmute |
| `S` | Solo or unsolo |
| `L` | Lock or unlock (locked tracks are excluded from ripple) |
| `N` | Rename |
| `Shift+G` | Set the level in dB |
| `Shift+B` | Pan |
| `Ctrl+T` | New track; asks for the type |
| `Delete` | Delete this track, confirming first |
| `F5` | Arm or disarm |
| `Shift+F5` or `R` | Start or stop recording |
| `Ctrl+F5` | Choose input |
| `Ctrl+Alt+F5` | Choose input channel |
| `Ctrl+Shift+F5` | Choose monitoring output |

Mute, solo, lock, rename, level and pan are undoable. A locked track refuses level and pan.

Change a track's type (video, audio, image, mixed) from the track context menu or the palette. Arming sets the record target, names its input and runs the signal check (non-silent microphone, non-black frame, disk space). `R` also works in the Timeline.

## Transcript (Ctrl+3)

The same edit as text, one line per segment. Speech lines show words; others show `[card: ...]`, `[clip]`, `[hole: ...]`, `[pause 0.7s]`. Disabled segments stay visible as `[cut]`.

| Key | Action |
|---|---|
| `Ctrl+Shift+K` | Delete this segment |
| `Ctrl+Shift+E` | Cut or restore this segment |
| `Alt+Up` / `Alt+Down` | Move this line earlier / later; the video reorders |
| `Ctrl+Enter` | Split at the word the caret is on |
| `Ctrl+Shift+C` | Caption on or off for this segment |
| `Ctrl+;` | Read this line's position, times and text |
| `F3` | Find |

Typing edits caption text only, never the cut (announced on first keystroke). Caption edits commit when the caret leaves the line. A caption equal to the transcript clears the override. Editing a bracketed line is discarded ("that line is not editable text"). `[cut]` lines can be restored and moved. The cursor is shared with the Timeline: switching views keeps your place. Landing on a cut line says "cut, not in the programme".

## Media (Ctrl+4)

Everything imported, with `ffprobe` results: resolution, frame rate, duration, and each audio track by name (for `record-screen.sh`: 0 mix, 1 microphone, 2 system audio).

| Key | Action |
|---|---|
| `Ctrl+I` or `I` | Import |
| `Enter` or `,` | Insert the marked range at the cursor, rippling |
| `.` | Overwrite at the cursor |
| `U` | Make a subclip of the marked range |
| `Shift+U` | Subclip list: Enter inserts one at the cursor |
| `T` | Transcribe and insert at the cursor, one segment per sentence |
| `M` | Make a multicam group |
| `Shift+M` | Sync the angles by sound |
| `F4` | Quality report |

Subclips are named references, not copies; removing one leaves what you already placed. Marks given backwards are read as a range; marks past the end clamp. Duplicate names are refused.

Multicam: sync reports how well each angle matched and names poor ones. A poorly matched angle is refused for switching. In the Timeline, a digit cuts to that angle at the cursor; the transcript stays with the take.

Transcribing: the first time downloads the speech model, about 574 megabytes, to the editor's data folder. Progress is said at each quarter. `Escape` stops it from any view; `T` again stops it from here. A source transcribed once is not transcribed again: `T` inserts the saved transcript straight away.

To cut several videos together: import each, press `T` on each in turn, then delete the sentences you do not want in the Transcript view.

## Stream (Ctrl+5)

Areas, in order: scenes, sources, preview, then one chat area per platform. Chat is per platform so a reply cannot go to the wrong audience. Single letters are safe because the only text field is the reply box, which is checked first.

| Key | Action |
|---|---|
| `` Ctrl+` `` / `` Ctrl+Shift+` `` | Next / previous area |
| `1` to `9` | Cut to that scene |
| `N` | New scene |
| `Shift+N` | Starter setup: face cam and screen share |
| `F2` | Rename scene (renders the master in every other view) |
| `A` | Add a source: camera, screen, microphone, image, video, looping music |
| `V` | Show or hide a source |
| `M` | Mute a source |
| `[` / `]` | Move a source back / forward |
| `Delete` | Remove the scene or source, by area |
| `C` | Connect Twitch chat |
| `Y` | Connect YouTube chat |
| `F` | Connect Facebook comments |
| `Shift+C` | What can I do in this chat |
| `R` | Reply in the chat you are in |
| `Ctrl+Home` | Back to live chat |
| `D` | Delete this message |
| `T` | Time out this person (ten minutes) |
| `B` | Ban this person (asks first, No focused) |
| `Shift+P` | Pin this message |
| `Ctrl+Shift+P` | Announce in chat (Twitch only). The palette is in the menu bar here |
| `Space` / `Shift+Space` | Play / stop the playlist |
| `Shift+Right` / `Shift+Left` | Next / previous track |
| `Shift+S` | Shuffle |
| `Shift+A` | Add music |
| `H` | Stream health: bitrate, frame rate, dropped frames |
| `Shift+F9` | Meter the live mix |
| `K` | Set a stream key (Twitch, YouTube or Facebook) |
| `Shift+K` | Which keys are saved (names only) |
| `P` | Preflight: what to fix before going live |
| `Ctrl+Shift+L` | Go live, or stop |

- One encode goes to every destination, so settings satisfy the strictest service, and the app says which. A dropped service does not stop the others.
- Stream keys and tokens are never read back, spoken or logged. They are stored per [SETTINGS.md](SETTINGS.md).
- Twitch reads chat with no account. YouTube needs an API key and the live video id; Facebook needs a page token and video id. Posting and moderating on YouTube needs sign-in. Missing pieces are said aloud.
- Chat messages that want you (your name, first-time chatter, question, moderator) get their own earcons. A busy chat becomes a count; scrolling back counts new messages instead of reading them.
- Facebook hides rather than deletes and blocks rather than times out. No platform lets an outside app pin; `Shift+C` says what is possible. Twitch moderation uses its API.
- Music plays on this machine and needs a desktop-audio source in the scene to reach the stream; starting it says if there is none.
- Dropped frames, encoder lag and recovery each play an earcon once.

## Images (Ctrl+6)

Nothing touches the file until saved. A crop is a rectangle, a resize is a size, a rotation is an angle, a drawing is a shape in a list, so everything is reversible and readable. Opening a picture reports size, shape, tilt and empty margin.

| Key | Action |
|---|---|
| `O` | Open a picture |
| `E` | Save it |
| `F8` | What does it look like |
| `Arrows` | Resize; each press says the size (`Ctrl` for a bigger step) |
| `L` | Lock or unlock the shape |
| `S` | Size presets: half, double, fit 1080, fit 4K |
| `C` | Crop to the picture (remove empty margin) |
| `Shift+C` | Crop to a shape: square, 16 by 9, 4 by 5, anchored on a cell |
| `Shift+Arrows` | Move one crop edge |
| `Shift+R` | Back to the whole picture |
| `T` | Straighten by the measured angle |
| `[` / `]` | Turn a quarter left / right |
| `Shift+F` | Fix the scan: straighten and crop |
| `Shift+S` | Split into one file per picture |
| `Shift+D` | Draw something, said as a sentence |
| `Delete` | Remove a shape |
| `K` | What colours are on it |
| `P` | What colour is that point |
| `U` | What would undo do |
| `Ctrl+Z` | Undo |
| `V` | Correct the colour |
| `Shift+V` | What is wrong with the colour |
| `;` | Levels |
| `Shift+;` (`:`) | Levels per channel |
| `'` | Read the histogram |
| `Shift+'` (`"`) | Which way is the colour pulling |
| `B` | Do this to a whole folder |
| `Shift+A` | Put a card on it (the timeline's card editor) |
| `I` | Send it to the project media bin |
| `G` | Sweep: a pointer you can hear |

Sweep mode (arrows move the pointer instead of resizing):

| Key | Action |
|---|---|
| `Arrows` | Move the pointer |
| `Enter` | Read what is under it |
| `1` to `9` | Jump to that cell |
| `+` / `-` | Finer / coarser step |
| `F12` | Exact position |
| `W` | White balance on the pointer: sweep to something that should be grey |
| `Escape` or `G` | Leave |

Tone is panned to horizontal position and pitched to height. It speaks only on entering a new cell.

Drawing sentences:

    circle at centre, radius 20 percent, white
    rectangle at bottom left, 30 percent, red
    line from top left to bottom right, yellow
    gradient navy to black
    text "Chapter one" at centre, white

- Each shape is a layer that reads back as its sentence and says how much it covered. Text is drawn at export with an outline chosen from its brightness.
- Resize: the shape is locked by default; unlocked, each press says the ratio drift. Enlarging past the original warns of softness; each change gives print size at its dpi and approximate file weight.
- Scanner case: one picture found, 2400 by 1600, rotated 2.4 degrees, filling 38 percent. `Shift+F` fixes it; several pictures on the bed are split with `Shift+S`.
- Colour: `V` offers brighter, warmer, punchier, lift the shadows, each said in stops or kelvin. `Shift+V` advises using the same names. Levels auto sets points from the histogram and warns on banding. `Shift+'` reports a cast as a direction and percentage.
- Batch: corrections travel, geometry is measured per picture. It states what it will do and asks before running, skips unreadable files by name, and never overwrites originals.

## Preferences (Ctrl+Comma)

An ordinary form: GTK labels and checkboxes carry their own roles to Orca. Six groups: speech (verbosity, earcons, follow playback, your name), saving and output (autosave interval, render directory), new-project defaults (canvas, frame rate, snapping, ripple, scrub, still duration, loudness), devices, chat, tool paths. File locations are in [SETTINGS.md](SETTINGS.md).

- Saving says what changed: "settings saved. Speech is verbose, and autosave is off." An unchanged save says so.
- Unusable values are corrected aloud, for example "the canvas is now 1920 by 1080, because video cannot be an odd number of pixels."
- Stream keys are not here; set them with `K` in the Stream view.
- A track armed with no input takes the preferred device and says "from preferences".

## Recording and takes

Input is a property of the track, by type:

| Track medium | Records from |
|---|---|
| Video or mixed | Cameras |
| Audio | Microphones and system-audio sources |
| Image | Nothing; cannot be armed |

1. Arm the track (`F5`), choose its input (`Ctrl+F5`) and channel if the interface has several (`Ctrl+Alt+F5`: both, left, right). The monitoring output (`Ctrl+Shift+F5`) is a project setting separate from any input.
2. Press `Shift+F5` or `R` (in Tracks or Timeline). The signal check captures one second. A silent microphone and a black picture refuse to record; clipping warns but records.
3. A spoken countdown: three, two, one.
4. Recording goes to `~/.local/share/videoedit/recordings`. Press again to stop; ffmpeg finishes cleanly.
5. The result becomes a take on the segment at the cursor and is the active one.

- Every armed track records at once to its own file; devices are all checked first. A multi-angle recording goes to the media bin as separate footage, not takes.
- Recording again into the same segment gives take 2, not a new segment. `T` / `Shift+T` cycles, announcing "take 2 of 3, 4.1 seconds" and any capture issues. The original media is take 1; rejected takes stay in the document; anchored overlays and markers stay attached.
- Recording into a hole: cursor on the hole, arm, record. The take splices in at that point.
- Listing devices never opens one. `AccessibleVideoEditor.Cli devices` prints the same list.

Viewfinder (`F9`, a mode): says "opening the camera" first. A tone is panned to where your face is, pitched to how high, and ticks faster the closer you are. Silence means framed. Words only when guidance changes ("move left", "raise the camera"). `F8` says what is in shot. `Escape` closes it and turns the camera off. It detects a face; it does not identify one.

Level meter (`Shift+F9`, a mode that opens the microphone): a tick whose pitch follows level, with zone names spoken only on crossing.

| Zone | Level |
|---|---|
| Silent | below -50 dB |
| Green | -50 to -18 dB |
| Yellow | -18 to -6 dB |
| Red | -6 to -0.5 dB |
| Clipping | above -0.5 dB; tick rate doubles |

A reading must fall 2 dB clear before a lower zone is announced again. Switching off reports the peak ("monitoring off, peak -4 decibels, red").

## Cards, overlays and placement

| Key | Action |
|---|---|
| `Ctrl+Shift+L` | Add a lower third (card with transparent background, over the video) |
| `Ctrl+G` | Add an image, chosen from the media bin |
| `Ctrl+B` | Add b-roll, chosen from the media bin |
| `Ctrl+Alt+B` | Add a music bed from the cursor to the end, chosen from the media bin |
| `Ctrl+E` | Edit the card under the cursor |

(`Ctrl+Shift+L` is go-live in the Stream view.) B-roll covers picture and leaves programme sound alone. Full-screen cards (`Ctrl+Shift+T`) and inserting a card, hole or pause (`Ctrl+Shift+N`) work from any view. Templates: title card, section break, quote, lower third, end screen.

Card editor keys (a separate window):

| Key | Action |
|---|---|
| `Enter` | Edit the focused layer |
| `T` | Add text |
| `Delete` | Remove the focused layer |
| `Alt+Up` / `Alt+Down` | Reorder the layer |
| `B` | Choose the background |
| `L` | Toggle stack and grid layout |
| `1` to `9` or `Numpad1` to `Numpad9` | Place the focused layer in that cell (switches to grid) |
| `Escape` | Close |

Placement is a numpad grid:

    7 8 9    top-left   top     top-right
    4 5 6    left       centre  right
    1 2 3    bottom-left bottom bottom-right

In the registry a second digit picks a sub-cell and `Alt+Arrows` nudge in 1 percent steps; the card editor places a cell only, and nudge is not wired. The anchor derives from the cell so a graphic cannot drift off canvas. Stack layout (default) flows layers top to bottom; grid places them by cell.

Audio effects (`Ctrl+Alt+E`) ask whether you mean this track or this segment. Effects are named by purpose (room tone removal, rumble filter, levelling, presence lift), each has one control in an engineer's unit, and they run in a fixed order: filtering, compression, loudness. Ready chains: close mic, laptop mic, noisy room, voice polish, broadcast. `Ctrl+F4` measures the recording and suggests effects by name.

Change over time (`Ctrl+Alt+A`): the title says what is asked. On a segment it is volume: duck, fade up, fade down, ease in, hold quieter. On an overlay it is position and opacity: fade up or out, slide in from left or right, rise into place, hold half transparent. A slide ends where the placement says the layer sits. Each reads back as a sentence.

Groups: `Ctrl+Shift+G` groups the marked run; `Ctrl+Alt+G` lists them. Collapsed, a group moves, cuts and restores as one; expanded, its members behave as before. Grouping, ungrouping and deleting say how many segments were touched, and deleting says how long they were. A group broken apart by an insert refuses to move.

## Shot descriptions

`Ctrl+F8` finds where the picture changes in the take under the cursor and has each shot described once, by Claude through the `claude` command. It says how many shots it found before starting, counts as it goes, and caches by file size and modification time. Re-importing an edited file describes it again.

- Moving inside a shot is silent. Crossing into another adds a short label: "0:12.4, blank, the keyboard, close". A shot that could not be described gets its timecode as label.
- `Ctrl+Alt+F8` gives the full description. `Ctrl+Shift+Right` / `Ctrl+Shift+Left` land on the next or previous shot change, which is where a marker belongs.
- `F8` describes the exact frame at the cursor live; it takes seconds.

## Rendering and export

| Key | Action |
|---|---|
| `F2` | Master: 1080p plus `captions.srt` |
| `Shift+F2` | Draft: 540p |
| `Ctrl+F2` | Export presets |

The render includes everything placed: b-roll picture and sound, graphics, detached audio, music beds ducked under the programme, and each track's level, pan, mute, solo and effects. Preview plays the programme only, so check a mix by rendering a draft.

Master is blocked while holes remain. Presets: YouTube 1080p, YouTube 4K, Shorts, Square, Audio only, Small preview. Each says what it will cost before it runs, for example "Shorts. 1080 by 1920. The sides are cropped, losing about 68 percent of the frame." A preset changes only the final encode, and each writes its own file. Segments are cached by content hash, so changing one line re-renders one segment and reordering costs nothing. Output goes to `out/` in the project, or the render directory in Preferences.

## Saving, autosave and recovery

A project is a folder with `project.json`. Saving writes a temporary file and moves it, so a crash cannot leave half a project, and also writes `edit.md`.

Every few minutes (default 3; set in Preferences, 0 is off) a project that has a home is autosaved to `project.autosave.json`, beside `project.json` and never over it.

- `Ctrl+Shift+R` reverts to the last explicit save, after asking.
- Opening a project after a crash offers the recovery and says how much newer it is. Choosing no opens the saved project and leaves the recovery alone. Recovered work opens unsaved.
- Every explicit save deletes the recovery file. A failing autosave says so once.
- `Ctrl+Shift+O` recent projects; `Ctrl+Shift+I` reloads `edit.md`.

### Missing media

Media is stored relative to the project folder, with the last place it was found kept as well. So the project still finds its media in two cases:
- the project folder and the media move together
- the project folder moves on its own and the media stays put

Save as re-points every file at the new folder.

Opening a project says how many files are missing, and each missing file says "missing" after its name in the media bin. `Ctrl+Alt+M` asks for a folder and looks under it, including subfolders, for every missing file by name.
- A quick search says only what it found. A slow one says "searching" after a moment and "still searching" every five seconds.
- If two files share a name, the one in the matching subfolder wins. If neither matches better, it picks one and says to check it in the media bin.
- It names up to three files it did not find. Run it again on another folder for the rest.
- One undo puts every path back.

## Marking, finding and reviewing

Markers, the to-do list and search results share one list window: arrows then Enter to go there.

| Key | Action |
|---|---|
| `M` / `Shift+M` / `Ctrl+M` | Add / remove / list markers (Timeline) |
| `Ctrl+F` | Find (Timeline) |
| `F3` | Find, any view |
| `F7` | To-do list |
| `Shift+F8` | Read me the edit, any view (`Ctrl+Alt+D` in the Timeline) |

Read me the edit gives length, segment count and kinds, what is muted, hidden or disabled, what is on other tracks, and what remains to do.

## The edit.md round trip and the CLI

    project.json            the project, canonical
    project.autosave.json   recovery copy
    edit.md                 text export that reads back in
    media/                  imported footage
    work/                   transcripts, segment cache
    out/                    master and captions.srt

`edit.md` is written on every save. Reading it back (`Ctrl+Shift+I`, or the CLI `import`) keeps element ids, so hand-editing it in a text editor or having Claude edit it works.

    dotnet run --project src/AccessibleVideoEditor.Cli -- <command> <dir>

| Command | Action |
|---|---|
| `new <dir>` | Create a project |
| `info <dir>` | Describe a project |
| `export <dir>` | Write `edit.md` |
| `import <dir>` | Reconcile a hand-edited `edit.md` into `project.json` |
| `render <dir>` | Render the project |
| `devices` | List cameras and microphones |
| `keys` | Print the whole keymap |

## Keys that do not work yet

The registry lists these, and no key handler runs them. Use the menu bar or the palette where the command exists.

| Key | Command | What happens instead |
|---|---|---|
| `Shift+Space` | Loop the selection | Plays, as `Space` does (in the Stream view it stops the music, as intended) |
| `Shift+F3` | Find previous | Finds the next match, as `F3` does |
| `Alt+Arrows` | Nudge placement | Nothing; the card editor places by cell only |
| `Numpad1` to `Numpad9` | Place at cell | Works in the card editor only |
| `Ctrl+Shift+C` | Toggle caption | Works in the Transcript only |

Held for unbuilt features and not usable: workflows (`Ctrl+Alt+K`), nudge a segment (`Alt+Left` / `Alt+Right`), move to another track (`Alt+Up` / `Alt+Down` in the Timeline).

## Key scheme

| Shape | Meaning |
|---|---|
| Plain letter | A verb at the cursor, only where nothing is a text field |
| `Ctrl` + letter | Project or document scope |
| `Shift` + letter | The bigger or opposite variant |
| `Ctrl` + arrows | Navigate by structure |
| `Alt` + arrows | Adjust the thing under the cursor |
| `Shift` + punctuation | Jump to an edge |
| `Ctrl` + digit | Switch view |
| Function keys | Reports, output and help |

There are no modal tools: every tool is a verb that acts at the cursor.
