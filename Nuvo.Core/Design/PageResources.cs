using Nuvo.Core.Pages;

namespace Nuvo.Core.Design;

/// <summary>
/// The files a page uses, such as stylesheets and images, found beside it. The design view draws a page from files on
/// this computer only: it never fetches from the web, so opening a page saved from it tells no one.
/// </summary>
public static class PageResources
{
    /// <summary>The largest stylesheet read.</summary>
    public const long MaximumStylesheetSize = 1024 * 1024;

    /// <summary>The largest image read.</summary>
    public const long MaximumImageSize = 8 * 1024 * 1024;

    /// <summary>
    /// The file <paramref name="reference"/>, as a page in <paramref name="folder"/> writes it, names: a relative path
    /// or a <c>file:</c> address. <see langword="null"/> for anything else, such as a web address, a path from a site's
    /// root, which the folder can't say, or any reference from an untitled page.
    /// </summary>
    public static string? Find(string? folder, string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return null;
        var trimmed = reference.Trim();
        try
        {
            if (trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                return Uri.TryCreate(trimmed, UriKind.Absolute, out var address) && address.IsFile ? Path.GetFullPath(address.LocalPath) : null;
            if (folder is null || trimmed.StartsWith('/') || trimmed.StartsWith('\\') || HasScheme(trimmed) || Path.IsPathRooted(trimmed))
                return null;

            // What follows ? or # is for a server, not a file's name.
            var end = trimmed.IndexOfAny(['?', '#']);
            var path = Uri.UnescapeDataString(end < 0 ? trimmed : trimmed[..end]);
            return path.Length == 0 ? null : Path.GetFullPath(Path.Combine(folder, path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// How a page in <paramref name="folder"/> names the file at <paramref name="path"/>: a relative address, with
    /// <c>/</c> between folders and each name escaped, so it works on any server; or a <c>file:</c> address when there's
    /// no relative one, as from an untitled page or to another drive. <see cref="Find"/> reads it back.
    /// </summary>
    public static string Reference(string? folder, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        var relative = folder is null ? null : Path.GetRelativePath(Path.GetFullPath(folder), full);
        if (relative is null || Path.IsPathRooted(relative))
            return new Uri(full).AbsoluteUri;
        var names = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return string.Join('/', names.Select(name => name == ".." ? name : Uri.EscapeDataString(name)));
    }

    /// <summary>
    /// Reads the stylesheet at <paramref name="path"/>, in whatever encoding it's in, or gives <see langword="null"/>
    /// when it's missing, unreadable, larger than <see cref="MaximumStylesheetSize"/>, or not text.
    /// </summary>
    public static async Task<string?> ReadStylesheetAsync(string path, CancellationToken cancellation = default)
    {
        var bytes = await ReadAsync(path, MaximumStylesheetSize, cancellation).ConfigureAwait(false);
        return bytes is null ? null : PageEncoding.Detect(bytes)?.Text;
    }

    /// <summary>
    /// Reads the file at <paramref name="path"/> whole, or gives <see langword="null"/> when it's missing, unreadable,
    /// or larger than <paramref name="maximumSize"/>.
    /// </summary>
    public static async Task<byte[]?> ReadAsync(string path, long maximumSize, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            FileInfo file = new(path);
            if (!file.Exists || file.Length > maximumSize)
                return null;
            var bytes = await File.ReadAllBytesAsync(path, cancellation).ConfigureAwait(false);
            // It may have grown since it was measured.
            return bytes.LongLength > maximumSize ? null : bytes;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static readonly System.Buffers.SearchValues<char> SchemeCharacters =
        System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.");

    // Whether it starts like an address with a scheme of its own, such as http:, data:, or mailto:. A Windows drive
    // letter is one letter, so it doesn't count.
    private static bool HasScheme(string reference)
    {
        var colon = reference.IndexOf(':', StringComparison.Ordinal);
        if (colon < 2)
            return false;
        var slash = reference.IndexOfAny(['/', '\\', '?', '#']);
        return (slash < 0 || colon < slash) && char.IsAsciiLetter(reference[0])
            && !reference.AsSpan(0, colon).ContainsAnyExcept(SchemeCharacters);
    }
}
