using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaKitSheets"/>; kept out of the player's game.</summary>
internal static class AreaKitSheetsProbes
{
    /// <summary>The arts whose page draws its sheet from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> ShownForSelfTest() => [.. AreaKitSheets.Bar.Sheets.Keys.Union(AreaKitSheets.Menu.Sheets.Keys).Order()];

    /// <summary>ARC-UI-3182: the arts, round buttons and flat controls the bar panel publishes now (none while a menu screen is up), for the self-test.</summary>
    internal static (IReadOnlyCollection<int> Sheets, IReadOnlyCollection<int> Rounds, IReadOnlyCollection<int> Faces) BarShownForSelfTest() => ([.. AreaKitSheets.Bar.Sheets.Keys], [.. AreaKitSheets.Bar.Rounds.Keys], [.. AreaKitSheets.Bar.Faces.Keys]);

    /// <summary>ARC-UI-3182: the arts whose page draws its sheet from the menu screen's kit now (the creation editor), for the self-test.</summary>
    internal static IReadOnlyCollection<int> MenuShownForSelfTest() => [.. AreaKitSheets.Menu.Sheets.Keys.Order()];

    /// <summary>The arts whose round button draws from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> RoundShownForSelfTest() => [.. AreaKitSheets.Bar.Rounds.Keys.Union(AreaKitSheets.Menu.Rounds.Keys).Order()];

    /// <summary>The arts whose flat control draws from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> FacesShownForSelfTest() => [.. AreaKitSheets.Bar.Faces.Keys.Union(AreaKitSheets.Menu.Faces.Keys).Order()];

    /// <summary>ARC-UI-3182: the arts whose flat control draws from the menu screen's kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> MenuFacesShownForSelfTest() => [.. AreaKitSheets.Menu.Faces.Keys.Order()];

    /// <summary>ARC-UI-3182: the arts whose round button draws from the menu screen's kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> MenuRoundShownForSelfTest() => [.. AreaKitSheets.Menu.Rounds.Keys.Order()];
}
