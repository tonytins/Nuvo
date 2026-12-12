namespace Nuvo.Core.Pages;

/// <summary>
/// A page open in Nuvo: a file, or an untitled page, which has no file until Save As gives it one. Saving writes
/// the text exactly as edited, in the encoding the file had, through a temporary file, so a failed save leaves the
/// file as it was.
/// </summary>
/// <remarks>Use it from one thread, as the app does from its window's.</remarks>
public sealed class PageDocument
{
    /// <summary>The largest file Nuvo opens: far past any hand-made page, and small enough to edit smoothly.</summary>
    public const long MaximumSize = 8 * 1024 * 1024;

    /// <summary>
    /// What a new page starts as: an empty paragraph, as FrontPage's, so there's a line to type on and a block to put
    /// things after. Its <c>&amp;nbsp;</c> is the placeholder typing and inserting replace.
    /// </summary>
    public const string BlankPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>Untitled</title>
        </head>
        <body>
          <p>&nbsp;</p>
        </body>
        </html>

        """;

    /// <summary>Where the caret starts on a new page: in its paragraph, before the placeholder.</summary>
    public static int BlankPageCaret { get; } = BlankPage.IndexOf("<p>&nbsp;", StringComparison.Ordinal) + "<p>".Length;

    private readonly SemaphoreSlim writing = new(1, 1);

    private PageDocument(string? path, string text, PageEncoding encoding)
    {
        Path = path;
        SavedText = text;
        Encoding = encoding;
    }

    /// <summary>The file, as a full path, or <see langword="null"/> for an untitled page.</summary>
    public string? Path { get; }

    /// <summary>Whether it's an untitled page, which has no file yet.</summary>
    public bool IsUntitled => Path is null;

    /// <summary>The file's name, or <see langword="null"/> for an untitled page.</summary>
    public string? FileName => Path is null ? null : System.IO.Path.GetFileName(Path);

    /// <summary>The text as it was opened or last saved, or as an untitled page began.</summary>
    public string SavedText { get; private set; }

    /// <summary>The encoding the file is written in, which saving keeps.</summary>
    public PageEncoding Encoding { get; }

    /// <summary>An untitled page starting from <paramref name="text"/>, written in UTF-8 when it's saved.</summary>
    public static PageDocument Untitled(string text = BlankPage)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new PageDocument(null, text, PageEncoding.Utf8);
    }

    /// <summary>Opens a page.</summary>
    /// <param name="path">The file.</param>
    /// <param name="maximumSize">The largest file to read; <see cref="MaximumSize"/> unless a test needs less.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <exception cref="PageFileException">It's missing, unreadable, too large, or not text.</exception>
    public static async Task<PageDocument> OpenAsync(string path, long maximumSize = MaximumSize, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumSize);
        var full = System.IO.Path.GetFullPath(path);
        byte[] bytes;
        try
        {
            FileInfo file = new(full);
            if (!file.Exists)
                throw new PageFileException(Directory.Exists(full) ? PageFileProblem.NotText : PageFileProblem.Missing, full);
            if (file.Length > maximumSize)
                throw new PageFileException(PageFileProblem.TooLarge, full);
            bytes = await File.ReadAllBytesAsync(full, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new PageFileException(PageFileProblem.Unreadable, full, exception);
        }

        // The file may have grown between the check and the read.
        if (bytes.LongLength > maximumSize)
            throw new PageFileException(PageFileProblem.TooLarge, full);
        if (PageEncoding.Detect(bytes) is not var (text, encoding))
            throw new PageFileException(PageFileProblem.NotText, full);
        return new PageDocument(full, text, encoding);
    }

    /// <summary>Writes <paramref name="text"/> to the file, replacing it only once all of it is written.</summary>
    /// <exception cref="InvalidOperationException">The page is untitled; save it with <see cref="SaveAsAsync"/>.</exception>
    /// <exception cref="PageFileException">It couldn't be written, or its encoding can't hold the text; the file is left as it was.</exception>
    public async Task SaveAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Path is null)
            throw new InvalidOperationException("An untitled page has no file to save to; save it with SaveAsAsync.");

        // One write at a time, so a slow save can't land after a later one and leave older text in the file.
        await writing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteAsync(Path, text, Encoding, cancellationToken).ConfigureAwait(false);
            SavedText = text;
        }
        finally
        {
            writing.Release();
        }
    }

    /// <summary>
    /// Writes <paramref name="text"/> to <paramref name="path"/>, in this page's encoding, replacing a file already
    /// there only once all of it is written, and returns the page there, which is the one to edit from now on.
    /// Replacing a file is the caller's to confirm, as a save dialog does.
    /// </summary>
    /// <exception cref="PageFileException">It couldn't be written, or the encoding can't hold the text; any file there is left as it was.</exception>
    public async Task<PageDocument> SaveAsAsync(string path, string text, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);
        var full = System.IO.Path.GetFullPath(path);
        await WriteAsync(full, text, Encoding, cancellationToken).ConfigureAwait(false);
        return new PageDocument(full, text, Encoding);
    }

    /// <summary>
    /// The file a Save As goes to when someone names <paramref name="path"/>: as named, or with <c>.html</c> added when
    /// the name has no extension.
    /// </summary>
    public static string WithHtmlExtension(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return System.IO.Path.HasExtension(path) ? path : path + ".html";
    }

    // Writes through a temporary file beside the target, so a failed write leaves whatever was there as it was. A
    // link is followed, so the file it points to is replaced, not the link; a file's permissions are kept.
    private static async Task WriteAsync(string path, string text, PageEncoding encoding, CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = encoding.Encode(text);
        }
        catch (UnencodableTextException exception)
        {
            throw new PageFileException(PageFileProblem.Unencodable, path, exception);
        }

        string? temporary = null;
        try
        {
            // Only a link is resolved: resolving a file that doesn't exist yet, as Save As makes, throws.
            FileInfo file = new(path);
            var target = file.LinkTarget is null ? path : file.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
            var folder = System.IO.Path.GetDirectoryName(target) ?? throw new IOException("The file has no folder.");
            temporary = System.IO.Path.Combine(folder, $".{System.IO.Path.GetFileName(target)}.{Guid.NewGuid():N}.saving");

            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                // On disk, not just in the system's cache, before it replaces the file.
                stream.Flush(flushToDisk: true);
            }

            if (!OperatingSystem.IsWindows() && File.Exists(target))
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
            File.Move(temporary, target, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (temporary is not null)
                DeleteQuietly(temporary);
            if (exception is OperationCanceledException)
                throw;
            throw new PageFileException(PageFileProblem.Unwritable, path, exception);
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The save already failed and says so; a stray temporary file is the lesser problem.
        }
    }
}
