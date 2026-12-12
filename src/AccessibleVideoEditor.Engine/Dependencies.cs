using System.Runtime.InteropServices;
using AccessibleVideoEditor.Core.Platform;
using AccessibleVideoEditor.Core.Settings;

namespace AccessibleVideoEditor.Engine;

/// <summary>What one outside requirement is, whether it is here, and what to do if not.</summary>
/// <param name="Detail">Where it was found when present; empty otherwise.</param>
/// <param name="Consequence">What stops working without it.</param>
/// <param name="Install">How to get it on this system; empty when it is present.</param>
public sealed record DependencyStatus(
    string Name,
    bool Found,
    bool Optional,
    string Detail,
    string Consequence,
    string Install)
{
    /// <summary>
    /// Fetched by the application the first time it is needed, so its absence
    /// is not worth interrupting anyone about at start-up.
    /// </summary>
    public bool FetchesItself { get; init; }

    /// <summary>One sentence, written to be heard.</summary>
    public string Describe()
    {
        if (Found) return $"{Name} is installed{(Detail.Length > 0 ? $" at {Detail}" : string.Empty)}.";

        var kind = Optional ? " It is optional." : string.Empty;
        return $"{Name} was not found. {Consequence}{kind} To install it, {Install}";
    }
}

/// <summary>
/// Checks for what the editor needs from the system and says how to install
/// what is missing. Detection is a PATH lookup or a native library load, so
/// it needs nothing else to run. System packages need root on Linux, so those
/// are returned as commands rather than run.
/// </summary>
public static class Dependencies
{
    public static IReadOnlyList<DependencyStatus> Check(ToolPaths? tools = null, WhisperModels? models = null)
    {
        tools ??= new ToolPaths();
        models ??= new WhisperModels(
            tools.WhisperModelDirectory.Length > 0 ? tools.WhisperModelDirectory : null,
            tools.WhisperModel.Length > 0 ? tools.WhisperModel : null);

        var platform = Platform.Detect();
        var list = new List<DependencyStatus>();

        var ffmpeg = FindOnPath(tools.Ffmpeg);
        list.Add(new DependencyStatus(
            "ffmpeg", ffmpeg is not null, false, ffmpeg ?? string.Empty,
            "Nothing can be rendered, and audio cannot be read for transcription.",
            Install(platform, Package.Ffmpeg)));

        var ffprobe = FindOnPath(tools.Ffprobe);
        list.Add(new DependencyStatus(
            "ffprobe", ffprobe is not null, false, ffprobe ?? string.Empty,
            "Media files cannot be inspected, so clips cannot be added. It normally comes with ffmpeg.",
            Install(platform, Package.Ffmpeg)));

        var mpv = LoadableLibrary(MpvNames(platform));
        list.Add(new DependencyStatus(
            "libmpv", mpv is not null, false, mpv ?? string.Empty,
            "There is no preview playback, so you cannot hear the edit before rendering.",
            Install(platform, Package.Mpv)));

        var sdl = LoadableLibrary(SdlNames(platform));
        list.Add(new DependencyStatus(
            "SDL2", sdl is not null, false, sdl ?? string.Empty,
            "There are no earcons, no scrub sound and no viewfinder tone.",
            Install(platform, Package.Sdl)));

        var python = tools.WhisperPython.Length > 0 && File.Exists(tools.WhisperPython)
                                                   && tools.WhisperScript.Length > 0 && File.Exists(tools.WhisperScript);
        list.Add(new DependencyStatus(
            "Whisper model", models.IsInstalled || python,
            false,
            python ? tools.WhisperPython : models.ModelPath,
            "Transcription is unavailable, so there are no words to edit by.",
            $"transcribe something and the {models.Model} model downloads itself to {models.Directory}, "
            + "or run videocli doctor --install-model to fetch it now.")
        {
            FetchesItself = true,
        });

        var claude = FindOnPath(tools.Claude);
        list.Add(new DependencyStatus(
            "claude", claude is not null, true, claude ?? string.Empty,
            "Frame and shot descriptions are unavailable. Everything else works.",
            Install(platform, Package.Claude)));

        return list;
    }

    /// <summary>
    /// One sentence per missing item, for the application to speak at start-up.
    /// Empty when everything required is present; a missing optional item is
    /// still mentioned, marked as optional. Something the application fetches
    /// for itself is left out.
    /// </summary>
    public static string SpokenSummary(IEnumerable<DependencyStatus>? statuses = null, ToolPaths? tools = null)
    {
        statuses ??= Check(tools);

        return string.Join(
            " ",
            statuses.Where(s => !s.Found && !s.FetchesItself).Select(s =>
                $"{s.Name} is missing{(s.Optional ? " but optional" : string.Empty)}. {s.Consequence}"));
    }

    /// <summary>The full report in plain sentences, one item per paragraph.</summary>
    public static string Report(IEnumerable<DependencyStatus>? statuses = null, ToolPaths? tools = null)
    {
        statuses ??= Check(tools);
        var list = statuses.ToList();
        var missing = list.Count(s => !s.Found && !s.Optional && !s.FetchesItself);

        var head = missing == 0
            ? "Everything the editor needs is installed."
            : $"{missing} required {(missing == 1 ? "item is" : "items are")} missing.";

        return head + Environment.NewLine + Environment.NewLine
               + string.Join(Environment.NewLine + Environment.NewLine, list.Select(s => s.Describe()));
    }

    /// <summary>
    /// Installs ffmpeg and mpv through winget in user scope, for Windows only.
    /// Returns false when winget is absent so the caller can fall back to the
    /// printed instructions. Nothing here runs on Linux, where packages need
    /// root.
    /// </summary>
    public static async Task<bool> InstallWithWingetAsync(
        IProgress<string>? output = null,
        CancellationToken ct = default,
        IProcessRunner? runner = null)
    {
        if (!OperatingSystem.IsWindows()) return false;

        var winget = FindOnPath("winget");
        if (winget is null) return false;

        foreach (var id in new[] { WingetFfmpeg, WingetMpv })
        {
            output?.Report($"Installing {id}.");

            var result = await (runner ?? SystemProcessRunner.Default).RunAsync(
                new ProcessRequest(winget,
                [
                    "install", "--id", id, "--exact", "--scope", "user",
                    "--accept-package-agreements", "--accept-source-agreements",
                ]),
                ct).ConfigureAwait(false);

            // winget exits non-zero when the package is already installed, which
            // is not a failure worth stopping for.
            output?.Report($"winget finished {id} with code {result.ExitCode}.");
        }

        return true;
    }

    // Gyan.FFmpeg is the well-known full build (not checked from here). The mpv id is a
    // best guess: winget has no package for the libmpv development build, so
    // the player library may have to be placed beside the application by hand.
    internal const string WingetFfmpeg = "Gyan.FFmpeg";
    internal const string WingetMpv = "shinchiro.mpv";

    // ---- platform ----------------------------------------------------------

    internal enum Package { Ffmpeg, Mpv, Sdl, Claude }

    internal sealed record Platform(string Family, string Distro)
    {
        public static Platform Detect()
        {
            if (OperatingSystem.IsWindows()) return new Platform("windows", string.Empty);
            if (OperatingSystem.IsMacOS()) return new Platform("macos", string.Empty);
            return new Platform("linux", ReadDistro("/etc/os-release"));
        }
    }

    /// <summary>
    /// The package family from <c>ID</c> and <c>ID_LIKE</c>, so a derivative
    /// such as Mint or Manjaro lands on its parent's package manager.
    /// </summary>
    internal static string ReadDistro(string path)
    {
        if (!File.Exists(path)) return string.Empty;
        return DistroFrom(File.ReadAllLines(path));
    }

    internal static string DistroFrom(IEnumerable<string> lines)
    {
        var ids = new List<string>();

        foreach (var line in lines)
        {
            var parts = line.Split('=', 2);
            if (parts.Length != 2) continue;

            var value = parts[1].Trim().Trim('"', '\'').ToLowerInvariant();

            if (parts[0] == "ID") ids.Insert(0, value);
            else if (parts[0] == "ID_LIKE") ids.AddRange(value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        foreach (var id in ids)
        {
            switch (id)
            {
                case "gentoo": return "gentoo";
                case "debian" or "ubuntu": return "debian";
                case "fedora" or "rhel" or "centos": return "fedora";
                case "arch": return "arch";
                case "opensuse" or "opensuse-leap" or "opensuse-tumbleweed" or "suse" or "sles": return "opensuse";
            }
        }

        return string.Empty;
    }

    internal static string Install(Platform platform, Package package)
    {
        if (platform.Family == "windows") return WindowsInstall(package);
        if (platform.Family == "macos") return MacInstall(package);

        if (package == Package.Claude)
        {
            return "run: curl -fsSL https://claude.ai/install.sh | bash";
        }

        var name = (platform.Distro, package) switch
        {
            ("gentoo", Package.Ffmpeg) => "sudo emerge --ask media-video/ffmpeg",
            ("gentoo", Package.Mpv) => "sudo emerge --ask media-video/mpv, with the libmpv USE flag enabled",
            ("gentoo", Package.Sdl) => "sudo emerge --ask media-libs/libsdl2",
            ("debian", Package.Ffmpeg) => "sudo apt install ffmpeg",
            ("debian", Package.Mpv) => "sudo apt install libmpv2",
            ("debian", Package.Sdl) => "sudo apt install libsdl2-2.0-0",
            ("fedora", Package.Ffmpeg) => "sudo dnf install ffmpeg, which needs the RPM Fusion repository enabled",
            ("fedora", Package.Mpv) => "sudo dnf install mpv-libs",
            ("fedora", Package.Sdl) => "sudo dnf install SDL2",
            ("arch", Package.Ffmpeg) => "sudo pacman -S ffmpeg",
            ("arch", Package.Mpv) => "sudo pacman -S mpv",
            ("arch", Package.Sdl) => "sudo pacman -S sdl2-compat",
            ("opensuse", Package.Ffmpeg) => "sudo zypper install ffmpeg, from the Packman repository",
            ("opensuse", Package.Mpv) => "sudo zypper install libmpv2",
            ("opensuse", Package.Sdl) => "sudo zypper install libSDL2-2_0-0",
            _ => string.Empty,
        };

        if (name.Length > 0) return "run: " + name;

        return package switch
        {
            Package.Ffmpeg => "install ffmpeg, which includes ffprobe, with your package manager.",
            Package.Mpv => "install the libmpv library, often called libmpv2 or mpv-libs, with your package manager.",
            _ => "install SDL2, often called libsdl2, with your package manager.",
        };
    }

    private static string WindowsInstall(Package package) => package switch
    {
        Package.Ffmpeg => $"run: winget install --id {WingetFfmpeg} --scope user",
        Package.Mpv =>
            $"run: winget install --id {WingetMpv} --scope user. I am not sure of that id; if it fails, "
            + "download libmpv-2.dll from the mpv Windows builds and place it beside the application.",
        Package.Sdl => "SDL2.dll should come with the application. If it is missing, download the SDL2 runtime "
                       + "from libsdl.org and place SDL2.dll beside the application.",
        _ => "run: winget install Anthropic.ClaudeCode. I am not sure of that id; "
             + "otherwise follow the instructions at claude.ai.",
    };

    private static string MacInstall(Package package) => package switch
    {
        Package.Ffmpeg => "run: brew install ffmpeg",
        Package.Mpv => "run: brew install mpv",
        Package.Sdl => "run: brew install sdl2",
        _ => "run: brew install --cask claude-code",
    };

    // ---- detection ---------------------------------------------------------

    private static string[] MpvNames(Platform p) => p.Family switch
    {
        "windows" => ["mpv-2.dll", "libmpv-2.dll"],
        "macos" => ["libmpv.2.dylib", "libmpv.dylib"],
        _ => ["libmpv.so.2"],
    };

    private static string[] SdlNames(Platform p) => p.Family switch
    {
        "windows" => ["SDL2.dll"],
        "macos" => ["libSDL2-2.0.0.dylib", "libSDL2.dylib"],
        _ => ["libSDL2-2.0.so.0"],
    };

    /// <summary>The name that loaded, or null. The library is released again at once.</summary>
    private static string? LoadableLibrary(string[] names)
    {
        foreach (var name in names)
        {
            if (NativeLibrary.TryLoad(name, out var handle))
            {
                NativeLibrary.Free(handle);
                return name;
            }
        }

        return null;
    }

    /// <summary>A path given outright, or a name searched for along PATH.</summary>
    internal static string? FindOnPath(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;

        if (command.Contains(Path.DirectorySeparatorChar) || command.Contains(Path.AltDirectorySeparatorChar))
        {
            return File.Exists(command) ? command : null;
        }

        var extensions = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT").Split(';')
            : [string.Empty];

        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(directory, command + extension);
                if (File.Exists(candidate)) return candidate;
            }
        }

        return null;
    }
}
