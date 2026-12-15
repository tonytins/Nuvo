using System.Text;
using System.Xml;
using System.Xml.Linq;
using Nuvo.Core.Pages;

namespace Nuvo.Core.Settings;

/// <summary>What was wrong with a settings file.</summary>
public enum SettingsProblemKind
{
    /// <summary>It couldn't be read from the disk.</summary>
    Unreadable,

    /// <summary>It's larger than <see cref="NuvoSettings.MaximumSize"/>.</summary>
    TooLarge,

    /// <summary>It isn't well-formed XML.</summary>
    NotXml,

    /// <summary>It's XML, but not Nuvo's settings.</summary>
    NotNuvo,

    /// <summary>It's from a newer Nuvo, whose settings this one can't be sure of.</summary>
    Newer,

    /// <summary>It was read, but some entries in it couldn't be used.</summary>
    Skipped,
}

/// <summary>
/// What was wrong with a settings file, and what to say about it: the reason it couldn't be read, the line it isn't
/// XML at, the name its root has, the version it is, or how many entries were skipped.
/// </summary>
public sealed record SettingsProblem(SettingsProblemKind Kind, string Path, string Detail);

/// <summary>
/// What Nuvo remembers between runs: the pages opened and saved most recently, and whether the start page shows when
/// Nuvo starts with no page named.
/// </summary>
/// <remarks>
/// <para>Kept as XML: <c>&lt;Nuvo version="1"&gt;&lt;Start showAtStartup="true"/&gt;&lt;Recent path="…"/&gt;…&lt;/Nuvo&gt;</c>.
/// A newer Nuvo may add to it, so an element or attribute this doesn't know is kept and
/// written back. Reading never throws: a file this can't use gives the defaults and a problem to report, and isn't
/// saved over, so neither a newer Nuvo's settings nor a hand-edited file with a slip in it is lost. Entries this can't
/// use in a file it can read are skipped, and said so, and the rest is saved as usual.</para>
/// <para>Use one from one thread; <see cref="ToBytes"/> what's to be saved there, and <see cref="Save"/> it anywhere.</para>
/// </remarks>
public sealed class NuvoSettings
{
    /// <summary>The newest settings format this reads.</summary>
    public const int SupportedVersion = 1;

    /// <summary>How many recent pages are kept, newest first.</summary>
    public const int MostRecent = 10;

    /// <summary>The largest settings file this reads: far past any real one.</summary>
    public const long MaximumSize = 1024 * 1024;

    private readonly List<string> recent = [];

    // What a newer Nuvo wrote that this doesn't know, kept to be written back.
    private readonly List<XAttribute> otherRoot = [];
    private readonly List<XAttribute> otherStart = [];
    private readonly Dictionary<string, List<XAttribute>> otherRecent = new(StringComparer.Ordinal);
    private readonly List<XElement> otherElements = [];

    /// <summary>Where the settings live: Nuvo's folder among the user's application data, such as <c>~/.config/Nuvo</c>.</summary>
    /// <remarks>
    /// Not verified: a new account may have no <c>~/.config</c> yet, and asked to verify, .NET answers with an empty
    /// path, which would put the settings in whatever folder Nuvo was started from. <see cref="Save"/> makes it.
    /// </remarks>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Nuvo", "settings.xml");

    /// <summary>Whether the start page shows when Nuvo starts with no page named.</summary>
    public bool ShowStartPage { get; set; } = true;

    /// <summary>The pages opened or saved most recently, by full path, newest first.</summary>
    public IReadOnlyList<string> RecentPages => recent;

    /// <summary>Whether <see cref="ToBytes"/> may be saved; not over a file this couldn't use, which saving would lose.</summary>
    public bool CanSave { get; private init; } = true;

    /// <summary>Puts a page at the top of the recent pages, once, keeping <see cref="MostRecent"/>.</summary>
    /// <returns>Whether it was remembered; not a path that can't be made full, or that XML can't hold.</returns>
    public bool Remember(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (FullPath(path) is not { } full || !XmlCanHold(full))
            return false;

        Forget(full);
        recent.Insert(0, full);
        if (recent.Count > MostRecent)
            recent.RemoveRange(MostRecent, recent.Count - MostRecent);
        return true;
    }

    /// <summary>Takes a page off the recent pages, such as one that's gone.</summary>
    public void Forget(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (FullPath(path) is { } full)
            recent.RemoveAll(page => SiteFolder.SamePath(page, full));
    }

    /// <summary>Takes every page off the recent pages, with anything a newer Nuvo kept beside them.</summary>
    public void ForgetAll()
    {
        recent.Clear();
        otherRecent.Clear();
    }

    /// <summary>Reads the settings at <paramref name="path"/>; a missing file is the defaults, with nothing to report.</summary>
    /// <returns>The settings, and what was wrong with the file, or <see langword="null"/>.</returns>
    public static (NuvoSettings Settings, SettingsProblem? Problem) Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        NuvoSettings Unusable() => new() { CanSave = false };

        string text;
        try
        {
            FileInfo file = new(path);
            if (!file.Exists)
                return (new NuvoSettings(), null);
            if (file.Length > MaximumSize)
                return (Unusable(), new SettingsProblem(SettingsProblemKind.TooLarge, path, ""));
            text = File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (Unusable(), new SettingsProblem(SettingsProblemKind.Unreadable, path, exception.Message));
        }

        XDocument document;
        try
        {
            // No DTDs, so no entity in the file can reach outside it or grow without end.
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException exception)
        {
            return (Unusable(), new SettingsProblem(SettingsProblemKind.NotXml, path, exception.LineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (document.Root is not { Name.LocalName: "Nuvo" } root)
            return (Unusable(), new SettingsProblem(SettingsProblemKind.NotNuvo, path, document.Root?.Name.LocalName ?? ""));
        var version = (string?)root.Attribute("version");
        if (version is not null && (!int.TryParse(version, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) || number > SupportedVersion || number < 1))
            return (Unusable(), new SettingsProblem(SettingsProblemKind.Newer, path, version));

        NuvoSettings settings = new();
        settings.otherRoot.AddRange(root.Attributes().Where(attribute => attribute.Name != "version").Select(attribute => new XAttribute(attribute)));
        var skipped = 0;
        foreach (var child in root.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Start" when child.Name.Namespace == XNamespace.None:
                    foreach (var attribute in child.Attributes())
                    {
                        if (attribute.Name != "showAtStartup")
                            settings.otherStart.Add(new XAttribute(attribute));
                        else if (bool.TryParse(attribute.Value, out var show))
                            settings.ShowStartPage = show;
                        else
                            skipped++;
                    }

                    break;
                case "Recent" when child.Name.Namespace == XNamespace.None:
                    if ((string?)child.Attribute("path") is not { Length: > 0 } page || FullPath(page) is not { } full)
                    {
                        skipped++;
                        break;
                    }

                    if (settings.recent.Count < MostRecent && !settings.recent.Exists(known => SiteFolder.SamePath(known, full)))
                    {
                        settings.recent.Add(full);
                        List<XAttribute> other = [.. child.Attributes().Where(attribute => attribute.Name != "path").Select(attribute => new XAttribute(attribute))];
                        if (other.Count > 0)
                            settings.otherRecent[full] = other;
                    }

                    break;
                default:
                    // A newer Nuvo's, kept as it was.
                    settings.otherElements.Add(new XElement(child));
                    break;
            }
        }

        var problem = skipped == 0 ? null
            : new SettingsProblem(SettingsProblemKind.Skipped, path, skipped.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return (settings, problem);
    }

    /// <summary>The settings as they're saved: UTF-8 XML, with what a newer Nuvo added kept.</summary>
    /// <exception cref="InvalidOperationException"><see cref="CanSave"/> is false.</exception>
    public byte[] ToBytes()
    {
        if (!CanSave)
            throw new InvalidOperationException("These settings came from a file they couldn't be read from, which saving would lose.");

        XElement root = new("Nuvo", new XAttribute("version", SupportedVersion), otherRoot);
        root.Add(new XElement("Start", new XAttribute("showAtStartup", ShowStartPage ? "true" : "false"), otherStart));
        foreach (var page in recent)
            root.Add(new XElement("Recent", new XAttribute("path", page), otherRecent.TryGetValue(page, out var other) ? other : null));
        root.Add(otherElements);
        XDocument document = new(new XComment(" Nuvo's settings: the recent pages, and whether the start page shows. "), root);

        using MemoryStream bytes = new();
        using (var writer = XmlWriter.Create(bytes, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\n" }))
            document.Save(writer);
        return bytes.ToArray();
    }

    /// <summary>
    /// Writes settings, as <see cref="ToBytes"/> gave them, to <paramref name="path"/>, making its folder, through a
    /// file beside it, so a failure partway leaves the old settings whole.
    /// </summary>
    /// <exception cref="IOException">They couldn't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">They couldn't be written.</exception>
    public static void Save(string path, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(bytes);
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full) ?? throw new IOException($"{full} has no folder to go in.");
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}");
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static string? FullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    // A path with a control character XML can't carry would make the whole file unwritable.
    private static bool XmlCanHold(string text)
    {
        try
        {
            XmlConvert.VerifyXmlChars(text);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }
}
