using AccessibleVideoEditor.Core.Platform;
using AccessibleVideoEditor.Core.Settings;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// Where files go on each operating system, from a fake environment so every
/// platform is checked from whichever one the tests happen to run on.
/// </summary>
public class AppPathsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "ave-paths-" + Guid.NewGuid().ToString("n")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static Func<string, string?> Env(params (string Name, string Value)[] values) =>
        name => values.Where(v => v.Name == name).Select(v => v.Value).FirstOrDefault();

    private static string P(params string[] parts) => Path.Combine(parts);

    [Fact]
    public void Linux_without_xdg_variables_uses_the_paths_earlier_versions_wrote()
    {
        // Existing users' files live here; moving them would lose settings.
        var paths = new AppPaths(PlatformKind.Linux, Env(), "/home/me");

        Assert.Equal(P("/home/me", ".config", "video"), paths.ConfigDirectory);
        Assert.Equal(P("/home/me", ".local", "share", "videoedit"), paths.DataDirectory);
        Assert.Equal(P("/home/me", ".cache", "videoedit"), paths.CacheDirectory);
        Assert.Equal(P("/home/me", ".local", "share", "videoedit", "models"), paths.ModelsDirectory);
    }

    [Fact]
    public void Linux_honours_the_xdg_variables()
    {
        var paths = new AppPaths(
            PlatformKind.Linux,
            Env(("XDG_CONFIG_HOME", "/cfg"), ("XDG_DATA_HOME", "/data"), ("XDG_CACHE_HOME", "/cache")),
            "/home/me");

        Assert.Equal(P("/cfg", "video"), paths.ConfigDirectory);
        Assert.Equal(P("/data", "videoedit"), paths.DataDirectory);
        Assert.Equal(P("/cache", "videoedit"), paths.CacheDirectory);
    }

    [Fact]
    public void An_empty_xdg_variable_is_treated_as_unset()
    {
        var paths = new AppPaths(PlatformKind.Linux, Env(("XDG_CONFIG_HOME", "")), "/home/me");

        Assert.Equal(P("/home/me", ".config", "video"), paths.ConfigDirectory);
    }

    [Fact]
    public void Windows_puts_settings_in_roaming_and_bulk_files_in_local()
    {
        var paths = new AppPaths(
            PlatformKind.Windows,
            Env(("APPDATA", @"C:\Users\me\AppData\Roaming"), ("LOCALAPPDATA", @"C:\Users\me\AppData\Local")),
            @"C:\Users\me");

        Assert.Equal(P(@"C:\Users\me\AppData\Roaming", "AccessibleVideoEditor"), paths.ConfigDirectory);
        Assert.Equal(P(@"C:\Users\me\AppData\Local", "AccessibleVideoEditor"), paths.DataDirectory);
        Assert.Equal(P(@"C:\Users\me\AppData\Local", "AccessibleVideoEditor", "Cache"), paths.CacheDirectory);
        Assert.Equal(P(@"C:\Users\me\AppData\Local", "AccessibleVideoEditor", "models"), paths.ModelsDirectory);
    }

    [Fact]
    public void Windows_falls_back_to_the_profile_when_appdata_is_missing()
    {
        var paths = new AppPaths(PlatformKind.Windows, Env(), "home");

        Assert.Equal(P("home", "AppData", "Roaming", "AccessibleVideoEditor"), paths.ConfigDirectory);
        Assert.Equal(P("home", "AppData", "Local", "AccessibleVideoEditor"), paths.DataDirectory);
    }

    [Fact]
    public void MacOS_uses_library_folders_and_ignores_xdg()
    {
        var paths = new AppPaths(PlatformKind.MacOS, Env(("XDG_CONFIG_HOME", "/cfg")), "/Users/me");
        var support = P("/Users/me", "Library", "Application Support", "AccessibleVideoEditor");

        Assert.Equal(support, paths.ConfigDirectory);
        Assert.Equal(support, paths.DataDirectory);
        Assert.Equal(P("/Users/me", "Library", "Caches", "AccessibleVideoEditor"), paths.CacheDirectory);
        Assert.Equal(P(support, "models"), paths.ModelsDirectory);
    }

    [Fact]
    public void The_current_paths_are_absolute_and_distinct()
    {
        var current = AppPaths.Current;

        Assert.All(
            new[] { current.ConfigDirectory, current.DataDirectory, current.CacheDirectory, current.ModelsDirectory },
            directory => Assert.True(Path.IsPathRooted(directory), directory));
        Assert.NotEqual(current.DataDirectory, current.CacheDirectory);
    }

    [Fact]
    public void Settings_and_secrets_round_trip_inside_the_config_directory()
    {
        var paths = new AppPaths(PlatformKind.Linux, Env(("XDG_CONFIG_HOME", _root)), "/home/me");

        var settings = new AppSettings { DisplayName = "Cody" };
        Assert.Equal("settings saved", settings.Save(AppSettings.FilePathIn(paths)));

        var secrets = new SecretStore();
        secrets.TwitchToken = "token-value";
        Assert.Equal("saved", secrets.Save(SecretStore.FilePathIn(paths)));

        Assert.Equal(P(_root, "video", "settings.json"), AppSettings.FilePathIn(paths));
        Assert.Equal(P(_root, "video", "secrets.json"), SecretStore.FilePathIn(paths));
        Assert.Equal("Cody", AppSettings.Load(AppSettings.FilePathIn(paths)).DisplayName);
        Assert.Equal("token-value", SecretStore.Load(SecretStore.FilePathIn(paths)).TwitchToken);
    }

    [Fact]
    public void Demo_media_is_looked_for_in_the_data_directory()
    {
        var demo = P(_root, "demo");
        Directory.CreateDirectory(demo);
        File.WriteAllText(P(demo, "take1.mkv"), "x");

        var project = Samples.DemoProject.Create(new FixedPaths(_root));

        Assert.Equal(P(demo, "take1.mkv"), project.Sources[0].Path);
    }

    private sealed class FixedPaths(string root) : IAppPaths
    {
        public string ConfigDirectory => Path.Combine(root, "config");
        public string DataDirectory => root;
        public string CacheDirectory => Path.Combine(root, "cache");
        public string ModelsDirectory => Path.Combine(root, "models");
    }
}
