using Arcanum.Data.Traversal;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4322 (slice 3a of #4292, epic #4147): a tile the hero entered (a step, a push) or was placed on (an arrival). <paramref name="RequestsRefused"/>: the notification of a same-map change of place runs
/// inside it, while the hero's own request is pending, so the jump point and the tile's teleport ask for nothing (ledger TG9, RL21). <paramref name="TileScriptOnly"/> (ARC-MAGIC-036): only its tile script runs
/// (0x4C0980), no jump point and no sector entry.
/// </summary>
public readonly record struct MapEntry(AreaStepCell From, AreaStepCell To, bool RequestsRefused = false, bool TileScriptOnly = false);

/// <summary>What a live side shows and does around the tile-script passes (<see cref="MapEntryPass"/>, <see cref="NpcTileScripts"/>, <see cref="CompanionTileScripts"/>): a window or a log in the viewer, an event in the scenario kit. The passes decide the order and what runs; this only reports.</summary>
public interface ITileScriptLive
{
    /// <summary>Whether a conversation is open: the passes wait (hero, NPC) or stop (companions) while it is.</summary>
    bool ConversationOpen { get; }

    /// <summary>A hero entry is about to run (a step with <c>From == To</c> is an arrival).</summary>
    void BeforeHeroEntry(MapEntry step);

    /// <summary>One result of the hero's entry of <paramref name="step"/> (a jump point, a tile script); <paramref name="transferQueued"/>: an accepted transfer of this entry was shown already.</summary>
    void HeroEntered(MapEntry step, AreaMapUseResult entered, bool transferQueued);

    /// <summary>After the hero's tile (and again after its sector's script): the lines the run printed and the conversation it asked for.</summary>
    void HeroScriptDone(AreaMapTransfers transfers);

    /// <summary>The hero's sector entry ran a script (result <paramref name="sector"/>); <paramref name="transferQueued"/> as for <see cref="HeroEntered"/>.</summary>
    void HeroSectorEntered(MapEntry step, AreaMapUseResult sector, bool transferQueued);

    /// <summary>The hero's sector entry runs the new-sector script of every follower (point 27).</summary>
    void RunFollowersNewSector();

    /// <summary>An accepted transfer was queued by the entry: the hero's own route stops, and the rest of the entries are dropped.</summary>
    void TransferQueued();

    /// <summary>A following companion's step into a tile with a script ran (null <paramref name="ran"/> never reaches here); <paramref name="cell"/> is the tile.</summary>
    void CompanionRan(AreaCompanion companion, AreaStepCell cell, AreaScriptedUse ran);

    /// <summary>The tile script an AI-host mover (or a created critter, or a follower that arrived) was placed on ran for <paramref name="npc"/>.</summary>
    void NpcRan(string npc, int? homeMap, AreaStepCell at, AreaScriptedUse ran);

    /// <summary>Whether an NPC runs no tile script now: a carried companion (<paramref name="carried"/>, its death is the session's) that is dead, or an NPC the AI host has lost or that is dead.</summary>
    bool NpcGoneOrDead(string npc, bool carried);

    /// <summary>ARC-INPUT-2563: whether an NPC whose body was moved (the Alt pull) is gone; a dead body still runs the tile script (the original tests the object type only).</summary>
    bool NpcGone(string npc, bool carried) => NpcGoneOrDead(npc, carried);
}

/// <summary>
/// The hero's map entry pass (the viewer's <c>RunMapEntered</c>, the kit's <c>RunHeroTileScripts</c>), written once: the entries the hero's steps made wait while a conversation is open, and each runs the jump point and
/// the tile's script (<see cref="AreaMapTransfers.Enter"/>), then the sector's script (<see cref="AreaMapTransfers.EnterSector"/>) and the followers' new-sector scripts, unless the entry is tile-script only. Caller-serialized.
/// </summary>
public sealed class MapEntryPass
{
    private readonly Queue<MapEntry> _entered = new();

    /// <summary>Entries waiting to run.</summary>
    public int Count => _entered.Count;

    /// <summary>ARC-COMBAT-5524: an entry waits whose tile or sector has something to run (<see cref="AreaMapTransfers.EntryActs"/>).</summary>
    public bool Acts(AreaMapTransfers? transfers) => transfers is not null && _entered.Any(e => transfers.EntryActs(e.From, e.To));

    /// <summary>Queues a tile the hero entered or was placed on.</summary>
    public void Enqueue(MapEntry entry) => _entered.Enqueue(entry);

    /// <summary>Drops every waiting entry (a replaced actor, a transfer, a map change).</summary>
    public void Clear() => _entered.Clear();

    /// <summary>Per advance: every step the actor started into an open tile, in order (a frame can complete several steps; ledger TR3 fires on each).</summary>
    public void Note(AreaMapTransfers? transfers, GridAdvance advance, bool tileScriptOnly = false)
    {
        if (transfers is null) return;
        foreach (var evidence in advance.AreaEvidence)
            if ((evidence.Live?.Disposition ?? evidence.Assessment.Disposition) == CardinalTraversalDisposition.Open)
                _entered.Enqueue(new(transfers.Map.Chart.ToWorld(evidence.Key.From), transfers.Map.Chart.ToWorld(evidence.Key.To), TileScriptOnly: tileScriptOnly));
    }

    /// <summary>Runs the waiting entries while no conversation is open.</summary>
    public void Run(AreaMapTransfers? transfers, ITileScriptLive live)
    {
        if (transfers is null) return;
        while (!live.ConversationOpen && _entered.TryDequeue(out var step))
        {
            var queued = false;
            live.BeforeHeroEntry(step);
            foreach (var entered in transfers.Enter(step.To, step.RequestsRefused, !step.TileScriptOnly))
            {
                live.HeroEntered(step, entered, queued);
                queued |= entered.Outcome == AreaUseOutcome.Accepted;
            }
            live.HeroScriptDone(transfers);
            if (!step.TileScriptOnly && transfers.EnterSector(step.From, step.To) is { } sector)
            {
                live.HeroSectorEntered(step, sector, queued);
                queued |= sector.Outcome == AreaUseOutcome.Accepted;
                live.HeroScriptDone(transfers);
            }
            // ARC-SCRIPT-2822 (ledger TQ7, 0x4F2330): inside the same sector entry, after the sector's script (which may be none), every direct follower's new-sector script (point 27) runs.
            if (AreaMapTransfers.RunsFollowerNewSector(step.From, step.To, step.TileScriptOnly)) live.RunFollowersNewSector();
            if (queued) { live.TransferQueued(); _entered.Clear(); }
        }
    }
}

/// <summary>
/// ARC-SCRIPT-046 (ledger TR3): the tile script of the cell a following companion stepped into runs for it with the companion as the triggerer, in step order; a companion carried here is named by its home map
/// (ARC-DEV-328). Once a conversation is open the remaining steps of the drive run nothing. Static: it keeps no state.
/// </summary>
public static class CompanionTileScripts
{
    /// <summary>Runs the tile scripts of <paramref name="entered"/>.</summary>
    public static void Run(AreaMapTransfers? transfers, IEnumerable<(AreaCompanion Companion, AreaStepCell Cell)> entered, ITileScriptLive live)
    {
        if (transfers is null) return;
        foreach (var (companion, cell) in entered)
        {
            if (live.ConversationOpen) break;
            if (transfers.EnterByCritter(cell, companion.Template.Entity, companion.Template.Home.RuntimeMap) is not { } ran) continue;
            live.CompanionRan(companion, cell, ran);
        }
    }
}

/// <summary>A tile notice of an NPC waiting to run: the NPC, its home map when it is a companion carried here, the cell, and whether a save waits for it (a creation or a placement, ARC-SCRIPT-3613).</summary>
public readonly record struct NpcTileNotice(string Npc, int? HomeMap, AreaStepCell Cell, bool Held, bool Body = false);

/// <summary>
/// ARC-DEV-206 (B25, GR12): the shown map's tile script of the cell an AI-host mover was placed on runs with the NPC as the triggerer (the original runs a tile's scripts for every PC or NPC that moved, ledger TR3, RL5,
/// RL6). The notices wait (in order) while a conversation is open; an NPC gone or dead by the time its notice is read runs nothing. The oldest notice is dropped past 256. Caller-serialized.
/// </summary>
public sealed class NpcTileScripts
{
    private readonly Queue<NpcTileNotice> _pending = new();

    /// <summary>The notices waiting.</summary>
    public IEnumerable<NpcTileNotice> Pending => _pending;

    /// <summary>How many notices wait.</summary>
    public int Count => _pending.Count;

    /// <summary>Queues a notice; the oldest is dropped past 256.</summary>
    public void Queue(string npc, int? homeMap, AreaStepCell cell, bool held = false, bool body = false)
    {
        if (_pending.Count >= 256) _pending.Dequeue();
        _pending.Enqueue(new(npc, homeMap, cell, held, body));
    }

    /// <summary>Drops every waiting notice.</summary>
    public void Clear() => _pending.Clear();

    /// <summary>Runs the waiting notices while no conversation is open, at most 64 a frame (a tile script that creates a critter onto a tile with the same script would queue another notice for each run). True when a run changed the world.</summary>
    public bool Run(AreaMapTransfers? transfers, ITileScriptLive live)
    {
        var changed = false;
        var budget = 64;
        while (_pending.Count > 0 && !live.ConversationOpen && budget-- > 0)
        {
            var (npc, homeMap, at, _, body) = _pending.Dequeue();
            if (transfers is null || (body ? live.NpcGone(npc, homeMap is not null) : live.NpcGoneOrDead(npc, homeMap is not null))) continue;
            if (transfers.EnterByCritter(at, npc, homeMap) is not { } ran) continue;
            live.NpcRan(npc, homeMap, at, ran);
            changed |= Did(ran);
        }
        return changed;
    }

    /// <summary>Whether a run changed the world: not refused, and an outcome other than "no teleport", a dialog or a printed line.</summary>
    public static bool Did(AreaScriptedUse ran) =>
        ran.Outcome is not (AreaScriptedUseOutcome.Refused or AreaScriptedUseOutcome.ContentUnavailable)
        && (ran.Outcome != AreaScriptedUseOutcome.NoTeleport || ran.Dialog is not null || ran.Lines.Count > 0);
}
