namespace KanataStudio.Core;

// Keep offsets into the original text so editing a key never reprints its neighbours.
internal sealed record Expression(int Start, int End, IReadOnlyList<Expression>? Items)
{
    public string Read(string source) => source[Start..End];
}

internal static class NativeSyntax
{
    public static IReadOnlyList<Expression> Read(string text) => Read(text, null);

    private static IReadOnlyList<Expression> Read(string text, List<string>? comments)
    {
        var roots = new List<Expression>();
        var stack = new Stack<(int Start, List<Expression> Items)>();
        int pos = text.StartsWith('\uFEFF') ? 1 : 0;
        while (pos < text.Length)
        {
            int start = pos;
            char ch = text[pos++];
            if (IsSpace(ch)) continue;
            if (ch == ';' && text.AsSpan(pos).StartsWith(";"))
            {
                int newline = text.IndexOf('\n', pos);
                pos = newline < 0 ? text.Length : newline + 1;
                comments?.Add(text[start..pos]);
                continue;
            }
            if (ch == '#' && text.AsSpan(pos).StartsWith("|"))
            {
                pos = FindEnd(text, pos + 1, "|#", "block comment");
                comments?.Add(text[start..pos]);
                continue;
            }
            if (ch == '(')
            {
                stack.Push((start, []));
                continue;
            }

            Expression item;
            if (ch == ')')
            {
                if (!stack.TryPop(out var list))
                    throw new FormatException($"Unexpected closing parenthesis at character {pos}.");
                item = new Expression(list.Start, pos, list.Items);
            }
            else
            {
                if (ch == 'r' && text.AsSpan(pos).StartsWith("#\""))
                    pos = FindEnd(text, pos + 2, "\"#", "multiline string");
                else if (ch == '"')
                {
                    int end = text.IndexOfAny(['"', '\n'], pos);
                    if (end < 0 || text[end] != '"')
                        throw new FormatException($"Unterminated string at character {start + 1}.");
                    pos = end + 1;
                }
                else
                {
                    while (pos < text.Length && !IsAtomBoundary(text[pos]))
                        pos++;
                }
                item = new Expression(start, pos, null);
            }
            (stack.TryPeek(out var parent) ? parent.Items : roots).Add(item);
        }
        if (stack.TryPeek(out var unfinished))
            throw new FormatException($"Missing closing parenthesis for list at character {unfinished.Start + 1}.");
        return roots;
    }

    private static int FindEnd(string text, int pos, string delimiter, string description)
    {
        int end = text.IndexOf(delimiter, pos, StringComparison.Ordinal);
        if (end < 0) throw new FormatException($"Unterminated {description}.");
        return end + delimiter.Length;
    }

    private static bool IsSpace(char ch) => ch is ' ' or '\t' or '\n' or '\r' or '\f';
    internal static bool IsAtomBoundary(char ch) => IsSpace(ch) || ch is '(' or ')' or '"';

    internal static string ReplaceKeepingComments(string text, Expression old, string value)
    {
        string previous = old.Read(text);
        if (previous.Contains(";;", StringComparison.Ordinal) || previous.Contains("#|", StringComparison.Ordinal))
        {
            var original = new List<string>();
            var replacement = new List<string>();
            Read(previous, original);
            Read(value, replacement);
            var kept = replacement.GroupBy(comment => comment.TrimEnd('\r', '\n'))
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            var moved = new System.Text.StringBuilder();
            foreach (string comment in original)
            {
                string content = comment.TrimEnd('\r', '\n');
                if (kept.TryGetValue(content, out int count) && count > 0)
                {
                    kept[content] = count - 1;
                    continue;
                }
                // The replaced action no longer has a place for this comment. Keep it immediately before the edit.
                moved.Append(comment);
                if (!comment.EndsWith('\n'))
                    moved.Append(comment.StartsWith(";;", StringComparison.Ordinal) ? '\n' : ' ');
            }
            value = moved.Append(value).ToString();
        }
        return ReplaceSpan(text, old, value);
    }

    internal static string ReplaceSpan(string text, Expression old, string value)
    {
        // A list can touch its neighbours. Its replacement might be an atom.
        if (old.Start > 0 && !IsAtomBoundary(text[old.Start - 1]) && !IsAtomBoundary(value[0])) value = " " + value;
        if (old.End < text.Length && !IsAtomBoundary(value[^1]) && !IsAtomBoundary(text[old.End])) value += " ";
        return string.Concat(text.AsSpan(0, old.Start), value, text.AsSpan(old.End));
    }
}
