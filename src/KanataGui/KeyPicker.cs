using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using KanataGui.Core;

namespace KanataGui;

internal sealed class KeyPicker : StackPanel
{
    private const double KeyRowHeight = 27;
    private static readonly Dictionary<string, string[]> Categories = new()
    {
        ["Alpha"] = "a b c d e f g h i j k l m n o p q r s t u v w x y z".Split(),
        ["Numbers"] = "0 1 2 3 4 5 6 7 8 9 kp0 kp1 kp2 kp3 kp4 kp5 kp6 kp7 kp8 kp9".Split(),
        ["F-Keys"] = Enumerable.Range(1, 24).Select(number => $"f{number}").ToArray(),
        ["Navigation"] = "esc tab bspc ret spc ins del home end pgup pgdn up down left rght".Split(),
        ["Media"] = "mute volu vold pp next prev".Split(),
        ["Mouse"] = "mlft mrgt mmid mfwd mbck".Split(),
        ["System"] = ["caps", "nlck", "slck", "prnt", "pause", "menu", .. KeyCatalog.Modifiers.Select(m => m.Name)]
    };

    private readonly List<string> _selected;
    public string[] Selected => _selected.ToArray();
    public string Single => _selected.FirstOrDefault() ?? throw new FormatException("Select a key.");

    public KeyPicker(Keymap document, IEnumerable<string> initial, bool multiple, Action changed, bool physical = false)
    {
        _selected = initial.Distinct().ToList();
        var caps = new List<ToggleButton>();
        var listCaps = new List<ToggleButton>();
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void Update()
        {
            foreach (var cap in caps.Concat(listCaps)) cap.IsChecked = _selected.Contains((string)cap.Tag!);
            summary.Text = "Selected  ·  " + string.Join("  ", _selected);
        }
        ToggleButton Cap(string name, bool list = false)
        {
            string label = KeyCatalog.KeyLabel(name);
            var cap = new ToggleButton { Content = list ? label : name, Tag = name, Margin = new Thickness(1), MinWidth = 28,
                MinHeight = 25, Padding = new Thickness(3,1,3,1), IsChecked = _selected.Contains(name) };
            ToolTip.SetTip(cap, $"{label} · {name}");
            cap.Click += (_, _) =>
            {
                if (!multiple) _selected.Clear();
                if (!_selected.Remove(name)) _selected.Add(name);
                Update();
                changed();
            };
            return cap;
        }

        var keyboard = new Grid();
        var keys = (physical ? document : Keymap.Create()).Keys;
        foreach (var group in PhysicalLayout.Arrange(keys, PhysicalLayout.Infer(keys)))
        {
            int row = keyboard.RowDefinitions.Count;
            keyboard.RowDefinitions.Add(new RowDefinition(KeyRowHeight, GridUnitType.Pixel));
            foreach (var placement in group.Keys)
            {
                if (placement.Index < 0) continue;
                var cap = Cap(keys[placement.Index].Name);
                cap.Width = 33 * placement.Width - 2;
                cap.HorizontalAlignment = HorizontalAlignment.Left;
                cap.Margin = new Thickness(1 + 33 * placement.Left, 1, 1, 1);
                Grid.SetRow(cap, row);
                Grid.SetRowSpan(cap, placement.RowSpan);
                caps.Add(cap);
                keyboard.Children.Add(cap);
            }
        }
        Children.Add(new ScrollViewer { Content = keyboard, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 210 });
        var bar = new WrapPanel { Margin = new Thickness(0,7,0,3) };
        var category = new ComboBox { ItemsSource = new[] { "All keys", "Profile keys" }.Concat(Categories.Keys),
            SelectedIndex = 0, MinWidth = 120 };
        var search = new TextBox { Width = 170, Padding = new Thickness(4), Watermark = "Search key names" };
        bar.Children.Add(category);
        bar.Children.Add(new Label { Content = "_Search", Target = search });
        bar.Children.Add(search);
        Children.Add(bar);
        var results = new WrapPanel();
        Children.Add(new ScrollViewer { Content = results, MaxHeight = 3 * KeyRowHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Children.Add(summary);
        void Filter()
        {
            results.Children.Clear();
            listCaps.Clear();
            IEnumerable<string> source = document.Keys.Select(k => k.Name);
            var names = (category.SelectedItem as string) switch
            {
                "Profile keys" => source,
                "All keys" => source.Concat(Categories.Values.SelectMany(keys => keys)).Concat(_selected),
                string group => Categories[group],
                _ => []
            };
            foreach (var name in names.Distinct().Where(k => k.Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase) ||
                KeyCatalog.KeyLabel(k).Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase)))
            {
                var cap = Cap(name, list: true);
                results.Children.Add(cap);
                listCaps.Add(cap);
            }
        }
        search.TextChanged += (_, _) => Filter();
        category.SelectionChanged += (_, _) => Filter();
        Filter();
        Update();
    }
}
