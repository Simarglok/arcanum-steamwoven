using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Objects;
using Arcanum.Data.StaticObjects;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-TECHNOLOGY-5471 (ledger LT6, LT7): damage to an area reaches the script trap marker the hero laid, which goes off with no triggerer and is destroyed at 0 hit points, and its row names it as a trap object. The prototype is invented.
public sealed partial class AreaTrapsTests
{
    private const int MarkerPrototype = 26021, MarkerName = 26001, MarkerPoints = 100, DontDraw = 0x100;

    // A v119 prototype file of a trap object: hit points (26), material (29), description (22), object flags (18) and no destroyed art (24); every other field is 0 or absent.
    private static byte[] TrapPrototype()
    {
        var bytes = new List<byte>();
        void I32(int value) => bytes.AddRange(BitConverter.GetBytes(value));
        void Id(short kind, int number)
        {
            var raw = new byte[24];
            BinaryPrimitives.WriteInt16LittleEndian(raw, kind);
            BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(8), number);
            bytes.AddRange(raw);
        }
        I32(119); Id(-1, 0); Id(1, MarkerPrototype); I32(TrapObject);
        for (var word = 0; word < StaticObjectLoader.MaskWords(TrapObject); word++) I32(0);
        var kinds = StaticObjectLoader.FieldsFor(TrapObject);
        for (var slot = 0; slot < kinds.Length; slot++)
            if (kinds[slot] == StaticObjectLoader.WireKind.I32) I32(slot switch { 18 => DontDraw | 0x400, 22 => MarkerName, 24 => -1, 26 => MarkerPoints, 29 => 5, _ => 0 });
            else bytes.Add(0);
        return [.. bytes];
    }

    private static PrototypeFile MarkerFile(int number) => number == MarkerPrototype ? new(PrototypeFileStatus.Found, TrapPrototype()) : new(PrototypeFileStatus.Missing, null);

    private sealed class NoLife : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static (AreaUseScriptHost Host, AreaTraps Traps, AreaSpellCastMap Map, SessionSpellCaster Caster) Damageable(GameSessionOwner session, Arcanum.Data.Scripts.ScriptContent content, AreaTrapEffects? side)
    {
        var host = new AreaUseScriptHost(session, 1, [], [], content);
        var traps = new AreaTraps(session, host, [], _ => false, () => side, prototypes: () => MarkerFile);
        var map = new AreaSpellCastMap(session, 1, AreaAiHostRebindTests.Sector(0, 0), [], new AreaCombatHost(new AreaInventoryHost([])), () => new CellCoord(48, 20), () => null) { CreatedTarget = traps.LaidTarget };
        var caster = new SessionSpellCaster(session, _ => new(null!, new(), default, [new SpellTargetArea(0)], []), map, new NoLife(), _ => null)
        {
            SummonMap = new SessionMapId(1), SummonPrototypes = file => file == MarkerPrototype ? new(TrapObject, DontDraw | 0x400) : null,
        };
        return (host, traps, map, caster);
    }

    // ARC-INPUT-6271: a laid marker is no row of the map, and a pointer on its tile finds it.
    [TestMethod]
    public void The_marker_is_an_object_of_its_tile_that_blocks_nothing()
    {
        WithContent(content =>
        {
            using var session = LayingHero();
            var marker = Lay(session);
            var (_, _, map, _) = Damageable(session, content, null);
            SpellTargetObject[] On(int x, int types) => [.. map.ObjectsAt(new((uint)x, (uint)LaidCell.Y), types)];
            Assert.AreEqual(marker.Entity, On(LaidCell.X, SpellUiRules.PickTileTypes).Single().Id);
            Assert.IsEmpty(On(LaidCell.X + 1, SpellUiRules.PickTileTypes), "the next tile");
            Assert.IsEmpty(On(LaidCell.X, 1 << SpellTargetObject.Container), "the type mask");
            Assert.AreEqual(SpellTargetObject.NoBlock, On(LaidCell.X, SpellUiRules.PickTileTypes).Single().ObjectFlags & (SpellTargetObject.NoBlock | SpellTargetObject.DontDraw), "spotted, and no obstacle for a summoned creature");
        });
    }

    [TestMethod]
    public void Damage_adds_up_on_a_laid_trap_and_at_zero_hit_points_it_goes_off_with_no_triggerer_and_is_destroyed()
    {
        WithContent(content =>
        {
            using var session = LayingHero();
            var marker = Lay(session);
            var effects = new Effects();
            List<string> order = [];
            var side = effects.Side with
            {
                ApplyWithoutTriggerer = (row, run, counters, flags) =>
                {
                    order.Add($"{run.Script}:{counters}:{TrapEffectRules.CreditsPlayer(flags)}:{session.QueryCreatedObject(AreaUseScriptHost.EntityId(row)) is not null}");
                    return SessionTrapEffectResult.None;
                },
            };
            var (host, traps, map, caster) = Damageable(session, content, side);

            Assert.AreEqual(AttackTargetKind.OtherObject, map.ObjectCombat(marker.Entity)!.Value.Kind, "no material reduction: that is a portal's and a container's");
            var first = caster.ApplyScriptDamage(marker.Entity, MarkerPoints - 1, 0, unresistable: false);
            Assert.AreEqual((true, MarkerPoints - 1), (first.Applied, first.HitPointDamage));
            var kept = map.TakeObjectHits().Single();
            Assert.IsFalse(kept.Hit.Broken);
            Assert.IsNotNull(session.QueryCreatedObject(marker.Entity), "below its hit points it stays");
            Assert.AreEqual(1, traps.TrapObjectsOn(LaidCell).Count, "and stays armed");

            Assert.IsTrue(caster.ApplyScriptDamage(marker.Entity, 1, 0, unresistable: false).Applied);
            var broken = map.TakeObjectHits().Single();
            Assert.AreEqual(ObjectBreak.Destroyed, broken.Hit.Break);
            Assert.AreEqual(SessionObjectHostSteps.TrapFires | SessionObjectHostSteps.ObjectBroken | SessionObjectHostSteps.ObjectDestroyed | SessionObjectHostSteps.DestroySound, broken.Host, "no BUST script: it has no destroyed art");
            Assert.IsFalse(caster.ApplyScriptDamage(marker.Entity, 5, 0, unresistable: false).Applied, "a destroyed marker takes nothing more");

            var row = map.Row(broken.Id)!;
            Assert.AreEqual((marker.Entity, TrapObject), (AreaUseScriptHost.EntityId(row), row.Type), "the row outlives the break for the host's steps");
            var ran = AreaObjectBreakHost.Run(host, traps, row, broken.Host, byHero: false, ranged: false, session.Rules.Scripts, SessionSpellCaster.Hero);
            Assert.IsTrue(ran.Trap is { Cause: SessionTrapCause.Attack, Outcome: SessionTrapOutcome.Fired }, ran.Describe());
            CollectionAssert.AreEqual(new[] { $"30004:{unchecked((int)LaidCounters)}:True:True" }, order, "the device's script, the player credited, the marker still there while it runs");
            Assert.AreEqual(0, effects.Calls.Count, "nobody is the triggerer");
            Assert.IsNull(session.QueryCreatedObject(marker.Entity), "then the marker is gone");
            Assert.IsNull(traps.Step(LaidCell));
        });
    }

    [TestMethod]
    public void A_spell_takes_a_spotted_laid_trap_as_its_target_and_a_plain_created_scenery_takes_no_damage()
    {
        WithContent(content =>
        {
            using var session = LayingHero();
            var marker = Lay(session);
            var (_, traps, map, caster) = Damageable(session, content, null);
            bool Passes() => caster.PickTarget(SessionSpellCaster.Hero, 1, SpellUiRules.ObjectBit, marker.Entity, null).Test.Passes;
            Assert.IsTrue(Passes(), "the spotted mark cleared 0x100 (0x4BC090), so the area test takes it (0x4F2D20)");
            var key = MapChangeKey.ForEntity(marker.Entity, GameSessionOwner.TrapStateProperty);
            session.ApplyChanges(session.Version, null, [new(marker.Map, key, 4)]);
            Assert.IsFalse(Passes(), "an unspotted trap is refused");
            session.ApplyChanges(session.Version, null, [new(marker.Map, key, 5)]);

            var scenery = session.CreateObject(session.Version, SessionCreatedKind.Scenery, 4047, new SessionMapId(1), LaidCell).Object!;
            Assert.IsNull(map.ObjectCombat(scenery.Entity));
            Assert.IsFalse(caster.ApplyScriptDamage(scenery.Entity, 500, 0, unresistable: true).Applied);
            Assert.IsNull(map.Row(scenery.Entity));
            Assert.IsNull(new AreaTraps(session, new AreaUseScriptHost(session, 1, [], [], content), [], _ => false, () => null).LaidTarget(marker.Entity), "no prototypes: its hit points are not known");
            Assert.IsNotNull(traps.LaidTarget(marker.Entity));
        });
    }

    [TestMethod]
    public void A_spotted_trap_of_the_map_loses_the_dont_draw_flag_for_a_spell_too()
    {
        using var session = ConversationSessionFixture.Create();
        var row = Row(1, TrapObject, 30004, objectFlags: DontDraw);
        var map = new AreaSpellCastMap(session, 1, AreaAiHostRebindTests.Sector(0, 0), [row], new AreaCombatHost(new AreaInventoryHost([])), () => null, () => null);
        Assert.AreEqual(DontDraw, map.Object(map.Id(row))!.ObjectFlags & DontDraw);
        var trapped = AreaUseScriptHost.Trapped(row);
        session.ApplyChanges(session.Version, null, [new(trapped.Map, MapChangeKey.ForEntity(trapped.Entity, GameSessionOwner.TrapStateProperty), 1)]);
        Assert.IsTrue(session.TrapSpotRecorded(trapped));
        Assert.AreEqual(0, map.Object(map.Id(row))!.ObjectFlags & DontDraw);
    }

    [TestMethod]
    public void A_laid_traps_row_is_named_by_its_prototypes_description_as_a_trap()
    {
        var row = CreatedObjectRows.TrapMarker(MarkerFile, MarkerPrototype, "scenery:1", 1, LaidCell.X, LaidCell.Y);
        Assert.AreEqual((TrapObject, (long?)MarkerName), (row.Type, row.EffectiveFields.Single(f => f.Slot == Arcanum.Data.Messages.ObjectDisplayName.DescriptionSlot).Number));
    }
}
