using System.Text.Json.Nodes;
using AccessibleVideoEditor.Core.Model;

namespace AccessibleVideoEditor.Core.Serialization;

/// <summary>
/// One step in the history of the file format: turns a document of version
/// <see cref="From"/> into one of <c>From + 1</c>.
///
/// Steps work on the JSON tree rather than on the model, because the model only
/// describes the current version - by the time an old file reaches it, the
/// shape it was written in is already gone.
/// </summary>
public interface IProjectMigration
{
    int From { get; }

    /// <summary>Edits <paramref name="root"/> in place. The version number is set by the chain.</summary>
    void Migrate(JsonObject root);
}

/// <summary>
/// Brings a project document up to a version this build understands.
///
/// Adding a schema version is one migration class, one entry in
/// <see cref="Default"/>, and a bump of <see cref="Project.CurrentSchemaVersion"/>.
/// </summary>
public sealed class ProjectMigrations
{
    public const string VersionProperty = "schemaVersion";

    /// <summary>Every migration this build knows. Version 1 is the first format, so there are none yet.</summary>
    public static readonly ProjectMigrations Default = new(Project.CurrentSchemaVersion, []);

    private readonly Dictionary<int, IProjectMigration> _steps = [];

    public int CurrentVersion { get; }

    /// <exception cref="ArgumentException">
    /// When the chain has a gap or a duplicate. Caught here, at start-up, rather
    /// than by the one user whose file happens to need the missing step.
    /// </exception>
    public ProjectMigrations(int currentVersion, IEnumerable<IProjectMigration> steps)
    {
        CurrentVersion = currentVersion;

        foreach (var step in steps)
        {
            if (step.From < 1 || step.From >= currentVersion)
            {
                throw new ArgumentException(
                    $"Migration from version {step.From} is outside 1 to {currentVersion - 1}.", nameof(steps));
            }

            if (!_steps.TryAdd(step.From, step))
            {
                throw new ArgumentException($"Two migrations both start from version {step.From}.", nameof(steps));
            }
        }

        for (var version = 1; version < currentVersion; version++)
        {
            if (!_steps.ContainsKey(version))
            {
                throw new ArgumentException(
                    $"No migration from version {version} to {version + 1}.", nameof(steps));
            }
        }
    }

    /// <summary>
    /// The version a document claims to be. A missing one is 1: a file with no
    /// version is the first format, which is also what the model assumes.
    /// </summary>
    public static int VersionOf(JsonObject root)
    {
        if (root[VersionProperty] is not { } node) return 1;

        try
        {
            return node.GetValue<int>();
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("project.json has a schema version that is not a whole number.");
        }
    }

    /// <summary>Migrates in place to <see cref="CurrentVersion"/> and returns the version it started at.</summary>
    public int Upgrade(JsonObject root)
    {
        var started = VersionOf(root);

        if (started > CurrentVersion)
        {
            throw new InvalidDataException(
                $"project.json is schema version {started}; this build understands up to {CurrentVersion}. " +
                "It was saved by a newer version of the application, so open it there or update this one.");
        }

        if (started < 1)
        {
            throw new InvalidDataException($"project.json has schema version {started}, which never existed.");
        }

        for (var version = started; version < CurrentVersion; version++)
        {
            _steps[version].Migrate(root);
            root[VersionProperty] = version + 1;
        }

        return started;
    }
}
