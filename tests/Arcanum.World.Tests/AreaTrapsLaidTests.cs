using Arcanum.Data.Objects;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-TECHNOLOGY-5459 (ledger LT1..LT5): the script trap marker the hero laid on a tile meets every walker, spot and disarm rule of a trap object. The stack, the scripts and the counters are the invented ones of AreaTrapsTests.
public sealed partial class AreaTrapsTests
{
    private const string LaidDevice = "kit:1";
    private const uint LaidCounters = 0x8C00_0A05;
    private static readonly CellCoord LaidCell = new(50, 20);

    private static GameSessionOwner LayingHero()
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 20, 20, 8, 8, 0, 0], 1, 0, 0, null, null, 385, [new(new(SessionItemType.Generic, 15120, 4101, 15120))]);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner
            ?? throw new InvalidOperationException("SESSION_HERO");
    }

    private static SessionCreatedObject Lay(GameSessionOwner session, int script = 30004)
    {
        var placed = session.PlaceScriptTrapDevice(session.Version, LaidDevice, new SessionMapId(1), LaidCell, null, new(script, 0, LaidCounters), 26021);
        Assert.AreEqual(GameSessionDisposition.Changed, placed.Disposition, placed.Failure.ToString());
        return placed.Marker!;
    }

    [TestMethod]
    public void A_laid_trap_goes_off_once_under_the_hero_a_companion_a_free_npc_and_an_enemy_and_its_marker_is_gone()
    {
        WithContent(content =>
        {
            foreach (var who in new[] { null, Led("oid:companion"), Free("oid:neutral"), Free("oid:enemy") })
            {
                using var session = LayingHero();
                var marker = Lay(session);
                var effects = new Effects();
                var (host, traps) = Hosts(session, content, () => effects.Side, null);
                var draws = session.QueryRandom().Draws;
                AreaTrapMeeting? Step(CellCoord cell) => who is null ? traps.Step(cell) : traps.StepNpc(who, cell);
                Assert.IsNull(Step(new(51, 20)), "the next tile holds no trap");
                Assert.IsTrue(traps.StepEndsWalk(LaidCell, who), "the walk ends on the marker's tile");
                // The hero and a companion know the hero's trap, which fires under them all the same; a free NPC does not know it and here has no sheet to roll with.
                var met = Step(LaidCell)!;
                Assert.IsTrue(met is { Cause: SessionTrapCause.Step, Outcome: SessionTrapOutcome.Fired, EndsWalk: true, Result.State: { Removed: true, PlacedByPc: true } }, met.Describe());
                Assert.AreEqual(draws, session.QueryRandom().Draws, "no spot roll");
                Assert.AreEqual(marker.Entity, AreaUseScriptHost.EntityId(met.Row));
                var call = effects.Calls.Single();
                Assert.AreEqual((30004, unchecked((int)LaidCounters)), (call.Run.Script, call.Counters), "the device's own script and counters");
                Assert.IsTrue(TrapEffectRules.CreditsPlayer(call.Flags), "the player is the damage source of a trap it placed");
                CollectionAssert.AreEqual(who is null ? [] : new[] { who.Entity }, effects.Triggerers, "the one who stepped is the triggerer");
                Assert.IsNull(session.QueryCreatedObject(marker.Entity), "the marker is destroyed");
                Assert.IsNull(Step(LaidCell), "it goes off once");
                Assert.IsFalse(traps.StepEndsWalk(LaidCell, who));
                Assert.AreEqual(1, effects.Calls.Count);
            }
        });
    }

    [TestMethod]
    public void A_walker_with_the_step_over_flags_leaves_a_laid_trap_and_without_a_cast_host_none_is_consumed()
    {
        WithContent(content =>
        {
            using var session = LayingHero();
            var marker = Lay(session);
            var effects = new Effects { WalkerFlags = { ["oid:ghost"] = 0x2 } };
            AreaTrapEffects? side = effects.Side;
            var (_, traps) = Hosts(session, content, () => side, null);
            Assert.AreEqual(SessionTrapOutcome.SteppedOver, traps.StepNpc(Free("oid:ghost"), LaidCell)!.Outcome);
            side = null;
            Assert.IsNull(traps.Step(LaidCell));
            Assert.IsNotNull(session.QueryCreatedObject(marker.Entity));
            Assert.AreEqual(0, effects.Calls.Count);
        });
    }

    [TestMethod]
    public void The_hero_knows_its_laid_trap_and_a_free_npc_rolls_for_it_marks_nothing_and_leaves_it_in_place()
    {
        WithContent(content =>
        {
            using var session = LayingHero();
            var marker = Lay(session);
            var effects = new Effects();
            var (_, traps) = Hosts(session, content, () => effects.Side, null);
            Assert.AreEqual(new AreaTrapWalk(null, null, 0), traps.WalkCheck(LaidCell), "the hero placed it: no spot attempt and no stop before it");
            Assert.AreEqual(marker.Entity, AreaUseScriptHost.EntityId(traps.KnownTrapObjectsOn(LaidCell).Single()));
            Assert.AreEqual(marker.Entity, AreaUseScriptHost.EntityId(traps.LaidMarker(marker.Entity)!));
            Assert.IsNull(traps.LaidMarker("scenery:999"));
            // The detect flag spots without a roll: the free NPC, which does not know the PC's trap, is stopped before the tile and on it.
            effects.SpellFlags = Detect;
            var sheet = MasterSheet("oid:thug")!.Value;
            var spot = new SessionNpcSpot(SessionLifeTarget.Critter("oid:thug", new LifeFacts(), LifeState.Unharmed), sheet.Loaded, sheet.Modifiers, LedByPc: false);
            Assert.AreEqual(marker.Entity, AreaUseScriptHost.EntityId(traps.WalkCheckNpc(spot, LaidCell).Spotted!));
            Assert.IsNull(traps.WalkCheckNpc(spot with { LedByPc = true }, LaidCell).Spotted, "a companion knows it");
            Assert.AreEqual(SessionTrapOutcome.Spotted, traps.StepNpc(Free("oid:thug") with { Spot = spot }, LaidCell)!.Outcome, "a spotted trap does not go off");
            Assert.IsNotNull(session.QueryCreatedObject(marker.Entity));
            Assert.AreEqual(0, effects.Calls.Count);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Disarming_a_laid_trap_ends_its_marker_when_it_is_removed_or_sprung_and_keeps_it_when_the_attempt_fails(bool byFollower)
    {
        WithContent(content =>
        {
            var seen = new HashSet<TrapDisarm>();
            for (var attempt = 0; attempt < 400 && seen.Count < 3; attempt++)
            {
                using var session = LayingHero();
                var marker = Lay(session);
                // Every session starts from the same seed: each attempt rolls from a later place of the sequence.
                for (var draw = 0; draw < attempt; draw++) session.CombatRolls.Roll(Arcanum.Simulation.Combat.CombatRollPurpose.HitLocation, 1, 100);
                var effects = new Effects();
                var (_, traps) = Hosts(session, content, () => effects.Side, null);
                var row = traps.KnownTrapObjectsOn(LaidCell).Single();
                var insert = new SessionInsertCheck(_ => SessionInsertVerdict.Accepted);
                var sheet = MasterSheet("oid:companion")!.Value;
                var disarm = (byFollower
                    ? traps.DisarmByNpc(row, new(SessionLifeTarget.Critter("oid:companion", new LifeFacts(), LifeState.Unharmed), sheet.Loaded, sheet.Modifiers, true), insert)
                    : traps.Disarm(row, null, insert))!;
                Assert.IsFalse(disarm.Rejected, disarm.Describe());
                seen.Add(disarm.Outcome);
                Assert.AreEqual(disarm.Outcome == TrapDisarm.Failed, session.QueryCreatedObject(marker.Entity) is not null, disarm.Describe());
                Assert.AreEqual(disarm.Outcome == TrapDisarm.Sprung ? 1 : 0, effects.Calls.Count, "a critical failure sets it off on the disarmer");
                CollectionAssert.AreEqual(byFollower && disarm.Outcome == TrapDisarm.Sprung ? new[] { "oid:companion" } : [], effects.Triggerers);
                Assert.AreEqual(disarm.Outcome == TrapDisarm.Failed ? 1 : 0, traps.TrapObjectsOn(LaidCell).Count);
            }
            CollectionAssert.AreEquivalent(new[] { TrapDisarm.Removed, TrapDisarm.Failed, TrapDisarm.Sprung }, seen.ToArray());
        });
    }

    [TestMethod]
    public void A_laid_trap_waits_on_its_own_map_and_goes_off_after_a_save_and_a_load()
    {
        WithContent(content =>
        {
            using var saved = LayingHero();
            var marker = Lay(saved);
            using var session = ConversationSessionFixture.SaveAndLoad(saved);
            var effects = new Effects();
            var elsewhere = new AreaTraps(session, new AreaUseScriptHost(session, 2, [], [], content), [], _ => false, () => effects.Side);
            Assert.IsNull(elsewhere.Step(LaidCell), "another map's same cell holds no trap");
            Assert.IsNull(elsewhere.LaidMarker(marker.Entity));
            var (_, traps) = Hosts(session, content, () => effects.Side, null);
            Assert.IsTrue(traps.StepNpc(Free("oid:late"), LaidCell) is { Outcome: SessionTrapOutcome.Fired });
            // Fired, then saved again: it stays gone.
            using var after = ConversationSessionFixture.SaveAndLoad(session);
            var (_, afterTraps) = Hosts(after, content, () => effects.Side, null);
            Assert.IsNull(afterTraps.Step(LaidCell));
            Assert.IsNull(after.QueryCreatedObject(marker.Entity));
            Assert.AreEqual(1, effects.Calls.Count);
        });
    }

    [TestMethod]
    public void A_marker_s_row_is_a_hidden_trap_object_named_by_its_session_entity()
    {
        var row = CreatedObjectRows.TrapMarker(null, 26021, "scenery:7", 1, 50, 20);
        Assert.AreEqual("scenery:7", AreaUseScriptHost.EntityId(row));
        Assert.AreEqual((17, 26021, 50L, 20L), (row.Type, row.PrototypeNumber, row.WorldX, row.WorldY));
        Assert.AreEqual(TrapRules.DontDrawFlag, (int)row.EffectiveFields.Single(f => f.Slot == 18).Number! & TrapRules.DontDrawFlag);
        Assert.AreEqual(0, AreaTraps.TrapDifficulty(row));
    }
}
