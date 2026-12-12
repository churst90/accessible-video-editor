# What's new since 0.17.0

Not yet released. This is the `tighten-up` branch: mostly fixes, found by
testing what each edit says and does.

## The render now has everything in it

Before, a render had the programme, titles, cards and one music bed. B-roll, graphics, detached audio and every track setting were said back to you and left out of the file.

- B-roll picture and sound, graphics, detached audio and music beds are all rendered.
- Each track's level, pan, mute, solo and effects are applied.
- Preview still plays the programme only. Render a draft with `Shift+F2` to hear the mix.

## Sound

- `Shift+B` pans the focused track. Type "centre", "left 30" or "right 100". It is said back the same way.
- `Ctrl+Alt+B` adds a music bed from the cursor to the end, chosen from the media bin.
- `Shift+D` sets how far the music ducks under speech, in dB. 0 turns ducking off.
- Track mute, solo, lock, rename, level and pan can be undone.

## Colour

- `Ctrl+Alt+C` measures the picture under the cursor and says what is off, for example "dark and warm", with a correction to apply or leave. Press it again to refine.
- `Ctrl+Alt+Shift+C` types a correction: "exposure up 1, warmer 20, saturation 110". "none" removes it.
- Preview does not show colour yet. A draft render does.

## Media that moved

- Media is stored relative to the project, so a project folder moved with its media still opens.
- Opening a project says which files are missing. `Ctrl+Alt+M` asks for a folder and finds them by name anywhere under it.

## Transcription is built in

`T` in the media bin transcribes the file. The editor fetches the speech model itself the first time; there is nothing to install. `Escape` stops it from any view. `videocli doctor` lists what is installed and what is missing.

## Fixes you would hear

- Cutting b-roll or a title no longer deletes the speech under it.
- Every text prompt says what its field is for. Accepting it empty says "nothing entered, nothing changed", and Escape says "cancelled".
- A value that is refused is repeated back, for example "left thirty is not a pan".
- Dismissing the media chooser says "nothing chosen". Escape in any list says "cancelled", and the list's question is written in the window as well as its title.
- Pressing a measuring key again while it measures says "still measuring" rather than starting a second.
- "1 second", not "1 seconds".
- Changing a fade, speed or effect and rendering again could give the old version. It no longer does.
- Reloading `edit.md` with a mistake in it names the line and leaves your project as it was.
- A quote inside a title no longer cuts it short in `edit.md`.

## Known problem

`Ctrl+Alt+R` announces a ripple mode that edits do not yet obey. Every edit ripples all tracks.

Full list: [CHANGELOG.md](CHANGELOG.md)
