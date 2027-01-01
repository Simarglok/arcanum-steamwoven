using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4298: the Godot-free part of what the viewer does with its companion group once a frame, lifted out of the viewer so that the viewer and the headless quest kit call the same code
/// (ARC-SCRIPT-4292 direction): the drive of the group to the hero's frontier with the steps it started into tiles (for the tile scripts after the drive), and the loyalty pass with its speech.
/// What stays with the caller: the log lines, the tile scripts and traps the steps ran, the notice and the portraits.
/// </summary>
public static class AreaCompanionFrame
{
    /// <summary>What one drive of the group did: its advances, the tiles its steps started into (<see cref="Entered"/>, the jump's landing included, for the tile scripts), and the tiles of the steps the companions
    /// walked on their own (<see cref="Stepped"/>, the AI host's own were met when it began them).</summary>
    public sealed record Driven(IReadOnlyList<(AreaCompanion Companion, GridAdvance Advance)> Advances, IReadOnlyList<(AreaCompanion Companion, AreaStepCell Cell)> Entered,
        IReadOnlyList<(AreaCompanion Companion, AreaStepCell Cell)> Stepped, IReadOnlyList<AreaCompanion> Jumped);

    /// <summary>
    /// One frame after the hero's advance to <paramref name="frontier"/>: every following companion drives to it (ARC-COMBAT-020: in a turn-based <paramref name="round"/> only the ones the AI holds). With a
    /// <paramref name="tiles"/> chart the open steps and the follow jumps are collected as the tiles they entered (ARC-SCRIPT-046, ARC-DEV-328); without one nothing is.
    /// </summary>
    public static Driven Drive(AreaCompanionGroup group, GameSessionOwner owner, MovementState pc, SimulationTime frontier, bool round, AreaChart? tiles)
    {
        ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(owner); ArgumentNullException.ThrowIfNull(pc);
        var entered = new List<(AreaCompanion, AreaStepCell)>();
        var stepped = new List<(AreaCompanion, AreaStepCell)>();
        var jumpsBefore = group.Companions.ToDictionary(c => c, c => c.Jumps);
        var advances = group.Drive(owner, pc, frontier, heldOnly: round);
        if (tiles is not null)
            foreach (var (companion, advance) in advances)
                foreach (var evidence in advance.AreaEvidence)
                    if ((evidence.Live?.Disposition ?? evidence.Assessment.Disposition) == CardinalTraversalDisposition.Open)
                    {
                        entered.Add((companion, tiles.ToWorld(evidence.Key.To)));
                        if (group.HeldByAi?.Invoke(companion.Entity) != true && !AreaWindowJumpTraps.Passed(owner, evidence)) stepped.Add((companion, tiles.ToWorld(evidence.Key.To)));
                    }
        var jumped = group.Companions.Where(c => c.LastUpdate.Action == FollowAction.Jump && c.Grid.State.Time == frontier).ToArray();
        // ARC-DEV-328 (B25): the follow jump ends in the relocation 0x43E770, whose notification runs the landing tile's script for the NPC (ledger TG2, TG9).
        if (tiles is not null)
            foreach (var companion in jumped)
                if (jumpsBefore.GetValueOrDefault(companion) < companion.Jumps) entered.Add((companion, tiles.ToWorld(companion.Grid.State.CommittedCell)));
        return new(advances, entered, stepped, jumped);
    }

    /// <summary>
    /// ARC-WORLD-045: each following companion's AI tick runs the loyalty step (the original's non-combat pass, so none while a turn-based round runs, nor where <see cref="AreaAiHost.PassMissesLoyalty"/>) with the shown area's conversation state as the PC side. A
    /// follower that left floats the refusal line of its reason (ARC-AI-1677) and one that stayed with a leader-check warning floats the warning (ARC-AI-1685) when it can speak, through <paramref name="ai"/>.
    /// Returns the steps that changed the session or were refused, for the caller's log and notice.
    /// </summary>
    public static IReadOnlyList<(AreaCompanion Companion, SessionLoyaltyResult Result)> Loyalty(AreaCompanionGroup group, GameSessionOwner owner, MovementState pc, SimulationTime now,
        AreaConversationState state, AreaAiHost? ai)
    {
        if (owner.QueryCombatRound() is not null) return [];
        var changed = new List<(AreaCompanion, SessionLoyaltyResult)>();
        foreach (var (companion, result) in group.Loyalty(owner, pc, now, c => ai?.PassMissesLoyalty(c.Entity) == true ? null : AreaCompanionLoyalty.Facts(owner, c, state, ai)))
        {
            if (result.Disposition == GameSessionDisposition.NoChange) continue;
            changed.Add((companion, result));
            if (result.Step is { Kind: LoyaltyStepKind.Left } left) ai?.SayLoyaltyLeave(companion.Entity, left);
            else if (result.Step is { Warning: not LeaderWarning.None } warned) ai?.SayLoyaltyWarning(companion.Entity, warned);
        }
        return changed;
    }
}

/// <summary>
/// ARC-WORLD-115: the companions of the shown map as the AI host runs them (lifted from the viewer by ARC-SCRIPT-4298): their session entity, T0 row and home map data's world cell, and their steps, turns and
/// jumps through the group's own walk (chart cells), read from the group of the moment.
/// </summary>
public sealed class AreaAiFollowers(AreaCompanionGroup group, Func<AreaCompanionGroup?> now, AreaChart chart) : IAreaAiFollowers
{
    public IReadOnlyList<AreaAiNpc> Npcs { get; } = group.Npcs();

    public bool Step(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false) =>
        now()?.StepTo(entity, chart.ToChart(new(next.X, next.Y)), running, sneaking, passesCritters) == true;

    public CellCoord? StepEnd(string entity) => now()?.StepEnd(entity) is { } end ? World(chart.ToWorld(end)) : null;

    public int StepRest(string entity) => now()?.StepRest(entity) ?? 0;

    public bool EndStep(string entity) => now()?.EndStep(entity) != false;

    public void Face(string entity, CellCoord toward) => now()?.FaceTo(entity, chart.ToChart(new(toward.X, toward.Y)));

    public bool Jump(string entity, CellCoord cell) => now()?.JumpTo(entity, chart.ToChart(new(cell.X, cell.Y))) == true;

    public bool Jump(string entity, CellCoord cell, NeighborDirection facing) => now()?.JumpTo(entity, chart.ToChart(new(cell.X, cell.Y)), facing: facing) == true;

    public bool Push(string entity, CellCoord cell) => now()?.JumpTo(entity, chart.ToChart(new(cell.X, cell.Y)), keepOffset: true) == true;

    public bool SendBeyond(GameSessionOwner session, string entity, CellCoord cell) => now()?.SendBeyond(session, entity, cell) == true;

    public bool BreakJump(string entity) => now() is { } group && group.Companions.FirstOrDefault(c => c.Entity == entity)?.Grid is { Jumping: true } grid && group.JumpTo(entity, grid.State.CommittedCell);

    public void EndWalk(string entity) => now()?.EndWalk(entity);

    public void Centre(string entity)
    {
        if (now()?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion) companion.Centre();
    }

    public void LeaveOffCentre(string entity, (int X, int Y) offset)
    {
        if (now()?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion) companion.LeaveOffCentre(offset);
    }

    public ((int X, int Y) Offset, NeighborDirection Facing)? Stance(string entity) =>
        now()?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion ? (companion.Rest, companion.Facing) : null;

    private static CellCoord World(AreaStepCell cell) => new(checked((int)cell.X), checked((int)cell.Y));
}
