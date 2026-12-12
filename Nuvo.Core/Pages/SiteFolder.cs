namespace Nuvo.Core.Pages;

/// <summary>Paths as the file system compares them.</summary>
public static class SiteFolder
{
    /// <summary>
    /// Whether two full paths name one file, as the file system compares names: by case on Linux, and ignoring it on
    /// macOS and Windows, whose usual file systems do.
    /// </summary>
    public static bool SamePath(string? first, string? second) =>
        first is not null && second is not null
        && string.Equals(first, second, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
