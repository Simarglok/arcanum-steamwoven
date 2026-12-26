// smoke zones: as src/Arcanum.World/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

// Pushing a critter off its tile: a slide along a line, a bump, and what an interrupted push leaves.
public sealed partial class AreaAiHost
{
    // ARC-RENDER-5551 (0x42FA50, goals 43 and 64, ledger WO9): what a knockback cut half way leaves on the pushed body.
    /// <summary>
    /// The push of <paramref name="id"/> was interrupted on <paramref name="tile"/>, <paramref name="offset"/> pixels off its centre: neither goal has an end node, so the body keeps that offset until an end node, a walk or a
    /// relocation writes 0, 0. Nothing for a body that no longer stands on that tile (it was moved on since). ARC-RENDER-5593: the hero's body keeps it the same way (the tick has no test for a player character).
    /// </summary>
    public void PushInterrupted(string id, CellCoord tile, (int X, int Y) offset)
    {
        if (offset == (0, 0) || !CanBePushed(id) || Tile(id) != tile) return;
        if (id == Pc) { _scene.HeroPush?.LeaveOffCentre(offset); return; }
        if (!_npcs.TryGetValue(id, out var npc)) { _scene.Followers?.LeaveOffCentre(id, offset); return; }
        Movers.LeaveOffCentre(id, npc.Row.Key, npc.Origin, npc.MapFacing, npc.MapOffset, offset);
        RecordPlace(id);
    }

    // ---- ARC-DEV-141 (MIG13 S8c): the pushed NPC's bodies for the knockback host (AreaAiKnockbackBodies) ----

    /// <summary>Whether <paramref name="id"/> is a map NPC or (ARC-DEV-285, GT59: goal 43 has no test of the pushed object's kind) a companion the host runs that the knockback can push here, or (ARC-DEV-287) the
    /// hero when the scene gives its body (<see cref="AreaAiScene.HeroPush"/>). A companion's place is the followers' own, so its slide is their jump onto each tile (<see cref="IAreaAiFollowers.Jump"/>); the hero's is the viewer's relocation.</summary>
    public bool CanBePushed(string id) => id == Pc ? _scene.HeroPush is not null : _npcs.ContainsKey(id) || _followers.ContainsKey(id) && _scene.Followers is not null;

    /// <summary>The pushed object's rotation 0..7 now (ARC-RENDER-5654: the facing it is drawn in, <see cref="FacingOf(string)"/>; the hero's art rotation).</summary>
    public int PushRotation(string id) => id == Pc ? _scene.HeroPush?.Rotation ?? 0 : (int)(FacingOf(id) ?? NeighborDirection.XPlus);

    /// <summary>Whether the shown map holds the world tile (the loaded-sector chart, else the chart's range).</summary>
    public bool OnMap(CellCoord world) => _scene.LoadedSteps is not null || _scene.Chart.Contains(ToChart(world));

    /// <summary>
    /// The block test of the knockback's step from <paramref name="left"/> toward its neighbour <paramref name="tested"/> (0x42FD70, GT61): the terrain test of a walker's step (walls, doors, objects other than critters,
    /// the map data's blocked tiles), and a living critter other than the pushed NPC (the hero, a companion, an NPC) on that tile, on any tile change.
    /// </summary>
    [OriginalFunction(0x42FD70, OriginalFunctionScope.Partial)]
    public KnockbackBlock PushBlock(string id, CellCoord left, CellCoord tested)
    {
        var chart = ToChart(left);
        var direction = RoutePlanner.Toward(chart, ToChart(tested));
        if (new AreaRouteSource(Steps, _scene.Chart, MovedRecords).Assess(chart, direction) != RouteStepVerdict.Open) return KnockbackBlock.Terrain;
        return LivingCritterOn(tested, id) ? KnockbackBlock.Critter : KnockbackBlock.None;
    }

    /// <summary>The NPC's slide (a companion's: the followers' jump onto the tile, its place being the group's, no session record, its tile script run through an <see cref="AreaAiNoticeKind.Entered"/> notice (ARC-DEV-298), false when the walk refuses) onto <paramref name="tile"/> over <paramref name="ms"/> milliseconds from <paramref name="nowMs"/> (the step's world clock, so the slide does not start a frame late), its facing kept; the place is recorded in the session (one revision).</summary>
    public bool PushSlide(string id, CellCoord tile, int ms, long nowMs)
    {
        // ARC-DEV-287: the hero's place is the viewer's movement runtime: the relocation, its location write and its tile's entry events are the body's.
        if (id == Pc) return _scene.HeroPush?.Slide(tile) == true;
        // ARC-DEV-285: a companion's body is the followers' own: the push puts it on each tile at once (no sub-tile slide, as an NPC's neither), its facing kept.
        if (!_npcs.TryGetValue(id, out var npc))
        {
            // ARC-DEV-298 (B25, GR12): a pushed companion is a PC-side NPC that moved onto the tile, so the tile's script runs for it as for a step (TG2, TR3); its
            // catch-up to the leader (MoveToLeader) and its route relocation (RelocateFollower) tell their own cell (ARC-DEV-328); its steps are the companion drive's.
            if (!_followers.ContainsKey(id) || _scene.Followers?.Push(id, tile) != true) return false;
            _notices.Add(new(AreaAiNoticeKind.Entered, id, null) { Cell = tile });
            return true;
        }
        _nowMs = Math.Max(_nowMs, nowMs);
        // ARC-RENDER-5552: an NPC that never moved keeps the facing of its map data (GT61: the push sets no rotation).
        if (Movers.Of(id) is null) Movers.Restore(id, npc.Row.Key, npc.Origin, npc.Origin, FacingOf(npc), npc.MapOffset, keepOffset: true);
        Movers.Step(id, npc.Row.Key, npc.Origin, tile, _nowMs, ms, keepFacing: true, mapOffset: npc.MapOffset);
        RecordPlace(id);
        NoteEntered(id, tile);
        return true;
    }

    /// <summary>
    /// The collision damage of a blocked knockback step (GT66): normal and fatigue damage, each rolled 1 to <paramref name="maximum"/>, through the damage step with no attacker. The step carries no
    /// effect flags, so the bump itself never stuns or knocks down; the session's life change starts the unconscious fall or the death its result asks for (which ends the push, GT62). Nothing for an NPC without a life record.
    /// ARC-MAGIC-5394 (0x42FA50, 0x4B4390, 0x45DA20): <paramref name="credit"/> is the damage's credit object, the push's source: it is the killer (the dying script's triggerer, the focus, the kill notice), a hero gets the
    /// experience of the damage and the kill award goes to the hero for its own or its follower's kill (<see cref="GameSessionOwner.RecordDamageExperience"/>); the taking-damage script still sees no attacker.
    /// ARC-MAGIC-5528 (0x4B4390, ledger KC6): the step joins the cast host's damage steps as a spell's, a burn's and a trap's does (the number over the critter, a follower's near-death line), and the victim's worn items answer
    /// after the experience and before the AI pass: going unconscious (0x45D5A0), then, with a credit object, dying (0x45DA20).
    /// </summary>
    public void PushBump(string id, int maximum, string? credit = null)
    {
        // ARC-RENDER-5384 (0x42FA50, WO9): a blocked push puts the object back on the tile it left with its pixel offsets 0, 0.
        CentreOnTile(id);
        if (id == Pc) { PushHeroBump(maximum, credit); return; }
        if (Build(id) is not { } build || Status(id) is not { } status || LifeState(id) is not { } state) return;
        var normal = _session.AiRolls.Roll(AiRollPurpose.KnockbackBump, 1, Math.Max(maximum, 1));
        var fatigue = _session.AiRolls.Roll(AiRollPurpose.KnockbackBump, 1, Math.Max(maximum, 1));
        // ARC-DEV-261 (GT198): the pushed NPC's taking-damage script comes first in the damage apply, with no attacker; a veto cancels the bump (the amounts are drawn already).
        if (_scene.TakingDamage is { } asks && !asks(id, null)) return;
        var step = AttackResolver.DamageStep(new DamageStepRequest
        {
            Attacker = new Combatant(), Target = build.Combatant(status, state, _session.Rules.Combat), TargetKind = AttackTargetKind.Critter, Difficulty = _session.Difficulty,
            Damage = DamageByType.Zero.With(DamageType.Normal, normal).With(DamageType.Fatigue, fatigue),
        });
        if (LifeDamage.FromStep(step) is not { } damage) return;
        var applied = _session.ApplyDamage(_session.Version, build.Target, damage, new SessionDamageParties(null, credit));
        var spells = _scene.Spells?.Invoke();
        spells?.KeepDamageStep(id, step, applied);
        // The experience comes before the AI pass (0x4B5215, 0x4B52FC).
        if (credit is not null && applied.Outcome is { } outcome)
        {
            var by = credit == SessionSpellCaster.Hero ? SessionCombatant.Hero : SessionCombatant.Critter(credit);
            var given = _session.RecordDamageExperience(_session.Version, build, outcome, status.MaxHitPoints, by, applied.DeathStopped);
            spells?.KeepDamageExperience(id, given);
        }
        spells?.FireItemEvents(applied.ItemEvents);
        if (applied.Disposition == GameSessionDisposition.Changed) Struck(id);
    }

    // ARC-DEV-287: the hero's collision damage, the same draw and damage step as an NPC's, from the hero's own combatant and life (no stats of an attacker, no attacker party). The taking-damage script is the NPC's (the hero has
    // none); a dead hero takes nothing (0x4B4784), and the life step starts the fatigue knock-out or the death its result asks for (the bump itself never stuns or knocks down, Tail T4d read).
    private void PushHeroBump(int maximum, string? credit)
    {
        if (_session.QueryHero() is null || Status(Pc) is not { IsDead: false }) return;
        var normal = _session.AiRolls.Roll(AiRollPurpose.KnockbackBump, 1, Math.Max(maximum, 1));
        var fatigue = _session.AiRolls.Roll(AiRollPurpose.KnockbackBump, 1, Math.Max(maximum, 1));
        var step = AttackResolver.DamageStep(new DamageStepRequest
        {
            Attacker = new Combatant(), Target = _session.QueryHeroAttack()?.Combatant ?? new Combatant { IsPc = true }, TargetKind = AttackTargetKind.Critter, Difficulty = _session.Difficulty,
            Damage = DamageByType.Zero.With(DamageType.Normal, normal).With(DamageType.Fatigue, fatigue),
        });
        if (LifeDamage.FromStep(step) is not { } damage) return;
        var applied = _session.ApplyDamage(_session.Version, SessionLifeTarget.Hero, damage, new SessionDamageParties(null, credit));
        var spells = _scene.Spells?.Invoke();
        spells?.KeepDamageStep(SessionSpellCaster.Hero, step, applied);
        spells?.FireItemEvents(applied.ItemEvents);
    }

    /// <summary>The step onto <paramref name="next"/>: a map NPC's mover takes the cell at once and slides its body there over the step's
    /// time; ARC-WORLD-115: a companion's own walk is told to step there (<see cref="IAreaAiFollowers.Step"/>), its cell changing as
    /// that walk goes.</summary>
    // ARC-WORLD-115: the step's terrain test with the T0 records the planner moves too (the moved NPCs' and the companions'; the ones
    // the session removed), no live cells (the destination's critter is LivingCritterOn's): a route through a companion's home cell or
    // a walked NPC's origin is then not refused step by step while its planner keeps planning it.
    private AreaOccupancy MovedRecords() => MovedRecords(Pieces());

    private AreaOccupancy MovedRecords(IReadOnlySet<CellCoord> pieces)
    {
        var occupancy = new AreaOccupancy(Movers.Moved.Concat(_followers.Values.Select(n => n.Row.Key))
            .Concat((_scene.Companions?.Invoke() ?? []).Select(c => c.Key)), []).WithPieces(pieces);
        return _scene.Removed?.Invoke() is { Count: > 0 } removed ? occupancy.WithRemoved(removed) : occupancy;
    }
}
