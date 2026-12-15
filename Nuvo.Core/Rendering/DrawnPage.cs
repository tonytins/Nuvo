namespace Nuvo.Core.Rendering;

/// <summary>A page as pgmk drew it: which element is where, by its map.</summary>
public sealed class DrawnPage(PageTree tree, PageMap map)
{
    // Worked out the first time they're needed.
    private MapPiece[]? sortedPieces;
    private int[]? stops;
    private Dictionary<MapPiece, int>? layerOfPiece;

    public PageTree Tree { get; } = tree ?? throw new ArgumentNullException(nameof(tree));

    public PageMap Map { get; } = map ?? throw new ArgumentNullException(nameof(map));

    /// <summary>
    /// The innermost element drawn at <paramref name="x"/>, <paramref name="y"/> on the page, or
    /// <see langword="null"/>, as its index in <see cref="PageTree.Structure"/>. Of the elements whose boxes hold the
    /// point, it's the one drawn last: pgmk lists what's inside an element after it, and what's drawn over it, such
    /// as a fixed bar written before the page's content, after what it's over.
    /// </summary>
    public int? ElementAt(float x, float y)
    {
        int? found = null;
        foreach (var box in Map.Boxes)
        {
            if (box.Width > 0 && box.Height > 0 && x >= box.X && x < box.X + box.Width && y >= box.Y && y < box.Y + box.Height
                && Tree.ElementOf(box.Node) is { } element)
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

    /// <summary>
    /// The place in the page's text nearest a click at <paramref name="x"/>, <paramref name="y"/>, on the line drawn
    /// there, or <see langword="null"/> when no line of text is drawn there, as between paragraphs. Where one layer is
    /// drawn over another, such as a header stuck over the page, it's a line of the one on top, never one under it.
    /// </summary>
    /// <remarks>Only what's in the picture can be clicked, since only its pieces say where each character went.</remarks>
    public int? PlaceAt(float x, float y) => PlaceAt(x, y, LayerAt(x, y));

    /// <summary>
    /// The place nearest <paramref name="x"/> on the line drawn at <paramref name="y"/>, in the same layer as the caret at
    /// <paramref name="caret"/>, even where another is over it: where Up and Down go.
    /// </summary>
    public int? PlaceBeside(int caret, float x, float y) =>
        PlaceAt(x, y, PieceAt(caret) is var (piece, _) ? LayerOf(piece) : null);

    private int? PlaceAt(float x, float y, int? layer)
    {
        MapPiece? nearest = null;
        var nearestDistance = float.PositiveInfinity;
        foreach (var piece in Map.Pieces)
        {
            if (!HasAdvances(piece) || y < piece.Y || y >= piece.Y + piece.Height || TextIn(piece) is null
                || (layer is { } wanted && LayerOf(piece) != wanted))
                continue;
            var distance = x < piece.X ? piece.X - x : Math.Max(0, x - (piece.X + piece.Width));
            if (distance < nearestDistance)
            {
                nearest = piece;
                nearestDistance = distance;
            }
        }

        if (nearest is null || TextIn(nearest) is not { } text)
            return null;
        // The boundary before the first character whose middle is past the click.
        var pen = nearest.X;
        var index = nearest.End;
        for (var at = nearest.Start; at < nearest.End; at++)
        {
            var advance = nearest.Advances[at - nearest.Start];
            if (advance > 0 && x < pen + advance / 2)
            {
                index = at;
                break;
            }

            pen += advance;
        }

        // Characters that aren't drawn, such as collapsed whitespace, share a boundary with the one before them; the
        // caret goes at the first, which is a stop.
        while (!IsStop(nearest, text, index) && index > nearest.Start)
            index--;
        return text.SourceOf(index);
    }

    /// <summary>
    /// Where the caret at <paramref name="place"/> in the page's text is drawn, or <see langword="null"/> when it isn't
    /// in drawn text, as in a tag. Where a line wraps, a place at the break is drawn at the start of the next line.
    /// </summary>
    public CaretPlace? CaretAt(int place)
    {
        if (PieceAt(place) is not var (piece, index))
            return null;
        if (!HasAdvances(piece))
            return new CaretPlace(piece.X, piece.Y, piece.Height, Exact: false);
        var x = piece.X;
        for (var at = piece.Start; at < index; at++)
            x += piece.Advances[at - piece.Start];
        return new CaretPlace(x, piece.Y, piece.Height, Exact: true);
    }

    /// <summary>
    /// The text drawn from <paramref name="start"/> to <paramref name="end"/> in the page's text, as a rectangle on
    /// each line; a selection that covers tags covers what's drawn between them. Only what's in the picture, and not under a box
    /// stuck over it.
    /// </summary>
    public IReadOnlyList<PageArea> AreasBetween(int start, int end)
    {
        List<PageArea> areas = [];
        if (end <= start)
            return areas;
        foreach (var piece in Map.Pieces)
        {
            if (!HasAdvances(piece) || TextIn(piece) is not { } text || text.End <= start || text.Start >= end)
                continue;
            var from = Math.Max(text.IndexOf(start), piece.Start);
            var to = Math.Min(text.IndexOf(end), piece.End);
            if (from >= to)
                continue;
            var left = piece.X;
            for (var at = piece.Start; at < from; at++)
                left += piece.Advances[at - piece.Start];
            var width = 0f;
            for (var at = from; at < to; at++)
                width += piece.Advances[at - piece.Start];
            PageArea area = new(left, piece.Y, width, piece.Height);
            if (width > 0 && !IsUnderStuck(LayerOf(piece), area))
                areas.Add(area);
        }

        return areas;
    }

    /// <summary>
    /// The caret's next place from <paramref name="place"/>, one character on in the text as it's drawn, skipping
    /// tags and what isn't drawn; or <see langword="null"/> at the page's first or last.
    /// </summary>
    /// <remarks>
    /// Where one element's text meets another's, as at <c>a&lt;b&gt;b</c>, the caret stops on either side of the tag,
    /// so text can be typed inside the element or outside it. Off the picture, where the map doesn't say which
    /// characters are drawn, it stops at every character.
    /// </remarks>
    public int? Step(int place, bool forward)
    {
        var stops = Stops();
        var index = Array.BinarySearch(stops, place);
        if (forward)
        {
            var next = index >= 0 ? index + 1 : ~index;
            return next < stops.Length ? stops[next] : null;
        }

        var previous = index >= 0 ? index - 1 : ~index - 1;
        return previous >= 0 ? stops[previous] : null;
    }

    /// <summary>
    /// The first or, with <paramref name="end"/>, the last place on the line the caret at <paramref name="place"/> is
    /// drawn on, or <see langword="null"/> when it isn't drawn.
    /// </summary>
    public int? LineEdge(int place, bool end)
    {
        if (PieceAt(place) is not var (piece, _))
            return null;
        var pieces = SortedPieces();
        var at = Array.IndexOf(pieces, piece);
        // A line is the pieces written one after another at the same height.
        var step = end ? 1 : -1;
        while (at + step >= 0 && at + step < pieces.Length && pieces[at + step].Y == piece.Y
               && LayerOf(pieces[at + step]) == LayerOf(piece) && TextIn(pieces[at + step]) is not null)
            at += step;
        var edge = pieces[at];
        if (TextIn(edge) is not { } text)
            return null;
        if (!end)
            return text.SourceOf(edge.Start);
        var index = edge.End;
        while (index > edge.Start && !IsStop(edge, text, index))
            index--;
        return text.SourceOf(index);
    }

    /// <summary>
    /// The middle of the line drawn above or, with <paramref name="down"/>, below the caret at
    /// <paramref name="place"/>, in pixels from the page's top, whether it's in the picture or not; or
    /// <see langword="null"/> when there's none, or the caret isn't drawn. The lines of what's drawn over it or under
    /// it, such as a header stuck to the top, aren't beside it.
    /// </summary>
    public float? LineBeside(int place, bool down)
    {
        if (PieceAt(place) is not var (piece, _))
            return null;
        MapPiece? nearest = null;
        foreach (var other in Map.Pieces)
        {
            var beside = down ? other.Y >= piece.Y + piece.Height - 0.5f : other.Y + other.Height <= piece.Y + 0.5f;
            if (!beside || TextIn(other) is null || LayerOf(other) != LayerOf(piece))
                continue;
            if (nearest is null || (down ? other.Y < nearest.Y : other.Y > nearest.Y))
                nearest = other;
        }

        return nearest is null ? null : nearest.Y + nearest.Height / 2;
    }

    /// <summary>
    /// The layer, in <see cref="PageMap.Layers"/>, that the text at <paramref name="place"/> is drawn in; the first when
    /// the map doesn't say, or the text isn't drawn.
    /// </summary>
    public int LayerOfText(int place) => PieceAt(place) is var (piece, _) ? LayerOf(piece) : 0;

    /// <summary>The layer the element at <paramref name="element"/> is drawn in, as <see cref="LayerOfText"/> has it.</summary>
    public int LayerOfElement(int element)
    {
        var layers = Map.Layers ?? [];
        for (var at = 0; at < layers.Count; at++)
        {
            if (RangeOf(layers[at]?.Boxes, Map.Boxes.Count) is not { } boxes)
                continue;
            for (var index = boxes.Start; index < boxes.End; index++)
            {
                if (Tree.ElementOf(Map.Boxes[index].Node) == element)
                    return at;
            }
        }

        return 0;
    }

    /// <summary>
    /// How much of the top of what shows is under boxes stuck there once the page is scrolled to show
    /// <paramref name="x"/>, <paramref name="y"/> in <paramref name="layer"/>, so that can be scrolled clear of them.
    /// None for what's drawn over them, above where they start sticking, or beside them.
    /// </summary>
    /// <param name="most">A box that covers more than this, such as a tall sidebar, isn't counted.</param>
    public float StuckOver(int layer, float x, float y, float most)
    {
        var covered = 0f;
        foreach (var (box, sticky) in StickyOver(layer))
        {
            var reach = sticky.Top + box.Height;
            if (sticky.Y < y && x >= box.X && x < box.X + box.Width && reach <= most)
                covered = Math.Max(covered, reach);
        }

        return covered;
    }

    /// <summary>
    /// Whether a box that sticks is drawn over <paramref name="area"/> in <paramref name="layer"/>, so a caret or a
    /// selection there isn't drawn over that box.
    /// </summary>
    public bool IsUnderStuck(int layer, PageArea area)
    {
        var middle = area.Y + area.Height / 2;
        return StickyOver(layer).Any(over => middle >= over.Box.Y && middle < over.Box.Y + over.Box.Height
            && area.X >= over.Box.X && area.X + area.Width <= over.Box.X + over.Box.Width);
    }

    // The boxes that stick, drawn over a layer. A layer's first box is the one that sticks; the rest are inside it.
    private IEnumerable<(MapBox Box, MapSticky Sticky)> StickyOver(int layer)
    {
        var layers = Map.Layers ?? [];
        for (var at = layer + 1; at < layers.Count; at++)
        {
            if (layers[at] is { Sticky: { } sticky } over && RangeOf(over.Boxes, Map.Boxes.Count) is { } boxes && boxes.Start < boxes.End)
                yield return (Map.Boxes[boxes.Start], sticky);
        }
    }

    // The layer drawn last with a box at a point, or null when no box is there or the page is one layer.
    private int? LayerAt(float x, float y)
    {
        var layers = Map.Layers ?? [];
        for (var at = layers.Count - 1; at >= 0; at--)
        {
            if (RangeOf(layers[at]?.Boxes, Map.Boxes.Count) is not { } boxes)
                continue;
            for (var index = boxes.Start; index < boxes.End; index++)
            {
                var box = Map.Boxes[index];
                if (x >= box.X && x < box.X + box.Width && y >= box.Y && y < box.Y + box.Height)
                    return at;
            }
        }

        return null;
    }

    // The layer a piece is in; the first when the map doesn't say.
    private int LayerOf(MapPiece piece)
    {
        if (Map.Layers is null)
            return 0;
        layerOfPiece ??= PieceLayers();
        return layerOfPiece.GetValueOrDefault(piece);
    }

    private Dictionary<MapPiece, int> PieceLayers()
    {
        Dictionary<MapPiece, int> found = new(ReferenceEqualityComparer.Instance);
        var layers = Map.Layers ?? [];
        for (var at = 0; at < layers.Count; at++)
        {
            if (RangeOf(layers[at]?.Pieces, Map.Pieces.Count) is not { } pieces)
                continue;
            for (var index = pieces.Start; index < pieces.End; index++)
                found[Map.Pieces[index]] = at;
        }

        return found;
    }

    // The map is another program's, so a range that isn't one, or reaches past the list, is passed over.
    private static (int Start, int End)? RangeOf(IReadOnlyList<int>? range, int count) =>
        range is [var start, var end] && start >= 0 && start <= end && end <= count ? (start, end) : null;

    // The run a piece is of, when the piece is one of its characters; the map is another program's, so a piece that
    // names characters the run hasn't is passed over rather than trusted.
    private DrawnText? TextIn(MapPiece piece) =>
        Tree.TextOf(piece.Node) is { } text && piece.Start >= 0 && piece.Start <= piece.End && piece.End <= text.Text.Length ? text : null;

    // JSON without the field gives null, whatever the type says.
    private static bool HasAdvances(MapPiece piece) =>
        piece.End > piece.Start && piece.Advances is { Count: var count } && count == piece.End - piece.Start;

    // Whether the caret can stand at index in piece: not inside a surrogate pair, and, where the map says how far each
    // character moves the pen, just after a character that's drawn, or at the line's start.
    private static bool IsStop(MapPiece piece, DrawnText text, int index)
    {
        if (index < piece.Start || index > piece.End)
            return false;
        if (index > 0 && index < text.Text.Length && char.IsHighSurrogate(text.Text[index - 1]) && char.IsLowSurrogate(text.Text[index]))
            return false;
        if (!HasAdvances(piece) || index == piece.Start)
            return true;
        return piece.Advances[index - 1 - piece.Start] > 0 || char.IsLowSurrogate(text.Text[index - 1]);
    }

    // The piece the caret at place is drawn in, and its index in the run: the one it's inside, or, at a line's end,
    // the one it ends; pieces in the picture first.
    private (MapPiece Piece, int Index)? PieceAt(int place)
    {
        (MapPiece, int)? ending = null;
        (MapPiece, int)? inside = null;
        foreach (var piece in Map.Pieces)
        {
            if (TextIn(piece) is not { } text || place < text.Start || place > text.End)
                continue;
            var index = text.IndexOf(place);
            if (index < piece.Start || index > piece.End)
                continue;
            if (index < piece.End)
            {
                if (inside is null || (HasAdvances(piece) && !HasAdvances(inside.Value.Item1)))
                    inside = (piece, index);
            }
            else if (ending is null || (HasAdvances(piece) && !HasAdvances(ending.Value.Item1)))
            {
                ending = (piece, index);
            }
        }

        return inside ?? ending;
    }

    // The pieces in the order they're written.
    private MapPiece[] SortedPieces() =>
        sortedPieces ??= [.. Map.Pieces.OrderBy(piece => piece.Node).ThenBy(piece => piece.Start)];

    // Every place the caret can stand, in order.
    private int[] Stops()
    {
        if (stops is not null)
            return stops;
        SortedSet<int> found = [];
        foreach (var piece in SortedPieces())
        {
            if (TextIn(piece) is not { } text)
                continue;
            for (var index = piece.Start; index <= piece.End; index++)
            {
                if (IsStop(piece, text, index))
                    found.Add(text.SourceOf(index));
            }
        }

        return stops = [.. found];
    }
}

/// <summary>Where a caret is drawn: a line <see cref="Height"/> tall from <see cref="X"/>, <see cref="Y"/> on the page.</summary>
/// <param name="Exact">
/// Whether <see cref="X"/> is where the caret is; for a line outside the picture, the map says only where the line is.
/// </param>
public readonly record struct CaretPlace(float X, float Y, float Height, bool Exact);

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
