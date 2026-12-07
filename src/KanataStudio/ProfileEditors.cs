using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;
using KanataStudio.Core;

namespace KanataStudio;

internal sealed class AliasEditor : EditorDialog
{
    public string AliasName => (_name.Text ?? "").Trim();
    private readonly TextBox _name;
    private readonly Func<string> _action;
    private readonly bool _create;
    internal AliasEditor(Keymap document, AliasBinding? alias, string? beforeAlias = null, string initialAction = "esc")
        : base(alias == null ? "Create alias" : "Edit alias", document, alias?.Name ?? beforeAlias)
    {
        _create = alias == null;
        Label(Body, "Alias name");
        _name = new TextBox { Text = alias?.Name ?? "", IsReadOnly = !_create, Padding = new Thickness(6) };
        Body.Children.Add(_name);
        _name.TextChanged += (_, _) => Refresh();
        _action = ActionField(Body, "Action", alias?.Action ?? initialAction);
        Generate(() =>
        {
            NativeAction.Atom(AliasName);
            if (_create && (AliasName.StartsWith('@') || Document.Aliases.Any(a => a.Name == AliasName)))
                throw new FormatException("Choose a unique alias name without @.");
            return $"(defalias {AliasName} {_action()})";
        });
    }

    protected override void Commit() => Document = _create ? Document.AddAlias(AliasName, _action(), BeforeAlias) :
        Document.SetAlias(AliasName, _action());
}

internal sealed class ChordEditor : EditorDialog
{
    private Keymap? _candidate;

    public ChordEditor(Keymap document, int? index) : base(index == null ? "Create chord" : "Edit chord", document)
    {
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
    protected override void Commit() => Document = _candidate!;
}


internal enum DefinitionGroup { Chords, TapDance, Macros, Overrides, Aliases }

internal sealed class ProfileEditors : StudioDialog
{
    private sealed record Entry(string Label, string Action, int Index, int? Layer = null)
    {
        public override string ToString() => Label;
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
        var preview = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 100,
            FontFamily = new FontFamily("monospace") };
        var expander = new Expander { Header = "Kanata preview", Content = preview };
        DockPanel.SetDock(expander, Dock.Bottom);
        layout.Children.Add(expander);
        var entries = new ListBox();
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
                var picker = new ActionEditor(Document, entry.Action);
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
        void Selection()
        {
            var current = entries.SelectedItem as Entry;
            edit.IsEnabled = current != null;
            preview.Text = current?.Action ?? "";
            if (delete != null) delete.IsEnabled = edit.IsEnabled;
        }
        entries.SelectionChanged += (_, _) => Selection();
        entries.DoubleTapped += async (_, _) => await EditAsync(false);
        EditorDialog.Command(buttons, "_Apply", () => Close(true));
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
