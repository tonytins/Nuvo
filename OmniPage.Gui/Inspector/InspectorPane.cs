using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using OmniPage.Core.Structure;

namespace OmniPage.Gui.Inspector;

/// <summary>
/// The chosen element's attributes, after Roundhouse's inspector: each can be set, removed, or added. The pane only
/// asks; the window makes each change to the page's text, through <see cref="SetAttribute"/>, <see cref="AddAttribute"/>, and
/// <see cref="RemoveAttribute"/>, and shows the element again once the page has been read.
/// </summary>
/// <remarks>
/// A value is set when Enter is pressed in its box or the box loses focus, and Escape puts it back. Showing the same
/// element again updates its rows in place, so the box being typed in keeps its focus.
/// </remarks>
public sealed class InspectorPane : Border
{
    private const double NameWidth = 84;

    private readonly TextBlock elementName = new() { FontWeight = FontWeight.SemiBold, Margin = new Thickness(10, 0, 10, 6) };
    private readonly TextBlock hint = Note(Words.Get(TextKeys.InspectorHint));
    private readonly TextBlock noAttributes = Note(Words.Get(TextKeys.InspectorNoAttributes));
    private readonly StackPanel rowsPanel = new() { Spacing = 4, Margin = new Thickness(10, 0, 10, 0) };
    private readonly StackPanel addPanel;
    private readonly List<AttributeRow> rows = [];
    // What's shown: the element's name, where it starts, and its attributes' names, which decide whether showing an
    // element again can keep the rows it has.
    private (string Name, int Start, string[] Attributes)? shownShape;

    public InspectorPane()
    {
        Classes.Add("sidebar");

        AddNameBox = new TextBox { PlaceholderText = Words.Get(TextKeys.InspectorName), Width = NameWidth };
        AddValueBox = new TextBox { PlaceholderText = Words.Get(TextKeys.InspectorValue) };
        AddButton = new Button { Content = Words.Get(TextKeys.InspectorAdd), Margin = new Thickness(0, 4, 0, 0) };
        AddButton.Click += (_, _) => AddFromBoxes();
        AddNameBox.KeyDown += OnAddKey;
        AddValueBox.KeyDown += OnAddKey;

        var addFields = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(AddNameBox, Dock.Left);
        AddValueBox.Margin = new Thickness(4, 0, 0, 0);
        addFields.Children.Add(AddNameBox);
        addFields.Children.Add(AddValueBox);
        addPanel = new StackPanel { Margin = new Thickness(10, 0, 10, 10) };
        addPanel.Children.Add(new TextBlock { Classes = { "heading" }, Text = Words.Get(TextKeys.InspectorAddHeading), Margin = new Thickness(0, 14, 0, 4) });
        addPanel.Children.Add(addFields);
        addPanel.Children.Add(AddButton);

        var content = new StackPanel();
        content.Children.Add(new TextBlock { Classes = { "heading" }, Text = Words.Get(TextKeys.PaneInspector) });
        content.Children.Add(hint);
        content.Children.Add(elementName);
        content.Children.Add(noAttributes);
        content.Children.Add(rowsPanel);
        content.Children.Add(addPanel);
        Child = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        Show(null);
    }

    /// <summary>Sets an attribute's value; gives whether it was changed, or refused and reported.</summary>
    public Func<PageAttribute, string, bool>? SetAttribute { get; set; }

    /// <summary>Adds an attribute by name and value; gives whether it was added, or refused and reported.</summary>
    public Func<string, string, bool>? AddAttribute { get; set; }

    /// <summary>Removes an attribute; gives whether it was removed, or refused and reported.</summary>
    public Func<PageAttribute, bool>? RemoveAttribute { get; set; }

    /// <summary>The element shown, or <see langword="null"/> when none is chosen.</summary>
    public PageElement? Element { get; private set; }

    /// <summary>The attribute rows' value boxes, in the order the attributes are written.</summary>
    internal IReadOnlyList<TextBox> ValueBoxes => [.. rows.Select(row => row.Value)];

    /// <summary>The attribute rows' remove buttons, in the order the attributes are written.</summary>
    internal IReadOnlyList<Button> RemoveButtons => [.. rows.Select(row => row.RemoveButton)];

    internal TextBox AddNameBox { get; }

    internal TextBox AddValueBox { get; }

    internal Button AddButton { get; }

    internal TextBlock Hint => hint;

    /// <summary>Shows <paramref name="element"/>'s attributes, or a hint when it's <see langword="null"/>.</summary>
    public void Show(PageElement? element)
    {
        Element = element;
        var chosen = element is not null;
        hint.IsVisible = !chosen;
        elementName.IsVisible = chosen;
        noAttributes.IsVisible = element is { Attributes.Count: 0 };
        rowsPanel.IsVisible = chosen;
        addPanel.IsVisible = chosen;

        if (element is null)
        {
            shownShape = null;
            Rebuild([]);
            return;
        }

        elementName.Text = Words.Get(TextKeys.InspectorElement, element.Name);
        (string, int, string[]) shape = (element.Name, element.Start, [.. element.Attributes.Select(attribute => attribute.Name)]);
        if (shownShape is { } shown && shown.Name == shape.Item1 && shown.Start == shape.Item2 && shown.Attributes.SequenceEqual(shape.Item3))
        {
            for (var index = 0; index < rows.Count; index++)
                rows[index].Update(element.Attributes[index]);
        }
        else
        {
            Rebuild(element.Attributes);
        }

        shownShape = shape;
    }

    private void Rebuild(IReadOnlyList<PageAttribute> attributes)
    {
        rows.Clear();
        rowsPanel.Children.Clear();
        foreach (var attribute in attributes)
        {
            AttributeRow row = new(this, attribute);
            rows.Add(row);
            rowsPanel.Children.Add(row.Panel);
        }
    }

    private void OnAddKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        e.Handled = true;
        AddFromBoxes();
    }

    private void AddFromBoxes()
    {
        if (AddAttribute is null || !AddAttribute(AddNameBox.Text?.Trim() ?? "", AddValueBox.Text ?? ""))
            return;
        AddNameBox.Text = "";
        AddValueBox.Text = "";
        AddNameBox.Focus();
    }

    private static TextBlock Note(string text) => new()
    {
        Classes = { "secondary" },
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12,
        Margin = new Thickness(10, 0, 10, 6),
    };

    // An attribute's name, its value's box, and a button that removes it.
    private sealed class AttributeRow
    {
        private readonly InspectorPane pane;
        private PageAttribute attribute;
        // The value last handed over, so a box that loses focus before the page is read again doesn't set it twice.
        private string? committed;

        public AttributeRow(InspectorPane pane, PageAttribute attribute)
        {
            this.pane = pane;
            this.attribute = attribute;

            var name = new TextBlock
            {
                Text = attribute.Name,
                Width = NameWidth,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = 12,
            };
            ToolTip.SetTip(name, attribute.Name);
            Value = new TextBox { Text = attribute.Value, Margin = new Thickness(4, 0) };
            ToolTip.SetTip(Value, Words.Get(TextKeys.InspectorValueTip));
            Value.KeyDown += OnKey;
            Value.LostFocus += (_, _) => Commit();
            RemoveButton = new Button { Content = "×", Padding = new Thickness(8, 2) };
            ToolTip.SetTip(RemoveButton, Words.Get(TextKeys.InspectorRemoveTip, attribute.Name));
            RemoveButton.Click += (_, _) => pane.RemoveAttribute?.Invoke(this.attribute);

            DockPanel.SetDock(name, Dock.Left);
            DockPanel.SetDock(RemoveButton, Dock.Right);
            Panel = new DockPanel { Children = { name, RemoveButton, Value } };
        }

        public DockPanel Panel { get; }

        public TextBox Value { get; }

        public Button RemoveButton { get; }

        public void Update(PageAttribute read)
        {
            attribute = read;
            committed = null;
            // What's being typed stays; a box that isn't being typed in shows what the page now says.
            if (!Value.IsFocused || Value.Text == read.Value)
                Value.Text = read.Value;
        }

        private void OnKey(object? sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    e.Handled = true;
                    Commit();
                    break;
                case Key.Escape:
                    e.Handled = true;
                    Value.Text = committed ?? attribute.Value;
                    break;
            }
        }

        private void Commit()
        {
            var value = Value.Text ?? "";
            if (value == (committed ?? attribute.Value) || pane.SetAttribute is null)
                return;
            if (pane.SetAttribute(attribute, value))
                committed = value;
        }
    }
}
