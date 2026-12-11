namespace OmniPage.Core.Structure;

/// <summary>What looks wrong in a page's markup. Browsers cope with all of it; it's worth knowing about.</summary>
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
}

/// <summary>Something that looks wrong in a page's markup, and where.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Offset">Where it is in the text.</param>
/// <param name="Source">The markup it's about, such as <c>&lt;/i&gt;</c>, cut short when it's long.</param>
public sealed record PageWarning(PageWarningKind Kind, int Offset, string Source);
