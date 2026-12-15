using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;
using Nuvo.Core.Styles;
using Nuvo.Gui.Logging;

namespace Nuvo.Gui.Design;

/// <summary>
/// The page as pgmk draws it, with the caret and the selection on it: clicking text places the caret, dragging or
/// Shift-clicking selects, the arrow keys, Home, and End move it, typing and the editing keys go to the window, and
/// clicking where there's no text, or on an image, chooses the element there. The chosen element is outlined. The renderer draws only the part of the page that
/// shows, so scrolling asks it for another part.
/// </summary>
/// <remarks>
/// A page is made ready off the window's thread and drawn in another process, so a page too long or too odd for the
/// renderer costs a picture, never the window. While one picture is drawn, only the newest request waits. Answers
/// carry the map of where everything went, which is what clicks and the outline go by.
/// The caret and the selection are places in the page's text, the editor's own: the view says where they go, and the
/// window moves the editor's, which come back here to be drawn.
/// </remarks>
public sealed class DesignView : Grid
{
    // Elements drawn as a whole, with no text of theirs to place a caret in, which a click chooses.
    private static readonly HashSet<string> Replaced = new(StringComparer.OrdinalIgnoreCase)
    {
        "img", "iframe", "video", "audio", "object", "embed", "canvas", "input", "select", "textarea",
    };

    // Where the picture goes, as wide and tall as the requests ask for.
    private readonly Canvas page = new()
    {
        ClipToBounds = true,
        // What a browser draws behind a page before it's drawn, in either look.
        Background = Brushes.White,
    };

    private readonly Image picture = new() { Stretch = Stretch.None, IsHitTestVisible = false };
    private readonly Border chosenBox = new() { BorderThickness = new Thickness(2), IsVisible = false, IsHitTestVisible = false };
    // The selection, a rectangle on each line, under the caret.
    private readonly Canvas selection = new() { IsHitTestVisible = false };
    // Black inside white edges, so it reads on any page.
    private readonly Border caretBox = new() { Width = 3, BorderThickness = new Thickness(1, 0), IsVisible = false, IsHitTestVisible = false };
    private readonly DispatcherTimer blink = new() { Interval = TimeSpan.FromMilliseconds(530) };
    // The tabs float over the top of the view, so the page starts scrolled down by their room, and can always be
    // scrolled clear of them: places above its top are below zero.
    private readonly ScrollBar scroll = new()
    {
        Orientation = Orientation.Vertical, SmallChange = 40, IsEnabled = false, Minimum = -Tokens.TabInset, Value = -Tokens.TabInset,
    };
    // What's behind the tabs then: the page's top row of pixels, carried up, so they float on the page, not a gap.
    private readonly Border above = new() { Height = Tokens.TabInset, IsHitTestVisible = false };
    private readonly TextBlock message = new()
    {
        Classes = { "secondary" },
        Margin = new Thickness(24),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = TextAlignment.Center,
        IsVisible = false,
    };

    private PreviewQueue? queue;
    // Where pgmk writes the picture: one file, read as soon as each answer comes, before the next request.
    private string? output;
    // The newest page made ready, which requests are made from, and the page each request still unanswered was made from.
    private DesignPage? ready;
    private readonly Dictionary<int, DesignPage> asked = [];
    private int tickets;
    private int shownTicket;
    private int latestShow;
    private Bitmap? bitmap;
    private float pictureTop;
    // The structure the chosen element's index belongs to, and whether it's to be scrolled to once it's drawn.
    private PageStructure? chosenIn;
    private bool bringChosenIntoView;
    // The selection's fixed end and the caret, places in the text of caretIn, the structure they were given with;
    // they're drawn only on a drawing of that structure.
    private int anchor;
    private int caret;
    private PageStructure? caretIn;
    // Whether the caret is to be scrolled to once it's drawn, as after a key moves it.
    private bool revealCaret;
    // Where Up and Down aim, so the caret keeps its column through short lines; null until one is pressed.
    private float? goalX;
    // A line Up or Down went to off the picture: the caret goes there once it's drawn, keeping or moving the anchor.
    private (float X, float Y, bool Extend)? pendingLine;
    private bool dragging;

    public DesignView()
    {
        ColumnDefinitions = new ColumnDefinitions("*,Auto");
        Focusable = true;
        chosenBox.Bind(Border.BorderBrushProperty, chosenBox.GetResourceObservable("chosenOutline"));
        caretBox.Bind(Border.BackgroundProperty, caretBox.GetResourceObservable("designCaret"));
        caretBox.Bind(Border.BorderBrushProperty, caretBox.GetResourceObservable("designCaretEdge"));
        page.Children.Add(above);
        page.Children.Add(picture);
        page.Children.Add(selection);
        page.Children.Add(chosenBox);
        page.Children.Add(caretBox);
        Children.Add(page);
        SetColumn(scroll, 1);
        Children.Add(scroll);
        SetColumnSpan(message, 2);
        Children.Add(message);

        page.SizeChanged += (_, _) => Ask();
        ActualThemeVariantChanged += (_, _) => Ask();
        scroll.ValueChanged += (_, _) =>
        {
            Place();
            Ask();
        };
        page.PointerPressed += OnPointerPressed;
        page.PointerMoved += OnPointerMoved;
        page.PointerReleased += (_, _) => dragging = false;
        page.PointerCaptureLost += (_, _) => dragging = false;
        blink.Tick += (_, _) => caretBox.Opacity = caretBox.Opacity > 0 ? 0 : 1;
        GotFocus += (_, _) => PlaceCaret();
        LostFocus += (_, _) => PlaceCaret();
        page.PointerWheelChanged += (_, e) =>
        {
            scroll.Value = Math.Clamp(scroll.Value - e.Delta.Y * 3 * scroll.SmallChange, scroll.Minimum, scroll.Maximum);
            e.Handled = true;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            blink.Stop();
            RemovePictureFolder();
        };
    }

    /// <summary>An element was clicked; its index in <see cref="Drawn"/>'s structure.</summary>
    public event Action<int>? ElementClicked;

    /// <summary>
    /// The caret was placed, or the selection made, by a click, a drag, or a key: the selection's fixed end and the
    /// caret, as places in the text of <see cref="Drawn"/>'s structure, the same when nothing is selected.
    /// </summary>
    public event Action<int, int>? CaretPlaced;

    /// <summary>Text was typed while the view had the keyboard.</summary>
    public event Action<string>? TextTyped;

    /// <summary>Backspace, Delete, Enter, or Shift+Enter was pressed while the view had the keyboard.</summary>
    public event Action<TypingKey>? KeyTyped;

    /// <summary>The page couldn't be drawn, or pgmk stopped; the words say which, for the status bar.</summary>
    public event Action<string>? RenderFailed;

    /// <summary>A drawing of the page was shown: <see cref="Drawn"/>, now, and the look it's drawn in.</summary>
    public event Action<DrawnPage, ColorScheme>? PageDrawn;

    /// <summary>
    /// Whether a drawing of the structure given, in the look given, should come with how its text looks, for design
    /// warnings.
    /// </summary>
    public Func<PageStructure, ColorScheme, bool>? WantsLooks { get; set; }

    /// <summary>The page drawn, with its map, or <see langword="null"/> when none is.</summary>
    public DrawnPage? Drawn { get; private set; }

    /// <summary>The structure last asked for, drawn or not, so the window knows whether to ask again.</summary>
    public PageStructure? Shown { get; private set; }

    /// <summary>The chosen element's index, or <see langword="null"/>.</summary>
    public int? Chosen { get; private set; }

    /// <summary>Why the page isn't drawn, or <see langword="null"/> when it is.</summary>
    public string? Message => message.IsVisible ? message.Text : null;

    internal Border ChosenBox => chosenBox;

    internal ScrollBar ScrollBar => scroll;

    internal Image Picture => picture;

    internal Border CaretBox => caretBox;

    /// <summary>The selection's rectangles, as they're drawn.</summary>
    internal IEnumerable<Rect> SelectionRectangles => selection.Children.Select(area => new Rect(Canvas.GetLeft(area), Canvas.GetTop(area), area.Width, area.Height));

    /// <summary>Scrolls to the caret once it's drawn, if it's out of sight, as after typing moves it.</summary>
    public void RevealCaretOnceDrawn()
    {
        revealCaret = true;
        RevealCaret();
    }

    /// <summary>
    /// Shows the caret at <paramref name="caretPlace"/> and the selection from <paramref name="anchorPlace"/> to it,
    /// places in the text of <paramref name="structure"/>, once a drawing of it shows; <see langword="null"/> for a
    /// structure that isn't current, which shows neither.
    /// </summary>
    public void ShowCaret(int anchorPlace, int caretPlace, PageStructure? structure)
    {
        if (anchorPlace != anchor || caretPlace != caret)
            caretBox.Opacity = 1;
        anchor = anchorPlace;
        caret = caretPlace;
        caretIn = structure;
        PlaceCaret();
        RevealCaret();
    }

    /// <summary>
    /// Draws with <paramref name="render"/>, such as <see cref="DesignRenderer.Render"/>, or, without one, says the
    /// renderer wasn't found.
    /// </summary>
    public void Attach(Func<RenderRequest, Task<RenderReply>>? render)
    {
        if (render is null)
            return;
        queue = new PreviewQueue(render);
        queue.Answered += OnAnswered;
        queue.Failed += OnFailed;
        output = Path.Combine(Path.GetTempPath(), $"nuvo-design-{Guid.NewGuid():N}", "page.png");
    }

    /// <summary>
    /// Draws <paramref name="structure"/>'s page, a page in <paramref name="pageFolder"/>, or <see langword="null"/>
    /// for an untitled one. It's made ready, and its stylesheets read, off the window's thread first; if another page
    /// is shown meanwhile, this one isn't.
    /// </summary>
    public async Task ShowAsync(PageStructure structure, string? pageFolder)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var ticket = ++latestShow;
        Shown = structure;
        if (queue is null || output is null)
        {
            ShowMessage(Words.Get(TextKeys.DesignNoRenderer, RendererLocation.Variable));
            return;
        }

        var made = await Task.Run(() => DesignPage.PrepareAsync(structure, pageFolder));
        if (ticket != latestShow)
            return;
        ready = made;
        Ask();
    }

    /// <summary>
    /// Outlines the element at <paramref name="index"/> in <paramref name="structure"/>, once a drawing of that
    /// structure shows, or nothing; with <paramref name="bringIntoView"/>, scrolls to it if it's out of sight.
    /// </summary>
    public void Choose(int? index, PageStructure? structure, bool bringIntoView)
    {
        Chosen = index;
        chosenIn = structure;
        bringChosenIntoView = bringIntoView && index is not null;
        BringChosenIntoView();
        Place();
    }

    /// <summary>
    /// The innermost element drawn at <paramref name="point"/>, in the view's own coordinates, as its index in
    /// <see cref="Drawn"/>'s structure, or <see langword="null"/>.
    /// </summary>
    public int? ElementAt(Point point)
    {
        if (Drawn is not { } drawn || this.TranslatePoint(point, page) is not { } inPage)
            return null;
        return drawn.ElementAt((float)inPage.X, (float)(inPage.Y + scroll.Value));
    }

    /// <summary>Where the element at <paramref name="index"/> is drawn now, in the view's coordinates, if it is.</summary>
    internal Rect? DrawnRectangle(int index)
    {
        if (Drawn?.AreaOf(index) is not { } area || page.TranslatePoint(default, this) is not { } origin)
            return null;
        return new Rect(area.X, area.Y - scroll.Value, area.Width, area.Height).Translate(origin);
    }

    /// <summary>The look a page is drawn in when Nuvo's own is <paramref name="theme"/>.</summary>
    internal static ColorScheme ColorSchemeFor(ThemeVariant theme) => theme == ThemeVariant.Dark ? ColorScheme.Dark : ColorScheme.Light;

    // How much of the view's top is over the place given once it's scrolled to: the tabs, and what's stuck below them.
    // A box that would leave less than half the view isn't reckoned with, since there'd be nowhere clear to scroll to.
    private double CoverOver(DrawnPage drawn, int layer, float x, float y) =>
        Tokens.TabInset + drawn.StuckOver(layer, x, y, (float)(page.Bounds.Height / 2));

    // Asks for the part of the newest page that shows, as wide and tall as the view, in Nuvo's look.
    private void Ask()
    {
        if (queue is null || output is null || ready is null)
            return;
        var width = (float)Math.Min(Math.Floor(page.Bounds.Width), RenderRequest.MaximumSide);
        var height = (float)Math.Min(Math.Floor(page.Bounds.Height), RenderRequest.MaximumSide);
        // Not laid out yet; it asks again once it has a size.
        if (width < 1 || height < 1)
            return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output) ?? ".");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowMessage(Words.Get(TextKeys.DesignNoFolder, exception.Message));
            return;
        }

        var ticket = ++tickets;
        asked[ticket] = ready;
        var colorScheme = ColorSchemeFor(ActualThemeVariant);
        var looks = WantsLooks?.Invoke(ready.Tree.Structure, colorScheme) == true;
        queue.Request(ready.Request(width, (float)Math.Max(0, scroll.Value), height, output, ticket, colorScheme, looks,
            // The tabs float over the picture's top, less of it when the page is scrolled down to clear them.
            coveredTop: (float)Math.Max(0, Tokens.TabInset + Math.Min(0, scroll.Value))));
    }

    private void OnAnswered(RenderRequest request, RenderReply reply)
    {
        if (!asked.Remove(request.Ticket, out var drawnPage))
            return;
        // Requests before this one were dropped while it waited.
        foreach (var older in asked.Keys.Where(ticket => ticket < request.Ticket).ToList())
            asked.Remove(older);
        if (request.Ticket < shownTicket)
            return;
        if (reply.Error is { } error)
        {
            RenderFailed?.Invoke(Words.Get(TextKeys.StatusDesignFailed, error));
            return;
        }

        if (reply.Map is not { } map)
            return;
        Bitmap drawn;
        try
        {
            drawn = new Bitmap(new MemoryStream(File.ReadAllBytes(request.Output)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or NotSupportedException)
        {
            RenderFailed?.Invoke(Words.Get(TextKeys.StatusDesignFailed, exception.Message));
            return;
        }

        shownTicket = request.Ticket;
        var old = bitmap;
        bitmap = drawn;
        picture.Source = drawn;
        // Out of sight unless the page is at its top, and then the picture starts there.
        above.Background = request.Top > 0 ? null : new ImageBrush(drawn)
        {
            SourceRect = new RelativeRect(0, 0, drawn.Size.Width, 1, RelativeUnit.Absolute), Stretch = Stretch.Fill,
        };
        old?.Dispose();
        pictureTop = request.Top;
        var shown = Drawn = new DrawnPage(drawnPage.Tree, map);
        message.IsVisible = false;
        page.IsVisible = true;

        scroll.ViewportSize = request.Height;
        scroll.LargeChange = request.Height * 0.9;
        scroll.Maximum = Math.Max(scroll.Minimum, map.Height - request.Height);
        scroll.IsEnabled = scroll.Maximum > scroll.Minimum;
        BringChosenIntoView();
        Place();
        RevealCaret();
        GoToPendingLine();
        PageDrawn?.Invoke(shown, request.ColorScheme);
    }

    private void OnFailed(RenderRequest request, Exception exception)
    {
        asked.Remove(request.Ticket);
        if (exception is RendererException { Problem: RendererProblem.CantStart } cantStart)
        {
            ShowMessage(Words.Get(TextKeys.DesignCantStart, cantStart.Detail ?? cantStart.Message));
            return;
        }

        var said = (exception as RendererException)?.Said?.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        RenderFailed?.Invoke(exception switch
        {
            RendererException { Problem: RendererProblem.TimedOut } => Words.Get(TextKeys.StatusRendererTimedOut, Renderer.Timeout.TotalSeconds),
            _ when said is not null => Words.Get(TextKeys.StatusRendererStoppedSaying, said),
            _ => Words.Get(TextKeys.StatusRendererStopped),
        });
    }

    // Says why the page isn't drawn, in its place. Every one is a problem, so it goes in the log too, once while it
    // stands rather than at every redraw.
    private void ShowMessage(string text)
    {
        if (!message.IsVisible || message.Text != text)
            NuvoLog.Problem(text);
        Drawn = null;
        page.IsVisible = false;
        message.Text = text;
        message.IsVisible = true;
        Place();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(page).Properties.IsLeftButtonPressed)
            return;
        Focus();
        goalX = null;
        pendingLine = null;
        if (Drawn is not { } drawn)
            return;
        var point = e.GetPosition(page);
        var (x, y) = ((float)point.X, (float)(point.Y + scroll.Value));
        var element = drawn.ElementAt(x, y);
        var onReplaced = element is { } index && index < drawn.Tree.Structure.Elements.Count && Replaced.Contains(drawn.Tree.Structure.Elements[index].Name);
        if (!onReplaced && drawn.PlaceAt(x, y) is { } place)
        {
            var extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && caretIn == drawn.Tree.Structure;
            CaretPlaced?.Invoke(extend ? anchor : place, place);
            dragging = true;
            e.Pointer.Capture(page);
            return;
        }

        if (element is { } chosen)
            ElementClicked?.Invoke(chosen);
    }

    // Dragging from where the caret was placed selects to the line under the pointer.
    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!dragging || Drawn is not { } drawn || caretIn != drawn.Tree.Structure)
            return;
        var point = e.GetPosition(page);
        if (drawn.PlaceAt((float)point.X, (float)(point.Y + scroll.Value)) is { } place && place != caret)
            CaretPlaced?.Invoke(anchor, place);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || string.IsNullOrEmpty(e.Text))
            return;
        e.Handled = true;
        TextTyped?.Invoke(e.Text);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
            return;
        // Typing goes to the window, which waits for the page to be read again between keys; the caret needn't be drawn.
        TypingKey? typing = e.Key switch
        {
            Key.Back => TypingKey.Backspace,
            Key.Delete => TypingKey.Delete,
            Key.Enter when e.KeyModifiers.HasFlag(KeyModifiers.Shift) => TypingKey.LineBreak,
            Key.Enter => TypingKey.Enter,
            _ => null,
        };
        if (typing is { } key && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) == 0)
        {
            e.Handled = true;
            goalX = null;
            pendingLine = null;
            KeyTyped?.Invoke(key);
            return;
        }

        if (Drawn is not { } drawn || caretIn != drawn.Tree.Structure)
            return;
        var extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var (start, end) = (Math.Min(anchor, caret), Math.Max(anchor, caret));
        int? to;
        switch (e.Key)
        {
            // With text selected, Left and Right go to its edge, as in a text editor.
            case Key.Left:
                to = !extend && start != end ? start : drawn.Step(caret, forward: false);
                break;
            case Key.Right:
                to = !extend && start != end ? end : drawn.Step(caret, forward: true);
                break;
            case Key.Home:
                to = drawn.LineEdge(caret, end: false);
                break;
            case Key.End:
                to = drawn.LineEdge(caret, end: true);
                break;
            case Key.Up or Key.Down:
                e.Handled = true;
                GoToLine(drawn, down: e.Key == Key.Down, extend);
                return;
            default:
                return;
        }

        e.Handled = true;
        goalX = null;
        pendingLine = null;
        if (to is not { } place)
            return;
        revealCaret = true;
        CaretPlaced?.Invoke(extend ? anchor : place, place);
    }

    // Up and Down go to the line beside the caret's, at the column they started from. A line off the picture is
    // scrolled to, and the caret goes there once it's drawn.
    private void GoToLine(DrawnPage drawn, bool down, bool extend)
    {
        if (drawn.CaretAt(caret) is not { } at || drawn.LineBeside(caret, down) is not { } y)
            return;
        var x = goalX ??= at.X;
        if (y >= pictureTop && y < pictureTop + page.Bounds.Height && drawn.PlaceBeside(caret, x, y) is { } place)
        {
            pendingLine = null;
            revealCaret = true;
            CaretPlaced?.Invoke(extend ? anchor : place, place);
            return;
        }

        var top = Math.Clamp(down ? y - page.Bounds.Height + 24 : y - 24 - CoverOver(drawn, drawn.LayerOfText(caret), x, y), scroll.Minimum, scroll.Maximum);
        // Already as far as it goes, no new picture is coming to go to the line in.
        if (top == scroll.Value)
            return;
        pendingLine = (x, y, extend);
        scroll.Value = top;
    }

    private void GoToPendingLine()
    {
        if (pendingLine is not { } line || Drawn is not { } drawn || caretIn != drawn.Tree.Structure)
            return;
        pendingLine = null;
        if (drawn.PlaceBeside(caret, line.X, line.Y) is { } place)
            CaretPlaced?.Invoke(line.Extend ? anchor : place, place);
    }

    // Scrolls to the caret after a key moved it, if it's out of sight; a caret off the picture is drawn once the
    // picture comes.
    private void RevealCaret()
    {
        if (!revealCaret || Drawn is not { } drawn || caretIn != drawn.Tree.Structure)
            return;
        revealCaret = false;
        if (drawn.CaretAt(caret) is not { } at)
            return;
        var height = page.Bounds.Height;
        var cover = CoverOver(drawn, drawn.LayerOfText(caret), at.X, at.Y);
        if (at.Y < scroll.Value + cover)
            scroll.Value = Math.Clamp(at.Y - 8 - cover, scroll.Minimum, scroll.Maximum);
        else if (at.Y + at.Height > scroll.Value + height)
            scroll.Value = Math.Clamp(at.Y + at.Height - height + 8, scroll.Minimum, scroll.Maximum);
    }

    // The caret, blinking while the view has the keyboard, and the selection, on a drawing of the structure they're
    // places in.
    private void PlaceCaret()
    {
        selection.Children.Clear();
        if (Drawn is not { } drawn || caretIn != drawn.Tree.Structure)
        {
            caretBox.IsVisible = false;
            blink.Stop();
            return;
        }

        foreach (var area in drawn.AreasBetween(Math.Min(anchor, caret), Math.Max(anchor, caret)))
        {
            Border shown = new() { Width = area.Width, Height = area.Height };
            shown.Bind(Border.BackgroundProperty, shown.GetResourceObservable("designSelection"));
            Canvas.SetLeft(shown, area.X);
            Canvas.SetTop(shown, area.Y - scroll.Value);
            selection.Children.Add(shown);
        }

        if (!IsFocused || drawn.CaretAt(caret) is not { Exact: true } at
            || drawn.IsUnderStuck(drawn.LayerOfText(caret), new PageArea(at.X, at.Y, 0, at.Height)))
        {
            caretBox.IsVisible = false;
            blink.Stop();
            return;
        }

        Canvas.SetLeft(caretBox, at.X - caretBox.Width / 2);
        Canvas.SetTop(caretBox, at.Y - scroll.Value);
        caretBox.Height = at.Height;
        caretBox.IsVisible = true;
        if (!blink.IsEnabled)
        {
            caretBox.Opacity = 1;
            blink.Start();
        }
    }

    // Scrolls to the chosen element, once it's drawn, if it's out of sight, so the page doesn't jump about as the
    // caret moves through it.
    private void BringChosenIntoView()
    {
        if (!bringChosenIntoView || Chosen is not { } index || Drawn is not { } drawn || drawn.Tree.Structure != chosenIn)
            return;
        bringChosenIntoView = false;
        if (drawn.AreaOf(index) is not { } area)
            return;
        var height = page.Bounds.Height;
        var cover = CoverOver(drawn, drawn.LayerOfElement(index), area.X, area.Y);
        if (area.Y < scroll.Value + cover || area.Y > scroll.Value + height)
            scroll.Value = Math.Clamp(area.Y - 16 - cover, scroll.Minimum, scroll.Maximum);
    }

    // The picture where it was drawn, as the page is scrolled meanwhile, and the outline around the chosen element.
    private void Place()
    {
        Canvas.SetTop(picture, pictureTop - scroll.Value);
        Canvas.SetTop(above, -Tokens.TabInset - scroll.Value);
        above.Width = page.Bounds.Width;
        PlaceCaret();
        if (Chosen is not { } index || Drawn is not { } drawn || drawn.Tree.Structure != chosenIn || drawn.AreaOf(index) is not { } area)
        {
            chosenBox.IsVisible = false;
            return;
        }

        var shown = new Rect(area.X, area.Y - scroll.Value, area.Width, area.Height).Inflate(2);
        Canvas.SetLeft(chosenBox, shown.X);
        Canvas.SetTop(chosenBox, shown.Y);
        chosenBox.Width = Math.Max(shown.Width, 4);
        chosenBox.Height = Math.Max(shown.Height, 4);
        chosenBox.IsVisible = true;
    }

    private void RemovePictureFolder()
    {
        if (output is null || Path.GetDirectoryName(output) is not { } folder)
            return;
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A picture left in the temporary folder is the system's to clear.
        }
    }
}

/// <summary>The keys that edit the page in the design view, other than text.</summary>
public enum TypingKey
{
    Backspace,
    Delete,
    Enter,

    /// <summary>Shift+Enter: a line break, not a new paragraph.</summary>
    LineBreak,
}
