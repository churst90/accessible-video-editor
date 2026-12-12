using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Navigation;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.App;

/// <summary>
/// The sentences the editor says about the session, built once so every
/// front end says the same thing. A front end decides when to speak and how
/// urgently; this decides what is said.
///
/// Sentences move here from the window as their commands do. What is here
/// now is what every command shares: the result of an edit, undo and redo,
/// and where you are.
/// </summary>
public sealed class Narrator(EditorSession session)
{
    public string Edited(EditResult result) => result.Announce();

    public string Undone(EditResult? result) => result?.Announce() ?? "nothing to undo";

    public string Redone(EditResult? result) => result?.Announce() ?? "nothing to redo";

    /// <summary>
    /// "Timeline. Programme, video and audio. ... stepping by segment. no
    /// selection." Always verbose: it is the question asked when lost.
    /// </summary>
    public string WhereAmI()
    {
        var project = session.Project;
        var cursor = session.Cursor;

        var track = project.TrackOf(cursor.FocusedTrack ?? default);
        var content = track is null
            ? TrackContent.Blank
            : TrackProbe.At(project, session.Map, track.Id, cursor.ProgrammeTime);

        return $"{Workspace.Name(session.Workspace.Focused)}. {track?.Describe() ?? "no track"}. " +
               TrackProbe.Announce(content, cursor.ProgrammeTime, Verbosity.Verbose) +
               $". stepping by {cursor.Granularity.Describe()}. " +
               $"{cursor.Selection?.Describe() ?? "no selection"}.";
    }
}
