namespace Nuvo.Core.Editing;

/// <summary>Formatting was refused; the page is unchanged. The app turns <see cref="Problem"/> into words.</summary>
public sealed class FormatEditException(FormatEditProblem problem) : Exception(problem.ToString())
{
    /// <summary>Why it was refused.</summary>
    public FormatEditProblem Problem { get; } = problem;
}
