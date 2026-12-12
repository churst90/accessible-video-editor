namespace AccessibleVideoEditor.Engine;

/// <summary>
/// A font that exists, so <c>drawtext</c> cannot fail for want of one.
///
/// Shared by the video renderer and the image editor rather than written twice:
/// the failure it prevents is a whole filter graph refusing to parse, and one
/// of the two copies drifting would mean text disappearing from renders and
/// nowhere else.
/// </summary>
public static class Fonts
{
    public static readonly string[] Candidates = [.. Linux(), .. Windows(), .. MacOS()];

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string[] Linux() =>
    [
        "/usr/share/fonts/liberation-fonts/LiberationSans-Regular.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
        "/usr/share/fonts/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/noto/NotoSans-Regular.ttf",
        System.IO.Path.Combine(Home, ".local", "share", "fonts", "LiberationSans-Regular.ttf"),
        System.IO.Path.Combine(Home, ".local", "share", "fonts", "DejaVuSans.ttf"),
    ];

    // Per-user installs on Windows go under %LOCALAPPDATA%, not %WINDIR%.
    private static string[] Windows()
    {
        var system = System.IO.Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows", "Fonts");
        var user = System.IO.Path.Combine(
            Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty, "Microsoft", "Windows", "Fonts");

        return
        [
            System.IO.Path.Combine(system, "arial.ttf"),
            System.IO.Path.Combine(system, "segoeui.ttf"),
            System.IO.Path.Combine(user, "arial.ttf"),
        ];
    }

    private static string[] MacOS() =>
    [
        "/System/Library/Fonts/Supplemental/Arial.ttf",
        "/System/Library/Fonts/Helvetica.ttc",
        "/Library/Fonts/Arial.ttf",
        System.IO.Path.Combine(Home, "Library", "Fonts", "Arial.ttf"),
    ];

    public static string Path() => Candidates.FirstOrDefault(File.Exists) ?? Candidates[0];

    public static bool Available => Candidates.Any(File.Exists);
}
