using System.Text.Json.Serialization;

namespace Nuvo.Core.Styles;

/// <summary>
/// The look a page is drawn in, which its stylesheets ask for with <c>prefers-color-scheme</c>. Light comes first,
/// as it's what browsers take when the reader has no preference, and what pgmk takes when it isn't told.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ColorScheme>))]
public enum ColorScheme
{
    /// <summary>Dark text on light.</summary>
    [JsonStringEnumMemberName("light")]
    Light,

    /// <summary>Light text on dark.</summary>
    [JsonStringEnumMemberName("dark")]
    Dark,
}
