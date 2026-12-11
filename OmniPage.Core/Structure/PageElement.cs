namespace OmniPage.Core.Structure;

/// <summary>
/// An element as it's written in the page's text. <see cref="Start"/> to <see cref="End"/> covers it whole, from its
/// start tag to its end tag, or, where the end tag is left out, as HTML allows for <c>li</c>, <c>td</c>, and <c>p</c>,
/// to the end of its content.
/// </summary>
/// <param name="Name">The tag's name, in lower case.</param>
/// <param name="Depth">How many elements it's inside.</param>
/// <param name="Start">Where its start tag begins: the <c>&lt;</c>.</param>
/// <param name="StartTagEnd">Just past its start tag's <c>&gt;</c>, or the text's end when there's none.</param>
/// <param name="End">Just past the element: past its end tag's <c>&gt;</c>, or past its content when it has none.</param>
/// <param name="HasEndTag">Whether it ends with an end tag of its own.</param>
/// <param name="Attributes">Its attributes, in the order they're written.</param>
public sealed record PageElement(
    string Name,
    int Depth,
    int Start,
    int StartTagEnd,
    int End,
    bool HasEndTag,
    IReadOnlyList<PageAttribute> Attributes)
{
    /// <summary>The value of the first attribute with this name, ignoring case, or <see langword="null"/>.</summary>
    public string? Attribute(string name) =>
        Attributes.FirstOrDefault(attribute => string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;

    /// <summary>Whether <paramref name="offset"/> falls inside the element.</summary>
    public bool Contains(int offset) => offset >= Start && offset < End;
}
