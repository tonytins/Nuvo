using Avalonia;
using OmniPage.Core.Structure;

namespace OmniPage.Gui.Design;

/// <summary>Which element is drawn at a point, found from the elements' rectangles, outermost first.</summary>
public static class DesignHitTest
{
    /// <summary>
    /// The innermost element whose rectangle holds <paramref name="point"/>, or <see langword="null"/>. An element
    /// that isn't drawn, such as <c>head</c>, is looked through to what's inside it; of siblings, the one written
    /// later wins, since it's drawn on top.
    /// </summary>
    /// <param name="rectangleOf">An element's rectangle, by its index, or <see langword="null"/> when it isn't drawn.</param>
    public static int? Find(PageStructure structure, Func<int, Rect?> rectangleOf, Point point)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(rectangleOf);
        int? found = null;
        var level = structure.ChildrenOf(null);
        var pending = new Stack<int>();
        while (true)
        {
            int? hit = null;
            foreach (var index in level)
                pending.Push(index);
            while (pending.TryPop(out var index))
            {
                if (rectangleOf(index) is not { } rectangle)
                {
                    foreach (var inside in structure.ChildrenOf(index))
                        pending.Push(inside);
                }
                else if (rectangle.Contains(point) && (hit is null || index > hit))
                {
                    hit = index;
                }
            }

            if (hit is not { } deeper)
                return found;
            found = deeper;
            level = structure.ChildrenOf(deeper);
        }
    }
}
