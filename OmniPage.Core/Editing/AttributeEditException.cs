namespace OmniPage.Core.Editing;

/// <summary>An attribute edit was refused; the page is unchanged. The app turns <see cref="Problem"/> into words.</summary>
public sealed class AttributeEditException(AttributeEditProblem problem, string element, string attribute)
    : Exception($"{problem}: {attribute} on <{element}>")
{
    /// <summary>Why it was refused.</summary>
    public AttributeEditProblem Problem { get; } = problem;

    /// <summary>The element's tag name.</summary>
    public string Element { get; } = element;

    /// <summary>The attribute's name, as asked for.</summary>
    public string Attribute { get; } = attribute;
}
