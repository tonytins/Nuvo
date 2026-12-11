namespace Nuvo.Core.Pages;

/// <summary>A file or folder in a <see cref="SiteListing"/>.</summary>
/// <param name="Path">Its full path.</param>
/// <param name="Name">Its name.</param>
/// <param name="Depth">How many folders down from the listed one it is; 0 is in that folder itself.</param>
/// <param name="IsFolder">Whether it's a folder, listed with what's in it after it.</param>
/// <param name="IsPage">Whether it's a web page, which Nuvo opens.</param>
/// <param name="IsUnreadable">Whether it's a folder whose contents couldn't be read, so none are listed.</param>
public sealed record SiteFile(string Path, string Name, int Depth, bool IsFolder, bool IsPage, bool IsUnreadable = false);

/// <summary>What <see cref="SiteFolder.List"/> found.</summary>
/// <param name="Folder">The folder listed, as a full path.</param>
/// <param name="Files">Its files and folders, each folder followed by what's in it.</param>
/// <param name="IsCut">Whether there was more than <see cref="SiteFolder.MaximumFiles"/>, so the rest isn't listed.</param>
public sealed record SiteListing(string Folder, IReadOnlyList<SiteFile> Files, bool IsCut);

/// <summary>Why a folder couldn't be listed.</summary>
public sealed class SiteFolderException(string folder, Exception inner)
    : Exception($"The folder {folder} couldn't be listed: {inner.Message}", inner)
{
    /// <summary>The folder.</summary>
    public string Folder { get; } = folder;
}

/// <summary>
/// The files beside a page, after Dreamweaver's Files panel: its folder and the folders in it, as a list of rows,
/// folders first, each followed by what's in it. A page can be opened from anywhere, even a home folder, so the listing
/// stops at <see cref="MaximumFiles"/> and <see cref="MaximumDepth"/>; it walks the folders without recursion, and
/// doesn't follow links to folders, which can loop.
/// </summary>
public static class SiteFolder
{
    /// <summary>The most files and folders listed.</summary>
    public const int MaximumFiles = 2000;

    /// <summary>How many folders down the listing goes.</summary>
    public const int MaximumDepth = 8;

    private static readonly string[] PageExtensions = [".html", ".htm", ".xhtml"];

    /// <summary>
    /// Whether two full paths name one file, as the file system compares names: by case on Linux, and ignoring it on
    /// macOS and Windows, whose usual file systems do.
    /// </summary>
    public static bool SamePath(string? first, string? second) =>
        first is not null && second is not null
        && string.Equals(first, second, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="path"/> names a web page by its extension, as the Open dialog's filter does.</summary>
    public static bool IsPage(string path) =>
        PageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Lists <paramref name="folder"/>. Names starting with a dot, such as <c>.git</c>, are left out, as file managers
    /// hide them. A folder inside it that can't be read is listed, marked, without its contents.
    /// </summary>
    /// <exception cref="SiteFolderException"><paramref name="folder"/> itself is missing or can't be read.</exception>
    public static SiteListing List(string folder, int maximumFiles = MaximumFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumFiles);
        string full;
        List<SiteFile> top;
        try
        {
            full = Path.GetFullPath(folder);
            top = Entries(full, 0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            throw new SiteFolderException(folder, exception);
        }

        List<SiteFile> files = [];
        // Rows still to list, the next on top; a folder's contents go on the stack in its place once it's listed.
        Stack<SiteFile> pending = new(Enumerable.Reverse(top));
        while (pending.TryPop(out var file))
        {
            if (files.Count == maximumFiles)
                return new SiteListing(full, files, IsCut: true);
            if (!file.IsFolder || file.Depth + 1 > MaximumDepth || IsLink(file.Path))
            {
                files.Add(file);
                continue;
            }

            List<SiteFile> inside;
            try
            {
                inside = Entries(file.Path, file.Depth + 1);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                files.Add(file with { IsUnreadable = true });
                continue;
            }

            files.Add(file);
            for (var index = inside.Count - 1; index >= 0; index--)
                pending.Push(inside[index]);
        }

        return new SiteListing(full, files, IsCut: false);
    }

    // One folder's entries, folders first, each part by name as people read it rather than by character code.
    private static List<SiteFile> Entries(string folder, int depth)
    {
        DirectoryInfo directory = new(folder);
        return
        [
            .. directory.EnumerateFileSystemInfos()
                .Where(entry => !entry.Name.StartsWith('.'))
                .Select(entry => entry is DirectoryInfo
                    ? new SiteFile(entry.FullName, entry.Name, depth, IsFolder: true, IsPage: false)
                    : new SiteFile(entry.FullName, entry.Name, depth, IsFolder: false, IsPage: IsPage(entry.Name)))
                .OrderBy(entry => entry.IsFolder ? 0 : 1)
                .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    private static bool IsLink(string path)
    {
        try
        {
            return new DirectoryInfo(path).LinkTarget is not null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder that can't be asked about isn't walked into.
            return true;
        }
    }
}
