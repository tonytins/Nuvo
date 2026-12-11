using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Nuvo.Gui.Panels;

/// <summary>
/// <see cref="PanelGroup"/>s stacked one above another, after Dreamweaver MX's panel column. Open groups share the
/// height by their weights, and a minimized one shrinks to its title row. With every group minimized, only the title
/// rows are left, at the top; hiding the whole stack is its edge tab's job, not the groups'.
/// </summary>
/// <remarks>
/// The groups are fixed: they can't be dragged, reordered, or moved to another stack. The edge between two open groups
/// can be dragged to share the height differently; the share isn't kept between runs.
/// </remarks>
public sealed class PanelStack : Grid
{
    /// <summary>How tall an open group's content stays, at least, when an edge is dragged against it.</summary>
    internal const double MinimumBody = 40;

    // The drag under way: the groups either side of the edge, their heights as it began, and where it began.
    private (PanelGroup Above, PanelGroup Below, double AboveHeight, double BelowHeight, double From)? drag;

    public PanelStack()
    {
        Children.CollectionChanged += OnChildrenChanged;
    }

    /// <summary>The groups, top to bottom.</summary>
    public IEnumerable<PanelGroup> Groups => Children.OfType<PanelGroup>();

    private void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var group in e.OldItems?.OfType<PanelGroup>() ?? [])
        {
            group.PropertyChanged -= OnGroupChanged;
            group.Grip.PointerPressed -= OnGripPressed;
            group.Grip.PointerMoved -= OnGripMoved;
            group.Grip.PointerReleased -= OnGripReleased;
            group.Grip.PointerCaptureLost -= OnGripLost;
        }

        foreach (var group in e.NewItems?.OfType<PanelGroup>() ?? [])
        {
            group.PropertyChanged += OnGroupChanged;
            group.Grip.PointerPressed += OnGripPressed;
            group.Grip.PointerMoved += OnGripMoved;
            group.Grip.PointerReleased += OnGripReleased;
            group.Grip.PointerCaptureLost += OnGripLost;
        }

        ShowGroups();
    }

    private void OnGroupChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == PanelGroup.IsOpenProperty || e.Property == PanelGroup.WeightProperty)
            ShowGroups();
    }

    // One row a child, in order. Anything that isn't a group is always open, at a weight of one.
    private void ShowGroups()
    {
        // The rows are kept and only their heights change: a Grid given new rows in place of the old ones laid a
        // minimized group out at no height at all.
        while (RowDefinitions.Count > Children.Count)
            RowDefinitions.RemoveAt(RowDefinitions.Count - 1);
        while (RowDefinitions.Count < Children.Count)
            RowDefinitions.Add(new RowDefinition());
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            RowDefinitions[i].Height = child switch
            {
                PanelGroup { IsOpen: false } => GridLength.Auto,
                PanelGroup group => new GridLength(group.Weight, GridUnitType.Star),
                _ => GridLength.Star,
            };
            SetRow(child, i);
        }

        foreach (var group in Groups)
            group.Grip.IsVisible = Sides(group) is not null;
    }

    // The open groups an edge sizes: the nearest above the group whose top it's on, and the nearest from that group
    // down, which may be the group itself. Null when either side has none, as at the top, so there's nothing to size.
    internal (PanelGroup Above, PanelGroup Below)? Sides(PanelGroup group)
    {
        var groups = Groups.ToList();
        var index = groups.IndexOf(group);
        if (index <= 0)
            return null;
        var above = groups.Take(index).LastOrDefault(other => other.IsOpen);
        var below = groups.Skip(index).FirstOrDefault(other => other.IsOpen);
        return above is not null && below is not null ? (above, below) : null;
    }

    /// <summary>
    /// Moves the edge on <paramref name="group"/>'s top by <paramref name="by"/> pixels, down when positive, from where it
    /// lay at <paramref name="aboveHeight"/> and <paramref name="belowHeight"/>: the open groups either side change
    /// height, each keeping its title row and <see cref="MinimumBody"/>, and the rest keep theirs.
    /// </summary>
    internal void MoveEdge(PanelGroup group, double by, double aboveHeight, double belowHeight)
    {
        if (Sides(group) is not var (above, below) || !double.IsFinite(by))
            return;
        // Every open group's weight becomes its height, so sizing two leaves the others where they are.
        foreach (var open in Groups.Where(other => other.IsOpen && other != above && other != below))
        {
            if (open.Bounds.Height > 0)
                open.Weight = open.Bounds.Height;
        }

        var total = aboveHeight + belowHeight;
        var aboveLeast = above.TitleButton.Bounds.Height + MinimumBody;
        var belowLeast = below.TitleButton.Bounds.Height + MinimumBody;
        // Too little room for both minimums: leave them as they are rather than squeeze one out.
        if (total < aboveLeast + belowLeast)
            return;
        var newAbove = Math.Clamp(aboveHeight + by, aboveLeast, total - belowLeast);
        above.Weight = newAbove;
        below.Weight = total - newAbove;
    }

    private void OnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border grip || Groups.FirstOrDefault(group => group.Grip == grip) is not { } group
            || Sides(group) is not var (above, below) || !e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            return;
        drag = (above, below, above.Bounds.Height, below.Bounds.Height, e.GetPosition(this).Y);
        e.Pointer.Capture(grip);
        e.Handled = true;
    }

    private void OnGripMoved(object? sender, PointerEventArgs e)
    {
        if (drag is not { } dragging || sender is not Border grip || Groups.FirstOrDefault(group => group.Grip == grip) is not { } group)
            return;
        MoveEdge(group, e.GetPosition(this).Y - dragging.From, dragging.AboveHeight, dragging.BelowHeight);
        e.Handled = true;
    }

    private void OnGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (drag is null)
            return;
        drag = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnGripLost(object? sender, PointerCaptureLostEventArgs e) => drag = null;
}
