namespace KanataStudio.Core;

public sealed record MacroStep(string Kind, string Value)
{
    public static List<MacroStep> Read(IEnumerable<string> tokens)
    {
        var parts = tokens.ToArray();
        var steps = new List<MacroStep>();
        for (int i = 0; i < parts.Length; i++)
        {
            string token = parts[i];
            if (NativeAction.ReadUnicode(token) is string character)
            {
                if (steps.LastOrDefault() is { Kind: "Text" } last) steps[^1] = last with { Value = last.Value + character };
                else steps.Add(new MacroStep("Text", character));
            }
            else if (token.All(char.IsAsciiDigit)) steps.Add(new MacroStep("Delay", token));
            else if (token.EndsWith('-') && KeyCatalog.SplitShortcut(token).Key.Length == 0 &&
                i + 1 < parts.Length && parts[i + 1].StartsWith('('))
                steps.Add(new MacroStep("Native step", token + parts[++i]));
            else if (token.StartsWith('(') || token.StartsWith('@')) steps.Add(new MacroStep("Native step", token));
            else steps.Add(new MacroStep("Key", token.Length == 6 && token.StartsWith("Digit") &&
                char.IsAsciiDigit(token[5]) ? token[5..] : token));
        }
        return steps;
    }

    public static string Serialize(string mode, IEnumerable<MacroStep> steps)
    {
        if (mode is not ("macro" or "macro-release-cancel")) throw new FormatException("Choose a macro mode.");
        var blocks = steps.Select(step => step.Kind switch
        {
            "Text" => string.Join(" ", NativeAction.UnicodeSteps(step.Value)),
            "Delay" => NativeAction.Positive(step.Value),
            "Key" when step.Value.Length == 1 && char.IsAsciiDigit(step.Value[0]) => "Digit" + step.Value,
            "Key" => NativeAction.Atom(step.Value),
            "Native step" => NativeBlock(step.Value),
            _ => throw new FormatException("Choose a macro step type.")
        }).ToArray();
        if (blocks.Length == 0) throw new FormatException("Add at least one macro step.");
        return "(" + mode + " " + string.Join(" ", blocks) + ")";
    }

    private static string NativeBlock(string block)
    {
        var parts = NativeSyntax.Read(block);
        if (parts.Count == 2 && parts[0].Items == null && parts[0].Read(block).EndsWith('-') &&
            parts[1].Items != null && parts[0].Start == 0 && parts[1].End == block.Length) return block;
        return NativeAction.Single(block);
    }
}
