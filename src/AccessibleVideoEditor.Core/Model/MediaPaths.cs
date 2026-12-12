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
        var guessed = 0;

        foreach (var source in missing)
        {
            var candidates = found[FileName(source)]
                .OrderByDescending(candidate => SharedTail(candidate, Native(source.Path)))
                .ThenBy(candidate => candidate, StringComparer.Ordinal)
                .ToList();

            if (candidates.Count == 0)
            {
                still.Add(source);
                continue;
            }

            // Two equally good matches: the choice is a guess, and is said to be.
            if (candidates.Count > 1
                && SharedTail(candidates[0], Native(source.Path)) == SharedTail(candidates[1], Native(source.Path)))
            {
                guessed++;
            }

            Link(project, source, candidates[0]);
            relinked.Add(source);
        }

        return new RelinkResult(relinked, still, guessed);
    }

    /// <summary>A source's file name, whichever platform wrote its path.</summary>
    public static string FileName(Source source) => Path.GetFileName(source.Path.Replace('\\', '/'));

    /// <summary>The title of the folder chooser, which is the only prompt it has.</summary>
    public static string SearchTitle(IReadOnlyList<Source> missing) => missing.Count == 1
        ? $"Choose a folder to search for {FileName(missing[0])}"
        : $"Choose a folder to search for {missing.Count} missing files";

    /// <summary>What opening a project adds when media is missing; empty when none is.</summary>
    public static string MissingNote(IReadOnlyList<Source> missing) => missing.Count switch
    {
        0 => string.Empty,
        1 => $"{FileName(missing[0])} is missing. Control Alt M looks for it",
        _ => $"{missing.Count} media files are missing. Control Alt M looks for them",
    };

    /// <summary>The first few names and how many more, so a long list never runs on.</summary>
    public static string Names(IReadOnlyList<Source> sources, int most = 3) => sources.Count <= most
        ? string.Join(", ", sources.Select(FileName))
        : $"{string.Join(", ", sources.Take(most).Select(FileName))} and {sources.Count - most} more";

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

/// <param name="Guessed">How many were found more than once, equally well, so one was picked.</param>
public sealed record RelinkResult(IReadOnlyList<Source> Relinked, IReadOnlyList<Source> StillMissing, int Guessed = 0)
{
    /// <summary>
    /// Full stops rather than semicolons between clauses: a screen reader at
    /// its default punctuation level reads a semicolon as nothing at all.
    /// </summary>
    public string Describe()
    {
        var total = Relinked.Count + StillMissing.Count;

        if (total == 0) return "no media is missing";

        if (Relinked.Count == 0)
        {
            return total == 1
                ? $"did not find {MediaPaths.FileName(StillMissing[0])} in that folder"
                : $"found none of the {total} files in that folder";
        }

        var found = StillMissing.Count == 0
            ? total == 1 ? $"found {MediaPaths.FileName(Relinked[0])}" : $"found all {total}"
            : $"found {Relinked.Count} of {total}. Still missing {MediaPaths.Names(StillMissing)}. "
              + "Control Alt M again searches another folder";

        return Guessed switch
        {
            0 => found,
            1 => $"{found}. One had two files of that name; check it in the media bin",
            _ => $"{found}. {Guessed} had two files of that name; check them in the media bin",
        };
    }
}
