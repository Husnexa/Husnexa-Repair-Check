using System.Globalization;
using System.Text.Json;

namespace RepairCheck.Core;

/// <summary>All words the app shows. To add a language, add Lang\xx.json with the same keys; the start page then offers it.</summary>
public static class Text
{
    private static readonly Dictionary<string, string> English = Load("en")!;
    private static Dictionary<string, string> _current = English;

    /// <summary>The languages this build holds, as two-letter codes.</summary>
    public static IReadOnlyList<string> Languages { get; } =
        [.. typeof(Text).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("Lang.", StringComparison.Ordinal)).Select(n => n[5..]).Order()];

    public static string Language { get; private set; } = "en";
    public static bool IsRightToLeft => Get("lang.rtl") == "yes";

    /// <summary>Falls back to English when this build does not hold the language.</summary>
    public static void Use(string language)
    {
        var words = Load(language);
        _current = words ?? English;
        Language = words is null ? "en" : language;
    }

    public static string NameOf(string language) => Load(language)?["lang.name"] ?? language;

    /// <summary>Keeps a model name or a code in one piece inside right-to-left text.</summary>
    public static string Ltr(string text) => IsRightToLeft && text.Length > 0 ? "\u200E" + text + "\u200E" : text;

    public static IReadOnlyCollection<string> Keys => English.Keys;

    public static string Get(string key, params object[] args)
    {
        var text = _current.GetValueOrDefault(key) ?? English.GetValueOrDefault(key) ?? key;
        return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
    }

    public static string Of(Note note) => Get("note." + note.Code, note.Args);

    private static Dictionary<string, string>? Load(string language)
    {
        using var stream = typeof(Text).Assembly.GetManifestResourceStream("Lang." + language);
        return stream is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
    }
}
