using System.Text.RegularExpressions;

namespace TalkMe.Core;

/// <summary>Ein gesprochenes Schlüsselwort oder eine Phrase, die beim Diktat durch Text ersetzt wird.</summary>
public sealed class TextSnippet
{
    public string Trigger { get; set; } = "";
    public string Expansion { get; set; } = "";
}

/// <summary>Zusätzliche kurze Stilvorgabe für die optionale KI-Glättung.</summary>
public sealed class StyleProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Instruction { get; set; } = "";

    public static List<StyleProfile> Defaults() => new()
    {
        new() { Id = "standard", Name = "Natürlich", Instruction = "" },
        new() { Id = "freundlich", Name = "Freundlich", Instruction = "Schreibe freundlich und natürlich." },
        new() { Id = "formell", Name = "Formell", Instruction = "Schreibe höflich und formell." },
        new() { Id = "knapp", Name = "Kurz", Instruction = "Fasse knapp, aber vollständig." },
        new() { Id = "technisch", Name = "Technisch", Instruction = "Bewahre Fachbegriffe, Code und Bezeichner exakt." },
    };
}

/// <summary>Ersetzt definierte Trigger in einem Durchlauf; eingefügter Text wird nicht erneut geprüft.</summary>
public static class SnippetExpander
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(100);

    public static string Expand(string text, IReadOnlyList<TextSnippet>? snippets)
    {
        if (string.IsNullOrEmpty(text) || snippets is null || snippets.Count == 0) return text;

        var valid = snippets
            .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Trigger) && !string.IsNullOrWhiteSpace(s.Expansion))
            .Select(s => (Trigger: s.Trigger.Trim(), Expansion: s.Expansion.Trim()))
            .OrderByDescending(s => s.Trigger.Length)
            .ToList();
        if (valid.Count == 0) return text;

        string alternatives = string.Join("|", valid.Select(s => Regex.Escape(s.Trigger).Replace(@"\ ", @"\s+")));
        string pattern = @"(?<![\p{L}\p{N}])(?:" + alternatives + @")(?![\p{L}\p{N}])";
        try
        {
            return Regex.Replace(text, pattern, match =>
            {
                string normalized = Regex.Replace(match.Value.Trim(), @"\s+", " ");
                var snippet = valid.FirstOrDefault(s => string.Equals(
                    Regex.Replace(s.Trigger, @"\s+", " "), normalized, StringComparison.OrdinalIgnoreCase));
                return snippet.Expansion ?? match.Value;
            }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return text; // Ein problematischer Trigger darf den erkannten Text nicht verlieren.
        }
    }
}
