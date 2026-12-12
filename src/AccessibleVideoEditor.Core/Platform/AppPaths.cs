namespace AccessibleVideoEditor.Core.Platform;

public enum PlatformKind
{
    Linux,
    Windows,
    MacOS,
}

/// <summary>
/// The conventional per-user locations for each operating system.
///
/// The environment and the platform are parameters rather than read directly,
/// so every platform's answer can be tested from any machine without mutating
/// real environment variables.
/// </summary>
public sealed class AppPaths : IAppPaths
{
    private const string ProductName = "AccessibleVideoEditor";

    /// <summary>The paths for the machine this is running on.</summary>
    public static IAppPaths Current { get; } = ForCurrentPlatform();

    public string ConfigDirectory { get; }

    public string DataDirectory { get; }

    public string CacheDirectory { get; }

    public string ModelsDirectory => Path.Combine(DataDirectory, "models");

    public AppPaths(PlatformKind platform, Func<string, string?> environment, string home)
    {
        string? Variable(string name) =>
            environment(name) is { Length: > 0 } value ? value : null;

        switch (platform)
        {
            case PlatformKind.Windows:
            {
                var roaming = Variable("APPDATA") ?? Path.Combine(home, "AppData", "Roaming");
                var local = Variable("LOCALAPPDATA") ?? Path.Combine(home, "AppData", "Local");

                ConfigDirectory = Path.Combine(roaming, ProductName);
                DataDirectory = Path.Combine(local, ProductName);
                CacheDirectory = Path.Combine(local, ProductName, "Cache");
                break;
            }

            case PlatformKind.MacOS:
            {
                var support = Path.Combine(home, "Library", "Application Support", ProductName);

                ConfigDirectory = support;
                DataDirectory = support;
                CacheDirectory = Path.Combine(home, "Library", "Caches", ProductName);
                break;
            }

            default:
                // These names are what earlier versions already wrote, so the
                // files of anyone upgrading are still found. They are not
                // renamed to match the other platforms for that reason alone.
                ConfigDirectory = Path.Combine(
                    Variable("XDG_CONFIG_HOME") ?? Path.Combine(home, ".config"), "video");
                DataDirectory = Path.Combine(
                    Variable("XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share"), "videoedit");
                CacheDirectory = Path.Combine(
                    Variable("XDG_CACHE_HOME") ?? Path.Combine(home, ".cache"), "videoedit");
                break;
        }
    }

    private static AppPaths ForCurrentPlatform()
    {
        var platform = OperatingSystem.IsWindows() ? PlatformKind.Windows
            : OperatingSystem.IsMacOS() ? PlatformKind.MacOS
            : PlatformKind.Linux;

        return new AppPaths(
            platform,
            Environment.GetEnvironmentVariable,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }
}
