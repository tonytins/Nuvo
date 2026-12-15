using System.Text;

namespace Nuvo.Core.Styles;

/// <summary>A property and its value, as written.</summary>
public sealed record CssDeclaration(string Property, string Value, bool Important);

/// <summary>A rule: its selectors as written, the ones Nuvo reads, and its declarations.</summary>
public sealed record CssRule(string SelectorText, IReadOnlyList<CssSelector> Selectors, IReadOnlyList<CssDeclaration> Declarations);

/// <summary>
/// Reads CSS as pgmk does (PageMake's <c>StyleSheet</c>), so the Styles group lists what the design view applies:
/// what can't be read is skipped, never refused; a selector list with a selector that can't be matched is dropped
/// whole, as browsers drop it; <c>@media</c> rules apply when they may be for a screen in the page's look; other at-rules are skipped.
/// Unlike pgmk, it keeps declarations as written, shorthands and all, since they're shown, not applied.
/// </summary>
public static class CssRules
{
    /// <summary>The rules in <paramref name="css"/> for a page in <paramref name="colorScheme"/>, in the order they're written.</summary>
    public static IReadOnlyList<CssRule> Read(string css, ColorScheme colorScheme)
    {
        ArgumentNullException.ThrowIfNull(css);
        var text = WithoutComments(css);
        List<CssRule> rules = [];
        var at = 0;
        while (true)
        {
            while (at < text.Length && IsWhitespace(text[at]))
                at++;
            if (at >= text.Length)
                break;
            // The end of an @media block that applies, or a stray brace.
            if (text[at] == '}')
            {
                at++;
                continue;
            }

            if (text[at] == '@')
            {
                if (Find(text, at, "{;") is not { } stop)
                    break;
                var prelude = text[at..stop].ToLowerInvariant();
                at = stop + 1;
                // An @media block that applies is read on as if its braces weren't there; others are skipped.
                if (text[stop] == '{' && !(prelude.StartsWith("@media", StringComparison.Ordinal) && IsForScreens(prelude[6..], colorScheme)))
                    at = EndOfBlock(text, at);
                continue;
            }

            if (Find(text, at, "{") is not { } open)
                break;
            var selectorText = text[at..open].Trim();
            var close = EndOfBlock(text, open + 1);
            var body = text[(open + 1)..Math.Max(open + 1, close - 1)];
            at = close;
            var parts = Split(selectorText, ',');
            List<CssSelector> selectors = [.. parts.Select(CssSelector.Read).OfType<CssSelector>()];
            if (selectors.Count == 0 || selectors.Count != parts.Count)
                continue;
            var declarations = Declarations(body);
            if (declarations.Count > 0)
                rules.Add(new CssRule(selectorText, selectors, declarations));
        }

        return rules;
    }

    /// <summary>The declarations in a block, such as a rule's or a <c>style</c> attribute's; one that can't be read is skipped.</summary>
    public static IReadOnlyList<CssDeclaration> Declarations(string block)
    {
        ArgumentNullException.ThrowIfNull(block);
        List<CssDeclaration> declarations = [];
        foreach (var part in Split(block, ';'))
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
                continue;
            var property = part[..colon].Trim().ToLowerInvariant();
            var value = part[(colon + 1)..].Trim();
            var important = false;
            var bang = value.LastIndexOf('!');
            if (bang >= 0 && value[(bang + 1)..].Trim().Equals("important", StringComparison.OrdinalIgnoreCase))
            {
                important = true;
                value = value[..bang].Trim();
            }

            if (property.Length > 0 && value.Length > 0)
                declarations.Add(new CssDeclaration(property, value, important));
        }

        return declarations;
    }

    /// <summary>
    /// Whether a media query list, such as <c>screen and (min-width: 600px)</c>, may be for a screen in the
    /// look given. Only a type such as <c>print</c>, or a <c>prefers-color-scheme</c> for the other look, rules a query
    /// out; other features aren't checked.
    /// </summary>
    public static bool IsForScreens(string query, ColorScheme colorScheme)
    {
        ArgumentNullException.ThrowIfNull(query);
        var queries = query.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (queries.Length == 0)
            return true;
        return queries.Any(part =>
        {
            var words = part.ToLowerInvariant().Split([' ', '\t', '\n', '\f', '\r', '(', ')', ':'], StringSplitOptions.RemoveEmptyEntries);
            if (words.FirstOrDefault() == "not")
                return false;
            var type = words.FirstOrDefault() == "only" ? words.Skip(1).FirstOrDefault() : words.FirstOrDefault();
            return (type is null or "screen" or "all" or "and" || part.StartsWith('(')) && Suits(words, colorScheme);
        });
    }

    // Whether a query's words may ask for the look given. One joined with "or", or with a "not" inside, may apply in
    // either look, so it isn't ruled out.
    private static bool Suits(string[] words, ColorScheme colorScheme)
    {
        if (words.Contains("or") || words.Contains("not"))
            return true;
        var look = colorScheme == ColorScheme.Dark ? "dark" : "light";
        // Without a value, the feature asks only whether there's a look at all.
        return !words.Where((word, at) => word == "prefers-color-scheme"
            && words.ElementAtOrDefault(at + 1) is { } value && value != "and" && value != look).Any();
    }

    internal static bool IsWhitespace(char character) => character is ' ' or '\t' or '\n' or '\f' or '\r';

    // Each comment becomes a space, so it can't join what's either side of it; quoted text is kept as it is.
    private static string WithoutComments(string css)
    {
        var result = new StringBuilder(css.Length);
        char? quote = null;
        for (var at = 0; at < css.Length; at++)
        {
            var character = css[at];
            if (quote is { } open)
            {
                result.Append(character);
                if (character == '\\' && at + 1 < css.Length)
                    result.Append(css[++at]);
                else if (character == open)
                    quote = null;
            }
            else if (character == '/' && at + 1 < css.Length && css[at + 1] == '*')
            {
                var end = css.IndexOf("*/", at + 2, StringComparison.Ordinal);
                result.Append(' ');
                at = end < 0 ? css.Length : end + 1;
            }
            else
            {
                if (character is '"' or '\'')
                    quote = character;
                result.Append(character);
            }
        }

        return result.ToString();
    }

    // The first of stops at or after from, outside quotes, or null.
    private static int? Find(string text, int from, string stops)
    {
        char? quote = null;
        for (var at = from; at < text.Length; at++)
        {
            var character = text[at];
            if (quote is { } open)
            {
                if (character == '\\')
                    at++;
                else if (character == open)
                    quote = null;
            }
            else if (stops.Contains(character, StringComparison.Ordinal))
            {
                return at;
            }
            else if (character is '"' or '\'')
            {
                quote = character;
            }
        }

        return null;
    }

    // Just past the } closing a block whose { is just before from, counting nested blocks; the end when it's never closed.
    private static int EndOfBlock(string text, int from)
    {
        var depth = 1;
        char? quote = null;
        for (var at = from; at < text.Length; at++)
        {
            var character = text[at];
            if (quote is { } open)
            {
                if (character == '\\')
                    at++;
                else if (character == open)
                    quote = null;
            }
            else if (character == '{')
            {
                depth++;
            }
            else if (character == '}' && --depth == 0)
            {
                return at + 1;
            }
            else if (character is '"' or '\'')
            {
                quote = character;
            }
        }

        return text.Length;
    }

    // Text split on separator outside quotes and parentheses, each part trimmed, empty ones left out.
    private static List<string> Split(string text, char separator)
    {
        List<string> parts = [];
        var start = 0;
        var depth = 0;
        char? quote = null;
        for (var at = 0; at < text.Length; at++)
        {
            var character = text[at];
            if (quote is { } open)
            {
                if (character == '\\')
                    at++;
                else if (character == open)
                    quote = null;
            }
            else if (character is '"' or '\'')
            {
                quote = character;
            }
            else if (character == '(')
            {
                depth++;
            }
            else if (character == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (character == separator && depth == 0)
            {
                parts.Add(text[start..at]);
                start = at + 1;
            }
        }

        parts.Add(text[start..]);
        return [.. parts.Select(part => part.Trim()).Where(part => part.Length > 0)];
    }
}
