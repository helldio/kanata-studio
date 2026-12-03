using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KanataGui.Core;

namespace KanataGui;

public partial class BindingDialog : Window
{
    private readonly int _layer;
    private readonly int _key;
    private readonly string _initialInput;
    public Keymap Document { get; private set; }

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
        _initialInput = ActionBox.Text;
        Loaded += (_, _) => Choose.Focus();
    }

    private void ChooseAction(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new ActionEditor(Document, NativeAction.Single(ActionBox.Text)) { Owner = this };
            if (picker.ShowDialog() != true) return;
            Document = picker.Document;
            ActionBox.Text = picker.Result;
        }
        catch (FormatException ex) { Error.Text = ex.Message; }
    }

    private void Preset(object sender, RoutedEventArgs e) => ActionBox.Text = (string)((Button)sender).Tag;

    private void ActionKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        Apply(sender, e);
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ActionBox.Text != _initialInput)
                Document = Document.Assign(_layer, _key, ActionBox.Text);
            DialogResult = true;
        }
        catch (FormatException ex) { Error.Text = ex.Message; }
    }
}
