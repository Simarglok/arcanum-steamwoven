using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>What one event of the timed random fidget did: the critters it listed as candidates in order, the one picked (null: none), whether it drank (a Wine run: the stunned animation)
/// and whether its fidget run started.</summary>
public sealed record AreaTimedFidgetResult(IReadOnlyList<string> Candidates, string? Picked, bool UnderWine, bool Started);

public sealed partial class AreaAiHost
{
    // The listing's excluded object flags (0x440B40, ARC-COMBAT-3979): destroyed 0x1 and off 0x2; an object drawn by nobody (0x100) is listed.
    private const uint UnlistedObject = 0x3;

    /// <summary>
    /// ARC-COMBAT-3979 (0x4300D0, ATB20–ATB23): the listing, the pick and the start of one event of the timed random fidget over the critters of <paramref name="cells"/> (the hero, the shown
    /// map's NPCs and the followers here): sector pieces of 64 tiles in rows of ascending y and ascending x (the order within a sector is the host's, the original's is not read), the candidate
    /// test, one pick (<paramref name="chain"/> keeps the last), the stunned art 23 for a Wine drinker and goal 2 through the generic starter; a refused start writes the stand art again.
    /// </summary>
    [OriginalFunction(0x4302D0, OriginalFunctionScope.Partial)]
    public AreaTimedFidgetResult TimedFidget(AreaFidgetCells cells, AreaTimedFidget chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var listed = new[] { Pc }.Concat(_npcs.Keys).Concat(_followers.Keys.Where(f => !_npcs.ContainsKey(f)))
            .Select(id => (Id: id, At: Tile(id)))
            .Where(c => c.At is { } at && cells.Contains(at) && Listed(c.Id))
            .OrderBy(c => c.At!.Value.Y >> 6).ThenBy(c => c.At!.Value.X >> 6);
        var candidates = listed.Select(c => c.Id).Where(IsFidgetCandidate).ToList();
        var picked = TimedFidgetRules.Pick(candidates, chain.LastPick, (low, high) => _session.AiRolls.Roll(AiRollPurpose.TimedFidgetPick, low, high));
        if (picked is null) return new(candidates, null, false, false);
        chain.LastPick = picked;
        var underWine = SpellRunRules.UnderInfluence(_session.QuerySpellRuns(), picked, TimedFidgetRules.WineSpell);
        if (underWine) ShowArt(picked, AiExecutorRules.StunAnimation, 0);
        var started = StartFidgetRun(picked);
        var art = TimedFidgetRules.ArtAnimation(underWine, started);
        if (!started) ShowArt(picked, art, 0);
        return new(candidates, picked, underWine, started);
    }

    // Whether the original's rectangle list 0x440B40 has the critter: the timed fidget and the AI's squares (0x4AE4E0) read the same one.
    // For critters it walks the index of the whole map by location (RL4, RL9), so one in a sector that is not loaded is in it. ObserveInsert, which stands for a sector's own list, tests the loaded sector itself.
    private bool Listed(string id)
    {
        if (id == Pc) return !_scene.HeroSwitchedOff();
        if (Gone(id)) return false;
        return Fields(id) is not { } fields || (ObjectFlagsOf(id, fields.Object.Flags) & UnlistedObject) == 0;
    }

    // ATB21 over the session. The runs the original holds and this table does not count: an NPC
    // still stepping, and for the hero what the viewer holds outside the table (a followed route, a swing, a spell).
    private bool IsFidgetCandidate(string id) => TimedFidgetRules.IsCandidate(new(
        HasMainRun: _session.QueryGoals().MainRunOf(id) is not null || Movers.Of(id)?.Stepping(_nowMs) == true || id == Pc && !_scene.HeroIdle(),
        InCombatMode: _session.QueryCombatMode(id == Pc ? SessionCombatant.Hero : SessionCombatant.Critter(id)),
        CanAct: Active(id),
        IsPc: id == Pc,
        TalkingToPc: id != Pc && Conversation(id) == AiConversation.Pc,
        ArtAnimation: FidgetArtAnimation(id)));

    // The host stores no crouch art for the hero (SyncCrouch): a concealed hero standing with no art written shows animation 5, as the original's object does (0x45EE90), so it is no candidate.
    private int FidgetArtAnimation(string id)
    {
        var shown = ShownAnimation(id);
        return id == Pc && shown == TimedFidgetRules.StandAnimation && _session.IsConcealed(SessionCombatant.Hero) ? AiExecutorRules.ConcealedAnimation : shown;
    }

    // The event's own start (0x44D4E0, 0x44D520), through the table's start gate; the first node runs 5 animation-clock units later (ATB10).
    private bool StartFidgetRun(string id)
    {
        var request = new GoalStartRequest(id, GoalStarters.Generic, new GoalFrame(GoalType.Fidget));
        if (!StartGatePasses(request)) return false;
        var started = _session.StartGoal(request, _startPorts ??= new StartPorts(this));
        foreach (var end in started.Ended) EndNodes(end);
        return started.Started;
    }

    /// <inheritdoc />
    public bool InCombatMode(string id) => _session.QueryCombatMode(id == Pc ? SessionCombatant.Hero : SessionCombatant.Critter(id));

    /// <inheritdoc />
    public void FidgetSound(string id) => _notices.Add(new(AreaAiNoticeKind.FidgetSound, id, null));
}
