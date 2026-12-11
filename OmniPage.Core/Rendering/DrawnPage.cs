namespace OmniPage.Core.Rendering;

/// <summary>A page as omnipage-render drew it: which element is where, by its map.</summary>
public sealed class DrawnPage(PageTree tree, PageMap map)
{
    public PageTree Tree { get; } = tree ?? throw new ArgumentNullException(nameof(tree));

    public PageMap Map { get; } = map ?? throw new ArgumentNullException(nameof(map));

    /// <summary>
    /// The innermost element drawn at <paramref name="x"/>, <paramref name="y"/> on the page, or
    /// <see langword="null"/>, as its index in <see cref="PageTree.Structure"/>. Of the elements whose boxes hold the
    /// point, it's the one written last: what's inside an element is written after it, and so is what's drawn over it.
    /// </summary>
    public int? ElementAt(float x, float y)
    {
        int? found = null;
        foreach (var box in Map.Boxes)
        {
            if (box.Width > 0 && box.Height > 0 && x >= box.X && x < box.X + box.Width && y >= box.Y && y < box.Y + box.Height
                && Tree.ElementOf(box.Node) is { } element && (found is null || element > found))
                found = element;
        }

        return found;
    }

    /// <summary>
    /// Where the element at <paramref name="element"/> in <see cref="PageTree.Structure"/> is drawn: around all its
    /// boxes, such as each line of a link. <see langword="null"/> when it isn't drawn.
    /// </summary>
    public PageArea? AreaOf(int element)
    {
        PageArea? area = null;
        foreach (var box in Map.Boxes)
        {
            if (Tree.ElementOf(box.Node) != element || (box.Width <= 0 && box.Height <= 0))
                continue;
            PageArea found = new(box.X, box.Y, box.Width, box.Height);
            area = area is { } known ? known.Union(found) : found;
        }

        return area;
    }
}

/// <summary>A rectangle on the page, in pixels from its top-left corner.</summary>
public readonly record struct PageArea(float X, float Y, float Width, float Height)
{
    public float Bottom => Y + Height;

    /// <summary>The rectangle around this one and <paramref name="other"/>.</summary>
    public PageArea Union(PageArea other)
    {
        var left = Math.Min(X, other.X);
        var top = Math.Min(Y, other.Y);
        return new(left, top, Math.Max(X + Width, other.X + other.Width) - left, Math.Max(Bottom, other.Bottom) - top);
    }
}
