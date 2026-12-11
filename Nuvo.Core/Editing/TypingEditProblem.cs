namespace Nuvo.Core.Editing;

/// <summary>Why typing in the design view was refused.</summary>
public enum TypingEditProblem
{
    /// <summary>The caret isn't in the page's text, as in a tag, or in a script or style.</summary>
    NotInText,

    /// <summary>The key would join two blocks, such as two paragraphs, which the design view doesn't do yet.</summary>
    CrossesBlock,

    /// <summary>There's nothing before the caret, or after it, to delete.</summary>
    AtEdge,
}
