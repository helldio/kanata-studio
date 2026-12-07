using System.Text;
using KanataStudio.Core;
using Xunit;
using Xunit.Abstractions;

namespace KanataStudio.Synthetic;

public sealed class SyntheticProfileTests(ITestOutputHelper output)
{
    public static TheoryData<LayoutPreset, int> Cases
    {
        get
        {
            var cases = new TheoryData<LayoutPreset, int>();
            foreach (var preset in Enum.GetValues<LayoutPreset>())
                for (int variant = 0; variant < 20; variant++)
                    cases.Add(preset, 1000 + (int)preset * 20 + variant);
            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task GeneratedProfileSurvivesExportAndReopen(LayoutPreset preset, int seed)
    {
        var profile = new SyntheticProfile(preset, seed);
        var document = profile.Generate();
        AssertModel(profile, document, preset);
        var folder = Directory.CreateTempSubdirectory("Kanata synthetic é ");
        try
        {
            string path = Path.Combine(folder.FullName, $"profile {seed}.kbd");
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, SyntheticProfile.IncludedFile), SyntheticProfile.IncludedText);
            var oracle = await ProfileFiles.ExportAsync(document, path, FindEngine(), overwrite: false);
            AssertValid(oracle);
            Assert.Equal(Encoding.UTF8.GetBytes(document.Text), await File.ReadAllBytesAsync(path));
            var reopened = ProfileFiles.Open(path);
            Assert.Equal(document.Text, reopened.Text);
            AssertModel(profile, reopened, preset);

            // An independent span assertion catches changes outside a localized binding edit.
            string header = "(deflayer base" + document.Newline;
            int offset = document.Text.IndexOf(header, StringComparison.Ordinal) + header.Length;
            while (char.IsWhiteSpace(document.Text[offset])) offset++;
            const string edited = "(multi lctl b)";
            string expected = document.Text.Remove(offset, profile.Rows[0][0].Length).Insert(offset, edited);
            Assert.Equal(expected, reopened.Assign(0, 0, edited).Text);
            Assert.Equal(2, folder.GetFiles().Length);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task ParserRejectsInvalidEditAndMissingDestinationRelativeInclude()
    {
        var folder = Directory.CreateTempSubdirectory("Kanata oracle é ");
        try
        {
            string binary = FindEngine();
            string path = Path.Combine(folder.FullName, "negative profile.kbd");
            string include = Path.Combine(folder.FullName, SyntheticProfile.IncludedFile);
            var document = Keymap.Parse($"(include {SyntheticProfile.IncludedFile})\n" +
                "(defcfg process-unmapped-keys no)\n(defsrc a)\n(deflayer base @included)\n");
            await File.WriteAllTextAsync(include, SyntheticProfile.IncludedText);
            AssertValid(await ProfileFiles.ExportAsync(document, path, binary, overwrite: false));
            AssertRejected(await ProfileFiles.SaveAsync(document.Assign(0, 0, "unknown-synthetic-action"),
                path, binary, document.Text), "unknown-synthetic-action");
            File.Delete(include);
            AssertRejected(await ProfileFiles.CheckAsync(binary, path), "synthetic-actions.kbd");
            Assert.Equal(document.Text, await File.ReadAllTextAsync(path));
            Assert.Single(folder.GetFiles());
        }
        finally { folder.Delete(recursive: true); }
    }

    internal static string FindEngine() => Environment.GetEnvironmentVariable("KANATA_TEST_EXECUTABLE") is { Length: > 0 } path
        ? Path.GetFullPath(path)
        : ProfileFiles.FindEngine() ?? throw new FileNotFoundException(
            "Put a Kanata TTY executable on PATH or set KANATA_TEST_EXECUTABLE to its full path.");

    private void AssertValid(ParserResult result)
    {
        output.WriteLine($"Kanata exit {result.ExitCode}\n{result.Diagnostics}");
        Assert.True(result.ExitCode == 0, result.Diagnostics);
        Assert.Contains("config file is valid", result.Diagnostics, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"(?im)^.*\bERROR\b", result.Diagnostics);
    }

    private void AssertRejected(ParserResult result, string diagnostic)
    {
        output.WriteLine($"Kanata exit {result.ExitCode}\n{result.Diagnostics}");
        Assert.Equal(1, result.ExitCode);
        Assert.Contains(diagnostic, result.Diagnostics);
    }

    private static void AssertModel(SyntheticProfile expected, Keymap document, LayoutPreset preset)
    {
        Assert.Equal(expected.Rows.SelectMany((row, index) => row.Select(key => (key, index))),
            document.Keys.Select(key => (key.Name, key.Row)));
        Assert.Equal(expected.Layers, document.LayerNames);
        Assert.Equal(expected.Alias, Assert.Single(document.Aliases));
        for (int layer = 0; layer < expected.Layers.Length; layer++)
            Assert.Equal(expected.Actions[layer], Enumerable.Range(0, document.Keys.Count).Select(key => document.Binding(layer, key)));
        Assert.Equal(expected.Chords.Length, document.Chords.Count);
        for (int i = 0; i < expected.Chords.Length; i++)
            Assert.Equal(expected.Chords[i].Fields, document.Chords[i].Fields);
        Assert.Equal(expected.Settings.Append(new KeyValuePair<string, string>("concurrent-tap-hold", "yes")).OrderBy(pair => pair.Key),
            document.ConfigOptions().OrderBy(pair => pair.Key));
        Assert.Contains(SyntheticProfile.Overrides, document.Text);
        Assert.Contains(SyntheticProfile.Ending, document.Text);
        Assert.Contains(";; base bindings", document.Text);
        foreach (int row in Enumerable.Range(0, expected.Rows.Length))
            Assert.Contains($";; source row {row}", document.Text);
        var placements = PhysicalLayout.Arrange(document.Keys, preset).SelectMany(row => row.Keys)
            .Where(key => key.Component == PhysicalComponent.Key).ToArray();
        Assert.Equal(preset switch
        {
            LayoutPreset.Ansi65 => 68,
            LayoutPreset.Ansi75 => 85,
            LayoutPreset.Tenkeyless => 87,
            LayoutPreset.FullSize => 104,
            LayoutPreset.Iso => 89,
            LayoutPreset.Abnt2_75 => 86,
            LayoutPreset.Abnt2FullSize => 107,
            LayoutPreset.ThinkPadAbnt => 83,
            LayoutPreset.Split => 62,
            _ => 61
        }, placements.Length);
        Assert.Equal(Enumerable.Range(0, document.Keys.Count), placements.Select(key => key.Index).Distinct().Order());
    }
}
