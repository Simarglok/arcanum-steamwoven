using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4725 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3): the critical-hit and line-of-fire parts of the windowed smoke stage <c>ranged</c> (ARC-COMBAT-009, ARC-COMBAT-010,
/// ARC-COMBAT-012), now headless in the quest kit's world on the town sector, with the viewer's own attack request (<see cref="AreaHeroAttackRequests"/>) and blocker decision (<see cref="AreaHeroStrikes"/>).
/// What stays out: the attack goal's animation.
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroStrikeRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static readonly HashSet<CombatRollPurpose> TablePurposes =
    [
        CombatRollPurpose.CriticalStun, CombatRollPurpose.CriticalStunCheck, CombatRollPurpose.CriticalKnockout, CombatRollPurpose.CriticalKnockoutCheck,
        CombatRollPurpose.CriticalCrippleArm, CombatRollPurpose.CriticalCrippleArmCheck, CombatRollPurpose.CriticalCrippleLeg,
        CombatRollPurpose.CriticalCrippleLegCheck, CombatRollPurpose.CriticalDropHelmet, CombatRollPurpose.CriticalBlind,
        CombatRollPurpose.CriticalBlindCheck, CombatRollPurpose.CriticalScar, CombatRollPurpose.CriticalKnockdown,
        CombatRollPurpose.CriticalDamageWeapon, CombatRollPurpose.CriticalDropWeapon, CombatRollPurpose.CriticalDamageArmor,
    ];

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    private static QuestWorld? Open()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        world.Frames(3);
        return world;
    }

    private static AreaCombatTarget[] LivingNpcs(QuestWorld world) =>
        world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => world.Combat.Target(world.Session, world.MapNumber, row.Key))
            .Where(t => t is { Dead: false, Follower: false, Build.Combat: not null } && world.Session.QueryLife(t.Build.Combat!.Target).View?.Status.IsDead != true)
            .Select(t => t!).OrderBy(t => t.Entity, StringComparer.Ordinal).ToArray();

    // The hero's critical-hit fate makes the next attack on the living NPC with the most hit points a critical hit, resolved by the original's critical-effect tables over the NPC's real data.
    [TestMethod, TestCategory("RealData")]
    public void A_fated_critical_hit_draws_the_effect_tables()
    {
        if (Open() is not { } world) return;
        var session = world.Session;
        var npc = LivingNpcs(world).OrderByDescending(t => LifeRules.MaxHitPoints(t.Build.Combat!.Facts, 0)).ThenBy(t => t.Entity, StringComparer.Ordinal).First();
        var combat = npc.Build.Combat!;
        Assert.AreEqual(GameSessionDisposition.Changed, session.GrantHeroFatePoint(session.Version).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ArmHeroFate(session.Version, FateKind.CriticalHit).Disposition);

        var cell = world.HeroPorts.NpcCell(npc.Row);
        var dropMap = world.DropMap();
        Assert.IsNotNull(dropMap, "the drop's map");
        // ARC-COMBAT-010: the drop's map over the real map: the path from the NPC's tile to the tile two steps away in each direction draw 0..8 (8 stays: no path).
        for (var direction = 0; direction <= DropPlacementRules.MaxDirection; direction++)
        {
            var target = cell;
            for (var step = 0; step < 2; step++) target = dropMap.Step(target, direction) ?? target;
            var path = dropMap.Path(cell, target, DropOwner.Npc);
            Assert.IsTrue(path.Result is >= 0 and <= AreaDropMap.ResultCap && path.Partial >= 0, $"path {direction} in range");
        }

        var request = AreaHeroAttackRequests.Critter(world.HeroPorts, session, npc, null, 1, null);
        Assert.AreEqual(cell, request.TargetCell);
        var result = session.AttackCritter(session.Version, request);
        Assert.IsTrue(result.Disposition == GameSessionDisposition.Changed && result.Resolution?.Outcome == AttackOutcome.CriticalHit,
            $"the fate made a critical hit ({result.Disposition} {result.Failure} {result.Resolution?.Outcome})");
        var defender = combat.Combatant(LifeRules.Evaluate(combat.Loaded, combat.Facts), combat.Loaded, CombatAnomalyProfile.Steamwoven);
        var tableRolls = result.Resolution!.Rolls.Count(roll => TablePurposes.Contains(roll.Purpose));
        // A recipient draws at least the stun roll unless it is of body type 2 or undead, and an undead one of body type 0 the knockdown roll; the item rolls need worn items.
        var undead = defender.Conditions.HasFlag(CombatantConditions.Undead);
        Assert.IsTrue(tableRolls > 0 || defender.CriticalBody == OriginalCriticalEffects.ItemsOnlyBody
            || undead && defender.CriticalBody != OriginalCriticalEffects.KnockdownBody, "the critical-effect tables drew");
        // ARC-WORLD-063: a drop where items lie gathers them into a junk pile on that cell.
        var current = session.QueryMapInventory(new(world.MapNumber))!;
        foreach (var drop in result.Criticals.Where(step => step.Outcome == SessionCriticalStepOutcome.Dropped && step.Whose == DamageRecipient.Target))
            Assert.IsTrue(current.Ground.Any(g => g.Item.Entity == drop.Entity && g.Cell == drop.Cell)
                || current.JunkPiles.Any(p => p.Cell == drop.Cell && p.Items.Any(item => item.Entity == drop.Entity)), $"the dropped {drop.Entity} lies on {drop.Cell}");
    }

    // A cell next to another NPC, or else next to an object the hero can attack, that stops the line to an NPC: the blow on the farther NPC strikes the nearer one instead (0x4B3170 with flag 0x200).
    [TestMethod, TestCategory("RealData")]
    public void The_blow_strikes_what_stops_the_line_of_fire()
    {
        if (Open() is not { } world) return;
        var session = world.Session;
        var live = world.HeroPorts;
        var npcs = LivingNpcs(world);
        (AreaCombatTarget Far, CellCoord Hero, AreaHeroBlocker Blocker)? found = null, objectFound = null;
        foreach (var far in npcs)
        {
            if (found is not null) break;
            var at = live.NpcCell(far.Row);
            for (var dy = -6; dy <= 6 && found is null; dy++)
            for (var dx = -6; dx <= 6 && found is null; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < 2) continue;
                var hero = new CellCoord(at.X + dx, at.Y + dy);
                if (AreaHeroStrikes.Interceptor(AreaHeroStrikes.Trace(live, session, hero, far.Row), far.Row) is not { WorldX: not null, WorldY: not null } row) continue;
                // A blocker the hero's real reach (1) strikes from a cell it can stand on.
                var near = live.NpcCell(row);
                if (Math.Max(Math.Abs(near.X - hero.X), Math.Abs(near.Y - hero.Y)) != 1) continue;
                var blocker = AreaHeroStrikes.Blocker(live, session, row);
                if (blocker.Kind is not (AreaHeroBlockerKind.Critter or AreaHeroBlockerKind.Object) || live.IsCompanion(row.Key)) continue;
                if (blocker.Kind == AreaHeroBlockerKind.Object && objectFound is not null) continue;
                if (!world.Actions.Place(hero)) continue;
                if (blocker.Critter is not null) found = (far, hero, blocker);
                else objectFound = (far, hero, blocker);
            }
        }
        found ??= objectFound;
        Assert.IsTrue(found is not null, $"an NPC or attackable object stops the line to one of {npcs.Length} NPCs from a cell next to it");
        var (target, standAt, struck) = found.Value;
        Assert.IsTrue(world.Actions.Place(standAt));
        world.Frames(1);
        var farHp = session.QueryLife(target.Build.Combat!.Target).View!.Status.HitPoints;
        var draws = session.QueryRandom().Draws;

        // The viewer's RunAttackHit: the line to the aimed NPC, what stands in it, and the attack on that thing from the hero's cell.
        var interceptor = AreaHeroStrikes.Interceptor(AreaHeroStrikes.Trace(live, session, standAt, target.Row), target.Row);
        Assert.AreEqual(struck.Row.Key, interceptor?.Key, "the line is stopped by the nearer one");
        var taken = AreaHeroStrikes.Blocker(live, session, interceptor!);
        Assert.AreEqual(struck.Kind, taken.Kind);
        if (taken.Critter is { } npc)
        {
            var line = AreaHeroStrikes.ShotLine(AreaHeroStrikes.Trace(live, session, standAt, npc.Row), npc.Row);
            var result = session.AttackCritter(session.Version, AreaHeroAttackRequests.Critter(live, session, npc, null, 1, line));
            Assert.AreNotEqual(GameSessionDisposition.Rejected, result.Disposition, $"{result.Failure}");
        }
        else
        {
            var thing = taken.Object!;
            var result = session.AttackObject(session.Version, thing.Attack(1, null, world.Combat.HeroWornNow(session, live.KitDurability)) with { DropMap = world.DropMap() });
            Assert.AreNotEqual(GameSessionDisposition.Rejected, result.Disposition, $"{result.Failure}");
        }
        Assert.IsTrue(session.QueryRandom().Draws > draws, "the hit rolled");
        Assert.AreEqual(farHp, session.QueryLife(target.Build.Combat!.Target).View!.Status.HitPoints, "the farther NPC keeps its hit points");
    }
}
