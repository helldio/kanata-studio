using System.IO;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;

namespace KanataStudio;

internal sealed class LoginDialog : StudioDialog
{
    public string? Binary { get; private set; }
    private bool _saving;

    public LoginDialog(LoginStartup startup, string? profile, string? preferred)
    {
        Title = "Startup / System integration";
        Width = 650;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) };
        Content = panel;
        var status = startup.Inspect();
        profile ??= status.Owned ? status.Target?.Profile : null;
        var active = new CheckBox { Content = "Start Kanata automatically on user login",
            IsChecked = status.Owned, FontWeight = FontWeight.SemiBold };
        panel.Children.Add(active);
        var feedback = new TextBlock { Text = $"{status.State}  ·  {status.Detail}", TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0,8,0,12) };
        panel.Children.Add(feedback);
        panel.Children.Add(new TextBlock { Text = "Saved profile", FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = profile ?? "Export a profile to bind it to login.", TextWrapping = TextWrapping.Wrap });
        bool windows = OperatingSystem.IsWindows();
        panel.Children.Add(new Label { Content = windows ? "Silent Kanata binary" : "Kanata binary", Padding = new Thickness(0,10,0,4) });
        var choices = new ComboBox();
        var paths = windows ? LoginStartup.GuiBinaries().ToList() : new List<string>();
        Binary = status.Target?.Binary ?? preferred ?? paths.FirstOrDefault();
        if (Binary != null && !paths.Contains(Binary, windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)) paths.Insert(0, Binary);
        foreach (var path in paths) choices.Items.Add(path);
        choices.SelectedItem = Binary;
        panel.Children.Add(choices);
        var buttons = new WrapPanel { Margin = new Thickness(0,12,0,0) };
        panel.Children.Add(buttons);
        EditorDialog.Command(buttons, "Browse…", async () =>
        {
            try
            {
                string? path = await StudioFiles.BrowseEngineAsync(this, windows
                    ? "Select a silent Kanata GUI executable" : "Select the Kanata executable");
                if (path == null) return;
                if (!windows) path = KanataRuntimeService.Current.ResolveSelectedExecutable(path);
                if (!choices.Items.Contains(path)) choices.Items.Add(path);
                choices.SelectedItem = path;
            }
            catch (Exception ex) { feedback.Text = ex.Message; }
        });
        var apply = new Button { Content = "_Apply", IsDefault = true };
        buttons.Children.Add(apply);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true });
        Closing += (_, e) => { if (_saving) e.Cancel = true; };
        apply.Click += async (_, _) =>
        {
            _saving = true;
            panel.IsEnabled = false;
            try
            {
                Binary = (string?)choices.SelectedItem;
                if (active.IsChecked == true)
                {
                    if (profile == null || Binary == null) throw new IOException("Select a saved profile and a Kanata executable.");
                    feedback.Text = "Checking the saved profile…";
                    await startup.EnableAsync(Binary, profile);
                }
                else startup.Disable();
                _saving = false;
                Close(true);
            }
            catch (Exception ex) { feedback.Text = ex.Message; }
            finally { _saving = false; panel.IsEnabled = true; }
        };
    }
}
