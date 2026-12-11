namespace Nuvo.Core.Editing;

/// <summary>Typing was refused; the page is unchanged. The app turns <see cref="Problem"/> into words.</summary>
public sealed class TypingEditException(TypingEditProblem problem) : Exception(problem.ToString())
{
    /// <summary>Why it was refused.</summary>
    public TypingEditProblem Problem { get; } = problem;
}
