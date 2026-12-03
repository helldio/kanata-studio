using System.Text;
using KanataGui.Core;

namespace KanataGui;

public sealed record ParserResult(int ExitCode, string Diagnostics);

public static class ProfileFiles
{
    public const string DefaultName = "kanata.kbd";
    private static readonly UTF8Encoding Utf8 = new(false, true);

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
