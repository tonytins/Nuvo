namespace Nuvo.Gui;

/// <summary>Nuvo's command line: <c>Nuvo [page.html]</c>.</summary>
public static class StartupArguments
{
    /// <summary>
    /// The page to open: the first argument that isn't an option. Options start with <c>-</c>, such as the
    /// <c>-psn_…</c> older macOS passes when Finder starts an app; Nuvo has none of its own yet.
    /// </summary>
    public static string? PagePath(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return arguments.FirstOrDefault(argument => !string.IsNullOrWhiteSpace(argument) && !argument.StartsWith('-'));
    }
}
