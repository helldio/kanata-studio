using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using System.ComponentModel;
using KanataStudio.Core;

namespace KanataStudio;

internal sealed class AliasEditor : EditorDialog
{
    public string AliasName => NativeAction.Parts(Result) is ["defalias", var name, _] ? name : DraftName;
    private string DraftName => (_name.Text ?? "").Trim();
    private readonly TextBox _name;
    private readonly Func<string> _action;
    private readonly bool _create;
    private readonly string? _originalName;
    internal AliasEditor(Keymap document, AliasBinding? alias, string? beforeAlias = null, string initialAction = "esc")
        : base(alias == null ? "Create alias" : "Edit alias", document, alias?.Name ?? beforeAlias)
    {
        _create = alias == null;
        _originalName = alias?.Name;
        Label(Body, "Alias name");
        _name = new TextBox { Text = alias?.Name ?? "", IsReadOnly = !_create, Padding = new Thickness(6) };
        Body.Children.Add(_name);
        _name.TextChanged += (_, _) => Refresh();
        _action = ActionField(Body, "Action", alias?.Action ?? initialAction);
        Generate(() =>
        {
            NativeAction.Atom(DraftName);
            if (_create && (DraftName.StartsWith('@') || Document.Aliases.Any(a => a.Name == DraftName)))
                throw new FormatException("Choose a unique alias name without @.");
            return $"(defalias {DraftName} {_action()})";
        });
    }

    protected override string ValidateExpression(string expression)
    {
        expression = NativeAction.Single(expression);
        if (NativeAction.Parts(expression) is not ["defalias", var name, var action])
            throw new FormatException("Enter one defalias declaration containing a name and an action.");
        if (_create) Document.AddAlias(name, action, BeforeAlias);
        else
        {
            if (name != _originalName) throw new FormatException($"Keep the existing alias name {_originalName}.");
            Document.SetAlias(name, action);
        }
        return expression;
    }

    protected override void Commit()
    {
        var parts = NativeAction.Parts(Result);
        Document = _create ? Document.AddAlias(parts[1], parts[2], BeforeAlias) : Document.SetAlias(parts[1], parts[2]);
    }
}

internal sealed class ChordEditor : EditorDialog
{
    private Keymap? _candidate;
    private readonly int? _index;

    public ChordEditor(Keymap document, int? index) : base(index == null ? "Create chord" : "Edit chord", document)
    {
        _index = index;
        Height = 740;
        var initial = index is int i ? document.Chords[i] : new Chord([], "esc", "40", "first-release", []);
        Label(Body, "Chord keys");
        var keys = new KeyPicker(document, initial.Keys, true, Refresh, physical: true);
        Body.Children.Add(keys);
        var output = ActionField(Body, "Output action", initial.Action);
        var timeout = Number(Body, "Timeout (ms)", initial.Timeout);
        var release = Segment(Body, "Release behavior", ["first-release", "all-released"], initial.Release);
        Label(Body, "Disable on layers");
        var disabled = Chips(Body, document.LayerNames.Select(n => (n, n)), initial.DisabledLayers, Refresh);
        if (!document.ConcurrentTapHold)
            Label(Body, "Applying this chord enables concurrent-tap-hold in defcfg.");
        Generate(() =>
        {
            var chord = new Chord(keys.Selected, output(), timeout(), release(), disabled());
            _candidate = Document.SetChord(index, chord);
            return _candidate.ChordText(index ?? Document.Chords.Count, wholeForm: Document.Chords.Count == 0);
        });
    }
    protected override string ValidateExpression(string expression)
    {
        _candidate = Document.SetChord(_index, Chord.ParseExpression(expression));
        return expression;
    }
    protected override void Commit() => Document = _candidate!;
}


internal enum DefinitionGroup { Chords, TapDance, Macros, Overrides, Aliases }

internal sealed class ProfileEditors : StudioDialog
{
    private sealed record Entry(string Label, string Action, int Index, int? Layer = null) : INotifyPropertyChanged
    {
        public string DisplayLabel { get; private set; } = Label;
        public event PropertyChangedEventHandler? PropertyChanged;
        public void UpdateLabel(string label)
        {
            DisplayLabel = label;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayLabel)));
        }
        public override string ToString() => DisplayLabel;
    }

    public Keymap Document { get; private set; }

    internal static async Task<Keymap?> ShowEditorAsync(Window owner, Keymap document, DefinitionGroup group)
    {
        if (group is DefinitionGroup.Chords or DefinitionGroup.TapDance or DefinitionGroup.Overrides &&
            !List(document, group).Any())
        {
            var creation = CreateDefinition(document, group);
            return await creation.ShowDialog<bool>(owner) == true ? creation.Document : null;
        }

        var library = new ProfileEditors(document, group);
        return await library.ShowDialog<bool>(owner) == true ? library.Document : null;
    }

    private static EditorDialog CreateDefinition(Keymap document, DefinitionGroup group)
    {
        if (group == DefinitionGroup.Chords) return new ChordEditor(document, null);
        string seed = group switch
        {
            DefinitionGroup.TapDance => "(tap-dance 200 (a b))",
            DefinitionGroup.Macros => "(macro a)",
            DefinitionGroup.Overrides => "(fork a b (lsft))",
            _ => "esc"
        };
        return new AliasEditor(document, null, initialAction: seed);
    }

    internal ProfileEditors(Keymap document, DefinitionGroup group)
    {
        Document = document;
        Title = group == DefinitionGroup.TapDance ? "Tap-Dance" : group.ToString();
        Width = 690;
        Height = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel { Margin = new Thickness(20) };
        Content = layout;
        var buttons = new WrapPanel { Margin = new Thickness(0,12,0,0) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        var preview = new TextBox { Name = "KanataExpression", AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap, MinHeight = 40, MaxHeight = 100,
            FontFamily = new FontFamily("monospace") };
        var expander = new Expander { Header = "Kanata expression", Content = preview,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        DockPanel.SetDock(expander, Dock.Bottom);
        layout.Children.Add(expander);
        var entries = new ListBox();
        entries.ItemTemplate = new FuncDataTemplate<Entry>((entry, _) =>
        {
            var label = new TextBlock();
            label.Bind(TextBlock.TextProperty, new Binding(nameof(Entry.DisplayLabel)) { Source = entry });
            return label;
        });
        layout.Children.Add(entries);
        void Reload(int index)
        {
            entries.ItemsSource = List(Document, group).ToArray();
            entries.SelectedIndex = Math.Min(Math.Max(0, index), entries.Items.Count - 1);
        }
        async Task EditAsync(bool create)
        {
            var entry = entries.SelectedItem as Entry;
            if (!create && entry == null) return;
            int selected = entries.SelectedIndex;
            if (!create && entry!.Layer is int layer)
            {
                var picker = new ActionEditor(Document, Document.Binding(layer, entry.Index));
                if (await picker.ShowDialog<bool>(this) != true) return;
                Document = picker.Document.Assign(layer, entry.Index, picker.Result);
            }
            else
            {
                EditorDialog dialog = create ? CreateDefinition(Document, group) :
                    group == DefinitionGroup.Chords ? new ChordEditor(Document, entry!.Index) :
                    new AliasEditor(Document, Document.Aliases[entry!.Index]);
                if (await dialog.ShowDialog<bool>(this) != true) return;
                Document = dialog.Document;
                if (create && dialog is AliasEditor alias)
                {
                    Reload(0);
                    entries.SelectedItem = entries.Items.Cast<Entry>().FirstOrDefault(e => e.Layer == null &&
                        Document.Aliases[e.Index].Name == alias.AliasName);
                    return;
                }
            }
            Reload(create ? entries.Items.Count : selected);
        }
        EditorDialog.Command(buttons, group == DefinitionGroup.Chords ? "Create chord…" : "Create alias…", async () => await EditAsync(true));
        var edit = EditorDialog.Command(buttons, "Edit…", async () => await EditAsync(false));
        Button? delete = null;
        if (group == DefinitionGroup.Chords) delete = EditorDialog.Command(buttons, "Delete", () =>
        {
            int index = entries.SelectedIndex;
            Document = Document.RemoveChord(index);
            Reload(index);
        });
        var error = new TextBlock { Name = "DraftError", Foreground = StudioTheme.Brush("Danger"), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(error, Dock.Bottom);
        layout.Children.Insert(layout.Children.IndexOf(expander), error);
        var apply = new Button { Content = "_Apply" };
        buttons.Children.Add(apply);
        var create = buttons.Children.OfType<Button>().First();
        bool selecting = false;
        void Selection()
        {
            var current = entries.SelectedItem as Entry;
            edit.IsEnabled = current != null;
            preview.IsEnabled = current != null;
            selecting = true;
            preview.Text = current == null ? "" : group == DefinitionGroup.Chords ? Document.ChordText(current.Index) :
                current.Layer is int layer ? Document.Binding(layer, current.Index) : Document.Aliases[current.Index].Action;
            selecting = false;
            error.Text = "";
            if (delete != null) delete.IsEnabled = edit.IsEnabled;
        }
        bool ValidateSelectedExpression()
        {
            if (selecting || entries.SelectedItem is not Entry current) return true;
            try
            {
                string expression = preview.Text ?? "";
                Document = group == DefinitionGroup.Chords ? Document.SetChord(current.Index, Chord.ParseExpression(expression)) :
                    current.Layer is int layer ? Document.Assign(layer, current.Index, expression) :
                    Document.SetAlias(Document.Aliases[current.Index].Name, expression);
                var chord = group == DefinitionGroup.Chords ? Document.Chords[current.Index] : null;
                current.UpdateLabel(chord != null ? $"{string.Join(" + ", chord.Keys)}   →   {chord.Action}   ·   {chord.Timeout} ms" :
                    current.Layer is int selectedLayer ? $"{Document.LayerNames[selectedLayer]} / {Document.Keys[current.Index].Name}   →   {expression}" :
                    $"@{Document.Aliases[current.Index].Name}   →   {expression}");
                error.Text = "";
                apply.IsEnabled = entries.IsEnabled = edit.IsEnabled = create.IsEnabled = true;
                if (delete != null) delete.IsEnabled = true;
                return true;
            }
            catch (FormatException ex)
            {
                error.Text = ex.Message;
                apply.IsEnabled = entries.IsEnabled = edit.IsEnabled = create.IsEnabled = false;
                if (delete != null) delete.IsEnabled = false;
                return false;
            }
        }
        preview.TextChanged += (_, _) => ValidateSelectedExpression();
        apply.Click += (_, _) => { if (ValidateSelectedExpression()) Close(true); };
        entries.SelectionChanged += (_, _) => Selection();
        entries.DoubleTapped += async (_, _) => await EditAsync(false);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true });
        Reload(0);
        Selection();
    }

    private static IEnumerable<Entry> List(Keymap document, DefinitionGroup group)
    {
        if (group == DefinitionGroup.Chords)
        {
            var chords = document.Chords;
            for (int i = 0; i < chords.Count; i++)
            {
                var c = chords[i];
                yield return new($"{string.Join(" + ", c.Keys)}   →   {c.Action}   ·   {c.Timeout} ms", document.ChordText(i), i);
            }
            yield break;
        }
        string badge = group switch { DefinitionGroup.TapDance => "TD", DefinitionGroup.Macros => "M", _ => "OVR" };
        var aliases = document.Aliases;
        for (int i = 0; i < aliases.Count; i++)
        {
            var alias = aliases[i];
            if (group == DefinitionGroup.Aliases || Keymap.ActionBadge(alias.Action) == badge)
                yield return new($"@{alias.Name}   →   {alias.Action}", alias.Action, i);
        }
        if (group == DefinitionGroup.Aliases) yield break;
        for (int layer = 0; layer < document.LayerNames.Count; layer++)
            for (int key = 0; key < document.Keys.Count; key++)
            {
                var action = document.Binding(layer, key);
                if (Keymap.ActionBadge(action) == badge)
                    yield return new($"{document.LayerNames[layer]} / {document.Keys[key].Name}   →   {action}", action, key, layer);
            }
    }
}
