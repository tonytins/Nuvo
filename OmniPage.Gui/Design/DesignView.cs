using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OmniPage.Core.Design;
using OmniPage.Core.Structure;
using TheArtOfDev.HtmlRenderer.Avalonia;
using TheArtOfDev.HtmlRenderer.Core.Entities;

namespace OmniPage.Gui.Design;

/// <summary>
/// The page drawn, with HtmlRenderer: clicking an element chooses it, and the chosen element is outlined. What's drawn
/// is a <see cref="DesignCopy"/> of the page, never the page itself, and only files beside the page are loaded.
/// </summary>
/// <remarks>
/// HtmlRenderer lays out and draws on the window's thread, and nests as deep as the page does, so a page that's too
/// long or too deep isn't drawn; the view says why. HtmlRenderer's own hit test doesn't find the element under a
/// point, so clicks are matched with element rectangles instead.
/// </remarks>
public sealed class DesignView : Panel
{
    /// <summary>The longest page drawn, in characters; laying out a longer one could hold the window up.</summary>
    public const int MaximumLength = 256 * 1024;

    /// <summary>
    /// The deepest page drawn. HtmlRenderer lays out and draws by recursion, so a page nested thousands deep would
    /// overflow the stack, which ends the process; this leaves a wide margin for Windows' smaller stack.
    /// </summary>
    public const int MaximumNesting = 256;

    private readonly HtmlPanel html = new()
    {
        IsSelectionEnabled = false,
        IsContextMenuEnabled = false,
        // What a browser draws behind a page that sets no background of its own, in either look.
        Background = Brushes.White,
    };

    private readonly Canvas overlay = new() { IsHitTestVisible = false };
    private readonly Border chosenBox = new() { BorderThickness = new Thickness(2), IsVisible = false };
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

    // Each element's rectangle in the drawing since it was last laid out, as found; a missing one isn't drawn.
    private readonly Dictionary<int, Rect?> rectangles = [];
    // Images read for the page, by path; kept across drawings so they don't flash while the page is typed in.
    private readonly Dictionary<string, (DateTime Written, long Length, Bitmap? Image)> images = [];
    // Stylesheets read for the drawing being made, by the reference the page gives.
    private Dictionary<string, string> stylesheets = [];
    // Images replaced while a drawing may still use them.
    private readonly List<Bitmap?> retired = [];
    private string? folder;
    // Counts drawings, so one whose stylesheets finish reading after a later one began isn't shown.
    private int latestShow;

    public DesignView()
    {
        chosenBox.Bind(Border.BorderBrushProperty, chosenBox.GetResourceObservable("chosenOutline"));
        overlay.Children.Add(chosenBox);
        Children.Add(html);
        Children.Add(overlay);
        Children.Add(message);

        html.StylesheetLoad += OnStylesheetLoad;
        html.ImageLoad += OnImageLoad;
        // A link chooses its element, like anything else; it never opens.
        html.LinkClicked += (_, e) => e.Event.Handled = true;
        html.RenderError += (_, e) =>
        {
            // A missing image is ordinary; anything else is worth saying.
            if (e.Event.Type != HtmlRenderErrorType.Image)
                RenderFailed?.Invoke(e.Event.Message);
        };
        html.AddHandler(PointerPressedEvent, OnPointerPressed, handledEventsToo: true);
        html.AddHandler(RangeBase.ValueChangedEvent, (_, _) => PlaceChosen(), handledEventsToo: true);
        // A layout pass, such as one after an image arrives, can move anything.
        html.LayoutUpdated += (_, _) =>
        {
            rectangles.Clear();
            PlaceChosen();
        };
    }

    /// <summary>An element was clicked; its index in <see cref="Copy"/>'s structure.</summary>
    public event Action<int>? ElementClicked;

    /// <summary>HtmlRenderer reported a problem drawing the page.</summary>
    public event Action<string>? RenderFailed;

    /// <summary>The copy drawn, or <see langword="null"/> when none is.</summary>
    public DesignCopy? Copy { get; private set; }

    /// <summary>The structure last asked for, drawn or not, so the window knows whether to ask again.</summary>
    public PageStructure? Shown { get; private set; }

    /// <summary>The chosen element's index, or <see langword="null"/>.</summary>
    public int? Chosen { get; private set; }

    /// <summary>Why the page isn't drawn, or <see langword="null"/> when it is.</summary>
    public string? Message => message.IsVisible ? message.Text : null;

    internal HtmlPanel Html => html;

    internal Border ChosenBox => chosenBox;

    /// <summary>
    /// Draws <paramref name="structure"/>'s page, a page in <paramref name="pageFolder"/>, or <see langword="null"/>
    /// for an untitled one. Its stylesheets are read off the window's thread first; if another page is shown
    /// meanwhile, this one isn't.
    /// </summary>
    public async Task ShowAsync(PageStructure structure, string? pageFolder)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var ticket = ++latestShow;
        Shown = structure;
        if (!string.Equals(folder, pageFolder, StringComparison.Ordinal))
        {
            // The images go once the drawing that may use them is replaced.
            folder = pageFolder;
            retired.AddRange(images.Values.Select(known => known.Image));
            images.Clear();
        }

        if (structure.Text.Length > MaximumLength)
        {
            ShowMessage(Words.Get(TextKeys.DesignTooLarge, MaximumLength.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)));
            return;
        }

        var copy = DesignCopy.Make(structure);
        if (copy.Nesting > MaximumNesting)
        {
            ShowMessage(Words.Get(TextKeys.DesignTooDeep, copy.Nesting, MaximumNesting));
            return;
        }

        var read = await ReadStylesheetsAsync(structure, pageFolder);
        if (ticket != latestShow)
            return;

        stylesheets = read;
        // Where the page was scrolled to, so drawing it again after an edit doesn't jump to the top.
        var scrolled = ScrollBars().Select(bar => bar.Value).ToList();
        Copy = copy;
        rectangles.Clear();
        message.IsVisible = false;
        html.IsVisible = true;
        html.Text = copy.Html;
        if (Chosen is { } chosen && chosen >= copy.Ids.Count)
            Chosen = null;
        html.UpdateLayout();
        foreach (var (bar, value) in ScrollBars().Zip(scrolled))
            bar.Value = Math.Clamp(value, bar.Minimum, bar.Maximum);
        PlaceChosen();
        DisposeRetired();
    }

    /// <summary>
    /// Outlines the element at <paramref name="index"/> in <see cref="Copy"/>'s structure, or nothing; with
    /// <paramref name="bringIntoView"/>, scrolls to it.
    /// </summary>
    public void Choose(int? index, bool bringIntoView)
    {
        Chosen = index;
        PlaceChosen();
        // Only when it's out of sight, so the page doesn't jump about as the caret moves through it.
        if (bringIntoView && index is { } shown && IdOf(shown) is { } id && Copy is not null
            && !(chosenBox.IsVisible && new Rect(html.Bounds.Size).Contains(new Rect(Canvas.GetLeft(chosenBox), Canvas.GetTop(chosenBox), chosenBox.Width, chosenBox.Height).TopLeft)))
        {
            html.ScrollToElement(id);
            PlaceChosen();
        }
    }

    /// <summary>
    /// The innermost element drawn at <paramref name="point"/>, in the view's own coordinates, or
    /// <see langword="null"/>. Of overlapping siblings, the one written later wins, as it's drawn on top.
    /// </summary>
    public int? ElementAt(Point point)
    {
        if (Copy is not { } copy || html.Container is not { } container)
            return null;
        var inContent = point - container.Location - ScrollOffset();
        return DesignHitTest.Find(copy.Structure, RectangleOf, inContent);
    }

    private void ShowMessage(string text)
    {
        Copy = null;
        rectangles.Clear();
        html.Text = "";
        html.IsVisible = false;
        message.Text = text;
        message.IsVisible = true;
        PlaceChosen();
        DisposeRetired();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(html).Properties.IsLeftButtonPressed)
            return;
        if (ElementAt(e.GetPosition(this)) is { } index)
            ElementClicked?.Invoke(index);
    }

    // The chosen element's rectangle, where it's drawn now.
    private void PlaceChosen()
    {
        if (Chosen is not { } index || Copy is null || html.Container is not { } container || RectangleOf(index) is not { } rectangle)
        {
            chosenBox.IsVisible = false;
            return;
        }

        var shown = ToView(rectangle, container).Inflate(2);
        Canvas.SetLeft(chosenBox, shown.X);
        Canvas.SetTop(chosenBox, shown.Y);
        chosenBox.Width = Math.Max(shown.Width, 4);
        chosenBox.Height = Math.Max(shown.Height, 4);
        chosenBox.IsVisible = true;
    }

    /// <summary>Where the element at <paramref name="index"/> is drawn now, in the view's coordinates, if it is.</summary>
    internal Rect? DrawnRectangle(int index) =>
        html.Container is { } container && RectangleOf(index) is { } rectangle ? ToView(rectangle, container) : null;

    private Rect ToView(Rect rectangle, HtmlContainer container) => rectangle.Translate(container.Location + ScrollOffset());

    // How far the page is scrolled, from the scroll bars: HtmlRenderer only takes their values when it next draws.
    private Vector ScrollOffset()
    {
        double across = 0, down = 0;
        foreach (var bar in ScrollBars())
        {
            if (!bar.IsVisible)
                continue;
            if (bar.Orientation == Orientation.Horizontal)
                across = bar.Value;
            else
                down = bar.Value;
        }

        return new Vector(-across, -down);
    }

    private Rect? RectangleOf(int index)
    {
        if (rectangles.TryGetValue(index, out var known))
            return known;
        var found = IdOf(index) is { } id ? html.GetElementRectangle(id) : null;
        // An element that takes no room, such as one in the head, isn't drawn.
        if (found is { Width: <= 0, Height: <= 0 })
            found = null;
        rectangles[index] = found;
        return found;
    }

    private string? IdOf(int index) => Copy is { } copy && index >= 0 && index < copy.Ids.Count ? copy.Ids[index] : null;

    private IEnumerable<ScrollBar> ScrollBars() => html.GetVisualChildren().OfType<ScrollBar>();

    // Reads every stylesheet the page links to that's beside it, off the window's thread.
    private static async Task<Dictionary<string, string>> ReadStylesheetsAsync(PageStructure structure, string? pageFolder)
    {
        Dictionary<string, string> read = new(StringComparer.Ordinal);
        foreach (var element in structure.Elements)
        {
            if (element.Name != "link" || element.Attribute("href") is not { } href || read.ContainsKey(href)
                || element.Attribute("rel") is not { } rel || !rel.Contains("stylesheet", StringComparison.OrdinalIgnoreCase))
                continue;
            if (PageResources.Find(pageFolder, href) is { } path && await PageResources.ReadStylesheetAsync(path) is { } css)
                read[href] = css;
        }

        return read;
    }

    private void OnStylesheetLoad(object? sender, HtmlRendererRoutedEventArgs<HtmlStylesheetLoadEventArgs> e)
    {
        // Something given stops HtmlRenderer reading or downloading it itself; an empty sheet isn't enough.
        e.Event.SetStyleSheet = e.Event.Src is { } source && stylesheets.TryGetValue(source, out var css) ? css : "/* not loaded */";
    }

    private void OnImageLoad(object? sender, HtmlRendererRoutedEventArgs<HtmlImageLoadEventArgs> e)
    {
        var load = e.Event;
        // HtmlRenderer decodes data: images itself.
        if (load.Src?.TrimStart().StartsWith("data:", StringComparison.OrdinalIgnoreCase) == true)
            return;
        load.Handled = true;
        if (PageResources.Find(folder, load.Src) is not { } path)
        {
            load.Callback();
            return;
        }

        FileInfo file = new(path);
        DateTime written;
        long length;
        try
        {
            written = file.Exists ? file.LastWriteTimeUtc : default;
            length = file.Exists ? file.Length : -1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            load.Callback();
            return;
        }

        if (images.TryGetValue(path, out var known) && known.Written == written && known.Length == length)
        {
            GiveImage(load, known.Image);
            return;
        }

        var ticket = latestShow;
        var loadingFolder = folder;
        _ = Task.Run(async () =>
        {
            Bitmap? image = null;
            try
            {
                if (await PageResources.ReadAsync(path, PageResources.MaximumImageSize) is { } bytes)
                    image = new Bitmap(new MemoryStream(bytes));
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
            {
                // Not an image Avalonia can decode; it's drawn as missing.
            }

            Dispatcher.UIThread.Post(() =>
            {
                // The page changed folders meanwhile; this image belongs to another.
                if (!string.Equals(loadingFolder, folder, StringComparison.Ordinal))
                {
                    image?.Dispose();
                    return;
                }

                if (images.TryGetValue(path, out var replaced) && replaced.Image != image)
                    retired.Add(replaced.Image);
                images[path] = (written, length, image);
                if (ticket == latestShow)
                    GiveImage(load, image);
            });
        });
    }

    private static void GiveImage(HtmlImageLoadEventArgs load, Bitmap? image)
    {
        try
        {
            if (image is null)
                load.Callback();
            else
                load.Callback(image);
        }
        catch (Exception exception) when (exception is ObjectDisposedException or InvalidOperationException)
        {
            // The drawing that asked for it has been replaced.
        }
    }

    // Lets go of images no drawing uses any more: the last folder's, and ones whose files have changed.
    private void DisposeRetired()
    {
        foreach (var image in retired)
            image?.Dispose();
        retired.Clear();
    }
}
