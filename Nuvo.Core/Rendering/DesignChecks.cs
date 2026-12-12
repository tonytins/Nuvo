using System.Globalization;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Rendering;

/// <summary>
/// Design warnings, from how pgmk drew a page: text too close in color to what's behind it, and text too small to
/// read easily. Text over a background image isn't checked for contrast, since what shows through can't be told.
/// </summary>
/// <remarks>
/// Contrast is WCAG 2's ratio, which runs from 1, the same color, to 21, black on white, and its AA levels: 4.5 for
/// text, and 3 for large text, 24 pixels or more, or bold and 18.66 or more.
/// </remarks>
public static class DesignChecks
{
    /// <summary>The contrast text needs.</summary>
    public const double TextContrast = 4.5;

    /// <summary>The contrast large text needs.</summary>
    public const double LargeTextContrast = 3;

    /// <summary>The smallest size, in pixels, text can be without a warning.</summary>
    public const float SmallestSize = 12;

    /// <summary>
    /// What's wrong with how <paramref name="page"/>'s text is drawn: for each element whose own text is, its lowest
    /// contrast and its smallest size, in the order the elements are written. None from a map without looks.
    /// </summary>
    public static IReadOnlyList<PageWarning> Find(DrawnPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var tree = page.Tree;
        var structure = tree.Structure;
        // By element: the lowest contrast that's too low, and the smallest size that's too small.
        SortedDictionary<int, double> contrast = [];
        SortedDictionary<int, double> small = [];
        foreach (var look in page.Map.Looks ?? [])
        {
            // The map is another program's: a look that names no run, or says nothing usable, is passed over.
            if (look is null || tree.TextOf(look.Node) is null || look.Node >= tree.Nodes.Count
                || tree.Nodes[look.Node].Parent is not { } parent || tree.ElementOf(parent) is not { } element
                || element >= structure.Elements.Count || !float.IsFinite(look.Size) || look.Size <= 0)
                continue;

            if (look.Size < SmallestSize)
                small[element] = Math.Min(small.GetValueOrDefault(element, double.MaxValue), look.Size);

            if (look.Backdrop is null || ParseColor(look.Color) is not { } text || ParseColor(look.Backdrop) is not { } backdrop)
                continue;
            var ratio = Contrast(text, backdrop);
            if (ratio < Needed(look.Size, look.Bold))
                contrast[element] = Math.Min(contrast.GetValueOrDefault(element, double.MaxValue), ratio);
        }

        List<PageWarning> found = [];
        foreach (var (element, ratio) in contrast)
            found.Add(Warning(structure, PageWarningKind.LowContrast, element, ratio));
        foreach (var (element, size) in small)
            found.Add(Warning(structure, PageWarningKind.SmallText, element, size));
        return [.. found.OrderBy(warning => warning.Offset).ThenBy(warning => warning.Kind)];
    }

    /// <summary>The contrast text of <paramref name="size"/> pixels needs.</summary>
    public static double Needed(float size, bool bold) =>
        size >= 24 || (bold && size >= 18.66f) ? LargeTextContrast : TextContrast;

    /// <summary>WCAG 2's contrast ratio between two opaque colors, from 1 to 21.</summary>
    public static double Contrast((byte Red, byte Green, byte Blue) one, (byte Red, byte Green, byte Blue) other)
    {
        var a = Luminance(one);
        var b = Luminance(other);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Reads <c>#rrggbb</c>, as pgmk writes colors; anything else is <see langword="null"/>.</summary>
    public static (byte Red, byte Green, byte Blue)? ParseColor(string? text)
    {
        if (text is not { Length: 7 } || text[0] != '#'
            || !byte.TryParse(text.AsSpan(1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var red)
            || !byte.TryParse(text.AsSpan(3, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var green)
            || !byte.TryParse(text.AsSpan(5, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var blue))
            return null;
        return (red, green, blue);
    }

    // How bright a color is to the eye, as WCAG 2 works it out from sRGB.
    private static double Luminance((byte Red, byte Green, byte Blue) color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(color.Red) + 0.7152 * Linear(color.Green) + 0.0722 * Linear(color.Blue);
    }

    // A warning about the element at index, known by its tag, at its start tag.
    private static PageWarning Warning(PageStructure structure, PageWarningKind kind, int index, double amount)
    {
        var element = structure.Elements[index];
        return new PageWarning(kind, element.Start, "<" + element.Name + ">", amount);
    }
}
