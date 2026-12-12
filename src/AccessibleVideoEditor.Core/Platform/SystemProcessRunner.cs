using System.Diagnostics;

namespace AccessibleVideoEditor.Core.Platform;

/// <summary>The real thing: <see cref="Process"/>.</summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    public static SystemProcessRunner Default { get; } = new();

    public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken ct = default)
    {
        using var process = Launch(request, redirectInput: false);

        try
        {
            // Both pipes are drained at once. Reading one to the end before
            // touching the other stalls the child as soon as it fills the
            // buffer you are not reading.
            var output = ReadAllAsync(process.StandardOutput.BaseStream, ct);
            var error = process.StandardError.ReadToEndAsync(ct);

            await process.WaitForExitAsync(ct).ConfigureAwait(false);

            return new ProcessResult(
                process.ExitCode,
                await output.ConfigureAwait(false),
                await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            Terminate(process);
            throw;
        }
    }

    public IRunningProcess Start(ProcessRequest request) =>
        new SystemRunningProcess(Launch(request, request.RedirectInput));

    private static Process Launch(ProcessRequest request, bool redirectInput)
    {
        var info = new ProcessStartInfo(request.FileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = redirectInput,
        };

        foreach (var argument in request.Arguments) info.ArgumentList.Add(argument);

        return Process.Start(info)
               ?? throw new InvalidOperationException($"Could not start {request.FileName}.");
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct).ConfigureAwait(false);
        return buffer.ToArray();
    }

    private static void Terminate(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Finished between the check and the kill.
        }
    }

    private sealed class SystemRunningProcess(Process process) : IRunningProcess
    {
        public bool HasExited => process.HasExited;

        public int ExitCode => process.ExitCode;

        public Stream StandardOutput => process.StandardOutput.BaseStream;

        public TextReader StandardError => process.StandardError;

        public TextWriter StandardInput => process.StandardInput;

        public Task WaitForExitAsync(CancellationToken ct = default) => process.WaitForExitAsync(ct);

        public bool WaitForExit(TimeSpan timeout) => process.WaitForExit(timeout);

        public void Kill() => Terminate(process);

        public void Dispose() => process.Dispose();
    }
}
