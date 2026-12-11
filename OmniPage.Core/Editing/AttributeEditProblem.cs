namespace OmniPage.Core.Editing;

/// <summary>Why an attribute edit was refused.</summary>
public enum AttributeEditProblem
{
    /// <summary>The name can't be an attribute's: it's empty, or has a space, a quote, <c>=</c>, <c>/</c>, or <c>&gt;</c> in it.</summary>
    InvalidName,

    /// <summary>The element already has an attribute of that name.</summary>
    AlreadyThere,

    /// <summary>The element's start tag isn't what the structure says, or never closes, so where to write is unknown.</summary>
    TagNotFound,
}
