using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KanataGui;
using KanataGui.Core;

namespace KanataGui.Checks;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.FirstOrDefault() is "--check" or "--no-wait") return RunProbe(args);
            if (args.Length > 1) throw new ArgumentException("Pass at most one path to a Kanata TTY executable.");
            string engine = args.FirstOrDefault() ?? ProfileFiles.FindEngine()
                ?? throw new FileNotFoundException("Pass the full path to the Kanata TTY executable.");
            CheckEdits();
            CheckDefinitions();
            CheckAdvancedFiles(engine).GetAwaiter().GetResult();
            CheckLogin(engine).GetAwaiter().GetResult();
            CheckFiles(engine).GetAwaiter().GetResult();
            CheckRun(engine).GetAwaiter().GetResult();
            CheckWorkspaceFiles(engine).GetAwaiter().GetResult();
            CheckWindow(engine);
            Console.WriteLine("Document, export, parser, launch, and WPF editing checks passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private const string Example = "\uFEFF;; two bindings\r\n(defsrc a b)\r\n" +
        "(include actions.kbd)\r\n(defalias paren (unicode \"(\"))\r\n" +
        "(defalias quote (unicode r#\"\"\"#))\r\n(deflayer base a #| keep ) |# @copy)\r\n" +
        "(deflayer other (tap-hold 200 200 esc lctl) _)\r\n";

    private static void CheckEdits()
    {
        var doc = Keymap.Parse(Example);
        var first = doc.Assign(0, 0, "tab");
        var second = first.Assign(1, 0, "(multi lctl c)");
        string expected = Example.Replace("base a ", "base tab ").Replace("(tap-hold 200 200 esc lctl)", "(multi lctl c)");
        Require(second.Text == expected && doc.Text == Example, "Edits changed surrounding text.");
        Require(second.Binding(0, 0) == "tab" && second.Binding(1, 0) == "(multi lctl c)", "Layers shared a binding.");
        var extended = doc.AddLayer("nav");
        Require(extended.Text == Example + "\r\n(deflayer nav\r\n  _ _\r\n)\r\n", "Adding a layer changed existing text or line endings.");
        foreach (string invalidName in new[] { "base", "nav", "two names", "", "(bad)", "x) (defsrc" })
        {
            try { extended.AddLayer(invalidName); }
            catch (FormatException) { continue; }
            throw new InvalidOperationException($"Accepted invalid or duplicate layer name '{invalidName}'.");
        }
        var compact = Keymap.Parse("(defsrc a b c)(deflayer base a(multi b c)c)");
        Require(compact.Assign(0, 1, "esc").Text.EndsWith("(deflayer base a esc c)"), "Adjacent actions merged.");
        foreach (string invalid in new[] { "", "a b", "(multi a", "a ;; tail", ")", "a) (defalias x b" })
        {
            try { doc.Assign(0, 0, invalid); }
            catch (FormatException) { continue; }
            throw new InvalidOperationException($"Accepted malformed action '{invalid}'.");
        }
        Console.WriteLine("Localized edits preserved comments, quoted strings, BOM, CRLF, and other layers.");
    }

    private static async Task CheckFiles(string engine)
    {
        string folder = Directory.CreateTempSubdirectory("Kanata Studio ç ").FullName;
        try
        {
            string destination = Path.Combine(folder, "edited keymap.kbd");
            string include = Path.Combine(folder, "actions.kbd");
            var template = Keymap.Create();
            var result = await ProfileFiles.ExportAsync(template, destination, engine, false);
            ExpectParser(result, 0, "identity template");
            await File.WriteAllTextAsync(include, "(defalias copy C-c)");
            var document = Keymap.Parse(Example).AddLayer("nav").Assign(2, 0, "home")
                .Assign(0, 0, "(layer-while-held nav)");
            result = await ProfileFiles.ExportAsync(document, destination, engine, true);
            ExpectParser(result, 0, "relative include");
            var reopened = ProfileFiles.Open(destination);
            Require(reopened.Text == document.Text && reopened.Binding(2, 0) == "home", "Reopen changed the profile.");
            ExpectParser(await ProfileFiles.CheckAsync(engine, destination), 0, "final destination");
            byte[] expected = Encoding.UTF8.GetBytes(document.Text);
            var invalid = document.Assign(1, 1, "not-a-kanata-action");
            try
            {
                var unexpected = await KanataRun.StartAsync(invalid, destination, engine);
                unexpected.Stop();
                await unexpected.Completion;
                throw new InvalidOperationException("Run accepted an invalid profile.");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("not-a-kanata-action")) { }
            result = await ProfileFiles.ExportAsync(invalid, destination, engine, true);
            ExpectParser(result, 1, "invalid action");
            Require(result.Diagnostics.Contains("not-a-kanata-action"), "Kanata diagnostic lost the action name.");
            File.Delete(include);
            ExpectParser(await ProfileFiles.ExportAsync(document, destination, engine, true), 1, "missing include");
            bool rejected = false;
            try { await ProfileFiles.ExportAsync(template, destination, engine, false); }
            catch (IOException) { rejected = true; }
            Require(rejected, "Export replaced an existing file without overwrite permission.");
            Require(File.ReadAllBytes(destination).SequenceEqual(expected), "Failed export changed the destination.");
            Require(Directory.GetFiles(folder).SequenceEqual([destination]), "Export left a temporary profile.");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void ExpectParser(ParserResult result, int expected, string scenario)
    {
        Console.WriteLine($"{scenario} (exit {result.ExitCode})\n{result.Diagnostics}");
        Require(result.ExitCode == expected, $"Expected exit {expected} for {scenario}.");
    }

    // This executable stands in for the remapper during lifecycle checks.
    private static int RunProbe(string[] args)
    {
        string snapshot = args[^1];
        bool check = args[0] == "--check";
        string[] expected = check ? ["--check", "--no-wait", "--cfg", snapshot] : ["--no-wait", "--cfg", snapshot];
        Require(args.SequenceEqual(expected) && Path.GetDirectoryName(snapshot) == Environment.CurrentDirectory,
            "The launch arguments or working directory changed.");
        Require(File.ReadAllText(snapshot) == File.ReadAllText("expected.txt"), "The snapshot lost current edits.");
        if (check)
        {
            File.WriteAllText("checked.txt", snapshot);
            return 0;
        }
        Require(File.ReadAllText("checked.txt") == snapshot, "The launched file was not validated.");
        Console.WriteLine("probe is running");
        Console.Out.Flush();
        File.WriteAllText("started.txt", snapshot);
        if (!File.Exists("exit-now")) Thread.Sleep(TimeSpan.FromSeconds(15));
        Console.Error.WriteLine("probe exited");
        return 7;
    }

    private static async Task CheckRun(string engine)
    {
        string folder = Directory.CreateTempSubdirectory("Kanata run ç ").FullName;
        try
        {
            string source = Path.Combine(folder, ProfileFiles.DefaultName);
            var saved = Keymap.Create();
            File.WriteAllText(source, saved.Text);
            var draft = saved.AddLayer("nav").Assign(0, 0, "esc");
            File.WriteAllText(Path.Combine(folder, "expected.txt"), draft.Text);
            string executable = Path.Combine(AppContext.BaseDirectory, "KanataGui.Checks.exe");
            var run = await KanataRun.StartAsync(draft, source, executable);
            try
            {
                string started = Path.Combine(folder, "started.txt");
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!File.Exists(started) && !run.Completion.IsCompleted) await Task.Delay(25, timeout.Token);
                Require(!run.Completion.IsCompleted, "The test remapper exited before Stop.");
                try
                {
                    await KanataRun.StartAsync(draft.Assign(0, 1, "invalid-restart-action"), source, engine, replace: run);
                    throw new InvalidOperationException("Restart accepted an invalid action.");
                }
                catch (InvalidDataException ex) when (ex.Message.Contains("invalid-restart-action")) { }
                Require(!run.StopRequested && !run.Completion.IsCompleted, "A rejected restart stopped the current session.");
                var previous = run;
                string oldSnapshot = File.ReadAllText(started);
                draft = draft.Assign(0, 2, "tab");
                File.WriteAllText(Path.Combine(folder, "expected.txt"), draft.Text);
                File.Delete(started);
                run = await KanataRun.StartAsync(draft, source, executable, replace: previous);
                while (!File.Exists(started) && !run.Completion.IsCompleted) await Task.Delay(25, timeout.Token);
                Require(previous.StopRequested && !File.Exists(oldSnapshot) && !run.Completion.IsCompleted,
                    "Restart failed to replace the owned session.");
            }
            finally
            {
                run.Stop();
                await run.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            }
            Require(run.StopRequested && !File.Exists(File.ReadAllText(Path.Combine(folder, "checked.txt"))),
                "Stopping the remapper left its snapshot behind.");
            File.WriteAllText(Path.Combine(folder, "exit-now"), "");
            run = await KanataRun.StartAsync(draft, source, executable);
            var exit = await run.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            Require(exit.ExitCode == 7 && exit.Diagnostics.Contains("probe exited") && !run.StopRequested,
                "Natural exit lost status or diagnostics.");
            Require(File.ReadAllText(source) == saved.Text && Directory.GetFiles(folder, "*.kbd").SequenceEqual([source]),
                "Run changed the saved file or left a snapshot.");
            Console.WriteLine("Run used the validated unsaved layout, stopped its process, and reported natural exit.");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void CheckWindow(string engine)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var uri in new[] { "/PresentationFramework.Fluent;component/Themes/Fluent.Dark.xaml", "/KanataGui;component/StudioTheme.xaml" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(uri, UriKind.Relative) });
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        string folder = Directory.CreateTempSubdirectory("Studio window ").FullName;
        var startup = new LoginStartup(LoginPlatform.Windows, folder);
        var window = new MainWindow(startup, engine) { ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        Require(window.Title.StartsWith("kanata.kbd"), "New profile has the wrong default name.");
        var keyboard = (StackPanel)window.FindName("Keyboard");
        Button FirstKey() => (Button)((StackPanel)keyboard.Children[0]).Children[0];
        string original = Keymap.Create().Keys[0].Name;
        void Edit(string action)
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                var dialog = app.Windows.OfType<BindingDialog>().Single();
                ((Expander)dialog.FindName("NativeEditor")).IsExpanded = true;
                dialog.UpdateLayout();
                var input = (TextBox)dialog.FindName("ActionBox");
                input.Text = action;
                input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(input),
                    Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            });
            FirstKey().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Edit("esc");
        Require(window.Title.Contains('*') && FirstKey().ToolTip.ToString() == $"{original} → esc", "Binding was not applied in the editor.");
        Edit(original);
        Require(!window.Title.Contains('*'), "Restoring the binding did not clear the dirty state.");
        CheckPickers(window);
        CheckWorkspaceWindow(window, startup, folder);
        window.Close();
        app.Shutdown();
        Directory.Delete(folder, recursive: true);
    }
}
