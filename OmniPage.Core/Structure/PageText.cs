namespace OmniPage.Core.Structure;

/// <summary>
/// A run of text as it's written in the page, between tags: <see cref="Start"/> to <see cref="End"/>, with character
/// references such as <c>&amp;amp;</c> still written out. Comments aren't text.
/// </summary>
/// <param name="Parent">The element it's in, as its index in <see cref="PageStructure.Elements"/>, or <see langword="null"/> for none.</param>
/// <param name="Start">Where it begins.</param>
/// <param name="End">Just past where it ends.</param>
public sealed record PageText(int? Parent, int Start, int End);
