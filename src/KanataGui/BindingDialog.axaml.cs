using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.Input;
using KanataGui.Core;

namespace KanataGui;

public partial class BindingDialog : StudioDialog
{
    private readonly int _layer;
    private readonly int _key;
    private readonly string _initialInput;
    public Keymap Document { get; private set; }

    public BindingDialog() : this(Keymap.Create(), 0, 0) { }

    public BindingDialog(Keymap document, int layer, int key)
    {
        InitializeComponent();
        Document = document;
        _layer = layer;
        _key = key;
        string name = document.Keys[key].Name;
        Selection.Text = $"{document.LayerNames[layer]}  /  {name}";
        Original.Tag = name;
        ActionBox.Text = document.Binding(layer, key);
        _initialInput = ActionBox.Text ?? "";
        ActionBox.AddHandler(KeyDownEvent, ActionKeyDown, RoutingStrategies.Tunnel);
        Loaded += (_, _) => Choose.Focus();
    }

    private async void ChooseAction(object? sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new ActionEditor(Document, NativeAction.Single(ActionBox.Text ?? ""));
            if (await picker.ShowDialog<bool>(this) != true) return;
            Document = picker.Document;
            ActionBox.Text = picker.Result;
        }
        catch (FormatException ex) { Error.Text = ex.Message; }
    }

    private void Preset(object? sender, RoutedEventArgs e) => ActionBox.Text = (string)((Button)sender!).Tag!;

    private void ActionKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        Apply(sender, e);
    }

    private void Apply(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (ActionBox.Text != _initialInput)
                Document = Document.Assign(_layer, _key, ActionBox.Text ?? "");
            Close(true);
        }
        catch (FormatException ex) { Error.Text = ex.Message; }
    }
}
