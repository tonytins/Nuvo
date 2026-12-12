namespace Nuvo.Core.Structure;

/// <summary>
/// What looks wrong in a page: in its markup, which browsers cope with but is worth knowing about, or, once it's
/// drawn, in how its text reads.
/// </summary>
public enum PageWarningKind
{
    /// <summary>An end tag with no start tag, such as a stray <c>&lt;/div&gt;</c>.</summary>
    NoStartTag,

    /// <summary>A start tag that's never closed, where HTML expects it to be.</summary>
    NotClosed,

    /// <summary>An end tag for an element that has none, such as <c>&lt;/br&gt;</c>.</summary>
    EndTagNotNeeded,

    /// <summary>An end tag where it isn't allowed.</summary>
    EndTagNotAllowed,

    /// <summary>Something else the reader noticed.</summary>
    Other,

    /// <summary>An element's text is too close in color to what's behind it, as it's drawn.</summary>
    LowContrast,

    /// <summary>An element's text is drawn smaller than people can easily read.</summary>
    SmallText,
}

/// <summary>Something that looks wrong in a page, and where.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Offset">Where it is in the text.</param>
/// <param name="Source">The markup it's about, such as <c>&lt;/i&gt;</c>, cut short when it's long.</param>
/// <param name="Amount">How far off it is, for a design warning: the contrast ratio, or the text's size in pixels.</param>
public sealed record PageWarning(PageWarningKind Kind, int Offset, string Source, double? Amount = null);
