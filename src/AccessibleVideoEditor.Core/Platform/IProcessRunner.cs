namespace AccessibleVideoEditor.Core.Platform;

/// <summary>
/// Every external program the application launches goes through this, so the
/// code that builds a command line and interprets what comes back can be tested
/// without ffmpeg, a camera or a network on the machine.
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// Runs to completion and returns what it printed. A program that cannot be
    /// started throws; one that starts and fails is a non-zero
    /// <see cref="ProcessResult.ExitCode"/>, because most callers want the
    /// message it printed rather than an exception.
    /// Cancelling kills the process, so an abandoned render does not carry on
    /// in the background.
    /// </summary>
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken ct = default);

    /// <summary>
    /// Starts something that keeps running - a recording, a stream, a camera -
    /// and hands back the live process. Output is redirected and left for the
    /// caller to read.
    /// </summary>
    IRunningProcess Start(ProcessRequest request);
}

/// <summary>
/// A command line. Arguments are a list rather than a string so nothing is ever
/// quoted or split by us: a path with a space in it is one argument.
/// </summary>
public sealed record ProcessRequest(string FileName, IReadOnlyList<string> Arguments)
{
    /// <summary>
    /// Only for <see cref="IProcessRunner.Start"/>: open standard input, which
    /// is how ffmpeg is asked to finish a recording cleanly.
    /// </summary>
    public bool RedirectInput { get; init; }

    /// <summary>The command as one readable line, for logs and test failures.</summary>
    public override string ToString() => string.Join(' ', [FileName, .. Arguments]);
}

/// <summary>
/// What a finished process produced. Standard output is kept as bytes because
/// some callers are reading raw pixels or samples, not text.
/// </summary>
public sealed record ProcessResult(int ExitCode, byte[] Output, string StandardError)
{
    public ProcessResult(int exitCode, string standardOutput = "", string standardError = "")
        : this(exitCode, System.Text.Encoding.UTF8.GetBytes(standardOutput), standardError)
    {
    }

    public bool Succeeded => ExitCode == 0;

    public string StandardOutput => System.Text.Encoding.UTF8.GetString(Output);
}

/// <summary>A process started by <see cref="IProcessRunner.Start"/>.</summary>
public interface IRunningProcess : IDisposable
{
    bool HasExited { get; }

    /// <summary>Only meaningful once <see cref="HasExited"/>.</summary>
    int ExitCode { get; }

    /// <summary>Raw bytes, for frames and samples.</summary>
    Stream StandardOutput { get; }

    TextReader StandardError { get; }

    /// <summary>Only open when the request asked for <see cref="ProcessRequest.RedirectInput"/>.</summary>
    TextWriter StandardInput { get; }

    Task WaitForExitAsync(CancellationToken ct = default);

    /// <summary>Returns false if it was still running when the time ran out.</summary>
    bool WaitForExit(TimeSpan timeout);

    /// <summary>Kills the process and anything it started. Already gone is not an error.</summary>
    void Kill();
}
