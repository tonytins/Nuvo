using OmniPage.Core.Structure;

namespace OmniPage.Core.Editing;

/// <summary>
/// The text edits that change an element's tag, such as a paragraph into a heading. Only the names in its start and
/// end tags change; its attributes, its content, and the spacing inside its tags stay as written.
/// </summary>
public static class TagEdits
{
    /// <summary>Renames <paramref name="element"/> to <paramref name="name"/>, in its start tag and its end tag.</summary>
    /// <returns>
    /// One edit, from the start tag's name to the end tag's, so one Undo takes it back; it's empty when the name is
    /// already that. The name is written in upper case when the element's was, and in lower case otherwise.
    /// </returns>
    /// <exception cref="TagEditException">
    /// The name isn't a tag's, the start tag isn't where <paramref name="element"/> says, or the element has no end
    /// tag of its own. An element whose end tag is left out ends where HTML's rules for its name say, so a new name
    /// would move its end.
    /// </exception>
    public static TextEdit Rename(string text, PageElement element, string name)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(name);
        if (!IsValidName(name))
            throw new TagEditException(TagEditProblem.InvalidName, element.Name, name);
        if (!AttributeEdits.StartTagIsAt(text, element))
            throw new TagEditException(TagEditProblem.TagNotFound, element.Name, name);
        if (!element.HasEndTag || EndTagStart(text, element) is not { } endTag)
            throw new TagEditException(TagEditProblem.NoEndTag, element.Name, name);

        var startName = element.Start + 1;
        var endName = endTag + 2;
        var written = text.Substring(startName, element.Name.Length);
        var renamed = IsUpperCase(written) ? name.ToUpperInvariant() : name.ToLowerInvariant();
        if (string.Equals(written, renamed, StringComparison.Ordinal)
            && string.Equals(text.Substring(endName, element.Name.Length), renamed, StringComparison.Ordinal))
            return new TextEdit(startName, 0, "");

        var between = text.AsSpan(startName + element.Name.Length, endName - startName - element.Name.Length);
        return new TextEdit(startName, endName + element.Name.Length - startName, string.Concat(renamed, between, renamed));
    }

    /// <summary>Whether <paramref name="name"/> can be a tag's name: a letter, then letters, digits, or <c>-</c>.</summary>
    public static bool IsValidName(string name) =>
        !string.IsNullOrEmpty(name) && char.IsAsciiLetter(name[0])
        && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    // Where the element's own end tag begins, checked against the text: the element ends just past it, and it reads
    // "</name", any spaces, then ">". Null when it doesn't.
    private static int? EndTagStart(string text, PageElement element)
    {
        if (element.End > text.Length || element.End <= element.StartTagEnd || text[element.End - 1] != '>')
            return null;
        var at = text.LastIndexOf('<', element.End - 1, element.End - element.StartTagEnd);
        if (at < element.StartTagEnd || at + 2 + element.Name.Length > element.End - 1 || text[at + 1] != '/'
            || string.Compare(text, at + 2, element.Name, 0, element.Name.Length, StringComparison.OrdinalIgnoreCase) != 0)
            return null;
        for (var i = at + 2 + element.Name.Length; i < element.End - 1; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
                return null;
        }

        return at;
    }

    private static bool IsUpperCase(string name) => name.Any(char.IsAsciiLetter) && !name.Any(char.IsAsciiLetterLower);
}
