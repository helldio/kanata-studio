using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using KanataStudio.Core;

namespace KanataStudio;

internal sealed class NativeProfileDialog : StudioDialog
{
    public Keymap Document { get; private set; }

    public NativeProfileDialog(Keymap document, string? executable = null, string? profilePath = null,
        IKanataRuntimeService? runtime = null)
    {
        Document = document;
        runtime ??= KanataRuntimeService.Current;
        executable ??= runtime.FindExecutable();
        Title = "Native Kanata Profile";
        Width = 900;
        Height = 700;
        MinWidth = 480;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"),
            Margin = new Thickness(20), RowSpacing = 10 };
        Content = layout;
        layout.Children.Add(new TextBlock { Text = "Edit native .kbd source. Validate with Kanata before applying.", TextWrapping = TextWrapping.Wrap });
        var font = new FontFamily("Cascadia Code, JetBrains Mono, Consolas, monospace");
        var source = new TextBox
        {
            Name = "NativeProfileSource", Text = document.Text, NewLine = document.Newline,
            AcceptsReturn = true, AcceptsTab = true, FontFamily = font, FontSize = 14,
            Background = new SolidColorBrush(Color.Parse("#1E1E1E")), BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 6), TextWrapping = TextWrapping.NoWrap
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(source, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(source, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(source, "Kanata profile source");
        var numbers = new TextBlock { FontFamily = font, FontSize = 14, LineHeight = 16,
            TextAlignment = TextAlignment.Right, Foreground = StudioTheme.Brush("Muted"), Margin = new Thickness(8, 6, 4, 6) };
        void UpdateNumbers() => numbers.Text = string.Join("\n", Enumerable.Range(1, (source.Text ?? "").Count(c => c == '\n') + 1));
        source.TextChanged += (_, _) => UpdateNumbers();
        UpdateNumbers();
        var code = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Background = new SolidColorBrush(Color.Parse("#1E1E1E")) };
        code.Children.Add(numbers);
        Grid.SetColumn(source, 1);
        code.Children.Add(source);
        var scroll = new ScrollViewer { Content = code, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1);
        layout.Children.Add(scroll);
        var diagnostics = new TextBlock { Name = "SourceDiagnostics", Foreground = StudioTheme.Brush("Muted"), TextWrapping = TextWrapping.Wrap };
        var diagnosticScroll = new ScrollViewer { Content = diagnostics, MaxHeight = 120,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(diagnosticScroll, 2);
        layout.Children.Add(diagnosticScroll);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetRow(buttons, 3);
        layout.Children.Add(buttons);
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var validate = new Button { Content = "Validate", Name = "ValidateSource" };
        var apply = new Button { Content = "Use edits", Name = "ApplySource" };
        buttons.Children.Add(cancel);
        buttons.Children.Add(validate);
        buttons.Children.Add(apply);
        bool checking = false;
        Closing += (_, e) => { if (checking) e.Cancel = true; };
        Keymap? ParseDraft()
        {
            try { return Keymap.Parse(source.Text ?? ""); }
            catch (FormatException ex)
            {
                diagnostics.Text = $"Visual editor: {ex.Message}";
                return null;
            }
        }
        source.TextChanged += (_, _) =>
        {
            diagnostics.Text = "";
            apply.IsEnabled = !checking && ParseDraft() != null;
        };
        async Task CheckAsync(bool commit)
        {
            if (executable == null) { diagnostics.Text = "Select a Kanata binary in Settings before validating."; return; }
            string text = source.Text ?? "";
            string folder = profilePath == null ? Path.GetTempPath() : Path.GetDirectoryName(Path.GetFullPath(profilePath))!;
            string candidate = Path.Combine(folder, $".kanata-source-{Guid.NewGuid():N}.kbd");
            bool accepted = false;
            checking = true;
            source.IsEnabled = validate.IsEnabled = apply.IsEnabled = cancel.IsEnabled = false;
            try
            {
                await File.WriteAllTextAsync(candidate, text, new System.Text.UTF8Encoding(false));
                var result = await runtime.CheckAsync(executable, candidate);
                diagnostics.Text = $"Kanata exit {result.ExitCode}\n{result.Diagnostics}";
                if (result.ExitCode != 0) return;
                string parserDiagnostics = diagnostics.Text;
                var parsed = ParseDraft();
                accepted = parsed != null;
                if (!accepted) diagnostics.Text = parserDiagnostics + "\n" + diagnostics.Text;
                if (commit && parsed != null) { Document = parsed; checking = false; Close(true); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            { diagnostics.Text = ex.Message; }
            finally
            {
                try { if (File.Exists(candidate)) File.Delete(candidate); }
                catch (IOException ex) { diagnostics.Text += $"\nCould not remove temporary profile: {ex.Message}"; }
                checking = false;
                source.IsEnabled = validate.IsEnabled = cancel.IsEnabled = true;
                apply.IsEnabled = accepted;
            }
        }
        validate.Click += async (_, _) => await CheckAsync(false);
        apply.Click += async (_, _) => await CheckAsync(true);
    }
}
