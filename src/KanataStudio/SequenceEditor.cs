using Avalonia;
using Avalonia.Layout;
using Avalonia.Controls;
using Avalonia.Input;
using KanataStudio.Core;

namespace KanataStudio;

internal sealed partial class ActionEditor
{
    private Func<string> Sequence(string[] p, bool macro)
    {
        var modes = macro ? new[] { "macro", "macro-release-cancel" } : ["tap-dance", "tap-dance-eager"];
        var mode = Segment(Body, macro ? "Playback" : "Tap recognition", modes, p.FirstOrDefault() ?? modes[0]);
        var time = macro ? null : Number(Body, "Timeout (ms)", p.ElementAtOrDefault(1) ?? "200");
        var steps = macro ? MacroStep.Read(p.Skip(1)) : NativeAction.Parts(p.ElementAtOrDefault(2) ?? "(a)")
            .Select(action => new MacroStep("Action", action)).ToList();
        Label(Body, macro ? "Macro timeline" : "Actions by tap count");
        var rows = new StackPanel();
        Body.Children.Add(rows);
        async Task EditAsync(int index, MacroStep step)
        {
            EditorDialog dialog = step.Kind switch
            {
                "Delay" or "Text" => new StepEditor(Document, step.Kind, step.Value),
                _ => new ActionEditor(Document, step.Value, BeforeAlias, shortcutOnly: macro)
            };
            if (await dialog.ShowDialog<bool>(this) != true) return;
            Document = dialog.Document;
            var edited = step with { Value = dialog is StepEditor detail ? detail.Value : dialog.Result };
            if (index == steps.Count) steps.Add(edited);
            else steps[index] = edited;
            Render();
        }
        void Move(int from, int to)
        {
            var item = steps[from];
            steps.RemoveAt(from);
            steps.Insert(to, item);
            Render();
        }
        var stepFormat = DataFormat.CreateStringApplicationFormat("KanataStudioMacroStep");
        void Render()
        {
            rows.Children.Clear();
            for (int i = 0; i < steps.Count; i++)
            {
                int index = i;
                var step = steps[i];
                var row = new DockPanel { Margin = new Thickness(0,3,0,3), Background = StudioTheme.Brush("Panel") };
                rows.Children.Add(row);
                var handle = new TextBlock { Text = "⠿", Padding = new Thickness(5),
                    Cursor = new Cursor(StandardCursorType.SizeAll) };
                ToolTip.SetTip(handle, "Drag to reorder");
                handle.PointerPressed += async (_, e) =>
                {
                    if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
                    var data = new DataTransfer();
                    data.Add(DataTransferItem.Create(stepFormat, index.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
                };
                DragDrop.SetAllowDrop(row, true);
                row.AddHandler(DragDrop.DragOverEvent, (_, e) =>
                {
                    e.DragEffects = e.DataTransfer.Contains(stepFormat) ? DragDropEffects.Move : DragDropEffects.None;
                });
                row.AddHandler(DragDrop.DropEvent, (_, e) =>
                {
                    if (int.TryParse(e.DataTransfer.TryGetValue(stepFormat), out int from) && from >= 0 && from < steps.Count) Move(from, index);
                });
                row.Children.Add(handle);
                var buttons = new WrapPanel();
                DockPanel.SetDock(buttons, Dock.Right);
                row.Children.Add(buttons);
                Command(buttons, "↑", () => Move(index, index - 1)).IsEnabled = index > 0;
                Command(buttons, "↓", () => Move(index, index + 1)).IsEnabled = index + 1 < steps.Count;
                Command(buttons, "Remove", () => { steps.RemoveAt(index); Render(); });
                string label = macro ? step.Kind : $"Tap {i + 1}";
                var edit = Command(row, $"{label}  ·  {step.Value}", async () => await EditAsync(index, step));
                edit.HorizontalContentAlignment = HorizontalAlignment.Left;
                edit.IsEnabled = step.Kind != "Native step";
            }
            Refresh();
        }
        var bar = new WrapPanel();
        Body.Children.Add(bar);
        if (macro)
        {
            Command(bar, "Add key / shortcut…", async () => await EditAsync(steps.Count, new MacroStep("Key", "a")));
            Command(bar, "Add Unicode text…", async () => await EditAsync(steps.Count, new MacroStep("Text", "")));
            Command(bar, "Add delay…", async () => await EditAsync(steps.Count, new MacroStep("Delay", "40")));
        }
        else Command(bar, "Add tap action…", async () => await EditAsync(steps.Count, new MacroStep("Action", "a")));
        Render();
        return () =>
        {
            if (steps.Count == 0) throw new FormatException("Add at least one step.");
            return macro ? MacroStep.Serialize(mode(), steps) :
                NativeAction.Form(mode(), time!(), NativeAction.List(steps.Select(s => s.Value)));
        };
    }

    private sealed class StepEditor : EditorDialog
    {
        private readonly Func<string> _value;
        private readonly string _kind;
        public string Value => _kind == "Delay" ? NativeAction.Positive(Result) :
            string.Concat(NativeAction.ReadExpressions(Result).Select(action => NativeAction.ReadUnicode(action)));

        public StepEditor(Keymap document, string kind, string initial) : base("Edit " + kind.ToLowerInvariant(), document)
        {
            _kind = kind;
            if (kind == "Delay")
            {
                _value = Number(Body, "Delay (ms)", initial);
                Generate(_value);
            }
            else
            {
                Label(Body, "Unicode text");
                var text = new TextBox { Text = initial, Padding = new Thickness(5) };
                Body.Children.Add(text);
                _value = () => text.Text ?? "";
                text.TextChanged += (_, _) => Refresh();
                Generate(() => string.Join(" ", NativeAction.UnicodeSteps(text.Text ?? "")));
            }
        }

        protected override string ValidateExpression(string expression)
        {
            if (_kind == "Delay") return NativeAction.Positive(expression.Trim());
            var actions = NativeAction.ReadExpressions(expression);
            if (actions.Length == 0 || actions.Any(action => NativeAction.ReadUnicode(action) == null))
                throw new FormatException("Enter one or more Unicode actions.");
            return expression;
        }
    }

    private Func<string> Switch(string[] p)
    {
        bool hasDefault = p.Length >= 4 && p[^3] == "()";
        int end = hasDefault ? p.Length - 3 : p.Length;
        var rules = new List<(string Condition, string Action, string Control)>();
        for (int i = 1; i < end; i += 3) rules.Add((p[i], p[i + 1], p[i + 2]));
        Label(Body, "Rules run from top to bottom");
        var rows = new StackPanel();
        Body.Children.Add(rows);
        async Task EditAsync(int index, string condition, string action, string control)
        {
            var dialog = new RuleEditor(Document, condition, action, control, BeforeAlias);
            if (await dialog.ShowDialog<bool>(this) != true) return;
            Document = dialog.Document;
            var rule = (dialog.Condition(), dialog.Output(), dialog.Control());
            if (index == rules.Count) rules.Add(rule);
            else rules[index] = rule;
            Render();
        }
        void Render()
        {
            rows.Children.Clear();
            for (int i = 0; i < rules.Count; i++)
            {
                int index = i;
                var (condition, action, control) = rules[i];
                var row = new WrapPanel { Margin = new Thickness(0,3,0,3) };
                rows.Children.Add(row);
                Command(row, $"If {condition} → {action} · {control}", async () => await EditAsync(index, condition, action, control));
                Command(row, "↑", () => { (rules[index], rules[index - 1]) = (rules[index - 1], rules[index]); Render(); }).IsEnabled = index > 0;
                Command(row, "Remove", () => { rules.RemoveAt(index); Render(); });
            }
            Refresh();
        }
        Command(Body, "Add rule…", async () => await EditAsync(rules.Count, "(lsft)", "a", "break"));
        var details = new StackPanel();
        bool useDefault = hasDefault || p.Length == 0;
        var enabled = new CheckBox { Content = "Use a default action", IsChecked = useDefault, Margin = new Thickness(0,12,0,0) };
        Body.Children.Add(enabled);
        Body.Children.Add(details);
        var fallback = ActionField(details, "Default action", hasDefault ? p[^2] : "XX");
        details.IsEnabled = useDefault;
        enabled.Click += (_, _) => { details.IsEnabled = enabled.IsChecked == true; Refresh(); };
        Render();
        return () => NativeAction.Switch(enabled.IsChecked == true ?
            rules.Append(("()", fallback(), hasDefault ? p[^1] : "break")) : rules, Document.Newline);
    }

    private sealed class RuleEditor : EditorDialog
    {
        public Func<string> Condition { get; private set; } = () => "";
        public Func<string> Output { get; private set; }
        public Func<string> Control { get; private set; }
        public RuleEditor(Keymap document, string condition, string action, string control, string? beforeAlias)
            : base("Edit switch rule", document, beforeAlias)
        {
            var test = NativeAction.Parts(condition);
            var args = test.Length == 1 ? NativeAction.Parts(test[0]) : [];
            string original = test.Length != 1 ? "Existing condition" : args switch
            {
                ["layer", _] => "Active layer",
                ["key-history", _, _] => "Key history",
                [] when !test[0].StartsWith('(') => "Held key",
                _ => "Existing condition"
            };
            var details = new StackPanel();
            void Select(string kind)
            {
                details.Children.Clear();
                if (kind == "Existing condition") { Condition = () => condition; return; }
                if (kind == "Active layer")
                {
                    var layer = Layer(details, original == kind ? args[1] : Document.LayerNames[0]);
                    Condition = () => NativeAction.List([NativeAction.Form("layer", layer())]);
                    return;
                }
                string key = original != kind ? "a" : kind == "Key history" ? args[1] : test[0];
                var picker = new KeyPicker(Document, [key], false, Refresh);
                details.Children.Add(picker);
                if (kind == "Held key") Condition = () => NativeAction.List([picker.Single]);
                else
                {
                    var recency = Number(details, "History position (1 is most recent)", original == kind ? args[2] : "1", 8);
                    Condition = () => NativeAction.List([NativeAction.Form("key-history", picker.Single, recency())]);
                }
            }
            string[] choices = ["Active layer", "Held key", "Key history"];
            if (original == "Existing condition") choices = [.. choices, original];
            Segment(Body, "If", choices, original, Select);
            Body.Children.Add(details);
            Select(original);
            Output = ActionField(Body, "Then perform", action);
            Control = Segment(Body, "After matching", ["break", "fallthrough"], control);
            Generate(() => $"{Condition()} {Output()} {Control()}");
        }

        protected override string ValidateExpression(string expression)
        {
            var parts = NativeAction.ReadExpressions(expression);
            if (parts is not [var condition, var action, var behavior] || !condition.StartsWith('('))
                throw new FormatException("Enter a condition list, an action, and a rule behavior.");
            NativeAction.Switch([(condition, action, behavior)], Document.Newline);
            return expression;
        }

        protected override void Commit()
        {
            var parts = NativeAction.ReadExpressions(Result);
            Condition = () => parts[0];
            Output = () => parts[1];
            Control = () => parts[2];
        }
    }
}
