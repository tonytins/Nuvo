namespace OmniPage.Core.Pages;

/// <summary>A page couldn't be opened or saved. The app turns <see cref="Problem"/> into words for people.</summary>
public sealed class PageFileException : Exception
{
    public PageFileException(PageFileProblem problem, string path, Exception? inner = null)
        : base($"{problem}: {path}{(inner is null ? "" : $" ({inner.Message})")}", inner)
    {
        Problem = problem;
        Path = path;
    }

    /// <summary>What went wrong.</summary>
    public PageFileProblem Problem { get; }

    /// <summary>The file, as a full path.</summary>
    public string Path { get; }

    /// <summary>The file's name, for messages.</summary>
    public string Name => System.IO.Path.GetFileName(Path);
}
