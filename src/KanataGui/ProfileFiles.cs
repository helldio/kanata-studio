using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using KanataGui.Core;

namespace KanataGui;

public sealed record ParserResult(int ExitCode, string Diagnostics);

public static class ProfileFiles
{
    public const string DefaultName = "kanata.kbd";
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static Keymap Open(string path) => Keymap.Parse(Utf8.GetString(File.ReadAllBytes(path)));

    public static string? FindEngine()
    {
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (string name in new[] { "kanata_windows_tty_winIOv2_x64.exe", "kanata.exe" })
            foreach (string directory in directories)
            {
                string folder = directory.Trim('"');
                if (!Path.IsPathFullyQualified(folder)) continue;
                string path = Path.Combine(folder, name);
                if (File.Exists(path)) return path;
            }
        return null;
    }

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

    public static async Task<ParserResult> CheckAsync(string executable, string profile)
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

    public static Task<ParserResult> SaveAsync(Keymap document, string path, string executable, string savedText) =>
        WriteCheckedAsync(document, path, executable, overwrite: true, savedText);

    public static Task<ParserResult> ExportAsync(Keymap document, string destination, string executable, bool overwrite) =>
        WriteCheckedAsync(document, destination, executable, overwrite, null);

    private static async Task<ParserResult> WriteCheckedAsync(Keymap document, string destination,
        string executable, bool overwrite, string? savedText)
    {
        destination = Path.GetFullPath(destination);
        string candidate = Path.Combine(Path.GetDirectoryName(destination)!, $".kanata-{Guid.NewGuid():N}.kbd");
        var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file) file.Write(Utf8.GetBytes(document.Text));
            var result = await CheckAsync(executable, candidate);
            if (result.ExitCode == 0)
            {
                if (savedText != null && (!File.Exists(destination) || Utf8.GetString(File.ReadAllBytes(destination)) != savedText))
                    throw new IOException("The profile changed on disk. Export your edits to another file or reopen the current version.");
                File.Move(candidate, destination, overwrite);
            }
            return result;
        }
        finally
        {
            File.Delete(candidate);
        }
    }
}
