using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4456 (viewer rules S1c): what a scenario reads of the shown window's items, headless: the objects the window draws no more and no pickup targets (the host's one decision,
/// <see cref="AreaInventoryHost.Hidden"/>, the call the viewer's per-frame sync makes) and the drop map a created item lands on (<see cref="AreaDropMap.Now"/>, the viewer's composition). The drawing is not here.
/// </summary>
public sealed partial class QuestWorld
{
    private AreaObjectTargets? Targets() => _portals is null ? null : _objectTargets ??= AreaObjectTargets.From(Area.Snapshot, _portals, Map);

    /// <summary>The session's view of the shown map's items now.</summary>
    public SessionMapInventory? MapInventory() => Session.QueryMapInventory(new SessionMapId(MapNumber));

    /// <summary>The objects of the shown window that are not drawn and are no pickup target now (taken, destroyed, switched off, piled).</summary>
    public IReadOnlySet<AreaObjectKey> Hidden() => Inventory.Hidden(Session, MapNumber, MapInventory(), Targets()?.Undrawn(Session));

    /// <summary>The shown map as a drop reads it now (the hero's, the companions' and the created critters' cells are live).</summary>
    public AreaDropMap DropMap() => AreaDropMap.Now((AreaGridSession)Hero.Session!, Area.Snapshot.Objects, PcOverlay.Pc() ?? AreaOccupancy.None,
        Targets()?.Gone(Session) ?? new HashSet<AreaObjectKey>(), row => AreaPcOverlay.CritterDead(Combat, Session, MapNumber, row.Key), PcOverlay.KnownTraps(), PcOverlay.CreatedTiles(), PcOverlay.MovedBodies());
}
