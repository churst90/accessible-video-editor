using System.Security.Cryptography;
using System.Text;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.Engine;

/// <summary>
/// Content-addressed segment cache. Changing one line re-renders one segment.
///
/// The key deliberately covers only what affects the pixels and samples of that
/// one segment - not its position in the timeline. Reordering the video
/// therefore costs nothing, which is what makes structural editing cheap enough
/// to do by ear.
/// </summary>
public sealed class RenderCache(string directory)
{
    public string Directory { get; } = directory;

    /// <summary>
    /// The hash of the ffmpeg command that renders this segment, so anything
    /// that changes the command - a fade, a speed, an effect, a colour, and
    /// whatever is added next - changes the key without being listed here.
    /// Listing fields by hand left fades, speed and effects out, and a changed
    /// fade rendered the old one from the cache. The command has no timeline
    /// position in it, so reordering still costs nothing. The source file's
    /// size and time are added, so a file recorded over in place is not reused.
    /// </summary>
    public string KeyFor(Project project, PlacedElement placed, RenderQuality quality)
    {
        var source = placed.Media is { } media ? project.SourceOf(media.Source) : null;
        var sourcePath = source is null ? string.Empty : MediaPaths.Resolve(project, source);

        var builder = new StringBuilder();
        builder.AppendJoin('\u001f', SegmentFilters.Build(project, placed, quality, sourcePath, "-"));

        if (sourcePath.Length > 0 && File.Exists(sourcePath))
        {
            var file = new FileInfo(sourcePath);
            builder.Append('|').Append(file.Length).Append('|').Append(file.LastWriteTimeUtc.Ticks);
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    public string PathFor(string key) => Path.Combine(Directory, key + ".mkv");

    public bool Has(string key) => File.Exists(PathFor(key));

    /// <summary>Drops everything not referenced by the current timeline.</summary>
    public int Sweep(IReadOnlySet<string> liveKeys)
    {
        if (!System.IO.Directory.Exists(Directory)) return 0;

        var removed = 0;

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*.mkv"))
        {
            if (liveKeys.Contains(Path.GetFileNameWithoutExtension(file))) continue;

            File.Delete(file);
            removed++;
        }

        return removed;
    }
}
