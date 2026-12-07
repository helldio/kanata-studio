using System.Globalization;
using System.Text;

namespace KanataStudio.Core;

public static class NativeAction
{
    public static string[] ReadExpressions(string expression) =>
        NativeSyntax.Read(expression).Select(part => part.Read(expression)).ToArray();

    public static string Single(string expression)
    {
        expression = expression.Trim();
        var roots = NativeSyntax.Read(expression);
        if (roots.Count != 1 || roots[0].Start != 0 || roots[0].End != expression.Length)
            throw new FormatException("Choose one Kanata action.");
        return expression;
    }

    public static string[] Parts(string expression)
    {
        var roots = NativeSyntax.Read(expression);
        return roots.Count == 1 && roots[0].Items is { } parts
            ? parts.Select(p => p.Read(expression)).ToArray() : [];
    }

    // The controls may normalize spelling on load. Compare against their initial
    // output to identify the fields the user actually changed in the source.
    public static string ApplyVisualEdit(string source, string initial, string edited)
    {
        if (initial == edited) return source;
        string result = source;
        void Merge(Expression old, Expression before, Expression after)
        {
            if (before.Read(initial) == after.Read(edited)) return;
            if (old.Items is { } original && before.Items is { } a && after.Items is { } b &&
                original.Count == a.Count && a.Count == b.Count)
            {
                for (int i = a.Count - 1; i >= 0; i--) Merge(original[i], a[i], b[i]);
            }
            else result = NativeSyntax.ReplaceSpan(result, old, after.Read(edited));
        }
        Merge(NativeSyntax.Read(source).Single(), NativeSyntax.Read(initial).Single(), NativeSyntax.Read(edited).Single());
        return result;
    }

    public static string Atom(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Any(NativeSyntax.IsAtomBoundary) ||
            name.StartsWith(";;") || name.StartsWith("#|") || Single(name) != name)
            throw new FormatException("Enter one unquoted name.");
        return name;
    }

    public static string List(IEnumerable<string> items) =>
        "(" + string.Join(" ", items.Select(Single)) + ")";

    public static string Form(string name, params string[] args) => List([Atom(name), .. args]);

    public static string Positive(string value, int maximum = ushort.MaxValue)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
            number < 1 || number > maximum)
            throw new FormatException($"Enter a whole number from 1 to {maximum}.");
        return number.ToString(CultureInfo.InvariantCulture);
    }

    public static string[] UnicodeSteps(string text)
    {
        if (text.Length == 0 || text.Any(char.IsControl))
            throw new FormatException("Enter one or more printable characters.");
        return text.EnumerateRunes().Select(r => r.Value == '"'
            ? "(unicode r#\"\"\"#)" : $"(unicode \"{r}\")").ToArray();
    }

    public static string UnicodeText(string text)
    {
        var steps = UnicodeSteps(text);
        return steps.Length == 1 ? steps[0] : Form("macro", steps);
    }

    public static string? ReadUnicode(string expression)
    {
        var p = Parts(expression);
        if (p is not ["unicode", var token]) return null;
        if (token.StartsWith("r#\"") && token.EndsWith("\"#")) token = token[3..^2];
        else if (token.StartsWith('"') && token.EndsWith('"')) token = token[1..^1];
        return token.EnumerateRunes().Count() == 1 ? token : null;
    }

    public static string? ReadUnicodeText(string expression)
    {
        var parts = Parts(expression);
        if (parts is not ["macro", _, ..]) return ReadUnicode(expression);
        var characters = parts.Skip(1).Select(ReadUnicode).ToArray();
        return characters.All(c => c != null) ? string.Concat(characters) : null;
    }

    public static string Fork(string standard, string alternate, IReadOnlyList<string> modifiers, bool suppress)
    {
        if (modifiers.Count == 0) throw new FormatException("Select at least one trigger.");
        string triggers = List(modifiers);
        if (suppress)
        {
            var held = modifiers.Where(k => KeyCatalog.Modifiers.Any(m => m.Name == k)).ToArray();
            if (held.Length == 0) throw new FormatException("Select a modifier to suppress.");
            alternate = Form("multi", Form("unmod", List(held), "nop0"), alternate);
        }
        return Form("fork", standard, alternate, triggers);
    }

    public static string Switch(IEnumerable<(string Condition, string Action)> rules, string fallback, string newline)
    {
        return Switch(rules.Append(("()", fallback)).Select(r => (r.Item1, r.Item2, "break")), newline);
    }

    public static string Switch(IEnumerable<(string Condition, string Action, string Control)> rules, string newline)
    {
        var rows = rules.Select(rule => "  " + Single(rule.Condition) + " " + Single(rule.Action) + " " +
            (rule.Control is "break" or "fallthrough" ? rule.Control : throw new FormatException("Choose a rule behavior.")));
        return "(switch" + newline + string.Join(newline, rows) + newline + ")";
    }
}
