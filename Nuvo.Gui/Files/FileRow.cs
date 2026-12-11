using Avalonia;
using FluentIcons.Common;
using Nuvo.Core.Pages;

namespace Nuvo.Gui.Files;

/// <summary>A file or folder as the Files group shows it, indented by how far down it is.</summary>
/// <param name="Path">Its full path.</param>
/// <param name="Name">What the row says.</param>
/// <param name="Indent">How far it's indented.</param>
/// <param name="Icon">A folder, a page, or another file.</param>
/// <param name="IsPage">Whether Nuvo opens it; other files are quieter.</param>
/// <param name="IsOpen">Whether it's the page open, which stands out.</param>
public sealed record FileRow(string Path, string Name, Thickness Indent, Symbol Icon, bool IsPage, bool IsOpen)
{
    /// <summary>The row for <paramref name="file"/>, which is <paramref name="openPage"/> when they're one path.</summary>
    public static FileRow For(SiteFile file, string? openPage)
    {
        ArgumentNullException.ThrowIfNull(file);
        var name = file.IsUnreadable ? Words.Get(TextKeys.FilesFolderUnreadable, file.Name) : file.Name;
        var icon = file.IsFolder ? Symbol.Folder : file.IsPage ? Symbol.Globe : Symbol.Document;
        var isOpen = SiteFolder.SamePath(file.Path, openPage);
        return new FileRow(file.Path, name, new Thickness(file.Depth * Structure.OutlineRow.IndentPerLevel, 0, 0, 0), icon, file.IsPage, isOpen);
    }
}
