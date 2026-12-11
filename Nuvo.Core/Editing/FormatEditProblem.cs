namespace Nuvo.Core.Editing;

/// <summary>Why formatting in the design view was refused.</summary>
public enum FormatEditProblem
{
    /// <summary>The selection doesn't start in the page's text.</summary>
    NotInText,

    /// <summary>Nothing is selected, and the caret isn't in an element that could be taken away.</summary>
    NothingSelected,

    /// <summary>There's no such element around the selection to take away, such as no link to remove.</summary>
    NotFormatted,

    /// <summary>The selection isn't in a block that can be changed so, such as a paragraph to align or make a list.</summary>
    NoBlock,
}
