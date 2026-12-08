using System.Text;
using KanataStudio.Core;

namespace KanataStudio;

public sealed record ParserResult(int ExitCode, string Diagnostics);

public static class ProfileFiles
{
    public const string DefaultName = "kanata.kbd";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly object SaveLock = new();
    private static readonly HashSet<string> BackedUpPaths = new(OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public static Keymap Open(string path) => Keymap.Parse(Utf8.GetString(File.ReadAllBytes(path)));

    public static string? FindEngine() => KanataRuntimeService.Current.FindExecutable();

    public static Task<ParserResult> CheckAsync(string executable, string profile) =>
        KanataRuntimeService.Current.CheckAsync(executable, profile);

    public static Task<ParserResult> SaveAsync(Keymap document, string path, string executable, string savedText, IKanataRuntimeService? runtime = null) =>
        WriteCheckedAsync(document, path, executable, overwrite: true, savedText, runtime);

    public static Task<ParserResult> ExportAsync(Keymap document, string destination, string executable, bool overwrite, IKanataRuntimeService? runtime = null) =>
        WriteCheckedAsync(document, destination, executable, overwrite, null, runtime);

    private static async Task<ParserResult> WriteCheckedAsync(Keymap document, string destination,
        string executable, bool overwrite, string? savedText, IKanataRuntimeService? runtime)
    {
        destination = Path.GetFullPath(destination);
        string candidate = Path.Combine(Path.GetDirectoryName(destination)!, $".kanata-{Guid.NewGuid():N}.kbd");
        var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file) file.Write(Utf8.GetBytes(document.Text));
            var result = await (runtime ?? KanataRuntimeService.Current).CheckAsync(executable, candidate);
            if (result.ExitCode == 0)
                CommitChecked(candidate, destination, overwrite, savedText);
            return result;
        }
        finally
        {
            File.Delete(candidate);
        }
    }

    private static void CommitChecked(string candidate, string destination, bool overwrite, string? savedText)
    {
        // Validation runs independently. Serialize the disk check, first backup, and replacement in this process.
        lock (SaveLock)
        {
            bool needsBackup = overwrite && !BackedUpPaths.Contains(destination);
            byte[]? original = needsBackup || savedText != null ? ReadExisting(destination) : null;
            if (savedText != null && (original == null || Utf8.GetString(original) != savedText))
                throw ChangedOnDisk();

            if (needsBackup && original != null)
            {
                WriteBackup(destination, original);
                if (ReadExisting(destination) is not { } current || !current.AsSpan().SequenceEqual(original))
                    throw ChangedOnDisk();
            }

            // If there was no original to back up, fail if a file appeared in the meantime.
            File.Move(candidate, destination, overwrite && (!needsBackup || original != null));
            if (needsBackup && original != null) BackedUpPaths.Add(destination);
        }
    }

    private static byte[]? ReadExisting(string path)
    {
        try { return File.ReadAllBytes(path); }
        catch (FileNotFoundException) { return null; }
    }

    private static IOException ChangedOnDisk() =>
        new("The profile changed on disk. Export your edits to another file or reopen the current version.");

    private static void WriteBackup(string destination, byte[] original)
    {
        string backup = destination + ".bak";
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".kanata-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(original);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, backup, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Could not create the profile backup at {backup}. {ex.Message}", ex);
        }
        finally { File.Delete(temporary); }
    }
}
