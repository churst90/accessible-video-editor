namespace AccessibleVideoEditor.Core.Platform;

/// <summary>
/// Where this application keeps its own files. One place decides, so nothing
/// else needs to know which operating system it is running on - and a test can
/// hand in a temp directory instead of touching the real profile.
/// </summary>
public interface IAppPaths
{
    /// <summary>Settings and secrets: small, personal, worth backing up.</summary>
    string ConfigDirectory { get; }

    /// <summary>Recordings and demo media: large, and not to be lost.</summary>
    string DataDirectory { get; }

    /// <summary>Anything that can be rebuilt, so clearing it is always safe.</summary>
    string CacheDirectory { get; }

    /// <summary>Downloaded speech-recognition models. Large, and re-downloadable.</summary>
    string ModelsDirectory { get; }
}
