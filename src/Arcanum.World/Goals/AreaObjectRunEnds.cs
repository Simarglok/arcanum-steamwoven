using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4747 (viewer rules slice S4, from the viewer's scenery animation): which goal runs end when an object of the shown map is destroyed or broken, and whose job it is (the scenery host, the door host, or the
/// session's goal table alone). One instance per host program: it keeps the ends the session refused for a pass in progress. The session, map and hosts are read at each call, as they are replaced over time.
/// </summary>
public sealed class AreaObjectRunEnds(Func<GameSessionOwner?> session, Func<int> map, Func<AreaSceneryHost?> scenery, Func<AreaDoorHost?> doors, Func<SessionSpellCaster?> caster, Action<string> log)
{
    private readonly List<(GameSessionOwner Session, string Owner, bool Kill)> _pending = [];

    /// <summary>
    /// ARC-SCRIPT-2514 (ledger BS3c, 0x43CCA0 → 0x423FF0, 0x459740): a script destroyed a scenery, container, created critter or (ARC-SCRIPT-3959) placed NPC of the shown map. Every goal run of the object ends (its loop, the eye-candy overlays and the hover: the scenery host does it with the loop,
    /// the session's goal table alone for an object with no loop) and the spell runs aimed at or cast from it hear of the destroy in the cast host. An object of another map has no run in the shown session's table.
    /// </summary>
    public void Destroyed(ScrObjectRef obj)
    {
        if (session() is not { } owner || obj.Map != map()) return;   // an empty reference has map 0, which is never shown
        var spells = caster();
        var castId = spells?.CastIdOf(obj.Code);
        bool ended;
        if (scenery() is { } host) ended = host.ObjectDestroyed(obj.Code, castId);
        else
        {
            ended = false;
            foreach (var id in new[] { obj.Code, castId }.Where(o => o is not null).Distinct())
                if (owner.QueryGoals().RunsOf(id!).Any(r => !r.Done)) ended |= End(owner, id!, kill: true);
        }
        spells?.ObjectGone(castId!);
        log($"ARC-SCRIPT-2514 object-destroyed object={obj.Code} runs-ended={ended} spell-runs-told={spells is not null}");
    }

    /// <summary>
    /// ARC-SCRIPT-2646 (ledger OD7, 0x43F1C0 → 0x424070 at level 5): a break of a container, scenery, trap, door or window of the shown map interrupts the object's goal runs before anything else of the break: a scenery's loop ends (the scenery host does it, and stops the voice),
    /// its overlays stay (no-interrupt goals). An object of another map has no run in the shown session's table.
    /// </summary>
    public void Broken(ScrObjectRef obj)
    {
        if (session() is not { } owner || obj.Map != map()) return;   // an empty reference has map 0, which is never shown
        var castId = caster()?.CastIdOf(obj.Code);
        bool ended;
        // ARC-SCRIPT-2669: a door or window's runs (70, 71, 72) are the door host's: it interrupts them and runs the end nodes (a cut closing snaps the door shut).
        if (doors() is { } door && ReferenceEquals(door.Session, owner) && door.Owns(obj.Code)) ended = door.ObjectBroken(obj.Code);
        else if (scenery() is { } host) ended = host.ObjectBroken(obj.Code, castId);
        else
        {
            ended = false;
            foreach (var id in new[] { obj.Code, castId }.Where(o => o is not null).Distinct())
                ended |= End(owner, id!, kill: false);
        }
        log($"ARC-SCRIPT-2646 object-broken object={obj.Code} runs-ended={ended}");
    }

    /// <summary>Tries again the ends the session refused for a pass in progress (the scenery host's own retry is not there when the host belongs to a replaced session); a replaced session's are dropped.</summary>
    public void Retry()
    {
        if (_pending.Count == 0) return;
        var due = _pending.ToArray();
        _pending.Clear();
        foreach (var (owner, id, kill) in due)
            if (ReferenceEquals(owner, session())) End(owner, id, kill);
    }

    private bool End(GameSessionOwner owner, string id, bool kill)
    {
        var change = kill ? owner.KillGoals(id) : owner.InterruptGoals(id, AreaSceneryHost.BreakInterruptLevel);
        if (change.Failure == SessionGoalFailure.PassInProgress) { _pending.Add((owner, id, kill)); return false; }
        return kill ? change.Succeeded : change.Ended.Any();
    }
}
