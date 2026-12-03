using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace KanataGui;

internal sealed class LoginDialog : Window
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
            IsChecked = status.Owned, FontWeight = FontWeights.SemiBold };
        panel.Children.Add(active);
        var feedback = new TextBlock { Text = $"{status.State}  ·  {status.Detail}", TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0,8,0,12) };
        panel.Children.Add(feedback);
        panel.Children.Add(new TextBlock { Text = "Saved profile", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = profile ?? "Export a profile to bind it to login.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new Label { Content = "Silent Kanata binary", Padding = new Thickness(0,10,0,4) });
        var choices = new ComboBox();
        var paths = LoginStartup.GuiBinaries().ToList();
        Binary = status.Target?.Binary ?? preferred ?? paths.FirstOrDefault();
        if (Binary != null && !paths.Contains(Binary, StringComparer.OrdinalIgnoreCase)) paths.Insert(0, Binary);
        foreach (var path in paths) choices.Items.Add(path);
        choices.SelectedItem = Binary;
        panel.Children.Add(choices);
        var buttons = new WrapPanel { Margin = new Thickness(0,12,0,0) };
        panel.Children.Add(buttons);
        EditorDialog.Command(buttons, "Browse…", () =>
        {
            var browse = new OpenFileDialog { Title = "Select a silent Kanata GUI executable", Filter = "Executables (*.exe)|*.exe" };
            if (browse.ShowDialog(this) != true) return;
            if (!choices.Items.Contains(browse.FileName)) choices.Items.Add(browse.FileName);
            choices.SelectedItem = browse.FileName;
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
                    if (profile == null || Binary == null) throw new IOException("Select a saved profile and a GUI executable.");
                    feedback.Text = "Checking the saved profile…";
                    await startup.EnableAsync(Binary, profile);
                }
                else startup.Disable();
                _saving = false;
                DialogResult = true;
            }
            catch (Exception ex) { feedback.Text = ex.Message; }
            finally { _saving = false; panel.IsEnabled = true; }
        };
    }
}
