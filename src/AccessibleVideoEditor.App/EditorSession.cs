using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Navigation;
using AccessibleVideoEditor.Core.Timeline;

namespace AccessibleVideoEditor.App;

/// <summary>
/// One open project and everything about editing it that is not a window:
/// the undo history, the cursor, the clipboard, which view is in front and
/// whether there is unsaved work. A front end shows this and sends keys to
/// it; a second front end shows the same thing.
///
/// The cursor, clipboard and workspace are the same objects for the life of
/// the session. Opening another project replaces the history and keeps them,
/// so a view holding the cursor never holds a stale one.
/// </summary>
public sealed class EditorSession
{
    private EditSession _edits;

    public EditorSession(Project project)
    {
        _edits = Track(new EditSession(project));
        Cursor.FocusedTrack = project.ProgrammeTrack.Id;
    }

    public Project Project => _edits.Project;

    public TimelineMap Map => _edits.Map;

    public DocumentCursor Cursor { get; } = new();

    public EditClipboard Clipboard { get; } = new();

    public Workspace Workspace { get; } = new();

    public bool CanUndo => _edits.CanUndo;

    public bool CanRedo => _edits.CanRedo;

    /// <summary>
    /// Set by every edit, undo and redo, and cleared by a save. What makes
    /// closing safe. Settable because some changes - preferences carried in
    /// the project, a recording - are not edits through the history.
    /// </summary>
    public bool Dirty { get; set; }

    /// <summary>Raised after an edit, undo or redo changed the project, and after a load.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Replaces the project. The history is rebuilt rather than kept so undo
    /// cannot reach back into a project you have closed.
    /// </summary>
    public void Load(Project project)
    {
        _edits = Track(new EditSession(project));
        Dirty = false;

        Cursor.FocusedTrack = project.ProgrammeTrack.Id;
        Cursor.MoveTo(0);
        Cursor.ClearSelection();

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public EditResult Apply(string label, Func<Project, TimelineMap, EditResult> mutate) =>
        _edits.Apply(label, mutate);

    public EditResult Apply(string label, Func<Project, EditResult> mutate) =>
        _edits.Apply(label, (project, _) => mutate(project));

    public EditResult? Undo() => _edits.Undo();

    public EditResult? Redo() => _edits.Redo();

    /// <summary>For a change made to the project directly, outside an edit, so the map is rebuilt.</summary>
    public void Invalidate() => _edits.Invalidate();

    /// <summary>
    /// Every change made through the history marks the project unsaved, undo
    /// and redo included. Done here rather than at each call site: fifteen of
    /// sixteen once forgot, so inserting, splitting or recording was never
    /// autosaved, and opening another project discarded it unasked.
    /// </summary>
    private EditSession Track(EditSession edits)
    {
        edits.Applied += (_, _) =>
        {
            Dirty = true;
            Changed?.Invoke(this, EventArgs.Empty);
        };

        return edits;
    }
}
