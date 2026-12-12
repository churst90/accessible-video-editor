using AccessibleVideoEditor.Core.Platform;
using AccessibleVideoEditor.Core.Settings;
using AccessibleVideoEditor.Engine;

namespace AccessibleVideoEditor.Core.Tests;

public sealed class DependenciesTests
{
    [Theory]
    [InlineData("ID=gentoo", "gentoo")]
    [InlineData("ID=ubuntu\nID_LIKE=debian", "debian")]
    [InlineData("ID=linuxmint\nID_LIKE=\"ubuntu debian\"", "debian")]
    [InlineData("ID=fedora", "fedora")]
    [InlineData("ID=manjaro\nID_LIKE=arch", "arch")]
    [InlineData("ID=opensuse-tumbleweed\nID_LIKE=\"opensuse suse\"", "opensuse")]
    [InlineData("ID=nixos", "")]
    public void The_distro_comes_from_id_and_id_like(string osRelease, string expected) =>
        Assert.Equal(expected, Dependencies.DistroFrom(osRelease.Split('\n')));

    [Theory]
    [InlineData("gentoo", "emerge")]
    [InlineData("debian", "apt install")]
    [InlineData("fedora", "dnf install")]
    [InlineData("arch", "pacman -S")]
    [InlineData("opensuse", "zypper install")]
    public void Every_supported_distro_gets_its_own_package_command(string distro, string command)
    {
        var platform = new Dependencies.Platform("linux", distro);

        foreach (var package in new[] { Dependencies.Package.Ffmpeg, Dependencies.Package.Mpv, Dependencies.Package.Sdl })
        {
            Assert.Contains(command, Dependencies.Install(platform, package));
        }
    }

    [Fact]
    public void An_unknown_distro_still_says_what_to_install()
    {
        var text = Dependencies.Install(new Dependencies.Platform("linux", string.Empty), Dependencies.Package.Mpv);

        Assert.Contains("libmpv", text);
    }

    [Fact]
    public void Windows_points_at_winget_and_mac_at_brew()
    {
        Assert.Contains(
            "winget", Dependencies.Install(new Dependencies.Platform("windows", string.Empty), Dependencies.Package.Ffmpeg));
        Assert.Contains(
            "brew", Dependencies.Install(new Dependencies.Platform("macos", string.Empty), Dependencies.Package.Sdl));
    }

    [Fact]
    public void The_spoken_summary_is_empty_when_nothing_is_missing()
    {
        var present = new DependencyStatus("ffmpeg", true, false, "/usr/bin/ffmpeg", "x", string.Empty);

        Assert.Equal(string.Empty, Dependencies.SpokenSummary([present]));
    }

    [Fact]
    public void The_spoken_summary_has_a_sentence_for_each_missing_item()
    {
        var gone = new DependencyStatus("libmpv", false, false, string.Empty, "There is no preview.", "run: x");
        var optional = new DependencyStatus("claude", false, true, string.Empty, "No descriptions.", "run: y");

        var summary = Dependencies.SpokenSummary([gone, optional]);

        Assert.Contains("libmpv is missing. There is no preview.", summary);
        Assert.Contains("claude is missing but optional.", summary);
    }

    [Fact]
    public void Something_the_editor_fetches_itself_is_not_announced_as_missing()
    {
        var model = new DependencyStatus("Whisper model", false, false, string.Empty, "No words.", "transcribe")
        {
            FetchesItself = true,
        };

        Assert.Equal(string.Empty, Dependencies.SpokenSummary([model]));

        // Still in the full report, which is where someone looks on purpose.
        Assert.Contains("Whisper model was not found.", Dependencies.Report([model]));
        Assert.StartsWith("Everything the editor needs is installed.", Dependencies.Report([model]), StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_is_fetched_by_the_editor_and_lives_under_its_data_directory()
    {
        var status = Dependencies.Check(
            new ToolPaths(),
            new WhisperModels(Path.Combine(Path.GetTempPath(), $"ave-nomodel-{Guid.NewGuid():N}")))
            .Single(s => s.Name == "Whisper model");

        Assert.False(status.Found);
        Assert.True(status.FetchesItself);
        Assert.Equal(AppPaths.Current.ModelsDirectory, WhisperModels.DefaultDirectory());
    }

    [Fact]
    public void A_missing_command_is_not_found()
    {
        Assert.Null(Dependencies.FindOnPath("definitely-not-a-real-command-xyz"));
        Assert.Null(Dependencies.FindOnPath(string.Empty));
    }

    [Fact]
    public void The_model_name_decides_the_file_and_the_directory_is_a_parameter()
    {
        var models = new WhisperModels("/tmp/models-here", "base.en");

        Assert.Equal(Path.Combine("/tmp/models-here", "ggml-base.en.bin"), models.ModelPath);
        Assert.False(models.IsInstalled);
    }
}
