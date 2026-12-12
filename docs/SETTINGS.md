# Settings

Which file holds what. Rule: if the setting should travel with the project to another computer it is a project setting; if it describes you or this machine it is an application setting; if it is a password it is a secret.

Paths below are the Linux ones. `AppPaths` in Core picks them per system:

- Config (settings and secrets): `$XDG_CONFIG_HOME/video` or `~/.config/video` on Linux, `%APPDATA%\AccessibleVideoEditor` on Windows, `~/Library/Application Support/AccessibleVideoEditor` on macOS.
- Data (recordings, demo, models): `$XDG_DATA_HOME/videoedit` or `~/.local/share/videoedit` on Linux, `%LOCALAPPDATA%\AccessibleVideoEditor` on Windows, the config directory on macOS.
- Cache: `$XDG_CACHE_HOME/videoedit` or `~/.cache/videoedit` on Linux, `%LOCALAPPDATA%\AccessibleVideoEditor\Cache` on Windows, `~/Library/Caches/AccessibleVideoEditor` on macOS.

Project files carry a schema version. An older one is upgraded on open through `ProjectMigrations`; a newer one is refused with a message saying so. `tests/.../Fixtures/project-v1.json` pins the version 1 format.

## Files

| File | Holds |
|---|---|
| `<project>/project.json` | The project: segments, tracks, project settings. Canonical. |
| `<project>/project.autosave.json` | Quiet recovery save, beside `project.json`. Deleted on every explicit save; offered on open when newer. |
| `<project>/edit.md` | Text export written on every save; reads back in with element ids intact. |
| `<project>/media/`, `work/`, `out/` | Imported footage; transcripts and segment cache (`work/cache/<quality>`); renders and `captions.srt`. |
| `~/.config/video/settings.json` | Application settings. `$XDG_CONFIG_HOME/video/` if set. |
| `~/.config/video/secrets.json` | Stream keys and tokens. Owner-readable only. |
| `~/.local/share/videoedit/recordings/` | Recorded takes. |
| `~/.local/share/videoedit/demo/take1.mkv` | Generated demo file with a tone that steps every eight seconds. |
| `~/voice/venv/bin/python` | Default Whisper interpreter, used when `WhisperPython` is empty. |
| Cache directory | `Tools.CacheDirectory`; empty means beside each project. |

`Ctrl+Comma` edits application settings except secrets. Secrets are set only in the Stream view (`K`); `Shift+K` reads back which are saved, never values. Nothing in the secret store is spoken, shown or logged. Keeping secrets in a separate file allows owner-only permissions and lets `settings.json` be shared or pasted into a bug report.

## Application settings (`settings.json`)

| Setting | Does |
|---|---|
| `DisplayName` | Picks your name out of chat. Not an account name. |
| `Defaults` | A whole `ProjectSettings` applied to new projects: canvas size, frame rate, span padding, jump-cut length, still duration, Ken Burns, snapping, ripple, scrub, loudness targets. |
| `Behaviour.Verbosity` | Speech amount. Default terse. |
| `Behaviour.Earcons` | Sound cues. Default on. |
| `Behaviour.FollowPlayback` | Cursor follows playback. Default on. |
| `Behaviour.AutosaveMinutes` | Autosave interval. Default 3; 0 is off. |
| `ChatSpeaking` | What chat is spoken: mentions, first-timers, questions, events. |
| `SpeakEveryChatMessage` | Default off. |
| `ChatBurst` / `ChatBurstWindow` | Above this many messages in this window chat becomes a count. Default 6 in 4 seconds. |
| `OutputDirectory` | Where renders go when nothing else is said. |
| `Devices` | Camera, microphone, monitoring output, input channel. A track armed with no input uses these and says "from preferences". |
| `Streaming` | Destinations without keys, Twitch channel, YouTube and Facebook live video ids (expected to change per broadcast; the prompt pre-fills the last), connect chat on open, broadcast size and frame rate. |
| `Tools` | Paths to `ffmpeg`, `ffprobe`, `claude`, `WhisperPython`, `CacheDirectory`. |
| `Recent` | Recently opened projects, newest first. |

## Secrets (`secrets.json`)

| Name | Unlocks |
|---|---|
| `stream-key.Twitch`, `.YouTube`, `.Facebook`, `.Custom` | Broadcasting to that service |
| `twitch.token` | Sending in Twitch chat, moderating |
| `twitch.clientId` | Required with the token by Twitch's API |
| `youtube.apiKey` | Reading a public YouTube live chat |
| `youtube.oauth` | Posting, deleting, banning on YouTube |
| `facebook.token` | Reading and moderating Facebook live comments |

## Failure behaviour

- Missing settings file: defaults, no complaint.
- Broken settings file: defaults, and it says so.
- Unreadable secrets file: no secrets; whatever needs one says what is missing.
- Preferences corrects unusable values on save and says so aloud.
