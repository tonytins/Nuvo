namespace OmniPage.Core.Editing;

/// <summary>A tag edit was refused; the page is unchanged. The app turns <see cref="Problem"/> into words.</summary>
public sealed class TagEditException(TagEditProblem problem, string element, string name)
    : Exception($"{problem}: <{element}> to <{name}>")
{
    /// <summary>Why it was refused.</summary>
    public TagEditProblem Problem { get; } = problem;

    /// <summary>The element's tag name.</summary>
    public string Element { get; } = element;

    /// <summary>The name asked for.</summary>
    public string Name { get; } = name;
}
