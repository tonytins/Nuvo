namespace OmniPage.Core.Pages;

/// <summary>Why a page couldn't be opened or saved.</summary>
public enum PageFileProblem
{
    /// <summary>There's no file there.</summary>
    Missing,

    /// <summary>The file couldn't be read, such as for permissions or a disk error.</summary>
    Unreadable,

    /// <summary>The file is larger than <see cref="PageDocument.MaximumSize"/>.</summary>
    TooLarge,

    /// <summary>The file isn't text.</summary>
    NotText,

    /// <summary>The page's encoding can't write one of its characters; <see cref="PageFileException.InnerException"/> says which.</summary>
    Unencodable,

    /// <summary>The file couldn't be written; whatever was there is left as it was.</summary>
    Unwritable,
}
