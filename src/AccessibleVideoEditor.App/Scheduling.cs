namespace AccessibleVideoEditor.App;

/// <summary>
/// Runs work on the thread that owns the window. Background work - a render,
/// a transcription, a measurement - finishes on a pool thread, and only the
/// window's own thread may touch the window or speak through it.
/// </summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

/// <summary>
/// Time, and things that happen on time: the playback tick, the level meter,
/// autosave, the check said after start-up. Behind an interface so a test can
/// move time on by a minute without waiting one.
/// </summary>
public interface IClock
{
    DateTimeOffset Now { get; }

    /// <summary>Calls <paramref name="tick"/> every interval until it returns false or the timer is stopped.</summary>
    IClockTimer Every(TimeSpan interval, Func<bool> tick);

    /// <summary>Calls <paramref name="action"/> once, after the delay, unless stopped first.</summary>
    IClockTimer After(TimeSpan delay, Action action);
}

/// <summary>A running timer. Stopping it twice, or after it has finished, does nothing.</summary>
public interface IClockTimer
{
    bool Running { get; }

    void Stop();
}

/// <summary>Runs posted work at once, on the caller's thread. For tests and the command line.</summary>
public sealed class InlineDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

/// <summary>
/// Time that only moves when told to. Timers fire in order of when they are
/// due, each on the caller's thread, so a test of autosave or the meter is
/// exact and instant.
/// </summary>
public sealed class ManualClock(DateTimeOffset start) : IClock
{
    private readonly List<ManualTimer> _timers = [];

    public ManualClock() : this(new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero))
    {
    }

    public DateTimeOffset Now { get; private set; } = start;

    public int Running => _timers.Count(t => t.Running);

    public IClockTimer Every(TimeSpan interval, Func<bool> tick)
    {
        if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));

        var timer = new ManualTimer(Now + interval, interval, tick);
        _timers.Add(timer);
        return timer;
    }

    public IClockTimer After(TimeSpan delay, Action action)
    {
        var timer = new ManualTimer(Now + delay, null, () =>
        {
            action();
            return false;
        });
        _timers.Add(timer);
        return timer;
    }

    /// <summary>Moves time on, firing every timer that falls due on the way, in order.</summary>
    public void Advance(TimeSpan by)
    {
        var until = Now + by;

        while (_timers.Where(t => t.Running && t.Due <= until).OrderBy(t => t.Due).FirstOrDefault() is { } next)
        {
            Now = next.Due;
            next.Fire();
        }

        Now = until;
        _timers.RemoveAll(t => !t.Running);
    }

    private sealed class ManualTimer(DateTimeOffset due, TimeSpan? interval, Func<bool> tick) : IClockTimer
    {
        public DateTimeOffset Due { get; private set; } = due;

        public bool Running { get; private set; } = true;

        public void Stop() => Running = false;

        public void Fire()
        {
            var again = tick();

            if (again && interval is { } every && Running) Due += every;
            else Running = false;
        }
    }
}
