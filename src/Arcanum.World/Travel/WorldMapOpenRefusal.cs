namespace Arcanum.World;

/// <summary>Why the world map did not open. The first four are the original's own (0x5607E0, ledger WM3, WM7), in its order; from <see cref="NotOnStartMap"/> on they are the
/// project's: the original has its files at hand, draws the map around the map's own area off the start map, and opens it while the hero walks.</summary>
public enum WorldMapOpenRefusal
{
    None,
    /// <summary>The 4,000 real milliseconds after an encounter (0x560720): message 602.</summary>
    AfterEncounter,
    /// <summary>The hero's sector is on the map's blocked list (0x4D0EE0): message 605.</summary>
    SectorBlocked,
    /// <summary>The exit gate of combat mode refuses (0x4B3D90): message 600.</summary>
    UnderAttack,
    /// <summary>The module has no world map that reads (0x560AA0), or the shown map has no area to stand at (0x560FA0): message 605.</summary>
    NotAvailable,
    /// <summary>The project's: off the start map on a map that has an area, where the original opens the map without travel. The player is told 605.</summary>
    NotOnStartMap,
    /// <summary>The project's: the files are still read in the background; the press is kept (<see cref="WorldMapPress"/>).</summary>
    Loading,
    /// <summary>The project's: a change of map is under way.</summary>
    TransferPending,
    /// <summary>The project's: the hero is between two cells.</summary>
    HeroMoving,
}
