using OmniPage.Core.Structure;

namespace OmniPage.Core.Editing;

/// <summary>
/// The text edits that set, add, and remove an element's attributes. Each changes only the characters it has to, so
/// everything else in the page, spacing, quoting, and case included, stays as written.
/// </summary>
/// <remarks>
/// Values are written exactly as given, character references and all, as the structure reads them; only a quote that
/// would end the value early is written as a reference, and only when switching quotes can't avoid it.
/// </remarks>
public static class AttributeEdits
{
    /// <summary>Sets <paramref name="attribute"/>'s value to <paramref name="value"/>.</summary>
    /// <returns>The edit, which is empty when the value is already that.</returns>
    /// <exception cref="AttributeEditException">The start tag isn't where <paramref name="element"/> says.</exception>
    public static TextEdit SetValue(string text, PageElement element, PageAttribute attribute, string value)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(value);
        CheckTag(text, element, attribute.Name);

        switch (attribute.Quote)
        {
            case AttributeQuote.NoValue:
                return value.Length == 0
                    ? new TextEdit(attribute.ValueStart, 0, "")
                    : new TextEdit(attribute.ValueStart, 0, "=" + Quoted(value, '"'));

            case AttributeQuote.None:
                return FitsUnquoted(value)
                    ? new TextEdit(attribute.ValueStart, attribute.ValueLength, value)
                    : new TextEdit(attribute.ValueStart, attribute.ValueLength, Quoted(value, '"'));

            default:
                var quote = attribute.Quote == AttributeQuote.Double ? '"' : '\'';
                var closed = HasClosingQuote(text, attribute, quote);
                // The value alone changes when it can keep its quotes; otherwise the quotes change with it.
                if (!value.Contains(quote, StringComparison.Ordinal) && closed)
                    return Unchanged(attribute, value) ? new TextEdit(attribute.ValueStart, 0, "") : new TextEdit(attribute.ValueStart, attribute.ValueLength, value);
                var start = attribute.ValueStart - 1;
                var end = attribute.ValueStart + attribute.ValueLength + (closed ? 1 : 0);
                return new TextEdit(start, end - start, Quoted(value, quote));
        }
    }

    /// <summary>Adds an attribute after the element's last one, or after its tag name when it has none.</summary>
    /// <exception cref="AttributeEditException">The name isn't one, the element already has it, or its start tag never closes.</exception>
    public static TextEdit Add(string text, PageElement element, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        if (!IsValidName(name))
            throw new AttributeEditException(AttributeEditProblem.InvalidName, element.Name, name);
        if (element.Attributes.Any(attribute => string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new AttributeEditException(AttributeEditProblem.AlreadyThere, element.Name, name);
        CheckTag(text, element, name);
        // An attribute can't go into a tag that never closes: whatever follows would become part of it.
        if (text[element.StartTagEnd - 1] != '>')
            throw new AttributeEditException(AttributeEditProblem.TagNotFound, element.Name, name);

        var at = element.Attributes.Count == 0 ? element.Start + 1 + element.Name.Length : End(text, element.Attributes[^1]);
        return new TextEdit(at, 0, $" {name}={Quoted(value, '"')}");
    }

    /// <summary>Removes an attribute, with the space before it, leaving the space after it as it was.</summary>
    /// <exception cref="AttributeEditException">The start tag isn't where <paramref name="element"/> says.</exception>
    public static TextEdit Remove(string text, PageElement element, PageAttribute attribute)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(attribute);
        CheckTag(text, element, attribute.Name);

        var tagNameEnd = element.Start + 1 + element.Name.Length;
        var start = attribute.NameStart;
        while (start > tagNameEnd && char.IsWhiteSpace(text[start - 1]))
            start--;
        return new TextEdit(start, End(text, attribute) - start, "");
    }

    /// <summary>
    /// Whether <paramref name="name"/> can be an attribute's name: not empty, and without spaces, quotes, <c>=</c>,
    /// <c>/</c>, <c>&gt;</c>, <c>&lt;</c>, or control characters, as HTML has it.
    /// </summary>
    public static bool IsValidName(string name) =>
        !string.IsNullOrEmpty(name)
        && !name.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character is '"' or '\'' or '=' or '/' or '>' or '<');

    // Where an attribute ends: past its closing quote, its value, or its name when it has no value.
    private static int End(string text, PageAttribute attribute) => attribute.Quote switch
    {
        AttributeQuote.NoValue => attribute.NameStart + attribute.Name.Length,
        AttributeQuote.None => attribute.ValueStart + attribute.ValueLength,
        AttributeQuote.Double => attribute.ValueStart + attribute.ValueLength + (HasClosingQuote(text, attribute, '"') ? 1 : 0),
        _ => attribute.ValueStart + attribute.ValueLength + (HasClosingQuote(text, attribute, '\'') ? 1 : 0),
    };

    private static bool HasClosingQuote(string text, PageAttribute attribute, char quote)
    {
        var at = attribute.ValueStart + attribute.ValueLength;
        return at < text.Length && text[at] == quote;
    }

    private static bool Unchanged(PageAttribute attribute, string value) => attribute.Value == value;

    // In the quote asked for, or the other one when the value has the first but not the second; with both, the
    // quote asked for, and that quote inside written as a reference.
    private static string Quoted(string value, char quote)
    {
        var other = quote == '"' ? '\'' : '"';
        if (!value.Contains(quote, StringComparison.Ordinal))
            return quote + value + quote;
        if (!value.Contains(other, StringComparison.Ordinal))
            return other + value + other;
        return quote + value.Replace(quote == '"' ? "\"" : "'", quote == '"' ? "&quot;" : "&#39;", StringComparison.Ordinal) + quote;
    }

    // An unquoted value can't be empty or hold spaces, quotes, '=', '<', '>', or '`'.
    private static bool FitsUnquoted(string value) =>
        value.Length > 0 && !value.Any(character => char.IsWhiteSpace(character) || character is '"' or '\'' or '=' or '<' or '>' or '`');

    // The structure's places are only used while the text still agrees with them.
    private static void CheckTag(string text, PageElement element, string attribute)
    {
        if (!StartTagIsAt(text, element))
            throw new AttributeEditException(AttributeEditProblem.TagNotFound, element.Name, attribute);
    }

    /// <summary>Whether <paramref name="text"/> has <paramref name="element"/>'s start tag where it says.</summary>
    internal static bool StartTagIsAt(string text, PageElement element) =>
        element.Start >= 0 && element.StartTagEnd <= text.Length && element.Start + 1 + element.Name.Length <= text.Length
        && text[element.Start] == '<'
        && string.Compare(text, element.Start + 1, element.Name, 0, element.Name.Length, StringComparison.OrdinalIgnoreCase) == 0;
}
