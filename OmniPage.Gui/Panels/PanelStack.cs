using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;

namespace OmniPage.Gui.Panels;

/// <summary>
/// <see cref="PanelGroup"/>s stacked one above another, after Dreamweaver MX's panel column. Open groups share the
/// height by their weights, and a minimized one shrinks to its title row. With every group minimized, only the title
/// rows are left, at the top; hiding the whole stack is its edge tab's job, not the groups'.
/// </summary>
/// <remarks>The groups are fixed: they can't be dragged, reordered, or moved to another stack.</remarks>
public sealed class PanelStack : Grid
{
    public PanelStack()
    {
        Children.CollectionChanged += OnChildrenChanged;
    }

    /// <summary>The groups, top to bottom.</summary>
    public IEnumerable<PanelGroup> Groups => Children.OfType<PanelGroup>();

    private void OnChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var group in e.OldItems?.OfType<PanelGroup>() ?? [])
            group.PropertyChanged -= OnGroupChanged;
        foreach (var group in e.NewItems?.OfType<PanelGroup>() ?? [])
            group.PropertyChanged += OnGroupChanged;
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
    }
}
