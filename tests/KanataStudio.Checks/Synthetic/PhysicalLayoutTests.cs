using System.Text;
using KanataStudio.Core;
using Xunit;

namespace KanataStudio.Synthetic;

public sealed class PhysicalLayoutTests
{
    [Theory]
    [InlineData(LayoutPreset.Ansi60, 61)]
    [InlineData(LayoutPreset.Ansi65, 68)]
    [InlineData(LayoutPreset.Ansi75, 85)]
    [InlineData(LayoutPreset.Tenkeyless, 87)]
    [InlineData(LayoutPreset.FullSize, 104)]
    [InlineData(LayoutPreset.Iso, 89)]
    [InlineData(LayoutPreset.Abnt2_75, 86)]
    [InlineData(LayoutPreset.Abnt2FullSize, 107)]
    [InlineData(LayoutPreset.ThinkPadAbnt, 83)]
    [InlineData(LayoutPreset.Split, 62)]
    public void PresetsRoundTripFromDiskAndEmbeddedResources(LayoutPreset preset, int count)
    {
        var embedded = PhysicalLayoutCatalog.GetEmbedded(preset);
        string file = $"{embedded.Id}.json";
        using var source = File.OpenRead(Path.Combine(RepositoryRoot(), "layouts", file));
        using var output = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "layouts", file));
        var disk = PhysicalLayoutSerializer.Read(source);
        byte[] expected = Serialize(disk);
        Assert.Equal(expected, Serialize(PhysicalLayoutSerializer.Read(output)));
        Assert.Equal(expected, Serialize(embedded));
        Assert.Equal(expected, Serialize(PhysicalLayoutSerializer.Read(expected)));
        Assert.Equal(count, disk.Keys.Count(key => key.Component == PhysicalComponent.Key));

        // Compare the displayed coordinates and the order of the keys to the serialized positions.
        double rowTop = 0;
        var arranged = disk.Arrange([]);
        var positions = new List<(string?, double, double, double, double, string?, string?, double)>();
        foreach (var row in arranged)
        {
            positions.AddRange(row.Keys.Select(key => (key.Component == PhysicalComponent.Key ? key.KeyName : null,
                key.Left, rowTop + key.Top, key.Width, key.Height, key.Legend, key.SecondaryLegend, key.LowerInset)));
            rowTop += row.Height;
        }
        Assert.Equal(disk.Keys.OrderBy(key => Math.Floor(key.Y)).Select(key => (key.KeyCode, key.X, key.Y, key.W,
            key.H, key.Label, key.SecondaryLabel, key.IsoEnter is { } iso ? iso.TopWidth - iso.BottomWidth : 0)), positions);

        if (disk.Id.StartsWith("abnt2-", StringComparison.Ordinal) || preset == LayoutPreset.ThinkPadAbnt)
        {
            Assert.Equal(preset == LayoutPreset.ThinkPadAbnt ? "Ç" : "ç", disk.Keys.Single(key => key.KeyCode == ";").Label);
            Assert.Equal("/ ? °", disk.Keys.Single(key => key.KeyCode == "ro").Label);
            var enter = disk.Keys.Single(key => key.KeyCode == "ret");
            Assert.Equal((13.5, 2.0, 1.5, 2.0), (enter.X, enter.Y, enter.W, enter.H));
            Assert.Equal(1.25, enter.IsoEnter!.BottomWidth);
        }
    }

    [Fact]
    public void CatalogUsesFallbacksAndUserPrecedence()
    {
        var root = Directory.CreateTempSubdirectory("Studio layout catalog ");
        try
        {
            var app = root.CreateSubdirectory("app");
            var user = root.CreateSubdirectory("user");
            var catalog = new PhysicalLayoutCatalog(app.FullName, user.FullName);
            var embeddedOnly = catalog.Load();
            Assert.Empty(embeddedOnly.Diagnostics);
            Assert.Equal(Enum.GetValues<LayoutPreset>().Length, embeddedOnly.Layouts.Count);
            Assert.Equal("ANSI 65%", embeddedOnly.Layouts.Single(layout => layout.Id == "ansi-65").Name);

            File.WriteAllText(Path.Combine(app.FullName, "ansi-60.json"), "broken");
            File.WriteAllText(Path.Combine(app.FullName, "ansi-65.json"), LayoutJson("ansi-65", "On disk"));
            File.WriteAllText(Path.Combine(app.FullName, "custom.json"), LayoutJson("personal", "App copy"));
            File.WriteAllText(Path.Combine(app.FullName, "extra.json"), LayoutJson("extra", "App only"));
            File.WriteAllText(Path.Combine(user.FullName, "01-user.json"), LayoutJson("PERSONAL", "User copy"));
            File.WriteAllText(Path.Combine(user.FullName, "02-duplicate.JSON"), LayoutJson("personal", "Duplicate"));
            File.WriteAllText(Path.Combine(user.FullName, "reserved.json"), LayoutJson("ansi-60", "Conflicting"));

            var discovered = catalog.Load();
            Assert.Equal("ANSI 60%", discovered.Layouts.Single(layout => layout.Id == "ansi-60").Name);
            Assert.Equal("On disk", discovered.Layouts.Single(layout => layout.Id == "ansi-65").Name);
            Assert.Equal("User copy", discovered.Layouts.Single(layout => layout.Id.Equals("personal", StringComparison.OrdinalIgnoreCase)).Name);
            Assert.Contains(discovered.Layouts, layout => layout.Id == "extra");
            Assert.Collection(discovered.Diagnostics,
                error => Assert.Contains("ansi-60.json", error),
                error => Assert.Contains("Duplicate layout id", error),
                error => Assert.Contains("reserved", error));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void ImportPreservesOriginalAndResolvesFilenameIdAndNameCollisions()
    {
        var root = Directory.CreateTempSubdirectory("Studio layout import ");
        try
        {
            string app = Path.Combine(root.FullName, "app");
            var user = root.CreateSubdirectory("user");
            string occupiedPath = Path.Combine(user.FullName, "layout-ergonomic.json");
            string occupied = LayoutJson("other", "Existing layout");
            File.WriteAllText(occupiedPath, occupied);

            string readme = File.ReadAllText(Path.Combine(RepositoryRoot(), "README.md")).ReplaceLineEndings("\n");
            const string marker = "\n```json\n";
            int markerAt = readme.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(markerAt >= 0);
            int start = markerAt + marker.Length;
            int end = readme.IndexOf("\n```", start, StringComparison.Ordinal);
            string example = readme[start..end].Replace("corne-36", "ergonomic", StringComparison.Ordinal);
            byte[] bytes = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(example)];

            var catalog = new PhysicalLayoutCatalog(app, user.FullName);
            var first = catalog.Import(new MemoryStream(bytes));
            Assert.Equal("ergonomic", first.Id);
            Assert.Equal("Corne-style 36-key split", first.Name);
            Assert.Equal(36, first.Keys.Count);
            Assert.Contains(first.Keys, key => key.X % 1 != 0 && key.Y % 1 != 0);
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(user.FullName, "layout-ergonomic-2.json")));

            var second = catalog.Import(new MemoryStream(bytes));
            Assert.Equal("ergonomic-2", second.Id);
            Assert.Equal("Corne-style 36-key split 2", second.Name);
            Assert.Equal(occupied, File.ReadAllText(occupiedPath));
            var loaded = new PhysicalLayoutCatalog(app, user.FullName).Load();
            Assert.Empty(loaded.Diagnostics);
            Assert.Equal(Serialize(first), Serialize(loaded.Layouts.Single(layout => layout.Id == first.Id)));
            Assert.Equal(Serialize(second), Serialize(loaded.Layouts.Single(layout => layout.Id == second.Id)));
            Assert.Equal(3, user.GetFiles().Length);
        }
        finally { root.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("{", "Invalid layout JSON")]
    [InlineData("null", "JSON object")]
    [InlineData("""{"id":"","name":"Board","keys":[]}""", "id must be nonempty")]
    [InlineData("""{"id":"board","name":" ","keys":[]}""", "name must be nonempty")]
    [InlineData("""{"id":"board","name":"Board","keys":[]}""", "at least one key")]
    [InlineData("""{"id":"board","name":"Board","keys":[null]}""", "keys[0] must be a key object")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":"a","x":0,"y":0,"w":0,"h":1}]}""", "keys[0].w")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":"a","x":0,"y":0,"w":1,"h":-1}]}""", "keys[0].h")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":"a","y":0,"w":1,"h":1}]}""", "required properties")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":"a","x":0,"y":0,"w":1,"h":1,"width":1}]}""", "width")]
    [InlineData("""{"id":"board","id":"override","name":"Board","keys":[]}""", "id")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":"(a b)","x":0,"y":0,"w":1,"h":1}]}""", "keys[0].keyCode")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":";;","x":0,"y":0,"w":1,"h":1}]}""", "keys[0].keyCode")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":"\"a\"","x":0,"y":0,"w":1,"h":1}]}""", "keys[0].keyCode")]
    [InlineData("""{"id":"board","name":"Board","keys":[{"keyCode":"ret","x":0,"y":0,"w":1.5,"h":2,"isoEnter":{"topWidth":1.5,"bottomWidth":2}}]}""", "keys[0].isoEnter")]
    public void InvalidLayoutsAreRejectedBeforeInstallation(string json, string message)
    {
        var root = Directory.CreateTempSubdirectory("Studio invalid layout ");
        try
        {
            string user = Path.Combine(root.FullName, "user");
            var catalog = new PhysicalLayoutCatalog(Path.Combine(root.FullName, "app"), user);
            var error = Assert.Throws<FormatException>(() => catalog.Import(new MemoryStream(Encoding.UTF8.GetBytes(json))));
            Assert.Contains(message, error.Message);
            Assert.False(Directory.Exists(user));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void SignedFractionalCoordinatesAndSparseRowsKeepOverflowBelowBoard()
    {
        const string json = """
            {"id":"sparse","name":"Sparse","keys":[
              {"keyCode":"my-local-key","x":-1.25,"y":-0.25,"w":1,"h":4},
              {"keyCode":"a","x":1.25,"y":2.5,"w":1,"h":2.5}
            ]}
            """;
        var layout = PhysicalLayoutSerializer.Read(Encoding.UTF8.GetBytes(json));
        var rows = layout.Arrange([new("my-local-key", 0, 1), new("b", 0, 1)]);
        Assert.Equal(3, rows.Count);
        var first = Assert.Single(rows[0].Keys);
        var second = Assert.Single(rows[1].Keys);
        Assert.Equal((0, 0d, 0d, 2), (first.Index, first.Left, first.Top, first.RowSpan));
        Assert.Equal((2.5, 0.75), (second.Left, second.Top));
        Assert.Equal(5.25, rows.Take(2).Sum(row => row.Height));
        Assert.True(rows[2].IsCustom);
        Assert.Equal(1, Assert.Single(rows[2].Keys).Index);
    }

    private static string LayoutJson(string id, string name) => $$"""
        {"id":"{{id}}","name":"{{name}}","keys":[{"keyCode":"a","x":0,"y":0,"w":1,"h":1}]}
        """;

    private static byte[] Serialize(PhysicalLayout layout)
    {
        using var stream = new MemoryStream();
        PhysicalLayoutSerializer.Write(stream, layout);
        return stream.ToArray();
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "KanataStudio.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("KanataStudio.slnx was not found above the test output.");
    }
}
