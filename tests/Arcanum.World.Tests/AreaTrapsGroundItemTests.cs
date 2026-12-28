using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Objects;
using Arcanum.Data.StaticObjects;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// Issue #6246 (ledger OD4, OD12, OD15): the break of an item on the ground that has no row on the shown map (a made one, one of another map) sets off its trap and has the sound of its prototype or row. Invented rows and prototypes.
public sealed partial class AreaTrapsTests
{
    private const int WeaponFile = 6050, WeaponSound = 7000, DeviceFile = 15199, ItemPoints = 30, Weapon = 5;
    private static readonly SessionItemKind Device = new(SessionItemType.Generic, DeviceFile, 7001, DeviceFile), Sword = new(SessionItemType.Weapon, WeaponFile, 7002, WeaponFile);

    // A v119 prototype file of an item whose every number is 0 but its sound (32).
    private static PrototypeFile ItemFile(int number)
    {
        if (number is not (WeaponFile or DeviceFile)) return new(PrototypeFileStatus.Missing, null);
        var type = number == WeaponFile ? Weapon : 14;
        var bytes = new List<byte>();
        void Id(short kind, int id) { bytes.AddRange(BitConverter.GetBytes((int)kind & 0xFFFF)); bytes.AddRange(new byte[4]); bytes.AddRange(BitConverter.GetBytes(id)); bytes.AddRange(new byte[12]); }
        bytes.AddRange(BitConverter.GetBytes(119)); Id(-1, 0); Id(1, number); bytes.AddRange(BitConverter.GetBytes(type));
        bytes.AddRange(new byte[4 * StaticObjectLoader.MaskWords(type)]);
        var kinds = StaticObjectLoader.FieldsFor(type);
        for (var slot = 0; slot < kinds.Length; slot++)
            if (kinds[slot] == StaticObjectLoader.WireKind.I32) bytes.AddRange(BitConverter.GetBytes(slot == 32 ? WeaponSound : 0));
            else bytes.Add(0);
        return new(PrototypeFileStatus.Found, [.. bytes]);
    }

    private static CombatFields ItemPrototype(int number) => new(CombatFieldOrigin.AreaObject,
        new CombatObjectFields(number == WeaponFile ? Weapon : 14, number, 0, 0, 0, 0, 0, ItemPoints, 0, 0, 4, [0, 0, 0, 0, 0], 0),
        new CombatItemFields(0, 3, 1, 0, 0, 0, -1, [10000, 10000, 10000, 10000, 10000], 0, 0, CombatItemArt.ItemArtType << 28, 0), null, null, null, null, null, null);

    private sealed class AnyGround : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => from;
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who) => new(0, 0, []);
        public bool HasCritter(CellCoord cell) => false;
    }

    private static (AreaUseScriptHost Host, AreaTraps Traps, AreaSpellCastMap Map, SessionSpellCaster Caster) Ground(GameSessionOwner session, Arcanum.Data.Scripts.ScriptContent content, AreaTrapEffects? side, params AreaInventoryMap[] maps)
    {
        var host = new AreaUseScriptHost(session, 1, [], [], content);
        var traps = new AreaTraps(session, host, [], _ => false, () => side);
        var map = new AreaSpellCastMap(session, 1, AreaAiHostRebindTests.Sector(0, 0), [], new AreaCombatHost(new AreaInventoryHost([.. maps]), ItemPrototype), () => new CellCoord(8, 8), () => null, objects: _ => null)
            { Prototypes = () => ItemFile, Trapped = row => host.IsTrap(row) == true };
        return (host, traps, map, new SessionSpellCaster(session, _ => new(null!, new(), default, [new SpellTargetArea(0)], []), map, new NoLife(), _ => null));
    }

    private static AreaInventoryMap Shown(GameSessionOwner session)
    {
        var seed = new SessionMapInventorySeed([], []);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), seed).Failure);
        return new(1, seed, new Dictionary<string, AreaObjectRecord>());
    }

    private static string MakeAt(GameSessionOwner session, SessionItemKind kind) => session.CreateGroundItem(session.Version, kind, new(1), new CellCoord(9, 9), new AnyGround()).Item!;

    // The break's cue as the viewer's sound reads it off the row (ViewerSound.PlayObjectBreakSounds).
    private static int? BreakSound(AreaObjectRecord row, MiscSoundAction action) => ObjectSoundReader.Read(row).Fields is { } fields ? SoundCueRules.Misc(fields.Type, fields.SoundEffect, action)?.Id : null;

    [TestMethod]
    public void A_made_weapon_broken_on_the_ground_has_the_sounds_of_its_prototype()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (_, _, map, caster) = Ground(session, content, null, Shown(session));
            var sword = MakeAt(session, Sword);
            Assert.IsTrue(caster.ApplyScriptDamage(sword, ItemPoints, 0, unresistable: false).Applied);
            var broken = map.TakeItemHits().Single();
            Assert.AreEqual((ItemBreakStep.Broken, SessionObjectHostSteps.BustScript | SessionObjectHostSteps.BustSound), (broken.Item.Break, broken.Host));
            Assert.AreEqual(WeaponSound + 1, BreakSound(broken.Lay!, MiscSoundAction.Busting));
            Assert.IsTrue(caster.ApplyScriptDamage(sword, ItemPoints, 0, unresistable: false).Applied);
            var gone = map.TakeItemHits().Single();
            Assert.AreEqual((ItemBreakStep.Deleted, SessionObjectHostSteps.DestroySound), (gone.Item.Break, gone.Host));
            Assert.AreEqual(WeaponSound + 2, BreakSound(gone.Lay!, MiscSoundAction.Destroying));
            var other = MakeAt(session, Device);
            Assert.IsNull(BreakSound(map.LyingTarget(other)!.Row, MiscSoundAction.Busting), "only a weapon sounds (0x4F1050)");
        });
    }

    [TestMethod]
    public void A_made_trap_device_broken_on_the_ground_goes_off_and_a_used_up_one_does_not()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            session.AttachItemScripts(prototype => prototype == DeviceFile ? [new(Arcanum.Scripting.Scr.ScrPoint.Use, 30001, 0, 0x190F)] : null);
            var effects = new Effects();
            var blind = new List<int>();
            var side = effects.Side with { ApplyWithoutTriggerer = (_, run, counters, _) => { blind.Add(counters); return SessionTrapEffectResult.None; } };
            var (host, traps, map, caster) = Ground(session, content, side, Shown(session));
            var device = MakeAt(session, Device);
            Assert.IsTrue(map.LyingTarget(device)!.ItemFacts!.Trapped, "an attack finds the trap too");

            Assert.IsTrue(caster.ApplyScriptDamage(device, ItemPoints, 0, unresistable: false).Applied);
            var hit = map.TakeItemHits().Single();
            Assert.IsTrue(hit.Host.HasFlag(SessionObjectHostSteps.TrapFires));
            var ran = AreaObjectBreakHost.Run(host, traps, hit.Lay!, hit.Host, byHero: false, ranged: false, session.Rules.Scripts, SessionSpellCaster.Hero);
            Assert.IsTrue(ran.Trap is { Outcome: SessionTrapOutcome.Fired }, ran.Describe());
            CollectionAssert.AreEqual(new[] { 0x190F }, blind, "a spell's break has no triggerer (0x4518D0 sets 0x200)");
            AreaObjectBreakHost.Run(host, traps, hit.Lay!, hit.Host, byHero: false, ranged: false, session.Rules.Scripts, "oid:striker", struck: true);
            CollectionAssert.AreEqual(new[] { "oid:striker" }, effects.Triggerers, "a blow's is the striker");

            // Broken once, it springs again when the next hit deletes it: the trigger writes nothing back (TT7).
            Assert.IsTrue(caster.ApplyScriptDamage(device, ItemPoints, 0, unresistable: false).Applied);
            Assert.AreEqual(SessionObjectHostSteps.TrapFires | SessionObjectHostSteps.DestroySound, map.TakeItemHits().Single().Host);

            var used = MakeAt(session, Device);
            Assert.AreEqual(GameSessionDisposition.Changed, session.StoreItemScriptSlot(session.Version, new(used, Arcanum.Scripting.Scr.ScrPoint.Use, 0, 0, 0)).Disposition);
            Assert.IsTrue(caster.ApplyScriptDamage(used, ItemPoints, 0, unresistable: false).Applied);
            Assert.IsFalse(map.TakeItemHits().Single().Host.HasFlag(SessionObjectHostSteps.TrapFires));
        });
    }

    [TestMethod]
    public void A_trap_device_brought_from_another_map_goes_off_and_a_plain_item_does_not()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            AreaObjectRecord Away(int index, int script) => AreaSpellCastItemDamageTests.Item(index, 0, 3, 3) is var item ? item with
            {
                Key = item.Key with { RuntimeMap = 2 },
                EffectiveFields = [.. item.EffectiveFields.Where(field => field.Slot != 31), .. Row(index, 14, script).EffectiveFields.Where(field => field.Slot == 31)],
            } : null!;
            AreaObjectRecord[] rows = [Away(1, 30001), Away(2, 700)];
            var ids = rows.Select(AreaUseScriptHost.EntityId).ToArray();
            var seed = new SessionMapInventorySeed([], [.. ids.Select(id => new SessionSeedItem(id, new SessionItemFacts(Device, 5, 0, -1, null, []), new CellCoord(3, 3)))]);
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(2), seed).Failure);
            var effects = new Effects();
            var (host, traps, map, caster) = Ground(session, content, effects.Side, Shown(session), new AreaInventoryMap(2, seed, rows.ToDictionary(AreaUseScriptHost.EntityId, StringComparer.Ordinal)));
            // Each on a tile of its own: two on one would make a junk pile.
            void Stand(int on, int x) => Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Map = new(on), Cell = new(x, 4) }).Disposition);
            foreach (var id in ids)
            {
                Stand(2, 3);
                Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, id, _ => SessionInsertVerdict.Accepted).Disposition);
                Stand(1, id == ids[0] ? 3 : 7);
                var dropped = session.DropHeroItem(session.Version, id, new(Device, false, []));
                Assert.AreEqual(GameSessionDisposition.Changed, dropped.Disposition, dropped.Failure.ToString());
            }
            foreach (var (id, trapped) in ids.Zip([true, false]))
            {
                if (session.QueryPlacedItems().All(item => item.Entity != id || item.Map.RuntimeMap != 1)) Assert.Fail("the drop lies on the shown map");
                Assert.IsTrue(caster.ApplyScriptDamage(id, 100, 0, unresistable: true).Applied);
                var hit = map.TakeItemHits().Single();
                Assert.AreEqual((ItemBreakStep.Broken, trapped), (hit.Item.Break, hit.Host.HasFlag(SessionObjectHostSteps.TrapFires)));
                Assert.AreEqual(id, map.Id(hit.Lay!), "the firing names the item, no row of this map");
                AreaObjectBreakHost.Run(host, traps, hit.Lay!, hit.Host, byHero: false, ranged: false, session.Rules.Scripts, "oid:striker", struck: true);
            }
            CollectionAssert.AreEqual(new[] { "oid:striker" }, effects.Triggerers);
        });
    }
}
