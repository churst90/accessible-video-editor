using AccessibleVideoEditor.App;
using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Navigation;
using AccessibleVideoEditor.Core.Samples;
using AccessibleVideoEditor.Core.Serialization;
using Xunit;

namespace AccessibleVideoEditor.Core.Tests;

public class ManualClockTests
{
    [Fact]
    public void An_every_timer_fires_once_per_interval_until_stopped()
    {
        var clock = new ManualClock();
        var ticks = 0;
        var timer = clock.Every(TimeSpan.FromSeconds(1), () => { ticks++; return true; });

        clock.Advance(TimeSpan.FromMilliseconds(999));
        Assert.Equal(0, ticks);

        clock.Advance(TimeSpan.FromSeconds(3.001));
        Assert.Equal(4, ticks);

        timer.Stop();
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(4, ticks);
        Assert.False(timer.Running);
        Assert.Equal(0, clock.Running);
    }

    [Fact]
    public void An_every_timer_that_returns_false_stops_itself()
    {
        var clock = new ManualClock();
        var ticks = 0;
        var timer = clock.Every(TimeSpan.FromSeconds(1), () => ++ticks < 2);

        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(2, ticks);
        Assert.False(timer.Running);
    }

    [Fact]
    public void An_after_timer_fires_once_and_not_when_stopped_first()
    {
        var clock = new ManualClock();
        var fired = 0;
        var once = clock.After(TimeSpan.FromSeconds(2), () => fired++);
        var cancelled = clock.After(TimeSpan.FromSeconds(2), () => fired += 100);

        cancelled.Stop();
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(1, fired);
        Assert.False(once.Running);
    }

    [Fact]
    public void Timers_fire_in_the_order_they_fall_due_with_the_clock_at_that_moment()
    {
        var start = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var clock = new ManualClock(start);
        var heard = new List<string>();

        clock.After(TimeSpan.FromSeconds(3), () => heard.Add($"late at {(clock.Now - start).TotalSeconds}"));
        clock.After(TimeSpan.FromSeconds(1), () => heard.Add($"early at {(clock.Now - start).TotalSeconds}"));

        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(["early at 1", "late at 3"], heard);
        Assert.Equal(start.AddSeconds(5), clock.Now);
    }

    [Fact]
    public void A_zero_interval_is_refused_rather_than_looping_forever()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ManualClock().Every(TimeSpan.Zero, () => true));
    }

    [Fact]
    public void The_inline_dispatcher_runs_work_at_once()
    {
        var ran = false;
        new InlineDispatcher().Post(() => ran = true);
        Assert.True(ran);
    }
}

public class EditorSessionTests
{
    private static EditResult Touch(Project project) => EditResult.Ok("touched");

    [Fact]
    public void A_new_session_is_clean_and_focused_on_the_programme()
    {
        var session = new EditorSession(DemoProject.Create());

        Assert.False(session.Dirty);
        Assert.False(session.CanUndo);
        Assert.Equal(session.Project.ProgrammeTrack.Id, session.Cursor.FocusedTrack);
    }

    [Fact]
    public void An_edit_undo_and_redo_each_mark_it_unsaved_and_say_so()
    {
        var session = new EditorSession(DemoProject.Create());
        var changes = 0;
        session.Changed += (_, _) => changes++;

        session.Apply("touch", Touch);
        Assert.True(session.Dirty);

        session.Dirty = false;
        Assert.NotNull(session.Undo());
        Assert.True(session.Dirty);

        session.Dirty = false;
        Assert.NotNull(session.Redo());
        Assert.True(session.Dirty);

        Assert.Equal(3, changes);
    }

    [Fact]
    public void An_edit_that_changes_nothing_leaves_it_clean()
    {
        var session = new EditorSession(DemoProject.Create());
        var changes = 0;
        session.Changed += (_, _) => changes++;

        session.Apply("nothing", _ => EditResult.NoChange("nothing there"));

        Assert.False(session.Dirty);
        Assert.False(session.CanUndo);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Loading_resets_history_and_position_but_keeps_the_same_cursor()
    {
        var session = new EditorSession(DemoProject.Create());
        var cursor = session.Cursor;
        var clipboard = session.Clipboard;
        var workspace = session.Workspace;
        var changes = 0;

        session.Apply("touch", Touch);
        session.Cursor.MoveTo(12);
        session.Cursor.SelectRange(1, 2);
        session.Changed += (_, _) => changes++;

        var other = DemoProject.Create();
        session.Load(other);

        Assert.Same(other, session.Project);
        Assert.Same(cursor, session.Cursor);
        Assert.Same(clipboard, session.Clipboard);
        Assert.Same(workspace, session.Workspace);
        Assert.False(session.Dirty);
        Assert.False(session.CanUndo);
        Assert.Equal(0, session.Cursor.ProgrammeTime);
        Assert.Null(session.Cursor.Selection);
        Assert.Equal(other.ProgrammeTrack.Id, session.Cursor.FocusedTrack);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Edits_after_a_load_still_mark_it_unsaved()
    {
        var session = new EditorSession(DemoProject.Create());
        session.Load(DemoProject.Create());

        session.Apply("touch", Touch);

        Assert.True(session.Dirty);
    }
}

public class AutosaverTests
{
    private sealed class Disk
    {
        public List<string> Written { get; } = [];
        public Exception? Failure { get; set; }

        public Task Write(Project project, string path)
        {
            if (Failure is not null) throw Failure;
            Written.Add(path);
            return Task.CompletedTask;
        }
    }

    private static (EditorSession Session, Disk Disk, List<string> Said, Autosaver Saver) Make(
        Func<int> minutes, string? root = "/projects/film")
    {
        var project = DemoProject.Create();
        project.RootPath = root;
        var session = new EditorSession(project) { Dirty = true };
        var disk = new Disk();
        var said = new List<string>();

        return (session, disk, said, new Autosaver(session, minutes, said.Add, disk.Write));
    }

    [Fact]
    public void It_saves_beside_the_project_when_the_interval_is_up()
    {
        var (session, disk, _, saver) = Make(() => 3);
        var clock = new ManualClock();
        saver.Start(clock);

        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Empty(disk.Written);

        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal([RecoveryFile.PathFor("/projects/film")], disk.Written);

        clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(2, disk.Written.Count);

        Assert.True(session.Dirty);
    }

    [Fact]
    public void A_changed_interval_takes_effect_without_a_restart()
    {
        var minutes = 10;
        var (_, disk, _, saver) = Make(() => minutes);
        var clock = new ManualClock();
        saver.Start(clock);

        clock.Advance(TimeSpan.FromMinutes(2));
        minutes = 3;
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Single(disk.Written);
    }

    [Fact]
    public void Zero_minutes_turns_it_off_and_starts_the_count_again()
    {
        var minutes = 2;
        var (_, disk, _, saver) = Make(() => minutes);

        saver.Tick();
        minutes = 0;
        saver.Tick();
        saver.Tick();
        Assert.Empty(disk.Written);

        minutes = 2;
        saver.Tick();
        Assert.Empty(disk.Written);

        saver.Tick();
        Assert.Single(disk.Written);
    }

    [Fact]
    public async Task Nothing_is_written_when_clean_or_with_nowhere_to_go()
    {
        var (session, disk, _, saver) = Make(() => 1);
        session.Dirty = false;
        await saver.SaveNow();

        var (_, homeless, _, nowhere) = Make(() => 1, root: null);
        await nowhere.SaveNow();

        var (_, blank, _, empty) = Make(() => 1, root: "");
        await empty.SaveNow();

        Assert.Empty(disk.Written);
        Assert.Empty(homeless.Written);
        Assert.Empty(blank.Written);
    }

    [Fact]
    public async Task A_failure_is_said_once_until_a_save_works_again()
    {
        var (_, disk, said, saver) = Make(() => 1);
        disk.Failure = new IOException("disk full");

        await saver.SaveNow();
        await saver.SaveNow();
        Assert.Equal(["autosave is failing: disk full"], said);

        disk.Failure = null;
        await saver.SaveNow();

        disk.Failure = new IOException("disk full");
        await saver.SaveNow();

        Assert.Equal(2, said.Count);
    }
}

public class NarratorTests
{
    [Fact]
    public void Undo_and_redo_say_what_changed_or_that_there_was_nothing()
    {
        var narrator = new Narrator(new EditorSession(DemoProject.Create()));

        Assert.Equal("nothing to undo", narrator.Undone(null));
        Assert.Equal("nothing to redo", narrator.Redone(null));
        Assert.Equal("split. gap left", narrator.Undone(EditResult.Ok("split", ["gap left"])));
        Assert.Equal("split", narrator.Redone(EditResult.Ok("split")));
        Assert.Equal("cut", narrator.Edited(EditResult.Ok("cut")));
    }

    [Fact]
    public void Where_am_i_names_the_view_the_track_and_the_selection()
    {
        var session = new EditorSession(DemoProject.Create());
        var narrator = new Narrator(session);

        var said = narrator.WhereAmI();

        Assert.StartsWith($"{Workspace.Name(Pane.Timeline)}. {session.Project.ProgrammeTrack.Describe()}. ", said);
        Assert.EndsWith("no selection.", said);

        session.Workspace.FocusOn(Pane.Transcript);
        session.Cursor.SelectRange(1, 2);

        said = narrator.WhereAmI();

        Assert.StartsWith($"{Workspace.Name(Pane.Transcript)}. ", said);
        Assert.EndsWith($"{session.Cursor.Selection!.Value.Describe()}.", said);
    }

    [Fact]
    public void Where_am_i_says_no_track_when_none_is_focused()
    {
        var session = new EditorSession(DemoProject.Create());
        session.Cursor.FocusedTrack = null;

        Assert.Contains(". no track. ", new Narrator(session).WhereAmI());
    }
}
