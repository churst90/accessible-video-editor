using System.Text;
using AccessibleVideoEditor.Core.Platform;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// Stands in for every external program. It records what was asked and answers
/// from a script, so a test can say "ffprobe prints this" and check what the
/// code did with it - and what it asked ffprobe for in the first place.
/// </summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private Func<ProcessRequest, ProcessResult> _respond =
        request => throw new InvalidOperationException($"Nothing scripted for: {request}");

    public List<ProcessRequest> Requests { get; } = [];

    /// <summary>Everything started with <see cref="Start"/>, in order.</summary>
    public List<FakeRunningProcess> Started { get; } = [];

    /// <summary>What <see cref="Start"/> hands out next; one is made if none is queued.</summary>
    public Queue<FakeRunningProcess> ToStart { get; } = new();

    /// <summary>When set, the program "is not installed".</summary>
    public Exception? FailToLaunch { get; set; }

    public ProcessRequest Single => Assert.Single(Requests);

    public FakeProcessRunner Returning(ProcessResult result) => Returning(_ => result);

    public FakeProcessRunner Returning(Func<ProcessRequest, ProcessResult> respond)
    {
        _respond = respond;
        return this;
    }

    public FakeProcessRunner Printing(string standardOutput = "", string standardError = "", int exitCode = 0) =>
        Returning(new ProcessResult(exitCode, standardOutput, standardError));

    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        Requests.Add(request);

        if (FailToLaunch is not null) throw FailToLaunch;

        return Task.FromResult(_respond(request));
    }

    public IRunningProcess Start(ProcessRequest request)
    {
        Requests.Add(request);

        if (FailToLaunch is not null) throw FailToLaunch;

        var process = ToStart.Count > 0 ? ToStart.Dequeue() : new FakeRunningProcess();
        Started.Add(process);

        return process;
    }

    /// <summary>The value following a flag in a request, or null.</summary>
    public static string? ValueOf(ProcessRequest request, string flag)
    {
        for (var i = 0; i < request.Arguments.Count - 1; i++)
        {
            if (request.Arguments[i] == flag) return request.Arguments[i + 1];
        }

        return null;
    }
}

/// <summary>
/// A process that is already running. Output is whatever was scripted, and it
/// ends when the script does; it counts as exited once killed or once
/// <see cref="Finish"/> is called.
/// </summary>
public sealed class FakeRunningProcess : IRunningProcess
{
    private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly StringWriter _input = new();

    public FakeRunningProcess(byte[]? output = null, string standardError = "")
    {
        StandardOutput = new MemoryStream(output ?? []);
        StandardError = new StringReader(standardError);
    }

    public FakeRunningProcess(string standardError) : this(null, standardError)
    {
    }

    public bool HasExited => _exited.Task.IsCompleted;

    public int ExitCode { get; private set; }

    public bool WasKilled { get; private set; }

    public Stream StandardOutput { get; }

    public TextReader StandardError { get; }

    public TextWriter StandardInput => _input;

    /// <summary>What was written to standard input.</summary>
    public string Written => _input.ToString();

    /// <summary>When set, writing "q" does not make it exit, as with a wedged encoder.</summary>
    public bool IgnoresQuit { get; init; }

    public void Finish(int exitCode = 0)
    {
        ExitCode = exitCode;
        _exited.TrySetResult();
    }

    public Task WaitForExitAsync(CancellationToken ct = default)
    {
        if (!IgnoresQuit && Written.Contains('q')) Finish();

        return _exited.Task.WaitAsync(ct);
    }

    public bool WaitForExit(TimeSpan timeout) => _exited.Task.Wait(timeout);

    public void Kill()
    {
        WasKilled = true;
        Finish(137);
    }

    public void Dispose()
    {
    }

    public static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
}
