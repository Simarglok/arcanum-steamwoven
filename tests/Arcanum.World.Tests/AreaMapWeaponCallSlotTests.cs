using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-3717 (ledger TZ24, TZ25): a map weapon's hit run calls its own wield-on script (point 24) with call script ex, which adds and removes effects of the attacker and keeps its counters in the weapon's point-24 slot. Synthetic scripts of
/// the shapes of the installed 30056 and 30059; the opt-in check runs the installed pair on the original data.</summary>
[TestClass]
public sealed class AreaMapWeaponCallSlotTests
{
    private const byte Triggerer = 0, Attachee = 1, Counter = 0, Number = 3, GlobalFlag = 4;
    private const int ItemType = 5, NpcType = 16, Between = 2440, Effect = 221, AptitudeEffect = 222;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => AreaUseScriptHost.EntityId(Item(index, (0, 0)));
    private static ScrObjectRef Ref(AreaObjectRecord row) => new(1, AreaUseScriptHost.EntityId(row));

    private static AreaObjectRecord Item(int index, params (int Point, int Script)[] attached)
    {
        // A complete item row for the combat reader (the magick-tech adjustment reads its complexity, slot 45: 0, a neutral item).
        static AreaFieldValue Value(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
        static AreaFieldValue Array(int slot, params long[] values) => new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
        List<AreaFieldValue> fields = [Value(0, 0x60000000), Value(18, 0), Value(19, 0), Value(21, 1), Value(22, 2), Value(25, 0), Value(26, 10), Value(27, 0), Value(28, 0), Value(29, 4), Array(30),
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. attached.Select(a => new AreaSparseElement(a.Point, [0, 0, a.Script]))], null),
            Value(36, 0), Value(38, 15), Value(39, 0), Value(40, 1), Value(41, 0), Value(42, 0x60000000), Value(43, 1004), Value(44, 0x60000000), Value(45, 0), Value(46, 0),
            Value(49, 10000), Value(50, 10000), Value(51, 10000), Value(52, 10000), Value(53, 10000), Value(54, 0), Value(55, 0),
            Value(59, 0x200), Value(61, 0), Value(62, 0), Array(63, 2, 0, 0, 0, 0), Array(64, 6, 0, 0, 0, 0), Array(65, 0, 0, 0, 0, 0), Value(66, 10), Value(67, 0), Value(68, 1), Value(69, 0),
            Value(70, 0), Value(71, 0), Value(72, 10000), Value(73, 0), Value(74, -1), Value(76, 0), Value(77, 0), Value(78, 0), Value(79, 0), Value(80, 0), Value(81, 0)];
        return new(Key(index), 0, ItemType, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private static AreaObjectRecord Npc(int index) => new(Key(index), 0, NpcType, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
        [], [new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null)], true, true, true);

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));
    private static (Clause, Clause, Clause) If(Clause condition, Clause onTrue, Clause onFalse) => (condition, onTrue, onFalse);
    private static (Clause, Clause, Clause) Call(int line) => Do(new(ScrCatalogue.Action.CallScriptEx, (Attachee, 0), N(SessionScriptPoint.WieldOn), N(line), (Triggerer, 0)));
    private static (Clause, Clause, Clause) End => Do(new(ScrCatalogue.Action.ReturnRunDefault));

    private static byte[] Program(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Condition), (44, lines[line].OnTrue), (88, lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-3717-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            // 960: 30056's shape: calls its own point-24 script from line 1 (take off), sets a flag, calls it from line 0 (put on).
            Write("scr/00960hit.scr", Program(Call(1), Do(new(ScrCatalogue.Action.Assign, (GlobalFlag, Between), N(1))), Call(0), End));
            // 961: 30059's shape. Line 0 puts on: rewield and identified are asked, the counter 0 keeps the power ratio's share of 2, one effect is added. Line 1 takes off what the counter says was put on.
            Write("scr/00961wield.scr", Program(
                Do(new(ScrCatalogue.Action.Goto, N(2))),
                Do(new(ScrCatalogue.Action.Goto, N(7))),
                If(new(ScrCatalogue.Condition.ItemsBeingRewielded), new(ScrCatalogue.Action.Goto, N(4)), new(ScrCatalogue.Action.DoNothing)),
                If(new(ScrCatalogue.Condition.Identified, (Attachee, 0)), new(ScrCatalogue.Action.PlayScriptEyeCandy, N(30), (Triggerer, 0)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.MagickTechAdjustment, N(2), (Attachee, 0), (Triggerer, 0), (Counter, 0))),
                Do(new(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(Effect), N((int)EffectCause.Item))),
                End,
                If(new(ScrCatalogue.Condition.Equal, (Counter, 0), N(0)), new(ScrCatalogue.Action.ReturnRunDefault), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.RemoveEffect, (Triggerer, 0), N(Effect))),
                Do(new(ScrCatalogue.Action.Assign, (Counter, 0), N(0))),
                End));
            // 962: a wield-on script that leaves 9 in counter 0, for the session's own wield run; its line 2 leaves 4 there, which 964 calls.
            Write("scr/00962keep.scr", Program(Do(new(ScrCatalogue.Action.Assign, (Counter, 0), N(9))), End, Do(new(ScrCatalogue.Action.Assign, (Counter, 0), N(4))), End));
            Write("scr/00964hit.scr", Program(Call(2), End));
            // 963: a hit script that adds an effect which changes the magick/tech aptitude.
            Write("scr/00963aptitude.scr", Program(Do(new(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(AptitudeEffect), N((int)EffectCause.Item))), End));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static EffectRule? Rules(int number) => number switch
    {
        Effect => new(Effect, true, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 1)]),
        AptitudeEffect => new(AptitudeEffect, true, [new(EffectAttributeKind.Stat, 23, EffectChangeOperator.Add, 1)]),
        _ => null,
    };

    private static AreaInventoryMap Map(params AreaObjectRecord[] items) => new(1,
        new([], [.. items.Select(row => new SessionSeedItem(AreaUseScriptHost.EntityId(row),
            new(new(SessionItemType.Armor, 8214, 2866, 200), 0, 0, 0, null, [SessionScriptPoint.WieldOn]), new CellCoord((int)row.WorldX!, (int)row.WorldY!)))]),
        items.ToDictionary(AreaUseScriptHost.EntityId));

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, Func<string, SessionLifeTarget?>? npcTarget, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Aptitude: _ => 0, NpcEffectTarget: npcTarget))
        {
            ItemScripts = new AreaItemScriptHost(session, [Map(shown.Where(row => row.Type == ItemType).ToArray())], content, Rules),
        };

    private static int HeroEffects(GameSessionOwner session) => session.QueryHeroEffects()!.Effects.Count(e => e.Number == Effect);
    private static uint Counters(AreaUseScriptHost host, AreaObjectRecord weapon) => host.Slot(Ref(weapon), SessionScriptPoint.WieldOn)!.Value.Counters;
    private static bool Flag(GameSessionOwner session, int flag) => session.Flags.Read(new(new(Guid.NewGuid()), session.FlagVersion, new FlagId(flag))).Value == true;

    [TestMethod]
    public void A_hit_run_calls_the_wield_on_script_adds_its_effect_and_the_next_run_after_a_save_reads_the_kept_counter()
    {
        WithContent(content =>
        {
            var weapon = Item(1, (ScrPoint.Hit, 960), (SessionScriptPoint.WieldOn, 961));
            using var session = ConversationSessionFixture.CreateWithHero(1);
            var host = Host(session, content, null, weapon);
            var ran = host.RunCombatPoint(ScrPoint.Hit, Ref(weapon), host.Pc, host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(Flag(session, Between));
            Assert.AreEqual(1, HeroEffects(session));
            var kept = Counters(host, weapon);
            Assert.AreNotEqual(0u, kept & 0xff, "counter 0 of the weapon's point-24 slot");
            // The session's item runs read the same slot (a wield off after the hit).
            Assert.AreEqual(kept, new AreaItemScriptHost(session, [Map(weapon)], content).Slot(Ref(weapon), SessionScriptPoint.WieldOn)!.Value.Counters);

            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            var after = Host(loaded, content, null, weapon);
            Assert.AreEqual(kept, Counters(after, weapon));
            // The take-off call reads the counter and removes the effect, so the put-on call leaves one again: without the kept counter there would be two.
            var again = after.RunCombatPoint(ScrPoint.Hit, Ref(weapon), after.Pc, after.Pc, loaded.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, again.Outcome, again.Detail);
            Assert.AreEqual(1, HeroEffects(loaded));
            Assert.AreEqual(kept, Counters(after, weapon));
        });
    }

    [TestMethod]
    public void A_map_weapon_s_slot_the_session_s_wield_run_kept_is_read_and_written_by_the_hit_run()
    {
        WithContent(content =>
        {
            var weapon = Item(1, (ScrPoint.Hit, 964), (SessionScriptPoint.WieldOn, 962));
            using var session = ConversationSessionFixture.CreateWithHero(1);
            var map = Map(weapon);
            var items = new AreaItemScriptHost(session, [map], content);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), map.Seed).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, AreaUseScriptHost.EntityId(weapon), _ => SessionInsertVerdict.Accepted).Disposition);
            var kind = session.QueryPcInventory().Single(item => item.Entity == AreaUseScriptHost.EntityId(weapon)).Kind;
            var worn = new SessionWearableItem(kind, [SessionScriptPoint.WieldOn], false, new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring } });
            var equipped = session.Equip(session.Version, AreaUseScriptHost.EntityId(weapon), EquipmentSlot.Ring1, worn, (_, _) => true, _ => SessionInsertVerdict.Accepted, items);
            Assert.AreEqual(GameSessionDisposition.Changed, equipped.Disposition, equipped.Failure.ToString());
            Assert.AreEqual(9u, session.QueryItemScriptSlot(AreaUseScriptHost.EntityId(weapon), SessionScriptPoint.WieldOn)!.Counters);

            var host = Host(session, content, null, weapon);
            Assert.AreEqual(9u, Counters(host, weapon), "the session's kept slot, over the loaded element");
            // A write of the use host lands in the slot the session keeps, which its wield-off run reads.
            var ran = host.RunCombatPoint(ScrPoint.Hit, Ref(weapon), host.Pc, host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(4u, session.QueryItemScriptSlot(AreaUseScriptHost.EntityId(weapon), SessionScriptPoint.WieldOn)!.Counters);
            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            Assert.AreEqual(4u, Counters(Host(loaded, content, null, weapon), weapon));
        });
    }

    [TestMethod]
    public void An_npc_attacker_s_effect_goes_to_its_list_and_without_its_life_target_the_run_is_refused_with_no_effect_applied()
    {
        WithContent(content =>
        {
            var weapon = Item(1, (ScrPoint.Hit, 960), (SessionScriptPoint.WieldOn, 961));
            var npc = Npc(2);
            using var session = ConversationSessionFixture.CreateWithHero(1);
            var blind = Host(session, content, null, weapon, npc);
            var held = session.Version;
            var refused = blind.RunCombatPoint(ScrPoint.Hit, Ref(weapon), Ref(npc), blind.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, refused.Outcome, refused.Detail);
            StringAssert.Contains(refused.Detail, "effect 221");
            // ARC-SCRIPT-4371 (IAD4): the flag write before the refused effect applied at its line, so the session moved; the effect itself changed nothing.
            Assert.AreNotEqual(held, session.Version);
            Assert.AreEqual(0, HeroEffects(session));

            var target = SessionLifeTarget.Critter(AreaUseScriptHost.EntityId(npc), new Arcanum.Simulation.Combat.LifeFacts(), default);
            var host = Host(session, content, entity => entity == target.Entity ? target : null, weapon, npc);
            for (var hit = 0; hit < 2; hit++)
            {
                var ran = host.RunCombatPoint(ScrPoint.Hit, Ref(weapon), Ref(npc), host.Pc, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
                Assert.AreEqual(1, session.QueryNpcEffects(target)!.Entries.Count(e => e.Number == Effect));
            }
            Assert.AreEqual(0, HeroEffects(session));
        });
    }

    [TestMethod]
    public void An_effect_that_changes_the_aptitude_is_not_applied_from_a_hit_run()
    {
        WithContent(content =>
        {
            var weapon = Item(1, (ScrPoint.Hit, 963));
            using var session = ConversationSessionFixture.CreateWithHero(1);
            var host = Host(session, content, null, weapon);
            var held = session.Version;
            var ran = host.RunCombatPoint(ScrPoint.Hit, Ref(weapon), host.Pc, host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "aptitude");
            Assert.AreEqual(held, session.Version);
        });
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_staff_s_hit_and_critical_hit_runs_apply_for_its_wielder_and_keep_the_point_24_counters()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in weapon hit slot check; this is not a synthetic pass."); return; }
        const string map = "Arcanum1-024-fixed";
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        long x, y;
        string holder;
        MesFile effects;
        using (var stack = ContentStack.Open(discovery.Plan!).Stack!)
        {
            var catalog = WorldCatalog.Open(stack);
            var found = catalog.ReadMobiles(catalog.Maps.Single(m => string.Equals(m.Name, map, StringComparison.OrdinalIgnoreCase))).Objects.Single(o => o.PrototypeNumber == 6057
                && o.Fields.TryGetValue(31, out var slots) && slots.Elements.Any(e => e.Key == ScrPoint.Hit && e.Words.Count == 3 && e.Words[2] == 30056));
            (x, y) = (found.Location!.Value.X, found.Location!.Value.Y);
            // The item's parent field (37) names its wielder.
            holder = found.Fields[37].Fingerprint!;
            effects = AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, true, out var detail) ?? throw new InvalidOperationException(detail);
        }
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", map, "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);
        var snapshot = result.Area!.Snapshot;
        var weapon = snapshot.Objects.Single(r => r.PrototypeNumber == 6057 && r.WorldX == x && r.WorldY == y);
        var wielder = snapshot.Objects.Single(r => r.Type == NpcType && r.Key.ObjectIdSha256 == holder);
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var weaponRef = new ScrObjectRef(snapshot.RuntimeMap, AreaUseScriptHost.EntityId(weapon));
        var npcRef = new ScrObjectRef(snapshot.RuntimeMap, AreaUseScriptHost.EntityId(wielder));
        var target = SessionLifeTarget.Critter(npcRef.Code, new Arcanum.Simulation.Combat.LifeFacts(), default);
        AreaUseScriptHost Installed(GameSessionOwner owner) => new(owner, snapshot.RuntimeMap, snapshot.Objects, [], content,
            new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Aptitude: _ => 0, NpcEffectTarget: entity => entity == target.Entity ? target : null))
        {
            ItemScripts = new AreaItemScriptHost(owner, [], content, number => EffectRules.ReadLoaded(effects, null, number)),
        };
        var host = Installed(session);
        Assert.AreEqual(0u, host.Slot(weaponRef, SessionScriptPoint.WieldOn)!.Value.Counters);
        // What the installed pair leaves after a run that passed 30056's draw, by global flag 2531: strength, dexterity and constitution up (221, 223, 225) counter 0 times, or down (220, 222, 224) counter 1 times. The take-off call
        // of the next hit reads the flag and the counters the weapon kept and removes exactly that.
        int Hits(GameSessionOwner owner, AreaUseScriptHost use)
        {
            var applied = 0;
            for (var hit = 0; hit < 40; hit++)
            {
                // ARC-SCRIPT-4371: the effect changes apply at their lines, so a hit that passed the draw is the one that moved the target's effect list or the weapon's counters.
                string State() => $"{string.Join(",", owner.QueryNpcEffects(target)!.Entries.Select(e => e.Number))}|{use.Slot(weaponRef, SessionScriptPoint.WieldOn)!.Value.Counters}";
                var before = State();
                var ran = use.RunCombatPoint(hit % 2 == 0 ? ScrPoint.Hit : ScrPoint.CriticalHit, weaponRef, npcRef, use.Pc, owner.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
                if (State() == before) continue;
                applied++;
                var down = Flag(owner, 2531);
                var count = (int)((use.Slot(weaponRef, SessionScriptPoint.WieldOn)!.Value.Counters >> (down ? 8 : 0)) & 0xff);
                CollectionAssert.AreEquivalent(Enumerable.Range(0, count).SelectMany(_ => down ? new[] { 220, 222, 224 } : [221, 223, 225]).ToArray(),
                    owner.QueryNpcEffects(target)!.Entries.Select(e => e.Number).Where(n => n is >= 220 and <= 225).ToArray(), $"hit {hit}");
            }
            return applied;
        }
        Assert.IsTrue(Hits(session, host) > 1, "no draw passed");
        var counters = host.Slot(weaponRef, SessionScriptPoint.WieldOn)!.Value.Counters;
        Assert.AreNotEqual(0u, counters);
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var next = Installed(loaded);
        Assert.AreEqual(counters, next.Slot(weaponRef, SessionScriptPoint.WieldOn)!.Value.Counters);
        Assert.IsTrue(Hits(loaded, next) > 1, "no draw passed after the load");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_lethe_wyvern_s_critter_hits_script_lowers_the_hero_s_intelligence_on_every_fifth_hit()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in critter-hits effect check; this is not a synthetic pass."); return; }
        MesFile effects;
        using (var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!)
            effects = AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, true, out var detail) ?? throw new InvalidOperationException(detail);
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var wyvern = new AreaObjectRecord(Key(1), 0, NpcType, 0, "p", "p", "r", "s", AreaScope.Core, null, 11, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], [new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null), new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.CritterHits, [0, 0, 30255])], null)], true, true, true);
        var host = new AreaUseScriptHost(session, 1, [wyvern], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null))
        {
            ItemScripts = new AreaItemScriptHost(session, [], content, number => EffectRules.ReadLoaded(effects, null, number)),
        };
        for (var hit = 1; hit <= 10; hit++)
        {
            var ran = host.RunCombatPoint(ScrPoint.CritterHits, Ref(wyvern), host.Pc, null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(hit / 5, session.QueryHeroEffects()!.Effects.Count(e => e.Number == 228), $"hit {hit}");
        }
    }
}
