using Avalonia;
using Avalonia.Interactivity;
using KanataStudio.Core;

namespace KanataStudio;

internal enum LayerOperation { Add, Duplicate, Rename, Delete }

public partial class AddLayerDialog : StudioDialog
{
    public Keymap Document { get; private set; }
    public int SelectedLayer { get; private set; }
    private readonly LayerOperation _operation;

    public AddLayerDialog() : this(Keymap.Create()) { }

    public AddLayerDialog(Keymap document) : this(document, 0, LayerOperation.Add) { }

    internal AddLayerDialog(Keymap document, int index, LayerOperation operation)
    {
        InitializeComponent();
        Document = document;
        SelectedLayer = index;
        _operation = operation;
        Title = operation + " layer";
        ApplyButton.Content = operation.ToString();
        string name = document.LayerNames[index];
        int suffix = 1;
        string stem = operation == LayerOperation.Duplicate ? name + "-copy" : "layer";
        while (document.LayerNames.Contains(stem + suffix)) suffix++;
        LayerName.Text = operation == LayerOperation.Rename ? name : stem + suffix;
        TemplateField.IsVisible = operation == LayerOperation.Add;
        if (operation == LayerOperation.Add)
        {
            TemplateChoice.ItemsSource = new[] { "Transparent keys" }.Concat(document.LayerNames.Select(n => $"Copy {n}"));
            TemplateChoice.SelectedIndex = 0;
        }
        if (operation == LayerOperation.Delete)
        {
            NameField.IsVisible = false;
            Prompt.IsVisible = true;
            int references = document.ExternalLayerReferences(index);
            Prompt.Text = $"Delete layer {name} and its bindings?";
            if (index == 0 && document.LayerNames.Count > 1)
                Prompt.Text += $" {document.LayerNames[1]} will become the base layer.";
            if (references > 0)
            {
                Prompt.Text += $" This profile contains {references} reference(s) to {name}.";
                TemplateField.IsVisible = true;
                TemplateLabel.Content = "Redirect references to";
                TemplateChoice.ItemsSource = document.LayerNames.Where(n => n != name);
                TemplateChoice.SelectedIndex = 0;
            }
            ApplyButton.IsDefault = false;
        }
        else Loaded += (_, _) => { LayerName.Focus(); LayerName.SelectAll(); };
        LayerName.TextChanged += (_, _) => BuildDraft();
        TemplateChoice.SelectionChanged += (_, _) => BuildDraft();
        BuildDraft();
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        if (BuildDraft() is not { } draft) return;
        Document = draft;
        SelectedLayer = _operation switch
        {
            LayerOperation.Duplicate or LayerOperation.Add => Document.LayerNames.Count - 1,
            _ => Math.Min(SelectedLayer, Document.LayerNames.Count - 1)
        };
        Close(true);
    }

    private Keymap? BuildDraft()
    {
        try
        {
            var draft = _operation switch
            {
                LayerOperation.Delete => Document.DeleteLayer(SelectedLayer, TemplateChoice.SelectedItem as string),
                LayerOperation.Rename => Document.RenameLayer(SelectedLayer, LayerName.Text ?? ""),
                LayerOperation.Duplicate => Document.DuplicateLayer(SelectedLayer, LayerName.Text ?? ""),
                _ when TemplateChoice.SelectedIndex > 0 => Document.DuplicateLayer(TemplateChoice.SelectedIndex - 1, LayerName.Text ?? ""),
                _ => Document.AddLayer(LayerName.Text ?? "")
            };
            Error.Text = "";
            ApplyButton.IsEnabled = true;
            return draft;
        }
        catch (FormatException ex)
        {
            Error.Text = ex.Message;
            ApplyButton.IsEnabled = false;
            return null;
        }
    }
}
