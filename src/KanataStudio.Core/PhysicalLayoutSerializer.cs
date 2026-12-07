using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KanataStudio.Core;

public static class PhysicalLayoutSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter<PhysicalComponent>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static PhysicalLayout Read(Stream source)
    {
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        return Read(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)));
    }

    public static PhysicalLayout Read(ReadOnlySpan<byte> utf8)
    {
        if (utf8.StartsWith("\uFEFF"u8)) utf8 = utf8[3..];
        PhysicalLayout? layout;
        try { layout = JsonSerializer.Deserialize<PhysicalLayout>(utf8, Options); }
        catch (JsonException error) { throw new FormatException($"Invalid layout JSON. {error.Message}", error); }
        if (layout == null) throw new FormatException("The layout must be a JSON object.");
        Validate(layout);
        return layout;
    }

    public static void Write(Stream destination, PhysicalLayout layout)
    {
        Validate(layout);
        JsonSerializer.Serialize(destination, layout, Options);
    }

    private static void Validate(PhysicalLayout layout)
    {
        if (string.IsNullOrWhiteSpace(layout.Id)) throw new FormatException("Layout id must be nonempty.");
        if (string.IsNullOrWhiteSpace(layout.Name)) throw new FormatException("Layout name must be nonempty.");
        ValidateKeys(layout.Keys, "keys");
        if (layout.SplitBackspace is not { } variant) return;

        if (variant.WhenSourceHas is not { Count: > 0 } || variant.WhenSourceHas.Any(group =>
            group is not { Count: > 0 } || group.Any(token => !IsSourceToken(token))))
            throw new FormatException("splitBackspace.whenSourceHas must contain nonempty groups of source key tokens.");
        ValidateKeys(variant.TopRow, "splitBackspace.topRow");
        if (variant.TopRow.Any(key => key.Y is < 0 or >= 1))
            throw new FormatException("splitBackspace.topRow keys must start in the first row (0 ≤ y < 1).");
        ValidateBounds(variant.TopRow.Concat(layout.Keys.Where(key => key.Y is < 0 or >= 1)), "splitBackspace");
    }

    private static void ValidateKeys(IReadOnlyList<PhysicalKey>? keys, string path)
    {
        if (keys is not { Count: > 0 }) throw new FormatException($"Layout {path} must contain at least one key.");
        for (int i = 0; i < keys.Count; i++)
        {
            string at = $"{path}[{i}]";
            var key = keys[i] ?? throw new FormatException($"{at} must be a key object.");
            if (key.Component == PhysicalComponent.Key)
            {
                if (!IsSourceToken(key.KeyCode))
                    throw new FormatException($"{at}.keyCode must be a single Kanata source key token.");
                if (key.Aliases?.Any(alias => !IsSourceToken(alias)) == true)
                    throw new FormatException($"{at}.aliases must contain only single Kanata source key tokens.");
            }
            else if (key.KeyCode != null || key.Aliases != null || key.IsoEnter != null)
                throw new FormatException($"{at} is a passive component and cannot specify keyCode, aliases, or isoEnter.");

            if (!double.IsFinite(key.X))
                throw new FormatException($"{at}.x must be a finite coordinate in key units.");
            if (!double.IsFinite(key.Y))
                throw new FormatException($"{at}.y must be a finite coordinate in key units.");
            if (!double.IsFinite(key.W) || key.W <= 0)
                throw new FormatException($"{at}.w must be a finite, positive width in key units.");
            if (!double.IsFinite(key.H) || key.H <= 0)
                throw new FormatException($"{at}.h must be a finite, positive height in key units.");
            if (key.IsoEnter is { } iso &&
                (key.H <= 1 || iso.TopWidth != key.W || !double.IsFinite(iso.BottomWidth)
                    || iso.BottomWidth <= 0 || iso.BottomWidth >= iso.TopWidth))
                throw new FormatException($"{at}.isoEnter requires h > 1, topWidth equal to w, and a positive, narrower bottomWidth.");
        }
        ValidateBounds(keys, path);
    }

    private static void ValidateBounds(IEnumerable<PhysicalKey> keys, string path)
    {
        double left = Math.Min(0, keys.Min(key => key.X));
        double top = Math.Min(0, keys.Min(key => key.Y));
        foreach (var key in keys)
        {
            double x = key.X - left;
            double y = key.Y - top;
            if (x + key.W <= x || y + key.H <= y ||
                !double.IsFinite((x + key.W) * 64) || !double.IsFinite((y + key.H) * 64))
                throw new FormatException($"{path} contains a key whose size or position exceeds the supported numeric range.");
        }
    }

    private static bool IsSourceToken(string? token) => !string.IsNullOrEmpty(token) &&
        !token.Any(ch => NativeSyntax.IsAtomBoundary(ch) || char.IsWhiteSpace(ch) || char.IsControl(ch) || ch == '\uFEFF') &&
        !token.Contains(";;", StringComparison.Ordinal) && !token.Contains("#|", StringComparison.Ordinal);
}
