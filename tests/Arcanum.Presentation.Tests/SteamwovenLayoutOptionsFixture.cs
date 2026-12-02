using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-DEV-3615: variants of <see cref="SteamwovenLayoutOptions"/> that only tests need.</summary>
internal static class SteamwovenLayoutOptionsFixture
{
    /// <summary>These options with the world side rectangles running to the window's edges.</summary>
    public static SteamwovenLayoutOptions WithWorldToEdges(this SteamwovenLayoutOptions options) =>
        options with { Column = options.Column with { WorldToEdges = true } };
}
