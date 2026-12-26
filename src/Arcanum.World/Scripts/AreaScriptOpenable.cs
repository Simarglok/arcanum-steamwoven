// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>ARC-SCRIPT-1164 (WO3, WO4): what a script's lock and open actions need of a portal or container of the shown map: the session's lock identity and T0 baseline (<see cref="GameSessionOwner.QueryOpenable"/>) and, for a portal, its ART
/// (<see cref="PortalArt"/>, the frames a toggle steps through, ledger LK10); for a container the ART's frame count (it opens to frame 1 when it has a second frame).</summary>
public sealed record AreaScriptOpenable(SessionOpenable Openable, SessionOpenableBaseline Baseline, Arcanum.Simulation.Locks.PortalArt? Art, int FrameCount)
{
    /// <summary>Whether a toggle of the closed object ends open: a portal has an open frame (<see cref="Arcanum.Simulation.Locks.PortalFrameRules.Toggled"/> from frame 0), a container a second frame.</summary>
    public bool CanOpen => Art is { } art ? Arcanum.Simulation.Locks.PortalFrameRules.Toggled(art, 0) != 0 : FrameCount > 1;

    /// <summary>The frame a toggle leaves from <paramref name="frame"/>: a portal's (<see cref="Arcanum.Simulation.Locks.PortalFrameRules.Toggled"/>), a container's previous frame when it is open (not frame 0) and 1 (its next frame) when closed (ledger WO4) with a second frame.</summary>
    public int ToggledFrame(int frame) => Art is { } art ? Arcanum.Simulation.Locks.PortalFrameRules.Toggled(art, frame) : frame != 0 ? frame - 1 : FrameCount > 1 ? 1 : 0;
}
