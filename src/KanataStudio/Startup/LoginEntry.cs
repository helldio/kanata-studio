using System.Xml.Linq;

namespace KanataStudio;

public enum LoginPlatform { Windows, Linux, MacOS }

public sealed record LoginTarget(string Binary, string Profile)
{
    public string Directory => Path.GetDirectoryName(Profile) ?? throw new FormatException("Expected an absolute profile path.");
}

public sealed record LoginStatus(string State, bool Owned, LoginTarget? Target, string Detail);

internal static class LoginEntry
{
    internal const string Owner = "Kanata Studio login profile";
    private const string Label = "com.jtroo.kanata";
    private static string EscapeValue(string s) => s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\t", "\\t").Replace("\r", "\\r");

    private static string ExecArgument(string s)
    {
        string quoted = s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "\\$")
            .Replace(((char)96).ToString(), "\\" + (char)96).Replace("%", "%%");
        return EscapeValue("\"" + quoted + "\"");
    }

    internal static string Render(LoginPlatform platform, LoginTarget target)
    {
        if (platform == LoginPlatform.Linux)
        {
            if (target.Binary.Contains('=')) throw new FormatException("XDG executable paths cannot contain an equals sign.");
            return "[Desktop Entry]\nType=Application\nName=Kanata\nTerminal=false\n" +
                $"Comment={Owner}\nExec={ExecArgument(target.Binary)} --cfg {ExecArgument(target.Profile)}\n" +
                $"Path={EscapeValue(target.Directory)}\nTryExec={EscapeValue(target.Binary)}\n" +
                $"X-Kanata-Profile={EscapeValue(target.Profile)}\n";
        }
        var plist = new XElement("plist", new XAttribute("version", "1.0"), new XComment(Owner),
            new XElement("dict", new XElement("key", "Label"), new XElement("string", Label),
                new XElement("key", "ProgramArguments"),
                new XElement("array", new XElement("string", target.Binary), new XElement("string", "--cfg"), new XElement("string", target.Profile)),
                new XElement("key", "WorkingDirectory"), new XElement("string", target.Directory),
                new XElement("key", "RunAtLoad"), new XElement("true")));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + plist + "\n";
    }

    internal static (bool Owned, LoginTarget? Target) Read(LoginPlatform platform, string content)
    {
        if (platform == LoginPlatform.Linux)
        {
            var lines = content.Split('\n');
            if (!lines.Contains("Comment=" + Owner)) return (false, null);
            string? Field(string name)
            {
                var value = lines.FirstOrDefault(s => s.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];
                if (value == null) return null;
                return System.Text.RegularExpressions.Regex.Replace(value, @"\\([\\nrt])", m => m.Groups[1].Value switch
                    { "n" => "\n", "r" => "\r", "t" => "\t", _ => "\\" });
            }
            return (true, Field("TryExec") is string binary && Field("X-Kanata-Profile") is string profile
                ? new LoginTarget(binary, profile) : null);
        }
        var plist = XElement.Parse(content);
        if (!plist.Nodes().OfType<XComment>().Any(c => c.Value == Owner)) return (false, null);
        var args = plist.Element("dict")?.Elements("array").FirstOrDefault()?.Elements("string").Select(x => x.Value).ToArray();
        return (true, args is [var exe, "--cfg", var cfg] ? new LoginTarget(exe, cfg) : null);
    }
}
