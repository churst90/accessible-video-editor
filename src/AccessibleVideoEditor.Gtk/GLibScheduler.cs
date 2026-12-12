using AccessibleVideoEditor.App;

namespace AccessibleVideoEditor.Gtk;

/// <summary>
/// The GLib main loop behind <see cref="IUiDispatcher"/> and <see cref="IClock"/>.
/// The only place in the application that calls <c>IdleAdd</c> or <c>TimeoutAdd</c>.
///
/// A timer finer than a second runs at default priority, as the playback and
/// meter ticks always have, so they keep pace while the window is busy
/// redrawing. Anything slower - autosave, the stream tick, a delay - waits
/// for idle, because it is not urgent to within a frame.
/// </summary>
public sealed class GLibScheduler : IUiDispatcher, IClock
{
    public DateTimeOffset Now => DateTimeOffset.Now;

    public void Post(Action action) =>
        GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
        {
            action();
            return false;
        });

    public IClockTimer Every(TimeSpan interval, Func<bool> tick)
    {
        var timer = new GLibTimer();

        timer.Start(Priority(interval), interval, () =>
        {
            if (!timer.Running) return false;
            if (tick()) return true;

            timer.Finished();
            return false;
        });

        return timer;
    }

    public IClockTimer After(TimeSpan delay, Action action)
    {
        var timer = new GLibTimer();

        timer.Start(Priority(delay), delay, () =>
        {
            if (timer.Running)
            {
                timer.Finished();
                action();
            }

            return false;
        });

        return timer;
    }

    private static int Priority(TimeSpan interval) =>
        interval < TimeSpan.FromSeconds(1) ? GLib.Constants.PRIORITY_DEFAULT : GLib.Constants.PRIORITY_DEFAULT_IDLE;

    private sealed class GLibTimer : IClockTimer
    {
        private uint _source;

        public bool Running { get; private set; }

        public void Start(int priority, TimeSpan interval, GLib.SourceFunc tick)
        {
            Running = true;
            _source = GLib.Functions.TimeoutAdd(priority, (uint)Math.Max(1, interval.TotalMilliseconds), tick);
        }

        /// <summary>The source has returned false and GLib has removed it; removing it again would warn.</summary>
        public void Finished()
        {
            Running = false;
            _source = 0;
        }

        public void Stop()
        {
            if (!Running) return;

            Running = false;
            if (_source != 0) GLib.Functions.SourceRemove(_source);
            _source = 0;
        }
    }
}
