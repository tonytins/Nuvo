using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OmniPage.Core.Rendering;
using OmniPage.Core.Structure;

namespace OmniPage.Gui.Design;

/// <summary>
/// The page as omnipage-render draws it: clicking an element chooses it, and the chosen element is outlined. The
/// renderer draws only the part of the page that shows, so scrolling asks it for another part.
/// </summary>
/// <remarks>
/// A page is made ready off the window's thread and drawn in another process, so a page too long or too odd for the
/// renderer costs a picture, never the window. While one picture is drawn, only the newest request waits. Answers
/// carry the map of where everything went, which is what clicks and the outline go by.
/// </remarks>
public sealed class DesignView : Grid
{
    // Where the picture goes, as wide and tall as the requests ask for.
    private readonly Canvas page = new()
    {
        ClipToBounds = true,
        // What a browser draws behind a page before it's drawn, in either look.
        Background = Brushes.White,
    };

    private readonly Image picture = new() { Stretch = Stretch.None, IsHitTestVisible = false };
    private readonly Border chosenBox = new() { BorderThickness = new Thickness(2), IsVisible = false, IsHitTestVisible = false };
    private readonly ScrollBar scroll = new() { Orientation = Orientation.Vertical, SmallChange = 40, IsEnabled = false };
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
    // Where omnipage-render writes the picture: one file, read as soon as each answer comes, before the next request.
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

    public DesignView()
    {
        ColumnDefinitions = new ColumnDefinitions("*,Auto");
        chosenBox.Bind(Border.BorderBrushProperty, chosenBox.GetResourceObservable("chosenOutline"));
        page.Children.Add(picture);
        page.Children.Add(chosenBox);
        Children.Add(page);
        SetColumn(scroll, 1);
        Children.Add(scroll);
        SetColumnSpan(message, 2);
        Children.Add(message);

        page.SizeChanged += (_, _) => Ask();
        scroll.ValueChanged += (_, _) =>
        {
            Place();
            Ask();
        };
        page.PointerPressed += OnPointerPressed;
        page.PointerWheelChanged += (_, e) =>
        {
            scroll.Value = Math.Clamp(scroll.Value - e.Delta.Y * 3 * scroll.SmallChange, scroll.Minimum, scroll.Maximum);
            e.Handled = true;
        };
        DetachedFromVisualTree += (_, _) => RemovePictureFolder();
    }

    /// <summary>An element was clicked; its index in <see cref="Drawn"/>'s structure.</summary>
    public event Action<int>? ElementClicked;

    /// <summary>The page couldn't be drawn, or omnipage-render stopped; the words say which, for the status bar.</summary>
    public event Action<string>? RenderFailed;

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
        output = Path.Combine(Path.GetTempPath(), $"omnipage-design-{Guid.NewGuid():N}", "page.png");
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

    // Asks for the part of the newest page that shows, as wide and tall as the view.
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
        queue.Request(ready.Request(width, (float)scroll.Value, height, output, ticket));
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
        old?.Dispose();
        pictureTop = request.Top;
        Drawn = new DrawnPage(drawnPage.Tree, map);
        message.IsVisible = false;
        page.IsVisible = true;

        scroll.ViewportSize = request.Height;
        scroll.LargeChange = request.Height * 0.9;
        scroll.Maximum = Math.Max(0, map.Height - request.Height);
        scroll.IsEnabled = scroll.Maximum > 0;
        BringChosenIntoView();
        Place();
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

    private void ShowMessage(string text)
    {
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
        if (ElementAt(e.GetPosition(this)) is { } index)
            ElementClicked?.Invoke(index);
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
        if (area.Y < scroll.Value || area.Y > scroll.Value + height)
            scroll.Value = Math.Clamp(area.Y - 16, scroll.Minimum, scroll.Maximum);
    }

    // The picture where it was drawn, as the page is scrolled meanwhile, and the outline around the chosen element.
    private void Place()
    {
        Canvas.SetTop(picture, pictureTop - scroll.Value);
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
