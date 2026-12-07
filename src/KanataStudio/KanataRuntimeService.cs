using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using KanataStudio.Core;

namespace KanataStudio;

public interface IKanataRuntimeService
{
    string? FindExecutable();
    string ResolveSelectedExecutable(string path);
    Keymap PrepareBindingEdit(Keymap current, Keymap edited);
    Task<ParserResult> CheckAsync(string executable, string profile);
    Task<KanataRun> StartAsync(Keymap document, string? sourcePath, string executable, KanataRun? replace = null);
}

public abstract class KanataRuntimeService : IKanataRuntimeService
{
    public static IKanataRuntimeService Current { get; } = OperatingSystem.IsWindows()
        ? new WindowsKanataRuntime()
        : OperatingSystem.IsLinux() ? new LinuxKanataRuntime() : new PathKanataRuntime();

    private sealed class PathKanataRuntime : KanataRuntimeService
    {
        protected override string[] ExecutableNames => ["kanata"];
    }

    protected abstract string[] ExecutableNames { get; }
    protected virtual bool IsExecutable(string path) => File.Exists(path);

    public string? FindExecutable()
    {
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (string name in ExecutableNames)
            foreach (string directory in directories)
            {
                string folder = directory.Trim('"');
                if (!Path.IsPathFullyQualified(folder)) continue;
                string path = Path.Combine(folder, name);
                if (IsExecutable(path)) return path;
            }
        return null;
    }

    public virtual string ResolveSelectedExecutable(string path) => Path.GetFullPath(path);
    public virtual Keymap PrepareBindingEdit(Keymap current, Keymap edited) => edited;

    public Task<KanataRun> StartAsync(Keymap document, string? sourcePath, string executable, KanataRun? replace = null) =>
        KanataRun.StartAsync(this, document, sourcePath, executable, replace);

    internal virtual void CheckLaunchAccess() { }

    internal static ProcessStartInfo EngineCommand(string executable, string profile, bool check)
    {
        profile = Path.GetFullPath(profile);
        var start = new ProcessStartInfo(Path.GetFullPath(executable))
        {
            WorkingDirectory = Path.GetDirectoryName(profile)!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        if (check) start.ArgumentList.Add("--check");
        start.ArgumentList.Add("--no-wait");
        start.ArgumentList.Add("--cfg");
        start.ArgumentList.Add(profile);
        return start;
    }

    public async Task<ParserResult> CheckAsync(string executable, string profile)
    {
        var start = EngineCommand(executable, profile, check: true);
        using var process = Process.Start(start) ?? throw new IOException("Could not start the Kanata parser.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(timeout.Token));
            string output = (stdout.Result + Environment.NewLine + stderr.Result).Trim();
            return Result(process.ExitCode, output);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new IOException("Kanata did not finish checking the profile within 30 seconds.");
        }
    }

    internal static ParserResult Result(int code, string output) =>
        new(code, Regex.Replace(output.Trim(), @"\x1B\[[0-9;]*m", ""));

}

public sealed class WindowsKanataRuntime : KanataRuntimeService
{
    protected override string[] ExecutableNames => ["kanata_windows_tty_winIOv2_x64.exe", "kanata.exe"];

    public override string ResolveSelectedExecutable(string path)
    {
        if (!Path.GetFileName(path).Contains("_gui_", StringComparison.OrdinalIgnoreCase))
            return base.ResolveSelectedExecutable(path);
        return LoginStartup.Companion(path, gui: false)
            ?? throw new FileNotFoundException("Install or select the matching Kanata TTY build.");
    }

    public override Keymap PrepareBindingEdit(Keymap current, Keymap edited)
    {
        if (!edited.CanEditConfigOptions || edited.WindowsAltGr != null) return edited;

        for (int index = 0; index < edited.Keys.Count; index++)
        {
            if (!IsRightAlt(edited.Keys[index].Name)) continue;
            for (int layer = 0; layer < edited.LayerNames.Count; layer++)
            {
                string action = edited.Binding(layer, index);
                if (action != current.Binding(layer, index) && action is not ("_" or "use-defsrc") && !IsRightAlt(action))
                    return edited.SetWindowsAltGr(Keymap.CancelLctlPress);
            }
        }
        return edited;
    }

    private static bool IsRightAlt(string name) => name is "ralt" or "altgr" or "AltRight" or "\u2387\u203a" or "\u2325\u203a" or "\u21ee";
}

public sealed class LinuxKanataRuntime : KanataRuntimeService
{
    protected override string[] ExecutableNames => ["kanata", "kanata_linux_x64", "kanata_linux_arm64"];

    protected override bool IsExecutable(string path)
    {
        if (!OperatingSystem.IsLinux() || !File.Exists(path)) return false;
        try
        {
            const UnixFileMode execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return (File.GetUnixFileMode(path) & execute) != 0;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public override string ResolveSelectedExecutable(string path) => IsExecutable(path)
        ? base.ResolveSelectedExecutable(path)
        : throw new IOException($"The selected Kanata binary is missing or has no execute permission: {path}");

    internal override void CheckLaunchAccess()
    {
        const string device = "/dev/uinput";
        try
        {
            using var input = File.Open(device, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        }
        catch (FileNotFoundException ex)
        {
            throw new IOException("Kanata needs /dev/uinput. Load the Linux uinput module and try again.", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException("Kanata cannot open /dev/uinput. Grant your account read/write access using your distribution's udev rules, then sign in again.", ex);
        }
        catch (IOException ex)
        {
            throw new IOException($"Kanata could not open /dev/uinput: {ex.Message}", ex);
        }
    }
}
