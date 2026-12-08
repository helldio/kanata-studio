using System.Text;
using KanataStudio.Core;
using Xunit;
using Xunit.Abstractions;

namespace KanataStudio.Synthetic;

public sealed class ProfilePreservationTests(ITestOutputHelper output)
{
    [Fact]
    public async Task InsertingFunctionRowPreservesPositionalBindingsAndNativeText()
    {
        var layout = PhysicalLayoutCatalog.GetEmbedded(LayoutPreset.Ansi75);
        layout = layout with { Keys = layout.Keys.Reverse().ToArray() };
        var compact = PhysicalLayout.Arrange([new SourceKey("grv", 0, 1)], LayoutPreset.Ansi60);
        string keys = string.Join("\r\n", compact.Select(row => "  " + string.Join(' ', row.Keys.Select(key => key.KeyName))));
        string baseBindings = keys.Replace("  grv 1", "  (tap-hold 150 200 grv lctl)  1");
        string navBindings = keys.Replace("  grv 1", "  @copy  #| Keep this spacing |#  _");
        string header = "\uFEFF;; Compact profile\r\n(defcfg process-unmapped-keys no)\r\n(include actions.kbd)\r\n";
        string source = $"{header}(defsrc\r\n{keys}\r\n)\r\n(deflayer base\r\n{baseBindings}\r\n)" +
            $"\r\n(deflayer nav\r\n{navBindings}\r\n)\r\n;; Keep this footer";
        var original = Keymap.Parse(source);
        Assert.Equal(61, original.Keys.Count);

        var f6 = original.AddSourceKey("f6", layout);
        Assert.Equal(new[] { "f6", "grv" }, f6.Keys.Take(2).Select(key => key.Name));
        Assert.All(Enumerable.Range(0, original.LayerNames.Count), layer => Assert.Equal("f6", f6.Binding(layer, 0)));
        var edited = f6.Assign(0, 0, "volu").AddSourceKey("esc", layout).AddSourceKey("f1", layout);
        Assert.Equal(new[] { "esc", "f1", "f6" }.Concat(original.Keys.Select(key => key.Name)),
            edited.Keys.Select(key => key.Name));
        Assert.Equal(source.Replace($"\r\n{keys}", $"\r\n  esc f1 f6\r\n{keys}")
            .Replace($"\r\n{baseBindings}", $"\r\n  esc f1 volu\r\n{baseBindings}")
            .Replace($"\r\n{navBindings}", $"\r\n  esc f1 f6\r\n{navBindings}"), edited.Text);
        foreach (int layer in Enumerable.Range(0, original.LayerNames.Count))
            Assert.Equal(Enumerable.Range(0, original.Keys.Count).Select(key => original.Binding(layer, key)),
                Enumerable.Range(3, original.Keys.Count).Select(key => edited.Binding(layer, key)));

        var directory = Directory.CreateTempSubdirectory("Kanata function row ");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "actions.kbd"), "(defalias copy C-c)");
            AssertValid(await ProfileFiles.ExportAsync(edited, Path.Combine(directory.FullName, "compact profile.kbd"),
                SyntheticProfileTests.FindEngine(), overwrite: false));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("workstation.kbd", "base", "a", "  a  @dance", "  C-a  @dance", false)]
    [InlineData("workstation.kbd", "base", "a", "  a  @dance", "  C-a  @dance", true)]
    [InlineData("editor.kbd", "typing", "q", "  q  @edit-quote", "  C-q  @edit-quote", false)]
    [InlineData("editor.kbd", "typing", "q", "  q  @edit-quote", "  C-q  @edit-quote", true)]
    public async Task ExistingProfileSurvivesSingleBindingEdit(string fixture, string layerName, string keyName,
        string originalFragment, string editedFragment, bool bomAndCrLf)
    {
        var directory = Directory.CreateTempSubdirectory("Kanata preservation é ");
        try
        {
            string fixtureDirectory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
            string includeName = "shared actions.kbd";
            string include = Path.Combine(directory.FullName, includeName);
            File.Copy(Path.Combine(fixtureDirectory, includeName), include);
            byte[] sharedSource = await File.ReadAllBytesAsync(include);
            string path = Path.Combine(directory.FullName, "working profile.kbd");
            string source = (await File.ReadAllTextAsync(Path.Combine(fixtureDirectory, fixture))).ReplaceLineEndings("\n");
            source = bomAndCrLf ? "\uFEFF" + source.ReplaceLineEndings("\r\n") : source.TrimEnd('\n');
            byte[] originalBytes = Encoding.UTF8.GetBytes(source);
            await File.WriteAllBytesAsync(path, originalBytes);
            string engine = SyntheticProfileTests.FindEngine();
            AssertValid(await ProfileFiles.CheckAsync(engine, path));

            var document = ProfileFiles.Open(path);
            Assert.Equal(source, document.Text);
            Assert.Equal(source, string.Concat(document.NativeBlocks.Select(block => block.Source.ToString())));
            Assert.All(document.Aliases, alias => Assert.DoesNotContain("(t!", alias.Name));
            if (fixture == "editor.kbd")
            {
                Assert.False(document.CanEditConfigOptions);
                Assert.Empty(document.ConfigOptions());
                Assert.Throws<FormatException>(() => document.SetConfigOption("log-layer-changes", "yes"));
            }
            int layer = document.LayerNames.ToList().IndexOf(layerName);
            int key = document.Keys.Select(sourceKey => sourceKey.Name).ToList().IndexOf(keyName);
            Assert.Equal(keyName, document.Binding(layer, key));
            Assert.Equal(2, source.Split(originalFragment, StringSplitOptions.None).Length);
            string expected = source.Replace(originalFragment, editedFragment, StringComparison.Ordinal);

            var edited = document.Assign(layer, key, "C-" + keyName);
            AssertValid(await ProfileFiles.SaveAsync(edited, path, engine, document.Text));
            Assert.Equal(Encoding.UTF8.GetBytes(expected), await File.ReadAllBytesAsync(path));
            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path + ".bak"));
            Assert.Equal(sharedSource, await File.ReadAllBytesAsync(include));
            AssertValid(await ProfileFiles.CheckAsync(engine, path));

            var reopened = ProfileFiles.Open(path);
            Assert.Equal(expected, reopened.Text);
            Assert.Equal(document.Keys, reopened.Keys);
            Assert.Equal(document.LayerNames, reopened.LayerNames);
            foreach (int otherLayer in Enumerable.Range(0, document.LayerNames.Count))
                foreach (int otherKey in Enumerable.Range(0, document.Keys.Count))
                    if (otherLayer != layer || otherKey != key)
                        Assert.Equal(document.Binding(otherLayer, otherKey), reopened.Binding(otherLayer, otherKey));
            Assert.Equal("C-" + keyName, reopened.Binding(layer, key));

            // Save after a reopen in the same process. The first backup must still contain the original bytes.
            AssertValid(await ProfileFiles.SaveAsync(reopened.Assign(layer, key, "S-" + keyName), path, engine, reopened.Text));
            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path + ".bak"));
            Assert.Equal(3, directory.GetFiles().Length);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void EngineExtensionsStayRawWhenBindingAndKnownSettingChange()
    {
        const string original = """
            ;; This profile targets a later engine build.
            (defcfg process-unmapped-keys no
              future-flag  #| formatting belongs to the author |#  ("alpha" (beta gamma)))
            #| A disabled example with unbalanced parentheses: (( |#
            (vendor-directive (platform-custom r#"text with ) and ;; inside"#))
            (defsrc a b)
            (deflayer base a  b)
            ;; footer
            """;
        var document = Keymap.Parse(original);
        var native = document.NativeBlocks.ToArray();
        Assert.Equal(new[] { "defcfg", "vendor-directive", "defsrc", "deflayer" },
            native.Where(block => block.Directive != null).Select(block => block.Directive));
        Assert.Contains(native, block => block.Directive == null && block.Source.Span.Contains("#| A disabled example", StringComparison.Ordinal));
        Assert.Equal("""("alpha" (beta gamma))""", document.ConfigOptions()["future-flag"]);

        var changed = document.Assign(0, 1, "esc").SetConfigOption("process-unmapped-keys", "yes");
        string expected = original.Replace("keys no", "keys yes").Replace("base a  b", "base a  esc");
        Assert.Equal(expected, changed.Text);
        Assert.Equal(expected, string.Concat(changed.NativeBlocks.Select(block => block.Source.ToString())));
    }

    [Fact]
    public void LayerRenameKeepsUnknownBlocksWithReferenceLikeData()
    {
        const string passthrough = "(vendor-directive (layer nav) #| data that looks like a layer reference |#)";
        string source = "(defsrc a)\n(deflayer base (layer-toggle nav))\n(deflayer nav _)\n" + passthrough;
        var renamed = Keymap.Parse(source).RenameLayer(1, "navigation");
        Assert.Equal("(layer-toggle navigation)", renamed.Binding(0, 0));
        Assert.Equal(passthrough, Assert.Single(renamed.NativeBlocks, block => block.Directive == "vendor-directive").Source.ToString());
    }

    [Fact]
    public async Task ReplacingACommentedBindingKeepsItsNotesAndQuotedTextOutsideTheEdit()
    {
        const string oldAction = "(tap-hold 160 #| keep the note |# 200\r\n  ;; Control for held keys\r\n  esc lctl)";
        const string source = "(defsrc a b)\r\n(deflayer base " + oldAction + " (unicode r#\"\"\"#))\r\n;; end";
        string expected = source.Replace(oldAction, "#| keep the note |# ;; Control for held keys\r\nC-a");
        var changed = Keymap.Parse(source).Assign(0, 0, "C-a");
        Assert.Equal(expected, changed.Text);
        Assert.Equal("C-a", changed.Binding(0, 0));
        Assert.Equal("(unicode r#\"\"\"#)", changed.Binding(0, 1));
        var directory = Directory.CreateTempSubdirectory("Kanata binding notes ");
        try
        {
            string path = Path.Combine(directory.FullName, "commented keys.kbd");
            AssertValid(await ProfileFiles.ExportAsync(changed, path, SyntheticProfileTests.FindEngine(), overwrite: false));
            Assert.Equal(expected, ProfileFiles.Open(path).Text);
            Assert.False(File.Exists(path + ".bak"));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task FailedBackupLeavesExistingProfileUntouchedAndCanBeRetried()
    {
        var directory = Directory.CreateTempSubdirectory("Kanata blocked backup ");
        try
        {
            string path = Path.Combine(directory.FullName, "existing profile.kbd");
            string backup = path + ".bak";
            var original = Keymap.Parse(";; original\n(defcfg process-unmapped-keys no)\n(defsrc a)\n(deflayer base a)\n");
            var edited = original.Assign(0, 0, "C-a");
            string engine = SyntheticProfileTests.FindEngine();
            File.WriteAllText(path, original.Text);
            Directory.CreateDirectory(backup);
            var error = await Assert.ThrowsAsync<IOException>(() => ProfileFiles.SaveAsync(edited, path, engine, original.Text));
            Assert.Contains("Could not create the profile backup", error.Message);
            Assert.Equal(original.Text, ProfileFiles.Open(path).Text);
            Assert.Single(directory.GetFiles());

            Directory.Delete(backup);
            File.WriteAllText(backup, "Previous session backup.");
            AssertValid(await ProfileFiles.ExportAsync(edited, path, engine, overwrite: true));
            Assert.Equal(original.Text, await File.ReadAllTextAsync(backup));
            Assert.Equal(edited.Text, ProfileFiles.Open(path).Text);

            var second = edited.Assign(0, 0, "S-a");
            AssertValid(await ProfileFiles.SaveAsync(second, path, engine, edited.Text));
            Assert.Equal(original.Text, await File.ReadAllTextAsync(backup));
            Assert.Equal(2, directory.GetFiles().Length);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task ConflictingFirstSaveLeavesTargetAndPreviousBackupUntouched()
    {
        var directory = Directory.CreateTempSubdirectory("Kanata backup conflict ");
        try
        {
            string path = Path.Combine(directory.FullName, "external edits.kbd");
            var opened = Keymap.Parse("(defcfg process-unmapped-keys no)\n(defsrc a)\n(deflayer base a)\n");
            string external = opened.Text + ";; saved by another editor\n";
            File.WriteAllText(path, external);
            File.WriteAllText(path + ".bak", opened.Text);
            var error = await Assert.ThrowsAsync<IOException>(() => ProfileFiles.SaveAsync(opened.Assign(0, 0, "C-a"),
                path, SyntheticProfileTests.FindEngine(), opened.Text));
            Assert.Contains("changed on disk", error.Message);
            Assert.Equal(external, ProfileFiles.Open(path).Text);
            Assert.Equal(opened.Text, await File.ReadAllTextAsync(path + ".bak"));
            Assert.Equal(2, directory.GetFiles().Length);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task ConcurrentSavesWithTheSameBaselineKeepTheOriginalBackup()
    {
        var directory = Directory.CreateTempSubdirectory("Kanata concurrent backup ");
        try
        {
            string path = Path.Combine(directory.FullName, "working profile.kbd");
            var opened = Keymap.Parse("(defcfg process-unmapped-keys no)\n(defsrc a)\n(deflayer base a)\n");
            File.WriteAllText(path, opened.Text);
            string engine = SyntheticProfileTests.FindEngine();
            var drafts = new[] { opened.Assign(0, 0, "C-a"), opened.Assign(0, 0, "S-a") };
            var results = await Task.WhenAll(drafts.Select(async draft =>
            {
                try
                {
                    AssertValid(await ProfileFiles.SaveAsync(draft, path, engine, opened.Text));
                    return draft;
                }
                catch (IOException ex)
                {
                    Assert.Contains("changed on disk", ex.Message);
                    return null;
                }
            }));
            var saved = Assert.Single(results.OfType<Keymap>());
            Assert.Equal(saved.Text, ProfileFiles.Open(path).Text);
            Assert.Equal(opened.Text, await File.ReadAllTextAsync(path + ".bak"));
            Assert.Equal(2, directory.GetFiles().Length);
        }
        finally { directory.Delete(recursive: true); }
    }

    private void AssertValid(ParserResult result)
    {
        output.WriteLine($"Kanata exit {result.ExitCode}\n{result.Diagnostics}");
        Assert.True(result.ExitCode == 0, result.Diagnostics);
        Assert.Contains("config file is valid", result.Diagnostics, StringComparison.OrdinalIgnoreCase);
    }
}
