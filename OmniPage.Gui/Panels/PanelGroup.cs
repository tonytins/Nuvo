using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Metadata;
using FluentIcons.Avalonia;
using FluentIcons.Common;

namespace OmniPage.Gui.Panels;

/// <summary>
/// One group in a <see cref="PanelStack"/>, after Dreamweaver MX's panel groups: a title row over its content. Clicking
/// the title minimizes the group to that row, or opens it again; the caret beside the title says which it is.
/// </summary>
public sealed class PanelGroup : DockPanel
{
    /// <summary>What the title row says.</summary>
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<PanelGroup, string>(nameof(Title), string.Empty);

    /// <summary>Whether the content is shown, rather than only the title row.</summary>
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<PanelGroup, bool>(nameof(IsOpen), true);

    /// <summary>How much of the stack's height the group takes while open, against the other open groups.</summary>
    public static readonly StyledProperty<double> WeightProperty =
        AvaloniaProperty.Register<PanelGroup, double>(nameof(Weight), 1, validate: weight => double.IsFinite(weight) && weight > 0);

    private readonly SymbolIcon caret = new() { IconVariant = IconVariant.Filled };
    private readonly TextBlock titleText = new() { Classes = { "groupTitle" }, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private Control? body;

    public PanelGroup()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(caret);
        row.Children.Add(titleText);
        TitleButton = new Button { Classes = { "groupTitle" }, Content = row };
        TitleButton.Click += (_, _) => IsOpen = !IsOpen;
        SetDock(TitleButton, Dock.Top);
        Children.Add(TitleButton);
        ShowState();
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="IsOpenProperty"/>
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <inheritdoc cref="WeightProperty"/>
    public double Weight
    {
        get => GetValue(WeightProperty);
        set => SetValue(WeightProperty, value);
    }

    /// <summary>What the group holds, under its title row.</summary>
    [Content]
    public Control? Body
    {
        get => body;
        set
        {
            if (ReferenceEquals(body, value))
                return;
            if (body is not null)
                Children.Remove(body);
            body = value;
            if (body is not null)
                Children.Add(body);
            ShowState();
        }
    }

    /// <summary>The title row, which minimizes or opens the group.</summary>
    internal Button TitleButton { get; }

    /// <summary>The caret beside the title: down while open, right while minimized.</summary>
    internal Symbol Caret => caret.Symbol;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // TitleButton is null while DockPanel's own constructor runs.
        if ((change.Property == TitleProperty || change.Property == IsOpenProperty) && TitleButton is not null)
            ShowState();
    }

    private void ShowState()
    {
        titleText.Text = Title;
        caret.Symbol = IsOpen ? Symbol.CaretDown : Symbol.CaretRight;
        AutomationProperties.SetName(TitleButton, Title);
        if (body is not null)
            body.IsVisible = IsOpen;
    }
}
