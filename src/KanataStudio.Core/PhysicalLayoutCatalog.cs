namespace KanataStudio.Core;

public sealed record PhysicalLayoutSnapshot(IReadOnlyList<PhysicalLayout> Layouts, IReadOnlyList<string> Diagnostics);

public sealed class PhysicalLayoutCatalog(string applicationDirectory, string userDirectory)
{
    private const string ResourcePrefix = "KanataStudio.Core.Layouts.";
    private static readonly (LayoutPreset Preset, string Id)[] Presets =
    [
        (LayoutPreset.Ansi60, "ansi-60"),
        (LayoutPreset.Ansi65, "ansi-65"),
        (LayoutPreset.Ansi75, "ansi-75"),
        (LayoutPreset.Tenkeyless, "ansi-tkl"),
        (LayoutPreset.FullSize, "ansi-full-size"),
        (LayoutPreset.Iso, "abnt2-iso"),
        (LayoutPreset.Abnt2_75, "abnt2-75"),
        (LayoutPreset.Abnt2FullSize, "abnt2-full-size"),
        (LayoutPreset.ThinkPadAbnt, "thinkpad-abnt"),
        (LayoutPreset.Split, "split-ortho")
    ];

    private static readonly StringComparer IdComparer = StringComparer.OrdinalIgnoreCase;
    private static readonly Lazy<IReadOnlyDictionary<LayoutPreset, PhysicalLayout>> Embedded =
        new(() => Presets.ToDictionary(preset => preset.Preset, preset => ReadEmbedded(preset.Id)));

    public static string GetId(LayoutPreset preset) => Presets.Single(item => item.Preset == preset).Id;
    public static bool IsBuiltIn(string id) => Presets.Any(preset => IdComparer.Equals(preset.Id, id));
    public static PhysicalLayout GetEmbedded(LayoutPreset preset) => Embedded.Value[preset];

    public PhysicalLayoutSnapshot Load()
    {
        var diagnostics = new List<string>();
        var installed = ReadFolder(applicationDirectory, application: true, diagnostics);
        var personal = ReadFolder(userDirectory, application: false, diagnostics);
        var layouts = new List<PhysicalLayout>();
        foreach (var (preset, id) in Presets)
        {
            if (installed.Remove(id, out var disk)) layouts.Add(disk);
            else layouts.Add(GetEmbedded(preset));
        }
        foreach (var (id, layout) in personal) installed[id] = layout;
        layouts.AddRange(installed.Values.OrderBy(layout => layout.Name, IdComparer).ThenBy(layout => layout.Id, IdComparer));
        return new(layouts.ToArray(), diagnostics.ToArray());
    }

    public PhysicalLayout Import(Stream source)
    {
        using var original = new MemoryStream();
        source.CopyTo(original);
        var layout = PhysicalLayoutSerializer.Read(original.GetBuffer().AsSpan(0, checked((int)original.Length)));
        Directory.CreateDirectory(userDirectory);

        // A competing import of the same ID delegates collision handling to the same destination path.
        var occupiedFiles = new HashSet<string>(IdComparer);
        while (true)
        {
            var existing = Load().Layouts;
            string id = Available(layout.Id, existing.Select(item => item.Id), "-");
            string name = Available(layout.Name, existing.Select(item => item.Name), " ");
            var imported = layout with { Id = id, Name = name };
            string stem = "layout-" + string.Concat(id.Take(64).Select(ch =>
                char.IsAsciiLetterOrDigit(ch) || ch == '-' ? char.ToLowerInvariant(ch) : '-'));
            string filename = Available(stem, occupiedFiles, "-") + ".json";
            string destination = Path.Combine(userDirectory, filename);
            string temporary = Path.Combine(userDirectory, $".{Guid.NewGuid():N}.tmp");
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                {
                    if (id == layout.Id && name == layout.Name) original.WriteTo(output);
                    else PhysicalLayoutSerializer.Write(output, imported);
                }
                File.Move(temporary, destination);
                return imported;
            }
            catch (IOException) when (File.Exists(destination) || Directory.Exists(destination))
            {
                occupiedFiles.Add(Path.GetFileNameWithoutExtension(filename));
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }

    private static string Available(string desired, IEnumerable<string> existing, string separator)
    {
        var used = existing.ToHashSet(IdComparer);
        string candidate = desired;
        for (int suffix = 2; used.Contains(candidate); suffix++) candidate = $"{desired}{separator}{suffix}";
        return candidate;
    }

    private static PhysicalLayout ReadEmbedded(string id)
    {
        using var source = typeof(PhysicalLayoutCatalog).Assembly.GetManifestResourceStream($"{ResourcePrefix}{id}.json")
            ?? throw new InvalidOperationException($"Missing embedded physical layout '{id}'.");
        var layout = PhysicalLayoutSerializer.Read(source);
        if (!IdComparer.Equals(id, layout.Id)) throw new InvalidOperationException($"Embedded layout '{id}' has id '{layout.Id}'.");
        return layout;
    }

    private static Dictionary<string, PhysicalLayout> ReadFolder(string directory, bool application, List<string> diagnostics)
    {
        var layouts = new Dictionary<string, PhysicalLayout>(IdComparer);
        string[] paths;
        try
        {
            paths = Directory.EnumerateFiles(directory)
                .Where(path => IdComparer.Equals(Path.GetExtension(path), ".json"))
                .OrderBy(path => path, IdComparer).ThenBy(path => path, StringComparer.Ordinal).ToArray();
        }
        catch (DirectoryNotFoundException) { return layouts; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add($"Could not read physical layouts in '{directory}'. {error.Message}");
            return layouts;
        }

        foreach (string path in paths)
        {
            try
            {
                string stem = Path.GetFileNameWithoutExtension(path);
                using var file = File.OpenRead(path);
                var layout = PhysicalLayoutSerializer.Read(file);
                if (application && IsBuiltIn(stem) && !IdComparer.Equals(stem, layout.Id))
                    throw new FormatException($"This built-in file must use id '{stem}'.");
                if (IsBuiltIn(layout.Id) && (!application || !IdComparer.Equals(stem, layout.Id)))
                    throw new FormatException($"Layout id '{layout.Id}' is reserved for a built-in preset.");
                if (!layouts.TryAdd(layout.Id, layout))
                    throw new FormatException($"Duplicate layout id '{layout.Id}'.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
            {
                diagnostics.Add($"Could not load physical layout '{path}'. {error.Message}");
            }
        }
        return layouts;
    }
}
