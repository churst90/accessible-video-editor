namespace AccessibleVideoEditor.Core.Model;

/// <summary>
/// Where a source's file is now, and finding it again when it has moved.
/// <see cref="Source.Path"/> is stored relative to the project folder, so a
/// project moved together with its media still opens; the last absolute
/// path is kept beside it, so a project folder moved on its own still finds
/// media that stayed where it was. Everything that opens a source's file
/// goes through <see cref="Resolve(Project, Source)"/>, because a relative
/// path read on its own only works when the current directory happens to
/// be the project folder.
/// </summary>
public static class MediaPaths
{
    /// <summary>
    /// The file to open for this source: beside the project first, then where
    /// it last was. If neither exists, the place beside the project, so a
    /// message about it names where it was expected.
    /// </summary>
    public static string Resolve(Project project, Source source)
    {
        var stored = Resolve(project, source.Path);

        if (File.Exists(stored)) return stored;
        if (source.LastKnownPath is { Length: > 0 } last && File.Exists(last)) return last;

        return stored;
    }

    /// <summary>A path as stored in the project, made absolute against its folder.</summary>
    public static string Resolve(Project project, string stored)
    {
        var path = Native(stored);

        return Path.IsPathRooted(path) || project.RootPath is null
            ? path
            : Path.GetFullPath(Path.Combine(project.RootPath, path));
    }

    /// <summary>
    /// How to store an absolute path: relative to the project folder when
    /// there is one and the file is on the same drive, with forward slashes,
    /// which every platform reads.
    /// </summary>
    public static string Store(Project project, string absolute)
    {
        if (project.RootPath is null) return absolute;

        var relative = Path.GetRelativePath(project.RootPath, absolute);

        // Another drive on Windows: there is no relative path.
        return Path.IsPathRooted(relative) ? absolute : relative.Replace('\\', '/');
    }

    /// <summary>Points a source at a file, keeping both ways of finding it again.</summary>
    public static void Link(Project project, Source source, string absolute)
    {
        source.Path = Store(project, absolute);
        source.LastKnownPath = absolute;
    }

    /// <summary>
    /// Re-expresses every source against a new project folder. Without this,
    /// saving to a different folder keeps paths relative to the old one, and
    /// every file goes missing the next time the project is opened.
    /// </summary>
    public static void Rebase(Project project, string newRoot)
    {
        var located = project.Sources.Select(s => (Source: s, At: Resolve(project, s))).ToList();

        project.RootPath = newRoot;

        foreach (var (source, at) in located) Link(project, source, at);
    }

    /// <summary>Sources whose file is in neither place.</summary>
    public static IReadOnlyList<Source> Missing(Project project) =>
        [.. project.Sources.Where(s => !File.Exists(Resolve(project, s)))];

    /// <summary>
    /// Every file under a folder, by name, to search for missing media. Done
    /// once, off the UI thread, before anything in the project changes.
    /// Folders that cannot be read are skipped rather than ending the search.
    /// </summary>
    public static ILookup<string, string> Index(string folder) =>
        Directory.EnumerateFiles(folder, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.System,
            })
            .ToLookup(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Links each missing source to the file of the same name in
    /// <paramref name="found"/>. Where several share the name, the one whose
    /// folders match more of the old path wins: <c>day2/a.mp4</c> stays
    /// <c>day2/a.mp4</c> rather than picking up <c>day1/a.mp4</c>.
    /// </summary>
    public static RelinkResult Relink(Project project, IReadOnlyList<Source> missing, ILookup<string, string> found)
    {
        var relinked = new List<Source>();
        var still = new List<Source>();

        foreach (var source in missing)
        {
            var name = Path.GetFileName(Native(source.Path));
            var best = found[name]
                .OrderByDescending(candidate => SharedTail(candidate, Native(source.Path)))
                .ThenBy(candidate => candidate, StringComparer.Ordinal)
                .FirstOrDefault();

            if (best is null)
            {
                still.Add(source);
                continue;
            }

            Link(project, source, best);
            relinked.Add(source);
        }

        return new RelinkResult(relinked, still);
    }

    /// <summary>How many trailing folder names two paths share, file name included.</summary>
    private static int SharedTail(string a, string b)
    {
        var x = a.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var y = b.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var shared = 0;

        while (shared < x.Length && shared < y.Length
               && string.Equals(x[^(shared + 1)], y[^(shared + 1)], StringComparison.OrdinalIgnoreCase))
        {
            shared++;
        }

        return shared;
    }

    private static readonly char[] Separators = ['/', '\\'];

    /// <summary>A project written on Windows opened on Linux: backslashes are separators there.</summary>
    private static string Native(string stored) =>
        Path.DirectorySeparatorChar == '/' ? stored.Replace('\\', '/') : stored;
}

public sealed record RelinkResult(IReadOnlyList<Source> Relinked, IReadOnlyList<Source> StillMissing)
{
    public string Describe()
    {
        var total = Relinked.Count + StillMissing.Count;

        if (total == 0) return "no media is missing";
        if (Relinked.Count == 0) return total == 1 ? "did not find it there" : $"found none of the {total} there";

        var found = StillMissing.Count == 0
            ? total == 1 ? $"found {Name(Relinked[0])}" : $"found all {total}"
            : $"found {Relinked.Count} of {total}";

        return StillMissing.Count == 0
            ? found
            : $"{found}; still missing {string.Join(", ", StillMissing.Select(Name))}";
    }

    private static string Name(Source source) => Path.GetFileName(source.Path.Replace('\\', '/'));
}
