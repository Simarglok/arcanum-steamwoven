// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// The critter a transform destroyed, as the rest of the same blow still finds it (ledger ARC-SCRIPT-6633). The original only flags it destroyed and leaves the object in place with its tile, hit points and picture, so its taking-damage
/// script (23), asked again by the next damage of the blow, transforms it once more and a second critter stands beside the first. Ours removes a created critter from the session, so what the script and the transform read is kept here.
/// Read in the Original setting only (<see cref="CombatAnomalyProfile.GoneTargetAsksDamageScript"/>). Only the last one is kept, and never saved: the damages of a blow follow each other at once.
/// </summary>
public sealed partial class AreaUseScriptHost
{
    private sealed record GoneCritter(ScrObjectRef Object, AreaObjectRecord Row, CellCoord Cell, AreaScriptVitals Vitals, NeighborDirection? Facing);

    private GoneCritter? _lastGone;

    private GoneCritter? Gone(ScrObjectRef obj) => _lastGone is { } gone && gone.Object == obj && _session.Rules.Combat.GoneTargetAsksDamageScript ? gone : null;

    /// <summary>The second transform of a critter that is gone already (0x447220 case 0x28 tests no destroyed flag): the new critter on the old tile with the old shares and rotation. The destroy after it (0x43CCA0) returns at once on the
    /// flag: no destroy script, no drops, no leader links. Null when something refused: nothing is left of it then.</summary>
    private ScrObjectRef? TransformGone(ScrObjectStateRequest request, GoneCritter gone)
    {
        if (MakeCritterOf(request, gone.Cell, gone.Facing) is not { } made) return null;
        if (!CarryShares(made, TransformPercents(gone.Vitals)))
        {
            _session.DestroyCreatedObject(_session.Version, made, scripts: ItemScripts);
            LastTransformed = null;
            return null;
        }
        return new(_shownMap, made);
    }

    // Makes the critter of a transform on the tile and tells the host. TI5c (F2, 0x502880, 0x502930): it takes the old object's art rotation, a follower's too (0x447E89 has no follower test). Steamwoven keeps that as its recorded place (npc.pos),
    // which the AI host reads once, when it hosts the critter: so it is written before anything syncs that host. A critter that is taken away again takes its place with it.
    private string? MakeCritterOf(ScrObjectStateRequest request, CellCoord cell, NeighborDirection? facing)
    {
        if (_session.CreateObject(_session.Version, SessionCreatedKind.Critter, request.Value + AreaPrototypeItems.PrototypeOffset, new SessionMapId(_shownMap), cell).Object is not { } critter) return null;
        LastTransformed = critter;
        if (facing is { } turned) _session.RecordNpcPlace(_session.Version, new SessionMapId(_shownMap), critter.Entity, cell, turned);
        _world!.CritterMade(critter.Entity);
        return critter.Entity;
    }

    private bool CarryShares(string made, (int HitPoints, int Fatigue) percents) => percents is (100, 100) || _world?.CarryVitals?.Invoke(made, percents.HitPoints, percents.Fatigue) == true;
}
