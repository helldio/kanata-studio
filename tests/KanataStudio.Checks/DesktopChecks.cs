using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace KanataStudio.Checks;

internal static partial class Program
{
    private static async Task<int> CheckDesktopShutdownAsync()
    {
        Require(OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY")) &&
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")),
            "The desktop smoke check requires Linux with an X11 or XWayland display and a session D-Bus.");
        using var directory = new DesktopCheckDirectory();
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            var start = new ProcessStartInfo(ProbeExecutable)
            {
                WorkingDirectory = directory.Path,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            start.ArgumentList.Add("--desktop-shutdown-child");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the desktop check.");
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw new InvalidOperationException("The desktop window did not close within 15 seconds.");
            }
            string stdout = await output, stderr = await errors;
            Require(process.ExitCode == 0 && stdout.Contains("Desktop lifetime returned normally", StringComparison.Ordinal) &&
                !stderr.Contains("Unhandled exception", StringComparison.OrdinalIgnoreCase),
                $"Desktop close attempt {attempt} failed (exit {process.ExitCode}).\n{stdout}\n{stderr}");
            Console.WriteLine($"Desktop close attempt {attempt}: exit 0, no unhandled exception.");
        }
        return 0;
    }

    private static int RunDesktopShutdownChild()
    {
        int result = AppBuilder.Configure<App>().UsePlatformDetect().AfterSetup(_ =>
        {
            DispatcherTimer.RunOnce(() =>
            {
                var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
                desktop.MainWindow!.Close();
            }, TimeSpan.FromSeconds(1));
        }).StartWithClassicDesktopLifetime([]);
        Console.WriteLine("Desktop lifetime returned normally");
        return result;
    }

    private sealed class DesktopCheckDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("Kanata desktop check ");
        internal string Path => _directory.FullName;
        public void Dispose() => _directory.Delete(recursive: true);
    }
}
