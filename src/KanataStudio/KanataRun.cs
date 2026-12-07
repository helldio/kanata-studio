using System.Diagnostics;
using System.Text;
using KanataStudio.Core;

namespace KanataStudio;

public sealed class KanataRun
{
    private readonly object _gate = new();
    private Process? _process;
    private readonly StringBuilder _output = new();
    public string Executable { get; }
    public string Snapshot { get; }
    public string? SourcePath { get; }
    public string DocumentText { get; }
    public string ValidationLog { get; }
    public string RecentOutput
    {
        get { lock (_gate) return KanataRuntimeService.Result(0, _output.ToString()).Diagnostics; }
    }
    public Task<ParserResult> Completion { get; }
    public bool StopRequested { get; private set; }

    private KanataRun(Process process, string snapshot, string? sourcePath, string documentText, string validationLog)
    {
        Executable = process.StartInfo.FileName;
        Snapshot = snapshot;
        SourcePath = sourcePath;
        DocumentText = documentText;
        ValidationLog = validationLog;
        _process = process;
        Completion = ObserveAsync(process, snapshot);
    }

    public static Task<KanataRun> StartAsync(Keymap document, string? sourcePath, string executable,
        KanataRun? replace = null) => KanataRuntimeService.Current.StartAsync(document, sourcePath, executable, replace);

    internal static async Task<KanataRun> StartAsync(KanataRuntimeService runtime, Keymap document,
        string? sourcePath, string executable, KanataRun? replace)
    {
        string directory = sourcePath == null ? Path.GetTempPath() : Path.GetDirectoryName(Path.GetFullPath(sourcePath))!;
        string snapshot = Path.Combine(directory, $".kanata-run-{Guid.NewGuid():N}.kbd");
        var file = new FileStream(snapshot, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file) file.Write(Encoding.UTF8.GetBytes(document.Text));
            var check = await runtime.CheckAsync(executable, snapshot);
            if (check.ExitCode != 0)
                throw new InvalidDataException($"Kanata validation exited with code {check.ExitCode}.\n\n{check.Diagnostics}");
            runtime.CheckLaunchAccess();
            if (replace != null)
            {
                replace.Stop();
                await replace.Completion;
            }
            var process = Process.Start(KanataRuntimeService.EngineCommand(executable, snapshot, check: false))
                ?? throw new IOException("Could not start Kanata.");
            return new KanataRun(process, snapshot, sourcePath, document.Text, check.Diagnostics);
        }
        catch
        {
            File.Delete(snapshot);
            throw;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_process == null || _process.HasExited) return;
            try
            {
                _process.Kill();
                StopRequested = true;
            }
            catch (InvalidOperationException) when (_process.HasExited) { }
        }
    }

    private async Task<ParserResult> ObserveAsync(Process process, string snapshot)
    {
        try
        {
            var stdout = DrainAsync(process.StandardOutput);
            var stderr = DrainAsync(process.StandardError);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync()).ConfigureAwait(false);
            return new ParserResult(process.ExitCode, RecentOutput);
        }
        finally
        {
            lock (_gate)
            {
                _process = null;
                process.Dispose();
            }
            File.Delete(snapshot);
        }
    }

    private async Task DrainAsync(StreamReader stream)
    {
        // A remapper can run all day. Retain enough recent output to diagnose an exit.
        const int limit = 16384;
        char[] buffer = new char[1024];
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            lock (_gate)
            {
                _output.Append(buffer, 0, count);
                if (_output.Length > limit) _output.Remove(0, _output.Length - limit);
            }
        }
    }
}
