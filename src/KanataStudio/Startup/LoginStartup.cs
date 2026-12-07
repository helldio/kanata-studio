using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace KanataStudio;

public sealed class LoginStartup
{
    private readonly LoginPlatform _platform;
    public string EntryPath { get; }

    public LoginStartup(LoginPlatform platform, string directory)
    {
        _platform = platform;
        EntryPath = Path.Combine(Path.GetFullPath(directory), platform switch
        {
            LoginPlatform.Windows => "Kanata Studio.lnk",
            LoginPlatform.Linux => "kanata.desktop",
            _ => "com.jtroo.kanata.plist"
        });
    }

    public static LoginStartup CurrentUser()
    {
        if (OperatingSystem.IsWindows())
            return new(LoginPlatform.Windows, Environment.GetFolderPath(Environment.SpecialFolder.Startup,
                Environment.SpecialFolderOption.DoNotVerify));
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS()) return new(LoginPlatform.MacOS, Path.Combine(home, "Library", "LaunchAgents"));
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return new(LoginPlatform.Linux, Path.Combine(Path.IsPathFullyQualified(xdg ?? "") ? xdg! : Path.Combine(home, ".config"), "autostart"));
    }

    private static IEnumerable<string> PathDirectories() => (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator).Select(p => p.Trim('"')).Where(Path.IsPathFullyQualified);

    public static string[] GuiBinaries()
    {
        var binaries = new List<string>();
        foreach (var folder in PathDirectories().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try { binaries.AddRange(Directory.GetFiles(folder, "kanata_windows_gui_*.exe")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return binaries.Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p.Contains("_cmd_allowed_", StringComparison.OrdinalIgnoreCase))
            .ThenBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static string? Companion(string? executable, bool gui)
    {
        if (executable == null) return null;
        string from = gui ? "_tty_" : "_gui_", to = gui ? "_gui_" : "_tty_";
        string name = Path.GetFileName(executable);
        if (!name.Contains(from, StringComparison.OrdinalIgnoreCase)) return null;
        string mate = name.Replace(from, to, StringComparison.OrdinalIgnoreCase);
        return new[] { Path.GetDirectoryName(executable)! }.Concat(PathDirectories())
            .Select(folder => Path.Combine(folder, mate)).FirstOrDefault(File.Exists);
    }

    public LoginStatus Inspect()
    {
        if (!File.Exists(EntryPath)) return new("Inactive", false, null, EntryPath);
        try
        {
            bool owned, matches;
            LoginTarget? target;
            if (_platform == LoginPlatform.Windows && OperatingSystem.IsWindows())
                (owned, target, matches) = ReadShortcut(EntryPath);
            else
            {
                string content = File.ReadAllText(EntryPath);
                (owned, target) = LoginEntry.Read(_platform, content);
                matches = target != null && content == LoginEntry.Render(_platform, target);
            }
            if (!owned) return new("Misconfigured", false, null, $"An unmanaged entry exists at {EntryPath}.");
            if (!matches || target == null || !File.Exists(target.Binary) || !File.Exists(target.Profile))
                return new("Misconfigured", true, target, $"Check the command and file paths in {EntryPath}.");
            return new("Active", true, target, $"{target.Binary}  ·  {target.Profile}");
        }
        catch (Exception ex) { return new("Misconfigured", false, null, ex.Message); }
    }

    public Task EnableAsync(string executable, string profile) => RegisterAsync(executable, profile, updateOnly: false);

    private async Task RegisterAsync(string executable, string profile, bool updateOnly)
    {
        var target = new LoginTarget(Path.GetFullPath(executable), Path.GetFullPath(profile));
        if (!File.Exists(target.Profile) || !File.Exists(target.Binary)) throw new FileNotFoundException("Select an existing profile and Kanata binary.");
        string validator = target.Binary;
        if (_platform == LoginPlatform.Windows)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            using var image = File.OpenRead(target.Binary);
            using var reader = new System.Reflection.PortableExecutable.PEReader(image);
            if (reader.PEHeaders.PEHeader?.Subsystem != System.Reflection.PortableExecutable.Subsystem.WindowsGui)
                throw new InvalidDataException("Select the silent Windows GUI build for login.");
            validator = Companion(target.Binary, gui: false) ?? throw new FileNotFoundException("Install the matching Kanata TTY build beside the GUI binary or on PATH.");
        }
        var check = await ProfileFiles.CheckAsync(validator, target.Profile);
        if (check.ExitCode != 0) throw new InvalidDataException($"Kanata validation exited with code {check.ExitCode}.\n\n{check.Diagnostics}");

        string parent = Path.GetDirectoryName(EntryPath)!;
        Directory.CreateDirectory(parent);
        string staging = Directory.CreateDirectory(Path.Combine(parent, ".kanata-" + Guid.NewGuid().ToString("N"))).FullName;
        string candidate = Path.Combine(staging, Path.GetFileName(EntryPath));
        try
        {
            if (_platform == LoginPlatform.Windows && OperatingSystem.IsWindows()) WriteShortcut(candidate, target);
            else File.WriteAllText(candidate, LoginEntry.Render(_platform, target));
            var status = Inspect();
            if (!status.Owned && status.State != "Inactive") throw new IOException(status.Detail);
            if (updateOnly && !status.Owned) return;
            File.Move(candidate, EntryPath, overwrite: status.Owned);
        }
        finally
        {
            File.Delete(candidate);
            Directory.Delete(staging);
        }
    }

    public async Task FollowSelectionAsync(string? parser, string? profile, bool keepRegisteredProfile = false)
    {
        var current = Inspect();
        if (!current.Owned) return;
        profile ??= keepRegisteredProfile ? current.Target?.Profile : null;
        if (profile == null) return;
        string? binary = parser;
        if (_platform == LoginPlatform.Windows)
        {
            string? registered = current.Target?.Binary;
            binary = registered != null && File.Exists(registered) && parser != null &&
                string.Equals(Companion(registered, gui: false), parser, StringComparison.OrdinalIgnoreCase)
                ? registered : Companion(parser, gui: true);
        }
        if (binary == null) throw new IOException("Select a Kanata binary with a matching login executable.");
        await RegisterAsync(binary, profile, updateOnly: true);
    }

    public void Disable()
    {
        var status = Inspect();
        if (status.State == "Inactive") return;
        if (!status.Owned) throw new IOException(status.Detail);
        File.Delete(EntryPath);
    }

    [SupportedOSPlatform("windows")]
    private static T WithShortcut<T>(string path, Func<dynamic, T> action)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!;
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(path);
            try { return action(shortcut); }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    [SupportedOSPlatform("windows")]
    private static void WriteShortcut(string path, LoginTarget target) => WithShortcut(path, s =>
    {
        s.TargetPath = target.Binary;
        s.Arguments = $"--cfg \"{target.Profile}\"";
        s.WorkingDirectory = target.Directory;
        s.Description = LoginEntry.Owner;
        s.Save();
        return true;
    });

    [SupportedOSPlatform("windows")]
    private static (bool, LoginTarget?, bool) ReadShortcut(string path) =>
        WithShortcut<(bool, LoginTarget?, bool)>(path, s =>
        {
            string arguments = s.Arguments;
            bool owned = (string)s.Description == LoginEntry.Owner;
            if (!arguments.StartsWith("--cfg \"") || !arguments.EndsWith('"') || arguments.Length < 9)
                return (owned, null, false);
            var target = new LoginTarget((string)s.TargetPath, arguments[7..^1]);
            bool matches = Path.IsPathFullyQualified(target.Profile) &&
                string.Equals(target.Directory, (string)s.WorkingDirectory, StringComparison.OrdinalIgnoreCase);
            return (owned, target, matches);
        });
}
