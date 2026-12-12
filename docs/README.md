# Accessible Video Editor

[![CI](https://github.com/churst90/accessible-video-editor/actions/workflows/ci.yml/badge.svg)](https://github.com/churst90/accessible-video-editor/actions/workflows/ci.yml)

A video editor built for a blind editor first. Edit by transcript, move through
the timeline by ear, frame the shot by tone. Speech goes through your own screen
reader; nothing is synthesised by the application.

## Status

Version 0.17.0, Linux only. All seventeen roadmap phases are built and 1568
tests pass. It is not 1.0: no whole video has been cut and published with it
yet. What is left is in [TODO.md](TODO.md).

What it does:

- **Editing:** transcript editing, split, trim, roll, ripple and lift, retime, takes, groups, subclips, multicam, cut, copy and paste across tracks, and undo for every action
- **Sound:** playback and audio scrub, an audible VU meter, effects with measure-then-advise, and volume over time
- **Picture:** cards, titles, overlays, fades and transitions, stills with Ken Burns, frame and shot descriptions, and an audible viewfinder for framing
- **Output:** rendering with export presets, and an SRT captions sidecar
- **Streaming and images:** streaming with scenes, multi-destination output and chat on Twitch, YouTube and Facebook, plus an image editor

## Build and run

Needs the .NET 10 SDK and GTK 4.14 or newer. Run these from the repository root.

    dotnet build
    dotnet test
    dotnet run --project src/AccessibleVideoEditor.Gtk

Runtime tools, called rather than bundled:

| Tool | Used for |
|---|---|
| `ffmpeg`, `ffprobe` | Probing, rendering, recording |
| `libmpv.so.2` | Preview playback |
| SDL2 | Earcons, scrub, viewfinder tone |
| Whisper in `~/voice/venv` | Word-level transcripts |
| `claude` | Frame and shot descriptions |

## First keys

| Key | Action |
|---|---|
| `F1` | What can I do here |
| `Shift+F1` | Read the whole keymap |
| `F12` | Where am I |
| `Ctrl+Shift+P` | Command palette |
| `Ctrl+1` to `Ctrl+6` | Timeline, tracks, transcript, media, stream, images |
| `Ctrl+Comma` | Preferences |

Everything else is in [MANUAL.md](MANUAL.md).

## Command line

    dotnet run --project src/AccessibleVideoEditor.Cli -- <new|info|export|import|render|devices|keys> <dir>

`export` writes `edit.md`; `import` reconciles a hand-edited `edit.md` back into
`project.json` with element ids intact.

## Tests

    dotnet test
    dotnet tool restore
    cd tests/AccessibleVideoEditor.Core.Tests && dotnet stryker

Stryker writes an HTML mutation report under `StrykerOutput/`. CI runs it weekly
and on demand.

## Documentation

- [WHATS_NEW.md](WHATS_NEW.md): what changed in this release, for the person using it
- [MANUAL.md](MANUAL.md): every view and key
- [SETTINGS.md](SETTINGS.md): which file holds what
- [ARCHITECTURE.md](ARCHITECTURE.md): design, layers, and why
- [TODO.md](TODO.md): everything still open
- [CHANGELOG.md](CHANGELOG.md): every change, by version

## Licence

MIT; see [LICENSE](../LICENSE). Anyone may use, change and ship the code.

The tools it calls keep their own licences. libmpv is GPL unless built with
`-Dgpl=false`, and ffmpeg is LGPL or GPL depending on the build. That only
matters to someone who bundles those libraries with a binary release.
