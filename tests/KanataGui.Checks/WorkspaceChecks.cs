using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KanataGui.Core;

namespace KanataGui.Checks;

internal static partial class Program
{
    private static async Task CheckWorkspaceFiles(string engine)
    {
        await CheckAltGrFiles(engine);
        const string text = "\uFEFF;; keep (layer-toggle nav)\r\n(defcfg concurrent-tap-hold yes)\r\n" +
            "(defsrc a ro nubs f1)\r\n(deflayer base @go ro nubs f1)\r\n" +
            "(deflayer nav _ #| nav |# _ _ _)\r\n(deflayer alt _ _ _ _)\r\n" +
            "(defalias go (tap-hold 150 200 a (layer-while-held nav)) jump (layer-switch nav) t (layer-toggle nav))\r\n" +
            "(defalias rules (switch ((layer nav)) a break () b break))\r\n" +
            "(defchordsv2 (a ro) esc 40 first-release (nav alt))\r\n";
        var doc = Keymap.Parse(text);
        var variable = Keymap.Parse("(defvar name nav ref $name)(defsrc a)(deflayer base (layer-toggle $ref))(deflayer nav _)");
        Require(variable.RenameLayer(1, "fn").Text == "(defvar name nav ref $name)(defsrc a)(deflayer base (layer-toggle fn))(deflayer fn _)",
            "Renaming a layer changed the shared variable or missed its resolved target.");
        var renamed = doc.RenameLayer(1, "symbols");
        string expected = text.Replace(" nav)", " symbols)").Replace("deflayer nav", "deflayer symbols")
            .Replace("(nav alt)", "(symbols alt)").Replace(";; keep (layer-toggle symbols)", ";; keep (layer-toggle nav)");
        Require(renamed.Text == expected, "Rename touched unrelated text or missed nested references.");
        var clone = renamed.DuplicateLayer(1, "copy");
        Require(clone.Text.StartsWith(renamed.Text) && clone.Text.Contains("(deflayer copy _ #| nav |# _ _ _)"), "Layer clone lost its source layout.");
        Require(clone.ExternalLayerReferences(1) == 5, "Delete warning missed an external reference.");
        ExpectFormat(() => clone.DeleteLayer(1), "deleting a referenced layer without a replacement");
        ExpectFormat(() => Keymap.Create().DeleteLayer(0), "deleting the final layer");
        ExpectFormat(() => clone.RenameLayer(1, "alt"), "renaming over another layer");
        var removed = clone.DeleteLayer(1, "alt");
        Require(removed.Chords.Single().DisabledLayers.SequenceEqual(["alt"]) && removed.LayerNames.SequenceEqual(["base", "alt", "copy"]),
            "Deleting a layer left invalid references.");
        foreach (var preset in Enum.GetValues<LayoutPreset>())
        {
            var rows = PhysicalLayout.Arrange(doc.Keys, preset);
            var indices = rows.SelectMany(r => r.Keys).Select(k => k.Index).Order().ToArray();
            Require(indices.SequenceEqual(Enumerable.Range(0, doc.Keys.Count)), $"Layout {preset} lost or duplicated source keys.");
        }
        var custom = PhysicalLayout.Arrange(doc.Keys, LayoutPreset.Ansi60).Where(r => r.IsCustom).SelectMany(r => r.Keys);
        Require(custom.Select(k => k.Index).SequenceEqual([1,2,3]), "Custom keys lost their source ordering.");
        Require(removed.BindingBadge("@go") == "TH" && removed.BindingBadge("@rules") == "OVR", "Alias badges missed the underlying actions.");
        string folder = Directory.CreateTempSubdirectory("Studio layers ç ").FullName;
        try
        {
            string path = Path.Combine(folder, "saved layout.kbd");
            File.WriteAllText(path, doc.Text);
            ExpectParser(await ProfileFiles.SaveAsync(removed, path, engine, doc.Text), 0, "rename, redirect, duplicate and save a non-ANSI layout");
            Require(ProfileFiles.Open(path).Text == removed.Text, "Direct save or reopen changed the source.");
            File.AppendAllText(path, ";; external edit\r\n");
            try { await ProfileFiles.SaveAsync(doc, path, engine, removed.Text); throw new Exception("Overwrote an external edit."); }
            catch (IOException ex) when (ex.Message.Contains("changed on disk")) { }
            Require(File.ReadAllText(path).EndsWith(";; external edit\r\n"), "External change was discarded.");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void PumpUntil(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition())
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(12)) throw new TimeoutException("Window state did not update.");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(10);
        }
    }

    private static void CheckWorkspaceWindow(MainWindow window, LoginStartup startup, string folder)
    {
        CheckAltGrWindow(window, folder);
        CheckLayerBar(window);
        var doc = Keymap.Parse("(defsrc a b)(deflayer base a b)");
        string path = Path.Combine(folder, "window profile.kbd");
        File.WriteAllText(path, doc.Text);
        window.ShowDocument(doc, path);
        var preset = (ComboBox)window.FindName("Preset");
        foreach (int index in Enumerable.Range(0, 4))
        {
            preset.SelectedIndex = index;
            var caps = Children<Button>((StackPanel)window.FindName("Keyboard")).ToArray();
            Require(caps.Length == 2 && caps.Select(b => (int)b.Tag).Order().SequenceEqual([0,1]), "Preset lost a physical key.");
        }
        Require(!window.Title.Contains('*') && !ApplicationCommands.Save.CanExecute(null, window), "A view change dirtied the profile.");
        var cap = Children<Button>((StackPanel)window.FindName("Keyboard")).First(b => (int)b.Tag == 1);
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            var dialog = Application.Current.Windows.OfType<BindingDialog>().Single();
            ((TextBox)dialog.FindName("ActionBox")).Text = "tab";
            Children<Button>(dialog).Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        cap.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(ApplicationCommands.Save.CanExecute(null, window) && ((Border)window.FindName("DirtyBadge")).IsVisible,
            "Editing a key did not enable Save.");
        ApplicationCommands.Save.Execute(null, window);
        PumpUntil(() => !window.Title.Contains('*'));
        doc = ProfileFiles.Open(path);
        Require(doc.Binding(0, 1) == "tab" && doc.Keys[1].Name == "b", "The Save command wrote the wrong source position.");
        var fixture = doc.AddAlias("dance", "(tap-dance 180 (a b))").Assign(0, 0, "(macro a b)")
            .Assign(0, 1, "(fork a b (lsft))");
        foreach (var group in new[] { DefinitionGroup.TapDance, DefinitionGroup.Macros, DefinitionGroup.Overrides })
        {
            var library = new ProfileEditors(fixture, group) { Owner = window };
            library.Show();
            library.UpdateLayout();
            Require(Children<ListBox>(library).Single().Items.Count == 1, $"{group} did not locate its definition.");
            library.Close();
        }

        string binary = Path.Combine(AppContext.BaseDirectory, "KanataGui.Checks.exe");
        var runtime = new MainWindow(startup, binary) { ShowActivated = false, ShowInTaskbar = false };
        runtime.ShowDocument(doc, path);
        runtime.Show();
        File.WriteAllText(Path.Combine(folder, "expected.txt"), doc.Text);
        var run = (Button)runtime.FindName("RunButton");
        var stop = (Button)runtime.FindName("StopButton");
        var badge = (TextBlock)runtime.FindName("RunStatus");
        var log = (TextBox)runtime.FindName("LogText");
        run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PumpUntil(() => badge.Text == "Running" && log.Text.Contains("probe is running"));
        Require(stop.IsEnabled && !run.IsEnabled && ((TextBlock)runtime.FindName("EngineName")).Text == Path.GetFileName(binary),
            "Owned process metadata or runtime controls are stale.");
        runtime.ShowDocument(Keymap.Create(), null);
        Require(((TextBlock)runtime.FindName("LoadedPath")).Text.Contains(path) && ((Button)runtime.FindName("RestartButton")).IsEnabled,
            "Switching documents lost the running profile or pending restart.");
        ((Button)runtime.FindName("RestartButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PumpUntil(() => log.Text.Contains("Restart failed"));
        Require(badge.Text == "Running" && stop.IsEnabled, "A failed restart hid the previous running session.");
        stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PumpUntil(() => badge.Text == "Stopped");
        run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PumpUntil(() => badge.Text == "Error");
        Require(((Expander)runtime.FindName("LogDrawer")).IsExpanded && log.Text.Contains("validation exited with code"),
            "Failed validation did not surface in the log drawer.");
        runtime.Close();
        Console.WriteLine("Layer dialogs, field-preserving Save, visual layouts, live output, rejected restart and process error feedback passed.");
    }

    private static void CheckLayerBar(MainWindow window)
    {
        window.ShowDocument(Keymap.Parse("(defsrc a)(deflayer base (layer-toggle nav))(deflayer nav tab)"), null);
        var layers = (ComboBox)window.FindName("Layers");
        void Use(string operation, Action<AddLayerDialog> configure)
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                var dialog = Application.Current.Windows.OfType<AddLayerDialog>().Single();
                configure(dialog);
                ((Button)dialog.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Children<Button>(window).Single(b => b.Tag as string == operation).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Use("Add", d =>
        {
            ((TextBox)d.FindName("LayerName")).Text = "symbols";
            ((ComboBox)d.FindName("TemplateChoice")).SelectedIndex = 1;
        });
        Require(layers.SelectedItem as string == "symbols", "Template creation lost the selected layer.");
        Use("Duplicate", d => ((TextBox)d.FindName("LayerName")).Text = "copy");
        Use("Rename", d => ((TextBox)d.FindName("LayerName")).Text = "numbers");
        layers.SelectedItem = "nav";
        Use("Delete", d =>
        {
            Require(((TextBlock)d.FindName("Prompt")).Text.Contains("3 reference"), "Layer confirmation missed the copied references.");
            ((ComboBox)d.FindName("TemplateChoice")).SelectedItem = "numbers";
        });
        layers.SelectedItem = "base";
        var cap = Children<Button>((StackPanel)window.FindName("Keyboard")).Single();
        Require(!layers.Items.Contains("nav") && cap.ToolTip.ToString() == "a → (layer-toggle numbers)",
            "Deleting the layer did not redirect the visible binding.");
    }
}
