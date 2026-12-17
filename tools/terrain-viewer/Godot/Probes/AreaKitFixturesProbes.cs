using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaKitFixtures"/>; kept out of the player's game.</summary>
internal static class AreaKitFixturesProbes
{
    /// <summary>The ids drawn from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<string> ShownForSelfTest() => [.. AreaKitFixtures.Held.Keys.Union(AreaKitFixtures.HeldMenu.Keys).Order()];

    /// <summary>ARC-UI-3182: the ids the bar panel publishes now (none while a menu screen is up), for the self-test.</summary>
    internal static IReadOnlyCollection<string> BarShownForSelfTest() => [.. AreaKitFixtures.Held.Keys.Order()];

    /// <summary>ARC-UI-3182: the ids the menu screen publishes now, for the self-test.</summary>
    internal static IReadOnlyCollection<string> MenuShownForSelfTest() => [.. AreaKitFixtures.HeldMenu.Keys.Order()];

    /// <summary>The ids drawn from the kit, and the ids a stand-in took the place of, since <see cref="ResetForSelfTest"/>.</summary>
    internal static IReadOnlyCollection<string> DrawnForSelfTest() => [.. AreaKitFixtures.Drawn.Order()];

    /// <summary>Where <see cref="Draw"/> last laid the fixture <paramref name="id"/> since <see cref="ResetForSelfTest"/>, in units; null when it did not.</summary>
    internal static Rect2? PlaceForSelfTest(string id) => AreaKitFixtures.DrawnAt.TryGetValue(id, out var place) ? place : null;

    /// <summary>ARC-UI-4716: every place the fixture <paramref name="id"/> was laid since <see cref="ResetForSelfTest"/>, for a part drawn more than once.</summary>
    internal static IReadOnlyCollection<Rect2> PlacesForSelfTest(string id) => AreaKitFixtures.DrawnPlaces.TryGetValue(id, out var places) ? places : [];

    internal static void ResetForSelfTest()
    {
        AreaKitFixtures.Drawn.Clear();
        AreaKitFixtures.DrawnAt.Clear();
        AreaKitFixtures.DrawnPlaces.Clear();
    }
}
