using Avalonia;
using OmniPage.Core.Structure;

namespace OmniPage.Gui.Structure;

/// <summary>An element as the outline shows it: its tag, id, and classes, indented by its depth.</summary>
/// <param name="Label">Such as <c>div#main.header</c>.</param>
/// <param name="Indent">How far it's indented.</param>
public sealed record OutlineRow(string Label, Thickness Indent)
{
    /// <summary>How far each level is indented.</summary>
    public const double IndentPerLevel = 12;

    // The most classes a row shows; a long list says no more than the first few.
    private const int MaximumClasses = 3;

    /// <summary>The row for <paramref name="element"/>.</summary>
    public static OutlineRow For(PageElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var label = element.Name;
        if (element.Attribute("id") is { Length: > 0 } id)
            label += "#" + id;
        if (element.Attribute("class") is { } classes)
        {
            var names = classes.Split((char[])[' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries);
            label += string.Concat(names.Take(MaximumClasses).Select(name => "." + name));
            if (names.Length > MaximumClasses)
                label += "…";
        }

        return new OutlineRow(label, new Thickness(element.Depth * IndentPerLevel, 0, 0, 0));
    }
}
