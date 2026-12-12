# What's new in 0.17.0

## Hear what is on screen

Until now a shot of footage announced nothing. Now it can.

- `Ctrl+F8` finds where the picture changes in the take under the cursor and has each shot described once. It tells you how many shots it found before it starts and counts as it goes.
- After that, moving the cursor says a short label when the shot changes. Moving inside a shot stays quiet.
- `Ctrl+Alt+F8` gives the full description of the shot under the cursor.
- `Ctrl+Shift+Left` and `Ctrl+Shift+Right` jump to the previous and next shot change, so you can find a cut inside a take and put a marker on it.

Each shot is described by Claude through the `claude` command. It only runs when you press `Ctrl+F8`, and footage is never described twice.

## Preferences

Press `Ctrl+Comma` to change settings without editing `settings.json` by hand.

- It is an ordinary form: checkboxes, fields and a Save button.
- Save tells you what changed, for example "settings saved. Speech is verbose, and autosave is off." If nothing changed, it says so.
- Values that would fail later, such as a zero frame rate or an odd canvas width, are corrected on the spot and you are told.
- Your defaults now apply to new projects and to newly armed tracks. A track using a default input says "from preferences".
- Stream keys are not shown here.

## Autosave no longer overwrites your project

Autosave now writes `project.autosave.json` beside your project. Your last deliberate save stays untouched.

- `Ctrl+Shift+R` reverts to the last save. It asks first.
- If a newer autosave exists when you open a project, you are offered it and told how much newer it is. Choosing no opens the saved project and leaves the recovery file alone.
- Recovered work opens unsaved, so save it if you want to keep it.
- Saving normally deletes the recovery file.
- If autosave fails, it tells you once.

## Fixes

- The manual said `Ctrl+5` was a record view. It is the stream view.

Full list: [CHANGELOG.md](../CHANGELOG.md)
