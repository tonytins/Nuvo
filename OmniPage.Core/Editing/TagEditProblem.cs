namespace OmniPage.Core.Editing;

/// <summary>Why a tag edit was refused.</summary>
public enum TagEditProblem
{
    /// <summary>The new name can't be a tag's: it's empty, or isn't a letter followed by letters, digits, or <c>-</c>.</summary>
    InvalidName,

    /// <summary>The element's start tag isn't where the structure says, so the text has changed since it was read.</summary>
    TagNotFound,

    /// <summary>The element has no end tag of its own, so renaming it would change where it ends.</summary>
    NoEndTag,
}
