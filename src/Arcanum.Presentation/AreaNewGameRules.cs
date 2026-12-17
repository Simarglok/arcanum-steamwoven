namespace Arcanum.Presentation;

/// <summary>ARC-DEV-4737: the shown scene, as a new game reads it.</summary>
/// <param name="ShownMapName">The shown map's name in map mode; null in the exterior mode.</param>
/// <param name="FromStart">This scene's session came from its start, not from a transfer or a load.</param>
/// <param name="SectorMoved">--sector moved the scene's start.</param>
public readonly record struct AreaShownScene(bool Loaded, bool InCave, string? ShownMapName, int CurrentMap, bool FromStart, bool SectorMoved);

/// <summary>
/// ARC-UI-011, ARC-UI-012, ARC-DEV-4737: whether a new game can start on the shown scene, which map the start scene loads when it
/// cannot, and whether a scene flow can begin. The original's new game puts the PC on the start map (runtime map 1) at its map-list
/// location. Godot-free.
/// </summary>
public static class AreaNewGameRules
{
    /// <summary>Why the shown scene is not the start scene a new game starts on; null when it is.</summary>
    public static string? StartSceneRefusal(AreaShownScene scene)
    {
        if (!scene.Loaded) return "no scene";
        if (scene.InCave) return "the shown map is the Crash Site cave";
        if (scene.ShownMapName is { } map && scene.CurrentMap != 1) return $"the shown map is {map}";
        if (!scene.FromStart) return "this scene's session came from a transfer or a load, not from its start";
        if (scene.SectorMoved) return "--sector moved the scene's start away from the map list's start";
        return null;
    }

    /// <summary>The start scene's map name: none for a launch of the exterior; else the shown start map's, or the map list's runtime map 1.
    /// <c>Why</c> says why it is not known here.</summary>
    public static (string? MapName, string? Why) StartMap(string? launchMapName, int currentMap, string? shownMapName, string? listStartName)
    {
        if (launchMapName is null) return (null, null);
        if (currentMap == 1 && shownMapName is not null) return (shownMapName, null);
        return listStartName is not null ? (listStartName, null) : (null, "the map list's start map (runtime map 1) is not known on the shown map");
    }

    /// <summary>Why the start scene cannot be loaded now; null when it can.</summary>
    public static string? SceneFlowRefusal(bool resetOrReload, bool mapLoading, bool flowRunning) => resetOrReload ? "a reset or reload is in progress"
        : mapLoading ? "another map is loading"
        // ARC-UI-026: a quit and a death (or two deaths) never load the start scene twice at once.
        : flowRunning ? "the start scene is loading" : null;
}
