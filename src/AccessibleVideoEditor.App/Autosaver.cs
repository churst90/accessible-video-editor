using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Serialization;

namespace AccessibleVideoEditor.App;

/// <summary>
/// Writes unsaved work beside the project every few minutes, without asking.
///
/// A one-minute tick that counts, rather than a timer built from the interval.
/// The interval is a preference, and a timer created once at start-up would
/// keep the old one until the application was restarted - so changing it would
/// appear to do nothing, which is the worst available outcome for a setting
/// you cannot see.
///
/// It writes the recovery file, never the project, and does not clear
/// <see cref="EditorSession.Dirty"/>. The work is safe from a crash but it is
/// not in the file of record, and saying otherwise is what let an afternoon's
/// abandoned experiment overwrite the last deliberate save.
/// </summary>
public sealed class Autosaver
{
    private readonly EditorSession _session;
    private readonly Func<int> _minutes;
    private readonly Action<string> _say;
    private readonly Func<Project, string, Task> _write;

    private int _minutesSince;
    private bool _failing;

    /// <param name="minutes">Read on every tick; zero or less turns autosave off.</param>
    /// <param name="say">Said once when autosave starts failing, and not again until it works.</param>
    /// <param name="write">Writes a project to a path; the recovery file by default.</param>
    public Autosaver(
        EditorSession session,
        Func<int> minutes,
        Action<string> say,
        Func<Project, string, Task>? write = null)
    {
        _session = session;
        _minutes = minutes;
        _say = say;
        _write = write ?? ((project, path) => ProjectJson.SaveToAsync(project, path));
    }

    public IClockTimer Start(IClock clock) => clock.Every(TimeSpan.FromMinutes(1), () =>
    {
        _ = Tick();
        return true;
    });

    /// <summary>One minute has passed. Saves when the interval is up.</summary>
    public Task Tick()
    {
        var minutes = _minutes();

        if (minutes <= 0)
        {
            _minutesSince = 0;
            return Task.CompletedTask;
        }

        if (++_minutesSince < minutes) return Task.CompletedTask;

        _minutesSince = 0;
        return SaveNow();
    }

    /// <summary>Writes the recovery file now, if there is unsaved work and somewhere to put it.</summary>
    public async Task SaveNow()
    {
        if (!_session.Dirty || _session.Project.RootPath is not { Length: > 0 } path) return;

        try
        {
            await _write(_session.Project, RecoveryFile.PathFor(path)).ConfigureAwait(true);

            _failing = false;
        }
        catch (Exception exception)
        {
            // Said once, then not again until one succeeds. A quiet save that
            // has been failing for an hour is worth interrupting for exactly
            // once; every three minutes is how a warning gets ignored.
            if (_failing) return;

            _failing = true;
            _say($"autosave is failing: {exception.Message}");
        }
    }
}
