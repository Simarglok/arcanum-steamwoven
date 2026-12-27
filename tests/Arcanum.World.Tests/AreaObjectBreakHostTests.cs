using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-260 (ledger OD4, OD15): the host side of an object break over an invented content stack and map (scripts, entities and
/// cells are invented): the BUST script (point 30) of an object with the breaker as its triggerer, the trap the attack fires (a native run's
/// effect with or without the hero, an ordinary trap script) and the order trap first, BUST second.</summary>
[TestClass]
public sealed class AreaObjectBreakHostTests
{
    private const byte Attachee = 1, Number = 3, Triggerer = 0, GlobalFlag = 4, Local = 2, Extra = 12, Player = (byte)ScrFocusKind.Player;
    private const int Npc = 16, Scenery = 3, Container = 4, ContainerType = 2, BustFlag = 2301, TrapUse = 1, BustPoint = ScrPoint.Bust;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    // A row on (10 + index, 20) with a use slot (point 1) and a BUST slot (point 30); a script of 0 leaves the slot out.
    private static AreaObjectRecord Row(int index, int type, int use, int bust, int destroy = 0, int taking = 0)
    {
        var slots = new List<AreaSparseElement>();
        if (use != 0) slots.Add(new(TrapUse, [0, 0, use]));
        if (destroy != 0) slots.Add(new(ScrPoint.Destroy, [0, 0, destroy]));
        if (bust != 0) slots.Add(new(BustPoint, [0, 0, bust]));
        if (taking != 0) slots.Add(new(ScrPoint.TakingDamage, [0, 0, taking]));
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, slots, null) };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], fields, true, true, true);
    }

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));

    private static byte[] Program(uint headerFlags, params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), headerFlags);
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

    // 30001: a non-magical trap (header 0x1); 30004: one that removes itself (0x4); 709: an ordinary trap script (0x1) that sets flag 2302 and runs
    // the default; 830: a BUST script that sets flag 2301, does 4 damage to its triggerer and runs the default; 831: sets a local flag only.
    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-dev-260-");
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
            var skip = ScrCatalogue.Action.ReturnSkipDefault;
            Write("scr/30001normal.scr", Program(0x1, Do(new(skip))));
            Write("scr/30004fire.scr", Program(0x1 | 0x4, Do(new(skip))));
            Write("scr/00709trap.scr", Program(0x1, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2302))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00830bust.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(BustFlag))),
                Do(new(ScrCatalogue.Action.Damage, (Triggerer, 0), N(4), N(0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 832 (ARC-SCRIPT-2338, BS1): a BUST script with the commands of the installed script 1734: set PC quest state for the triggerer, a script eye candy on the attachee and the story's rumor and reputation commands.
            Write("scr/00832story.scr", Program(0, Do(new(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(1016), N(2))), Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.SetRumor, N(1100), (Triggerer, 0))), Do(new(ScrCatalogue.Action.AddReputation, (Triggerer, 0), N(1005))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 833 (ARC-SCRIPT-2338, BS2): a script that sets flag 2301 and then destroys its own scenery.
            Write("scr/00833destroy.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(BustFlag))), Do(new(ScrCatalogue.Action.Destroy, (Attachee, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-2501 (BS3): destroy point scripts of a scenery: 834 sets flag 2303 and runs the default (the object goes), 835 sets flag 2304 and skips the default (the object stays), 836 is a script file that cannot be read.
            // 837 destroys the neighbour scenery given by the extra object (a use script), 838 destroys its own attachee at its destroy point (the guard).
            Write("scr/00834goes.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2303))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00835stays.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2304))), Do(new(skip))));
            Write("scr/00836unreadable.scr", new byte[10]);
            // 841 (ARC-SCRIPT-3527): a destroy point with a line outside the event set (an unknown action) that goes on to run the default.
            Write("scr/00841line.scr", Program(0, Do(new(250)), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00837neighbour.scr", Program(0, Do(new(ScrCatalogue.Action.Destroy, (Extra, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00838itself.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2305))), Do(new(ScrCatalogue.Action.Destroy, (Attachee, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 839: a destroy point that sets a local flag and skips the default (its slot is kept, the object stays); 840: a destroy point that teleports its scenery (a nested effect no host models: the point's own run is not applied).
            Write("scr/00839localskip.scr", Program(0, Do(new(ScrCatalogue.Action.SetLocalFlag, N(1))), Do(new(skip))));
            Write("scr/00840nestedrefused.scr", Program(0, Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-2513 (BS3d): a taking-damage script with the commands of the installed container script 2827: set a global flag, play a script eye candy on the attachee and destroy a scenery (here its own attachee).
            Write("scr/00841taking.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2306))), Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Attachee, -1))), Do(new(ScrCatalogue.Action.Destroy, (Attachee, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-2686: 842 is a destroy point that prints a line (entry type 6) of its dlg and runs the default; 843 prints it and skips the default.
            Write("scr/00842print.scr", Program(0, Do(new(ScrCatalogue.Action.PrintLine, N(1), N(6))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("dlg/00842print.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{The statue crumbles.}{}{}{}{}{}"));
            Write("scr/00843printstays.scr", Program(0, Do(new(ScrCatalogue.Action.PrintLine, N(1), N(6))), Do(new(skip))));
            Write("dlg/00843printstays.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{It holds.}{}{}{}{}{}"));
            // ARC-SCRIPT-2723: 844 is an ordinary trap script that prints a line (entry 1, type 6) and runs the default; 845 is a BUST script that sets global flag 2301 (the BUST set holds no print line command).
            Write("scr/00844trapprint.scr", Program(0x1, Do(new(ScrCatalogue.Action.PrintLine, N(1), N(6))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("dlg/00844trapprint.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{The trap clicks.}{}{}{}{}{}"));
            Write("scr/00845bustflag.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(BustFlag))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-3565: 846 removes itself (header 0x4) after setting flag 2307; 847 starts the schematic window of the triggerer, sets its auto level scheme and uses a power cell of it.
            Write("scr/00846autoremove.scr", Program(0x4, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2307))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00847sheet.scr", Program(0, Do(new(ScrCatalogue.Action.StartSchematicUi, (Triggerer, 0))), Do(new(ScrCatalogue.Action.SetAutoLevelScheme, (Triggerer, 0), N(3))),
                Do(new(ScrCatalogue.Action.UseAmmoUnits, N(1), (Triggerer, 0))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2308))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-4275: 848 is a BUST script that sets flag 2309 and teleports its triggerer (the K'na Tha shape); 849 one that teleports the player (the Ruins of Szabo shape). Map and cell are invented.
            Write("scr/00848busttriggerer.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2309))), Do(new(ScrCatalogue.Action.Teleport, (Triggerer, 0), N(5001), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00849bustplayer.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2309))), Do(new(ScrCatalogue.Action.Teleport, (Player, 0), N(5001), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-4371 (IAT18): 860 sets flag 2360, destroys its triggerer scenery (whose destroy point 862 sets flag 2361) and then sets 2362 only when it reads 2361 (the nested destroy point ran before this line); 861 adjusts the
            // hero's alignment, reads it back (flag 2363 when it reads the adjusted 100), then writes a story state and sets 2364.
            Write("scr/00860nested.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2360))), Do(new(ScrCatalogue.Action.Destroy, (Triggerer, 0))),
                (new(ScrCatalogue.Condition.Equal, (GlobalFlag, 2361), N(1)), new(ScrCatalogue.Action.SetGlobalFlag, N(2362)), new(0)), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00862raised.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2361))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00861adjust.scr", Program(0, Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.GetStat, N(19), (Player, -1), (Local, 6))),
                (new(ScrCatalogue.Condition.Equal, (Local, 6), N(100)), new(ScrCatalogue.Action.SetGlobalFlag, N(2363)), new(0)), Do(new(ScrCatalogue.Action.SetStoryState, N(5))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2364))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-4378: 870 sets flag 2370, asks for a teleport of its attachee (a request no host models, so the run is refused after the flag applied at its line) and skips the default; 871 the same with flag 2371 and run default.
            Write("scr/00870refusedskip.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2370))), Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(skip))));
            Write("scr/00872refusedfirst.scr", Program(0, Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(skip))));
            Write("scr/00871refuseddefault.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2371))), Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00831local.scr", Program(0, Do(new(ScrCatalogue.Action.SetLocalFlag, N(1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private sealed class Probe
    {
        public List<string> Order { get; } = [];
        public List<string> Damaged { get; } = [];
        public List<string> Gone { get; } = [];
        public AreaUseScriptHost? Host { get; set; }
        public bool ApplyWithoutTriggerer { get; set; } = true;
        public AreaTrapEffects Effects => new((row, run, counters, flags) => { Order.Add($"trap-hero:{run.Script}:bust={Host!.GlobalFlag(BustFlag)}"); return SessionTrapEffectResult.None; }, 0)
        {
            ApplyWithoutTriggerer = ApplyWithoutTriggerer
                ? (row, run, counters, flags) => { Order.Add($"trap-none:{run.Script}:bust={Host!.GlobalFlag(BustFlag)}"); return SessionTrapEffectResult.None; }
                : null,
        };
    }

    private static (AreaUseScriptHost Host, AreaTraps Traps) Hosts(GameSessionOwner session, ScriptContent content, Probe probe, bool castHost, params AreaObjectRecord[] shown)
    {
        var host = new AreaUseScriptHost(session, 1, shown, [], content, AreaScriptEmptyWorld.World with {
            ScriptDamage = (victim, amount, type, unresistable) => { probe.Damaged.Add($"{victim}:{amount}"); return "damaged"; },
            ObjectDestroyed = obj => probe.Gone.Add($"{obj.Map}:{obj.Code}:{session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Scenery)}") });
        probe.Host = host;
        var traps = new AreaTraps(session, host, shown, _ => false, () => castHost ? probe.Effects : null);
        host.Traps = traps.Use;
        return (host, traps);
    }

    private const SessionObjectHostSteps Both = SessionObjectHostSteps.TrapFires | SessionObjectHostSteps.BustScript;

    [TestMethod]
    public void A_bust_script_runs_with_the_breaker_as_the_triggerer_and_without_one()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var window = Row(1, Scenery, 0, 830);
            var probe = new Probe();
            var (host, _) = Hosts(session, content, probe, true, window);
            var rules = session.Rules.Scripts;
            var byHero = host.RunBust(AreaUseScriptHost.EntityId(window), host.Pc, rules);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, byHero.Outcome, byHero.Detail);
            Assert.IsTrue(host.GlobalFlag(BustFlag));
            CollectionAssert.AreEqual(new[] { $"{Arcanum.Simulation.Ai.AiSchedulerRules.Pc}:4" }, probe.Damaged, "the breaker is the triggerer of the script's action");
            Assert.AreEqual(0, host.RunBust("oid:nobody", host.Pc, rules).Run?.Script ?? 0, "not a row of the shown map");
            Assert.AreEqual("no script at the point", host.RunBust(AreaUseScriptHost.EntityId(Row(2, Scenery, 0, 0)), host.Pc, rules).Detail);
        });
    }

    // ARC-SCRIPT-4275 (BTP2): a bust run's teleport of the hero is checked and queued after the run's lines applied at their lines (ARC-SCRIPT-4371: the flag line before the teleport is already set at the check), through the seams the other hosts use.
    [TestMethod]
    public void A_bust_scripts_teleport_of_the_hero_is_queued_after_the_run_applied()
    {
        WithContent(content =>
        {
            foreach (var (script, byHero) in new[] { (848, true), (849, true), (849, false) })
            {
                using var session = ConversationSessionFixture.Create();
                var statue = Row(1, Scenery, 0, script);
                var log = new List<string>();
                AreaUseScriptHost? host = null;
                host = new AreaUseScriptHost(session, 1, [statue], [], content, AreaScriptEmptyWorld.World with {
                    HeroTeleportRefusal = t => { log.Add($"check {t.Object.Code} flag={host!.GlobalFlag(2309)}"); return null; },
                    RequestHeroTeleport = t => log.Add($"request {t.CatalogueMap} {t.X},{t.Y} flag={host!.GlobalFlag(2309)}") });
                var broke = AreaObjectBreakHost.Run(host, null, statue, SessionObjectHostSteps.BustScript, byHero, false, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.Teleport, broke.Bust!.Outcome, broke.Bust.Detail);
                CollectionAssert.AreEqual(new[] { $"check {host.Pc.Code} flag=True", "request 5001 30,40 flag=True" }, log, $"{script} by hero {byHero}");
            }
        });
    }

    // ARC-SCRIPT-4275: a bust with no attacker has nobody for the triggerer's teleport (the run applies); a teleport the viewer cannot take, or a host without the seams, leaves the request unmade (the flag line before it applied at its line, IAD4).
    [TestMethod]
    public void A_bust_teleport_asks_nothing_without_a_breaker_and_a_refused_one_queues_nothing()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 848);
            var entity = AreaUseScriptHost.EntityId(statue);
            var requests = 0;
            var host = new AreaUseScriptHost(session, 1, [statue], [], content, AreaScriptEmptyWorld.World with {
                HeroTeleportRefusal = _ => "ARRIVAL_NOT_ADMITTED", RequestHeroTeleport = _ => requests++ });
            var refused = host.RunBust(entity, host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.TeleportRefused, refused.Outcome, refused.Detail);
            Assert.IsTrue(host.GlobalFlag(2309), "the flag line before the teleport applied at its line (IAD4); only the request is refused");
            var (bare, _) = Hosts(session, content, new Probe(), true, statue);
            Assert.AreEqual(AreaScriptedUseOutcome.TeleportRefused, bare.RunBust(entity, bare.Pc, session.Rules.Scripts).Outcome);
            Assert.IsTrue(bare.GlobalFlag(2309));
            var nobody = host.RunBust(entity, null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, nobody.Outcome, nobody.Detail);
            Assert.IsTrue(host.GlobalFlag(2309));
            Assert.AreEqual(0, requests);
        });
    }

    // ARC-SCRIPT-4275: an NPC breaker (a spell's caster) is the triggerer the script teleports: its request is the NPC's, and one the AI host refuses is not requested (the lines before it stay applied, IAD4).
    [TestMethod]
    public void A_bust_teleport_of_an_npc_breaker_is_the_npcs_request()
    {
        WithContent(content =>
        {
            foreach (var refusal in new[] { null, "follows the hero" })
            {
                using var session = ConversationSessionFixture.Create();
                var statue = Row(1, Scenery, 0, 848);
                var caster = Row(2, Npc, 0, 0);
                var requested = new List<string>();
                var heroAsked = 0;
                var host = new AreaUseScriptHost(session, 1, [statue, caster], [], content, AreaScriptEmptyWorld.World with {
                    NpcTeleportRefusal = _ => refusal, RequestNpcTeleport = t => requested.Add(t.Object.Code), HeroTeleportRefusal = _ => null, RequestHeroTeleport = _ => heroAsked++ });
                var ran = host.RunBust(AreaUseScriptHost.EntityId(statue), host.BreakerRef(AreaUseScriptHost.EntityId(caster)), session.Rules.Scripts);
                Assert.AreEqual(refusal is null ? AreaScriptedUseOutcome.NoTeleport : AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
                CollectionAssert.AreEqual(refusal is null ? new[] { AreaUseScriptHost.EntityId(caster) } : [], requested);
                Assert.IsTrue(host.GlobalFlag(2309), "the flag line applied at its line either way (IAD4)");
                Assert.AreEqual(0, heroAsked);
            }
        });
    }

    // ARC-SCRIPT-4206 (OD15): a held item that broke runs its BUST point through the same host run, with the PC, another object or nobody as the triggerer, and the run is kept for the viewer.
    [TestMethod]
    public void A_held_items_bust_runs_with_the_named_breaker_and_is_kept_for_the_viewer()
    {
        const int ArmourType = 7;
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var armour = Row(1, ArmourType, 0, 830);
            var plain = Row(2, ArmourType, 0, 0);
            var golem = Row(3, Npc, 0, 0);
            var probe = new Probe();
            var (host, _) = Hosts(session, content, probe, true, armour, plain, golem);
            var rules = session.Rules.Scripts;
            Assert.AreEqual(830, host.RunHeldItemBust(AreaUseScriptHost.EntityId(armour), SessionEventKinds.PlayerEntity, rules).Run?.Script);
            Assert.IsTrue(host.GlobalFlag(BustFlag));
            host.RunHeldItemBust(AreaUseScriptHost.EntityId(armour), AreaUseScriptHost.EntityId(golem), rules);
            CollectionAssert.AreEqual(new[] { $"{Arcanum.Simulation.Ai.AiSchedulerRules.Pc}:4", $"{AreaUseScriptHost.EntityId(golem)}:4" }, probe.Damaged);
            Assert.AreEqual(2, host.TakeHeldItemBustRuns().Count);
            Assert.IsNull(host.RunHeldItemBust(AreaUseScriptHost.EntityId(plain), null, rules).Run);
            Assert.IsNull(host.RunHeldItemBust("kit:1", null, rules).Run, "an item with no row runs nothing");
            Assert.AreEqual(0, host.TakeHeldItemBustRuns().Count);
        });
    }

    // ARC-SCRIPT-4206: an item carried here from another map reads its origin map's row for the run.
    [TestMethod]
    public void A_carried_held_items_bust_runs_through_the_row_of_its_origin_map()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(runtimeMap: 2);
            var row = Row(1, 7, 0, 845);
            var entity = AreaUseScriptHost.EntityId(row);
            var seed = new SessionMapInventorySeed([], [new SessionSeedItem(entity, new(new SessionItemKind(SessionItemType.Armor, 2120, 1, 2), 1, 0, 0, null, []), new(10, 10))]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(2), seed).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, entity, _ => SessionInsertVerdict.Accepted).Disposition);
            var (host, _) = Hosts(session, content, new Probe(), true);
            Assert.IsNull(host.RunHeldItemBust(entity, null, session.Rules.Scripts).Run, "without the origin row the host knows no point");
            host.OtherMapRow = obj => obj.Map == 2 && obj.Code == entity ? row : null;
            Assert.AreEqual(845, host.RunHeldItemBust(entity, null, session.Rules.Scripts).Run?.Script);
            Assert.IsTrue(host.GlobalFlag(BustFlag));
        });
    }

    // ARC-SCRIPT-2338 (BS1): the bust host applies the story effects of the run as the use host does (the quest, rumor and reputation requests for the PC, a script eye candy for the viewer); the heartbeat set alone refuses them.
    [TestMethod]
    public void A_bust_script_applies_the_quest_rumor_and_reputation_commands_and_the_eye_candy_of_its_run()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 832);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.RunBust(AreaUseScriptHost.EntityId(statue), host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(SessionQuestState.Accepted, session.QueryQuest(1016)!.Value.State);
            Assert.IsNotNull(session.QueryRumor(1100));
            Assert.IsTrue(session.HeroHasReputation(1005));
            var candies = host.TakeEyeCandies();
            Assert.AreEqual(1, candies.Count, "the play script eye candy of the run reaches the viewer's request list");
            Assert.IsTrue(ScrAdmission.Admit(Read(content, 832), AreaUseScriptHost.Admission).IsAdmitted);
        });
        // A bust with no attacker has no PC triggerer, so the quest, rumor and reputation requests that name the triggerer ask for nobody (fresh session: nothing set before).
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 832);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var nobody = host.RunBust(AreaUseScriptHost.EntityId(statue), null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, nobody.Outcome, nobody.Detail);
            Assert.IsNull(session.QueryQuest(1016));
            Assert.IsNull(session.QueryRumor(1100));
            Assert.IsFalse(session.HeroHasReputation(1005));
        });
    }

    private static ScrProgram Read(ScriptContent content, int number) => content.Script(number).Program!;

    // ARC-SCRIPT-4203 (ledger BD8): the engine's destroy of an NPC (a decayed body) asks its destroy point: run default lets it go, skip default and a run that does not apply keep it, no point asks nothing.
    [TestMethod]
    public void A_decaying_npcs_destroy_point_decides_whether_it_goes()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            AreaObjectRecord goes = Row(1, Npc, 0, 0, 834), stays = Row(2, Npc, 0, 0, 835), plain = Row(3, Npc, 0, 0), broken = Row(4, Npc, 0, 0, 836), statue = Row(5, Scenery, 0, 0, 835);
            var (host, _) = Hosts(session, content, new Probe(), true, goes, stays, plain, broken, statue);
            Assert.IsTrue(host.DestroyPointAllows(AreaUseScriptHost.EntityId(goes)));
            Assert.IsTrue(host.GlobalFlag(2303), "the script ran before the answer");
            Assert.IsFalse(host.DestroyPointAllows(AreaUseScriptHost.EntityId(stays)));
            Assert.IsTrue(host.GlobalFlag(2304));
            var runs = host.TakeDestroyPointRuns();
            CollectionAssert.AreEqual(new[] { 834, 835 }, runs.Select(run => run.Run!.Script).ToArray(), "the runs are kept for the viewer");
            Assert.IsTrue(host.DestroyPointAllows(AreaUseScriptHost.EntityId(plain)), "no script at the point");
            Assert.AreEqual(0, host.TakeDestroyPointRuns().Count);
            Assert.IsFalse(host.DestroyPointAllows(AreaUseScriptHost.EntityId(broken)), "a run that did not apply destroys nothing on a guess");
            Assert.IsTrue(host.DestroyPointAllows(AreaUseScriptHost.EntityId(statue)), "no NPC");
            Assert.IsTrue(host.DestroyPointAllows("oid:nobody"));
            // The event world forwards to the host, and destroys without one.
            var world = new AreaEventWorld(() => null, () => null, bodyMayDestroy: (_, entity) => host.DestroyPointAllows(entity));
            Assert.IsFalse(world.BodyMayDestroy(new SessionMapId(1), AreaUseScriptHost.EntityId(stays)));
            Assert.IsTrue(new AreaEventWorld(() => null, () => null).BodyMayDestroy(new SessionMapId(1), "oid:nobody"));
        });
    }

    private static bool Destroyed(GameSessionOwner session, AreaObjectRecord row) =>
        session.QueryObjectCondition(new SessionMapId(1), AreaUseScriptHost.EntityId(row), Arcanum.Simulation.Combat.DamageableObjectKind.Scenery) == SessionObjectCondition.Destroyed;

    // ARC-SCRIPT-2513 (BS3d): the taking-damage point's set holds play script eye candy (120) and destroy (68), so the container script 2827's commands apply whole.
    [TestMethod]
    public void A_taking_damage_script_may_play_an_eye_candy_and_destroy_a_scenery_and_the_run_applies()
    {
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.Destroy));
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.PlayScriptEyeCandy));
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Scenery, 0, 0, taking: 841);
            var (host, _) = Hosts(session, content, new Probe(), true, chest);
            var ran = host.RunTakingDamage(AreaUseScriptHost.EntityId(chest), null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2306), "the run's flag applied with the rest");
            Assert.IsTrue(Destroyed(session, chest), "the destroy of the scenery applied");
            var candies = host.TakeEyeCandies();
            Assert.AreEqual(1, candies.Count, "the script eye candy was queued for the viewer");
        });
    }

    // ARC-SCRIPT-2513 (BS3d): the taking-damage set admits the commands, but a destroy of an object other than a scenery or an NPC of the shown map is still refused at its line (the flag line before it stays applied, IAD4).
    [TestMethod]
    public void A_taking_damage_script_that_destroys_a_container_is_refused_at_its_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 0, 0, taking: 841);
            var (host, _) = Hosts(session, content, new Probe(), true, chest);
            var ran = host.RunTakingDamage(AreaUseScriptHost.EntityId(chest), null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2306), "the flag line before the refused destroy applied at its line (IAD4)");
        });
    }

    // ARC-SCRIPT-2501 (BS3, TD2): a script's destroy of a scenery of the shown map is applied: the session records the scenery destroyed (the view reads it as gone), and the rest of the run applies.
    [TestMethod]
    public void A_script_that_destroys_its_scenery_destroys_it_and_the_run_applies()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 832);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(BustFlag), "the run's other effects applied");
            Assert.IsTrue(Destroyed(session, statue));
        });
    }

    // The destroy point (2) of the scenery runs first (TD2: the object is the triggerer and the attachee); a run-default answer lets the destroy go on.
    [TestMethod]
    public void The_destroy_point_of_a_scenery_runs_before_the_destroy_and_a_default_answer_lets_it_go()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 0, destroy: 834);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2303), "the destroy point ran");
            Assert.IsTrue(Destroyed(session, statue));
            // Destroyed once: a second destroy of the same object is left as it is and runs the point no more.
            var again = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, again.Outcome, again.Detail);
        });
    }

    // The destroyed scenery need not be the attachee: a use script destroys the extra object, whose destroy point runs with that scenery as triggerer and attachee.
    [TestMethod]
    public void A_script_that_destroys_another_scenery_runs_that_sceneries_destroy_point()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var lever = Row(1, Scenery, 837, 0);
            var statue = Row(2, Scenery, 0, 0, destroy: 834);
            var (host, _) = Hosts(session, content, new Probe(), true, lever, statue);
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(lever), host.Pc, host.ObjectRef(AreaUseScriptHost.EntityId(statue)), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2303), "the neighbour's destroy point ran");
            Assert.IsTrue(Destroyed(session, statue));
            Assert.IsFalse(Destroyed(session, lever));
        });
    }

    // ARC-SCRIPT-2514 (BS3c, 0x43CCA0 -> 0x423FF0, 0x459740): the destroy tells the viewer's hosts once, after the session recorded it; an object left as it is (skip default, already destroyed) tells nothing.
    [TestMethod]
    public void A_script_destroy_tells_the_object_destroyed_hook_once_and_only_when_it_applied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 0, destroy: 834);
            var kept = Row(2, Scenery, 833, 0, destroy: 835);
            var probe = new Probe();
            var (host, _) = Hosts(session, content, probe, true, statue, kept);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(statue, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { $"1:{AreaUseScriptHost.EntityId(statue)}:Destroyed" }, probe.Gone, "the session already holds the object destroyed when the hook runs");
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(statue, session.Rules.Scripts).Outcome);
            Assert.AreEqual(1, probe.Gone.Count, "an object already destroyed is not told again");
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(kept, session.Rules.Scripts).Outcome);
            Assert.IsFalse(Destroyed(session, kept));
            Assert.AreEqual(1, probe.Gone.Count, "a destroy point that skipped the default tells nothing");
        });
    }

    // The destroy point's return 0 (skip default) keeps the object, as 0x43CCA0 returns at once.
    [TestMethod]
    public void A_destroy_point_that_skips_the_default_keeps_the_scenery()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 0, destroy: 835);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2304), "the destroy point ran");
            Assert.IsFalse(Destroyed(session, statue), "the skip default kept the object");
        });
    }

    // ARC-SCRIPT-3527: a destroy point with a command the set does not run is planned and run; the command's line fails alone.
    [TestMethod]
    public void A_destroy_point_line_outside_the_set_fails_alone_and_the_object_goes_on_its_default()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 0, destroy: 841);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(BustFlag));
            Assert.IsTrue(Destroyed(session, statue));
        });
    }

    // A destroy point script that cannot be read refuses the destroy and with it the run (the object's script would not run); ARC-SCRIPT-4370: the line before applied at its line.
    [TestMethod]
    public void An_unreadable_destroy_point_script_refuses_the_destroy_run_at_the_destroy()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 0, destroy: 836);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "destroy script 836");
            Assert.IsTrue(host.GlobalFlag(BustFlag), "the line before the refused destroy applied at its line");
            Assert.IsFalse(Destroyed(session, statue));
        });
    }

    // A destroy point that destroys its own object is left to the running destroy (no second run of the point).
    [TestMethod]
    public void A_destroy_point_that_destroys_its_own_scenery_does_not_run_again()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 0, destroy: 838);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2305));
            Assert.IsTrue(Destroyed(session, statue));
        });
    }

    // The destroy point's own slot is kept as map changes (scr2.*): a point that sets a local flag and skips the default keeps the object and the flag.
    [TestMethod]
    public void A_destroy_point_that_writes_a_local_flag_and_skips_the_default_keeps_the_scenery_and_its_slot()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 833, 0, destroy: 839);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.Run(statue, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsFalse(Destroyed(session, statue), "the skip default kept the object");
            Assert.AreNotEqual(0u, host.Slot(new ScrObjectRef(1, AreaUseScriptHost.EntityId(statue)), ScrPoint.Destroy)!.Value.LocalFlags, "the destroy slot is kept as map changes (scr2.lf)");
        });
    }

    // A destroy point whose own run is not applied (it teleports a scenery, which no host models) does not destroy the scenery: the outer run fails instead of dropping the point silently.
    [TestMethod]
    public void A_destroy_point_whose_own_run_is_refused_leaves_the_scenery_and_fails_the_run()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 0, 0);
            var statue = Row(2, Scenery, 0, 0, destroy: 840);
            var lever = Row(3, Scenery, 837, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, chest, statue, lever);
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(lever), host.Pc, host.ObjectRef(AreaUseScriptHost.EntityId(statue)), session.Rules.Scripts);
            Assert.AreNotEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, "the run fails");
            Assert.IsFalse(Destroyed(session, statue), "the scenery stays");
            Assert.IsFalse(ran.Detail?.Contains("which the destroy-point set does not admit") == true, "the failure is the nested run's, not the plan's: " + ran.Detail);
        });
    }

    // ARC-SCRIPT-3565 (E3, 0x441980): a trap object whose script became 0 is destroyed instead of the slot's writeback, its destroy point run first; a skip default keeps it.
    [TestMethod]
    public void A_trap_object_whose_script_removes_itself_is_destroyed_unless_its_destroy_point_keeps_it()
    {
        foreach (var (destroy, gone) in new[] { (0, true), (834, true), (835, false) })
            WithContent(content =>
            {
                using var session = ConversationSessionFixture.Create();
                var trap = Row(1, Arcanum.Data.Combat.CombatFieldReader.TrapType, 846, 0, destroy: destroy);
                var (host, _) = Hosts(session, content, new Probe(), true, trap);
                var ran = host.Run(trap, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
                Assert.IsTrue(host.GlobalFlag(2307));
                Assert.AreEqual(gone ? SessionObjectCondition.Destroyed : SessionObjectCondition.Whole,
                    session.QueryObjectCondition(new SessionMapId(1), AreaUseScriptHost.EntityId(trap), Arcanum.Simulation.Combat.DamageableObjectKind.Trap), $"destroy point {destroy}");
                Assert.AreEqual(846, host.Slot(new ScrObjectRef(1, AreaUseScriptHost.EntityId(trap)), ScrPoint.Use)!.Value.Script, "no writeback");
            });
    }

    // ARC-SCRIPT-3565: the use host applies start schematic UI, set auto level scheme and use ammunition units as the dialog host does.
    [TestMethod]
    public void A_use_run_opens_the_schematic_window_and_goes_on_past_a_scheme_and_a_cell_use_it_cannot_take()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var lever = Row(1, Scenery, 847, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, lever);
            var ran = host.Run(lever, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2308), "a session without a hero takes neither and the run applies");
            CollectionAssert.AreEqual(new[] { new AreaSchematicScriptOpen(host.Pc, host.Pc, AreaSchematicScriptStatus.Open) }, host.TakeSchematics().ToArray());
        });
        foreach (var set in new[] { AreaUseScriptHost.Admission })
            foreach (var action in new[] { ScrCatalogue.Action.SetAutoLevelScheme, ScrCatalogue.Action.StartSchematicUi, ScrCatalogue.Action.UseAmmoUnits, ScrCatalogue.Action.UseItemWithSkill })
                Assert.IsTrue(set.Actions.Contains(action), $"{set.Id} {action}");
        Assert.IsTrue(AreaScriptHost.TalkAdmission.Actions.Contains(ScrCatalogue.Action.UseItemWithSkill) && AreaScriptHost.TalkAdmission.Actions.Contains(ScrCatalogue.Action.UseAmmoUnits));
    }

    // ARC-SCRIPT-3565: with a hero the use run sets the hero's auto level scheme and spends one of its power cells.
    [TestMethod]
    public void A_use_run_sets_the_heros_auto_level_scheme_and_spends_a_power_cell()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(1);
            var cells = new SessionMapInventorySeed([], [new("cells", new(new(SessionItemType.Ammo, 7060, 100, 200), 0, 0, 0, 2, []) { AmmoType = 2 }, new Arcanum.Simulation.Movement.CellCoord(101, 200))]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), cells).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, "cells", _ => SessionInsertVerdict.Accepted).Disposition);
            var lever = Row(1, Scenery, 847, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, lever);
            var ran = host.Run(lever, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(3, session.QueryHero()!.Advancement.AutoLevelScheme);
            Assert.AreEqual(1, session.QueryHeroAmmo().Single().Units);
        });
    }

    // ARC-WORLD-2502: a container of the shown map is destroyed too (its invulnerable items are dropped by the session); a portal is still not modelled: the run is refused whole with the reason.
    [TestMethod]
    public void A_script_that_destroys_a_container_applies_and_one_that_destroys_a_portal_is_still_refused_at_the_destroy()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, ContainerType, 833, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, chest);
            var ran = host.Run(chest, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(BustFlag), "the rest of the run applied");
            Assert.AreEqual(SessionObjectCondition.Destroyed, session.QueryObjectCondition(new SessionMapId(1), AreaUseScriptHost.EntityId(chest), Arcanum.Simulation.Combat.DamageableObjectKind.Container));
        });
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var door = Row(1, 1, 833, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, door);
            var ran = host.Run(door, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "is not modelled (only an NPC, a scenery, a container, a trap object or a lying item of the shown map)");
            Assert.IsTrue(host.GlobalFlag(BustFlag), "the line before the refused destroy applied at its line (ARC-SCRIPT-4370)");
        });
    }

    // ARC-WORLD-2502 (TD2, DD1): a container's destroy runs its destroy point (2) first, as a scenery's does: a run default destroys it, a skip default keeps it; a destroyed container (a break, an earlier destroy) is left as it is.
    [TestMethod]
    public void A_containers_destroy_point_runs_first_and_a_skip_default_keeps_the_container()
    {
        Arcanum.Simulation.Combat.DamageableObjectKind kind = Arcanum.Simulation.Combat.DamageableObjectKind.Container;
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var goes = Row(1, ContainerType, 833, 0, destroy: 834);
            var (host, _) = Hosts(session, content, new Probe(), true, goes);
            var ran = host.Run(goes, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2303), "the destroy point ran");
            Assert.AreEqual(SessionObjectCondition.Destroyed, session.QueryObjectCondition(new SessionMapId(1), AreaUseScriptHost.EntityId(goes), kind));
        });
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var stays = Row(1, ContainerType, 833, 0, destroy: 835);
            var (host, _) = Hosts(session, content, new Probe(), true, stays);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(stays, session.Rules.Scripts).Outcome);
            Assert.IsTrue(host.GlobalFlag(2304), "the destroy point ran and skipped the default");
            Assert.AreEqual(SessionObjectCondition.Whole, session.QueryObjectCondition(new SessionMapId(1), AreaUseScriptHost.EntityId(stays), kind), "the container stays");
        });
        // A container that broke earlier (its items spilled) is destroyed already: the destroy point does not run again.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var broken = Row(1, ContainerType, 833, 0, destroy: 834);
            var (host, traps) = Hosts(session, content, new Probe(), true, broken);
            var key = AreaUseScriptHost.EntityId(broken);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
                [new(new SessionMapId(1), MapChangeKey.ForEntity(key, GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Destroyed)]).Disposition);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(broken, session.Rules.Scripts).Outcome);
            Assert.IsFalse(host.GlobalFlag(2303), "TD2: left as it is, its destroy point not run");
        });
    }

    [TestMethod]
    public void A_bust_script_of_an_object_with_no_attacker_gets_no_triggerer_and_keeps_its_local_flags()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 831);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.RunBust(AreaUseScriptHost.EntityId(statue), null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(831, ran.Run!.Script);
            var slot = host.Slot(new ScrObjectRef(1, AreaUseScriptHost.EntityId(statue)), ScrPoint.Bust)!.Value;
            Assert.AreNotEqual(0u, slot.LocalFlags, "the BUST slot is kept as map changes (scr30.lf)");
        });
    }

    [TestMethod]
    public void An_attack_fires_a_native_trap_before_the_bust_script_and_never_removes_the_trap()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 30004, 830);
            var probe = new Probe();
            var (host, traps) = Hosts(session, content, probe, true, chest);
            var ran = AreaObjectBreakHost.Run(host, traps, chest, Both, byHero: true, ranged: false, session.Rules.Scripts);
            Assert.IsTrue(ran.Any);
            Assert.AreEqual(SessionTrapCause.Attack, ran.Trap!.Cause);
            Assert.AreEqual(SessionTrapOutcome.Fired, ran.Trap.Outcome);
            Assert.IsNull(ran.TrapScript, "a native trap needs no ordinary script");
            CollectionAssert.AreEqual(new[] { "trap-hero:30004:bust=False" }, probe.Order, "the trap runs first, with the hero as the triggerer");
            Assert.IsTrue(host.GlobalFlag(BustFlag), "then the BUST script");
            Assert.IsFalse(host.TrapState(chest)!.Value.Removed, "an attack's trap stays (OD6)");
            StringAssert.Contains(ran.Describe(), "bust script 830");
        });
    }

    [TestMethod]
    public void A_ranged_attack_and_a_damage_with_no_attacker_fire_the_trap_with_no_triggerer()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 30001, 830);
            var probe = new Probe();
            var (host, traps) = Hosts(session, content, probe, true, chest);
            var rules = session.Rules.Scripts;
            AreaObjectBreakHost.Run(host, traps, chest, Both, byHero: true, ranged: true, rules);
            Assert.IsTrue(host.GlobalFlag(BustFlag), "the hero still breaks it");
            CollectionAssert.AreEqual(new[] { $"{Arcanum.Simulation.Ai.AiSchedulerRules.Pc}:4" }, probe.Damaged, "a ranged break still names the hero as the BUST breaker");
            probe.Damaged.Clear();
            AreaObjectBreakHost.Run(host, traps, chest, Both, byHero: false, ranged: false, rules);
            CollectionAssert.AreEqual(new[] { "trap-none:30001:bust=False", "trap-none:30001:bust=True" }, probe.Order.Where(o => o.StartsWith("trap-none")).ToArray());
            Assert.AreEqual(0, probe.Damaged.Count, "no attacker: the BUST script has no triggerer, so its damage names none");
            Assert.AreEqual(0, probe.Order.Count(o => o.StartsWith("trap-hero")));
        });
    }

    // Ledger R5766 (OD4, OD15): a follower's blow broke the object.
    [TestMethod]
    public void An_npc_whose_blow_broke_the_object_is_the_bust_breaker_and_in_melee_the_traps_triggerer()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 30001, 830);
            var follower = Row(2, 16, 0, 0);
            var probe = new Probe();
            var (host, _) = Hosts(session, content, probe, true, chest, follower);
            var entity = AreaUseScriptHost.EntityId(follower);
            var triggerers = new List<string>();
            var traps = new AreaTraps(session, host, [chest, follower], _ => false, () => probe.Effects with { ApplyByCritter = (who, _, _, _, _) => { triggerers.Add(who); return SessionTrapEffectResult.None; } });
            var rules = session.Rules.Scripts;

            var melee = AreaObjectBreakHost.Run(host, traps, chest, Both, byHero: false, ranged: false, rules, entity, struck: true);
            Assert.AreEqual(SessionTrapOutcome.Fired, melee.Trap!.Outcome);
            CollectionAssert.AreEqual(new[] { entity }, triggerers);
            CollectionAssert.AreEqual(new[] { entity + ":4" }, probe.Damaged.ToArray(), "the BUST script names the follower");
            Assert.AreEqual(0, probe.Order.Count, "neither the hero's effect nor the one with no triggerer");

            AreaObjectBreakHost.Run(host, traps, chest, Both, byHero: false, ranged: true, rules, entity, struck: true);
            Assert.AreEqual(1, triggerers.Count, "a ranged blow has no triggerer");
            Assert.AreEqual(1, probe.Order.Count(o => o.StartsWith("trap-none")));
            CollectionAssert.AreEqual(new[] { entity + ":4", entity + ":4" }, probe.Damaged.ToArray(), "but still a breaker");
        });
    }

    [TestMethod]
    public void An_object_that_is_the_attacker_of_a_break_is_the_bust_breaker_and_fires_the_trap_with_no_triggerer()
    {
        // ARC-TECHNOLOGY-1760 (OD4, OD15): a trap's shot is a ranged context whose attacker is the shooter object: the trap of the broken object has no triggerer, the BUST script has the shooter object as its triggerer.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 30001, 830);
            var shooter = Row(2, Scenery, 0, 0);
            var probe = new Probe();
            var (host, traps) = Hosts(session, content, probe, true, chest, shooter);
            var shooterEntity = AreaUseScriptHost.EntityId(shooter);
            var ran = AreaObjectBreakHost.Run(host, traps, chest, Both, byHero: false, ranged: true, session.Rules.Scripts, shooterEntity);
            Assert.IsTrue(host.GlobalFlag(BustFlag));
            CollectionAssert.AreEqual(new[] { "trap-none:30001:bust=False" }, probe.Order, "a ranged context fires the trap with no triggerer");
            CollectionAssert.AreEqual(new[] { shooterEntity + ":4" }, probe.Damaged.ToArray(), "the shooter object is the triggerer of the script's action");
            Assert.IsNotNull(ran.Bust?.Run);
        });
    }

    [TestMethod]
    public void The_hero_as_the_attacker_of_other_damage_is_the_bust_breaker_and_not_the_traps_triggerer()
    {
        // ARC-SCRIPT-4265 (OD15): a spell of the hero is no attack of the hero here; its hit names the hero as the breaker.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 30001, 830);
            var probe = new Probe();
            var (host, traps) = Hosts(session, content, probe, true, chest);
            var ran = AreaObjectBreakHost.Run(host, traps, chest, Both, byHero: false, ranged: false, session.Rules.Scripts, SessionSpellCaster.Hero);
            CollectionAssert.AreEqual(new[] { "trap-none:30001:bust=False" }, probe.Order);
            CollectionAssert.AreEqual(new[] { $"{Arcanum.Simulation.Ai.AiSchedulerRules.Pc}:4" }, probe.Damaged.ToArray(), "the PC is the triggerer of the script's action");
            Assert.IsNotNull(ran.Bust?.Run);
        });
    }

    [TestMethod]
    public void An_ordinary_trap_script_runs_on_an_attack_and_a_native_trap_without_a_cast_host_is_not_consumed()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var ordinary = Row(1, Scenery, 709, 0);
            var native = Row(2, Container, 30001, 830);
            var probe = new Probe();
            var (host, traps) = Hosts(session, content, probe, false, ordinary, native);
            var rules = session.Rules.Scripts;
            var first = AreaObjectBreakHost.Run(host, traps, ordinary, SessionObjectHostSteps.TrapFires, true, false, rules);
            Assert.AreEqual(SessionTrapOutcome.Fired, first.Trap!.Outcome);
            Assert.IsNull(first.Trap.Result.Run);
            Assert.AreEqual(709, first.TrapScript!.Run!.Script);
            Assert.IsTrue(host.GlobalFlag(2302), "the ordinary script ran");
            var second = AreaObjectBreakHost.Run(host, traps, native, Both, true, false, rules);
            Assert.IsNull(second.Trap, "no cast host: the native trap is not met, so not consumed");
            Assert.IsTrue(host.GlobalFlag(BustFlag), "the BUST script runs anyway");
        });
    }

    [TestMethod]
    public void Only_the_steps_the_session_names_run_and_a_host_without_the_effect_for_no_triggerer_meets_no_such_trap()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 30001, 830);
            var probe = new Probe { ApplyWithoutTriggerer = false };
            var (host, traps) = Hosts(session, content, probe, true, chest);
            var rules = session.Rules.Scripts;
            Assert.IsFalse(AreaObjectBreakHost.Run(host, traps, chest, SessionObjectHostSteps.None, true, false, rules).Any);
            Assert.IsFalse(host.GlobalFlag(BustFlag));
            Assert.IsNull(AreaObjectBreakHost.Run(host, traps, chest, SessionObjectHostSteps.TrapFires, false, false, rules).Trap, "no triggerer-less effect: not met");
            Assert.AreEqual(0, probe.Order.Count);
            Assert.IsNotNull(AreaObjectBreakHost.Run(host, traps, chest, SessionObjectHostSteps.TrapFires, true, false, rules).Trap, "with the hero it is");
            Assert.IsNull(AreaObjectBreakHost.Run(host, null, chest, SessionObjectHostSteps.TrapFires, true, false, rules).Trap, "no trap host");
        });
    }

    // ARC-SCRIPT-2646 (OD7, 0x43F1C0 -> 0x424070): the interrupt of the object's runs follows the object-broken step, and it runs after the trap and before the BUST script.
    [TestMethod]
    public void The_interrupt_runs_after_the_trap_and_before_the_bust_script_and_only_for_its_step()
    {
        Assert.IsTrue(AreaObjectBreakHost.Interrupts(SessionObjectHostSteps.ObjectBroken));
        Assert.IsFalse(AreaObjectBreakHost.Interrupts(SessionObjectHostSteps.BustScript | SessionObjectHostSteps.ObjectDestroyed));
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, Container, 30001, 830);
            var probe = new Probe();
            var (host, traps) = Hosts(session, content, probe, true, chest);
            var seen = new List<string>();
            var steps = SessionObjectHostSteps.TrapFires | SessionObjectHostSteps.BustScript | SessionObjectHostSteps.ObjectBroken;
            var ran = AreaObjectBreakHost.Run(host, traps, chest, steps, true, false, session.Rules.Scripts, interrupt: () => seen.Add($"interrupt:trap={probe.Order.Count}:bust={host.GlobalFlag(BustFlag)}"));
            CollectionAssert.AreEqual(new[] { "interrupt:trap=1:bust=False" }, seen, "the trap ran, the BUST script did not yet");
            Assert.IsTrue(host.GlobalFlag(BustFlag));
            Assert.IsNotNull(ran.Bust?.Run);
            seen.Clear();
            AreaObjectBreakHost.Run(host, traps, chest, SessionObjectHostSteps.BustScript, true, false, session.Rules.Scripts, interrupt: () => seen.Add("x"));
            Assert.AreEqual(0, seen.Count, "no step, no interrupt");
        });
    }

    // ARC-SCRIPT-2620 (OD7-OD11, BS3c): the end of the runs follows the destroy step only: a bust, a witness, a sound or the trap alone end nothing.
    [TestMethod]
    public void Only_the_object_destroyed_step_ends_the_runs_of_a_break()
    {
        Assert.IsTrue(AreaObjectBreakHost.EndsRuns(SessionObjectHostSteps.ObjectDestroyed));
        Assert.IsTrue(AreaObjectBreakHost.EndsRuns(SessionObjectHostSteps.TrapFires | SessionObjectHostSteps.SpillEyeCandy | SessionObjectHostSteps.ObjectDestroyed));
        Assert.IsFalse(AreaObjectBreakHost.EndsRuns(SessionObjectHostSteps.None));
        Assert.IsFalse(AreaObjectBreakHost.EndsRuns(SessionObjectHostSteps.BustScript | SessionObjectHostSteps.BustSound | SessionObjectHostSteps.WitnessesHearBreak | SessionObjectHostSteps.TrapFires));
    }

    // ARC-SCRIPT-2644 (TD2, OD7-OD11, 0x43F1C0 -> 0x43CCA0): the break's destroy branches run the object's destroy point (2) before the session writes the destroyed condition, through the gate the host hands the session.
    private static SessionObjectTarget BreakTarget(AreaObjectRecord row, Arcanum.Simulation.Combat.DamageableObjectKind kind, int map = 1) =>
        new(new SessionMapId(map), AreaUseScriptHost.EntityId(row), new SessionObjectBaseline { Kind = kind, Points = 4, Busted = kind == Arcanum.Simulation.Combat.DamageableObjectKind.Scenery,
            Cell = new((int)row.WorldX!.Value, (int)row.WorldY!.Value) });

    private static SessionObjectCondition ConditionOf(GameSessionOwner session, AreaObjectRecord row, Arcanum.Simulation.Combat.DamageableObjectKind kind) =>
        session.QueryObjectCondition(new SessionMapId(1), AreaUseScriptHost.EntityId(row), kind);

    [TestMethod]
    public void A_break_that_destroys_a_scenery_runs_its_destroy_point_first_and_a_skip_default_keeps_it()
    {
        var kind = Arcanum.Simulation.Combat.DamageableObjectKind.Scenery;
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0, destroy: 834);
            var probe = new Probe();
            var (host, _) = Hosts(session, content, probe, true, statue);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            var broke = session.DamageObject(session.Version, BreakTarget(statue, kind), 10);
            Assert.AreEqual(Arcanum.Simulation.Combat.ObjectBreak.Destroyed, broke.Hit!.Break);
            Assert.IsTrue(host.GlobalFlag(2303), "the destroy point ran");
            Assert.AreEqual(SessionObjectCondition.Destroyed, ConditionOf(session, statue, kind));
            Assert.IsTrue(AreaObjectBreakHost.EndsRuns(broke.Host));
            Assert.IsFalse(broke.Host.HasFlag(SessionObjectHostSteps.DestroyKept), "a destroy that went through names no kept step");
        });
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0, destroy: 835);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            var broke = session.DamageObject(session.Version, BreakTarget(statue, kind), 10);
            Assert.IsTrue(host.GlobalFlag(2304), "the destroy point ran and skipped the default");
            Assert.AreEqual(SessionObjectCondition.Busted, ConditionOf(session, statue, kind), "the busted scenery stays");
            Assert.IsFalse(AreaObjectBreakHost.EndsRuns(broke.Host), "no destroy, no runs to end");
            Assert.IsTrue(broke.Host.HasFlag(SessionObjectHostSteps.DestroyKept), "ARC-SCRIPT-2686: the host says the destroy was refused");
            Assert.IsTrue(broke.Host.HasFlag(SessionObjectHostSteps.DestroySound), "the sound plays after the destroy returns");
            Assert.AreEqual(10, session.QueryObject(BreakTarget(statue, kind)).Damage, "the hit's damage is written");
        });
    }

    [TestMethod]
    public void A_break_without_a_destroy_point_or_off_the_shown_map_destroys_with_no_run()
    {
        var kind = Arcanum.Simulation.Combat.DamageableObjectKind.Scenery;
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            session.DamageObject(session.Version, BreakTarget(statue, kind), 10);
            Assert.AreEqual(SessionObjectCondition.Destroyed, ConditionOf(session, statue, kind));
            Assert.IsTrue(host.BreakMayDestroy(BreakTarget(Row(2, Scenery, 0, 0, destroy: 835), kind, map: 7)), "an object of another map is not the host's");
            Assert.IsFalse(host.GlobalFlag(2304));
            Assert.IsTrue(host.BreakMayDestroy(BreakTarget(Row(3, Scenery, 0, 0, destroy: 835), kind)), "not a row of the shown map");
        });
    }

    [TestMethod]
    public void An_unreadable_destroy_point_keeps_the_object_and_one_that_destroys_itself_leaves_it_destroyed()
    {
        var kind = Arcanum.Simulation.Combat.DamageableObjectKind.Scenery;
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0, destroy: 836);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            session.DamageObject(session.Version, BreakTarget(statue, kind), 10);
            Assert.AreEqual(SessionObjectCondition.Busted, ConditionOf(session, statue, kind), "a point run that did not apply destroys nothing on a guess");
        });
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0, destroy: 838);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            session.DamageObject(session.Version, BreakTarget(statue, kind), 10);
            Assert.IsTrue(host.GlobalFlag(2305), "the point ran");
            Assert.AreEqual(SessionObjectCondition.Destroyed, ConditionOf(session, statue, kind), "its own destroy inside the point is left to the break");
        });
    }

    [TestMethod]
    public void A_containers_break_runs_its_destroy_point_after_the_drop_and_a_skip_default_keeps_the_container()
    {
        var kind = Arcanum.Simulation.Combat.DamageableObjectKind.Container;
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, ContainerType, 0, 0, destroy: 835);
            var (host, _) = Hosts(session, content, new Probe(), true, chest);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            var broke = session.DamageObject(session.Version, BreakTarget(chest, kind), 10);
            Assert.AreEqual(Arcanum.Simulation.Combat.ObjectBreak.ContainerSpilled, broke.Hit!.Break);
            Assert.IsTrue(host.GlobalFlag(2304));
            Assert.AreEqual(SessionObjectCondition.Whole, ConditionOf(session, chest, kind), "the refused container stays");
            Assert.IsTrue(broke.Host.HasFlag(SessionObjectHostSteps.SpillEyeCandy));
            Assert.IsFalse(AreaObjectBreakHost.EndsRuns(broke.Host));
        });
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var chest = Row(1, ContainerType, 0, 0, destroy: 834);
            var (host, _) = Hosts(session, content, new Probe(), true, chest);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            session.DamageObject(session.Version, BreakTarget(chest, kind), 10);
            Assert.IsTrue(host.GlobalFlag(2303));
            Assert.AreEqual(SessionObjectCondition.Destroyed, ConditionOf(session, chest, kind));
        });
    }

    // ARC-SCRIPT-2686 (TD2, IS2, PW1): the lines the break's destroy point printed are kept with its run for the viewer's break step (the message window), whether the point lets the object go or keeps it; the run is taken once.
    [TestMethod]
    public void The_destroy_points_printed_lines_stay_with_the_run_the_break_gate_made()
    {
        var kind = Arcanum.Simulation.Combat.DamageableObjectKind.Scenery;
        foreach (var (script, text, condition) in new[] { (842, "The statue crumbles.", SessionObjectCondition.Destroyed), (843, "It holds.", SessionObjectCondition.Busted) })
            WithContent(content =>
            {
                using var session = ConversationSessionFixture.Create();
                var statue = Row(1, Scenery, 0, 0, destroy: script);
                var (host, _) = Hosts(session, content, new Probe(), true, statue);
                session.AttachObjectDestroyGate(host.BreakMayDestroy);
                session.DamageObject(session.Version, BreakTarget(statue, kind), 10);
                Assert.AreEqual(condition, ConditionOf(session, statue, kind));
                var ran = host.TakeDestroyPointRuns().Single(); // the gate's run is kept
                CollectionAssert.AreEqual(new[] { new AreaPrintedLine(6, text) }, ran.Printed.ToArray());
                Assert.AreEqual(0, host.TakeDestroyPointRuns().Count, "taken once");
            });
        // A run an earlier break left untaken stays for the viewer (ARC-SCRIPT-2749); a break of an object with no point adds none.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0, destroy: 842);
            var plain = Row(2, Scenery, 0, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, statue, plain);
            session.AttachObjectDestroyGate(host.BreakMayDestroy);
            session.DamageObject(session.Version, BreakTarget(statue, kind), 10);
            session.DamageObject(session.Version, BreakTarget(plain, kind), 10);
            // ARC-SCRIPT-2749: an untaken run stays for the viewer (a later break does not drop it), and the second break, with no point, adds none.
            Assert.AreEqual(1, host.TakeDestroyPointRuns().Count, "the first run is still waiting, and the second break had no point");
        });
    }

    // ARC-SCRIPT-2723 (IS2, PW1): the break's ordinary trap script keeps its printed line with its own run, and the BUST script of the same break runs too, so the viewer's break step can take both (a trapped window runs both), not only one of them.
    [TestMethod]
    public void The_trap_scripts_printed_line_stays_with_its_run_beside_the_bust_scripts_of_one_break()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var window = Row(1, Scenery, 844, 845);
            var probe = new Probe();
            var (host, traps) = Hosts(session, content, probe, false, window);
            var ran = AreaObjectBreakHost.Run(host, traps, window, Both, byHero: true, ranged: false, session.Rules.Scripts);
            Assert.AreEqual(844, ran.TrapScript!.Run!.Script);
            Assert.AreEqual(845, ran.Bust!.Run!.Script);
            CollectionAssert.AreEqual(new[] { new AreaPrintedLine(6, "The trap clicks.") }, ran.TrapScript.Printed.ToArray());
            Assert.IsTrue(host.GlobalFlag(BustFlag), "the BUST script ran too, after the trap script");
            Assert.AreEqual(0, ran.Bust.Printed.Count, "and its run is its own");
        });
    }

    // ARC-SCRIPT-2722 (TD2, OD12, 0x43F1C0 items case -> 0x43CCA0): an item's deleting break runs the item's destroy point (2) through the item gate; a skip default keeps the item, and the run (lines, awards) is kept for the viewer's break step.
    [TestMethod]
    public void An_items_deleting_break_runs_its_destroy_point_and_a_skip_default_keeps_the_item()
    {
        const int WeaponType = 5;
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var goes = Row(1, WeaponType, 0, 0, destroy: 834);
            var stays = Row(2, WeaponType, 0, 0, destroy: 835);
            var plain = Row(3, WeaponType, 0, 0);
            var (host, _) = Hosts(session, content, new Probe(), true, goes, stays, plain);
            Assert.IsTrue(host.ItemMayDestroy(AreaUseScriptHost.EntityId(goes)), "a point that does not skip the default lets the item go");
            Assert.IsTrue(host.GlobalFlag(2303), "the point ran");
            Assert.AreEqual(1, host.TakeDestroyPointRuns().Count);
            Assert.IsFalse(host.ItemMayDestroy(AreaUseScriptHost.EntityId(stays)), "a skip default keeps the item");
            Assert.IsTrue(host.GlobalFlag(2304));
            Assert.AreEqual(1, host.TakeDestroyPointRuns().Count);
            Assert.IsTrue(host.ItemMayDestroy(AreaUseScriptHost.EntityId(plain)), "no point, no run");
            Assert.AreEqual(0, host.TakeDestroyPointRuns().Count);
            Assert.IsTrue(host.ItemMayDestroy("not-a-row"), "an item the host holds no row for goes");
        });
    }

    // ARC-SCRIPT-2749 (ledger BS3g): two deleting steps of one pass keep their own runs, oldest first, for the viewer.
    [TestMethod]
    public void Two_destroy_point_runs_of_one_pass_are_kept_in_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var first = Row(1, 7, 0, 0, destroy: 834);
            var second = Row(2, 5, 0, 0, destroy: 843);
            var (host, _) = Hosts(session, content, new Probe(), true, first, second);
            Assert.IsTrue(host.ItemMayDestroy(AreaUseScriptHost.EntityId(first)));
            Assert.IsFalse(host.ItemMayDestroy(AreaUseScriptHost.EntityId(second)));
            var runs = host.TakeDestroyPointRuns();
            Assert.AreEqual(2, runs.Count);
            Assert.AreEqual(0, runs[0].Printed.Count);
            CollectionAssert.AreEqual(new[] { new AreaPrintedLine(6, "It holds.") }, runs[1].Printed.ToArray());
            Assert.AreEqual(0, host.TakeDestroyPointRuns().Count, "taken once");
        });
    }

    // ARC-SCRIPT-2749 (ledger BS3g): an item the hero carried here from another map has no row of the shown map; its destroy point runs through the row of its origin map.
    [TestMethod]
    public void An_item_carried_here_from_another_map_runs_its_destroy_point_through_the_row_of_its_origin_map()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(runtimeMap: 2);
            var row = Row(1, 14, 0, 0, destroy: 835);
            var entity = AreaUseScriptHost.EntityId(row);
            var kind = new SessionItemKind(SessionItemType.Generic, 2120, 1, 2);
            var seed = new SessionMapInventorySeed([], [new SessionSeedItem(entity, new(kind, 1, 0, 0, null, []), new(10, 10))]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(2), seed).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, entity, _ => SessionInsertVerdict.Accepted).Disposition);
            var (host, _) = Hosts(session, content, new Probe(), true);
            Assert.IsTrue(host.ItemMayDestroy(entity), "without the origin row the host knows no point");
            Assert.IsFalse(host.GlobalFlag(2304));
            host.OtherMapRow = obj => obj.Map == 2 && obj.Code == entity ? row : null;
            Assert.IsFalse(host.ItemMayDestroy(entity), "the origin row's skip default keeps the carried item");
            Assert.IsTrue(host.GlobalFlag(2304));
            Assert.AreEqual(1, host.TakeDestroyPointRuns().Count);
        });
    }

    [TestMethod]
    public void An_item_gate_leaves_other_objects_and_unrunnable_points_to_the_object_gate()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0, destroy: 835);
            var item = Row(2, 5, 0, 0, destroy: 836);
            var (host, _) = Hosts(session, content, new Probe(), true, statue, item);
            Assert.IsTrue(host.ItemMayDestroy(AreaUseScriptHost.EntityId(statue)), "a scenery is no item: its break has the object gate");
            Assert.IsFalse(host.GlobalFlag(2304));
            Assert.IsFalse(host.ItemMayDestroy(AreaUseScriptHost.EntityId(item)), "a point run that did not apply deletes nothing on a guess");
        });
    }

    [TestMethod]
    public void An_items_destroy_points_printed_lines_stay_with_the_gates_run()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var item = Row(1, 5, 0, 0, destroy: 843);
            var (host, _) = Hosts(session, content, new Probe(), true, item);
            Assert.IsFalse(host.ItemMayDestroy(AreaUseScriptHost.EntityId(item)));
            var ran = host.TakeDestroyPointRuns().Single();
            CollectionAssert.AreEqual(new[] { new AreaPrintedLine(6, "It holds.") }, ran.Printed.ToArray());
        });
    }

    // A row of any type with one script at one attachment point (the dying, hit, critical hit, miss, drop and critter-hits points the other rows do not take).
    private static AreaObjectRecord PointRow(int index, int type, int point, int script)
    {
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(point, [0, 0, script])], null) };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private static IEnumerable<(string Name, int Point, Func<AreaUseScriptHost, AreaObjectRecord, ScrObjectRef, ScrRuleProfile, AreaScriptedUse> Run)> NestingPoints()
    {
        string E(AreaObjectRecord row) => AreaUseScriptHost.EntityId(row);
        yield return ("dying", ScrPoint.Dying, (h, r, who, p) => h.RunDying(E(r), who, p));
        yield return ("bust", ScrPoint.Bust, (h, r, who, p) => h.RunBust(E(r), who, p));
        yield return ("taking damage", ScrPoint.TakingDamage, (h, r, who, p) => h.RunTakingDamage(E(r), who, p));
        yield return ("hit", ScrPoint.Hit, (h, r, who, p) => h.RunCombatPoint(ScrPoint.Hit, h.ObjectRef(E(r)), who, null, p));
        yield return ("critical hit", ScrPoint.CriticalHit, (h, r, who, p) => h.RunCombatPoint(ScrPoint.CriticalHit, h.ObjectRef(E(r)), who, null, p));
        yield return ("miss", ScrPoint.Miss, (h, r, who, p) => h.RunCombatPoint(ScrPoint.Miss, h.ObjectRef(E(r)), who, null, p));
        yield return ("critter hits", ScrPoint.CritterHits, (h, r, who, p) => h.RunCombatPoint(ScrPoint.CritterHits, h.ObjectRef(E(r)), who, null, p));
    }

    // ARC-SCRIPT-4371 (IAT18, NSC1-NSC9): a line's destroy of a neighbour scenery runs that scenery's destroy point at the line, before the outer run's next line, for every point whose finish nests a death or break script.
    [TestMethod]
    public void A_nesting_points_destroy_of_a_neighbour_runs_the_neighbours_destroy_point_before_the_next_line()
    {
        WithContent(content =>
        {
            foreach (var (name, point, run) in NestingPoints())
            {
                using var session = ConversationSessionFixture.Create();
                var attachee = PointRow(1, Scenery, point, 860);
                var neighbour = Row(2, Scenery, 0, 0, destroy: 862);
                var (host, _) = Hosts(session, content, new Probe(), true, attachee, neighbour);
                var ran = run(host, attachee, host.ObjectRef(AreaUseScriptHost.EntityId(neighbour)), session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{name}: {ran.Detail}");
                Assert.IsTrue(host.GlobalFlag(2361), $"{name}: the neighbour's destroy point ran");
                Assert.IsTrue(host.GlobalFlag(2362), $"{name}: the line after the destroy read the flag the nested destroy point set");
                Assert.IsTrue(Destroyed(session, neighbour), name);
                Assert.AreEqual(0, ran.Run!.Effects.ObjectStates.Count, $"{name}: the destroy applied at its line, not collected");
            }
        });
    }

    // ARC-SCRIPT-4371 (IAT18): the adjust stat and the story write of these runs apply at their lines (the read after the adjust sees it), nothing is collected.
    [TestMethod]
    public void A_nesting_points_adjust_stat_and_story_write_apply_at_their_lines()
    {
        WithContent(content =>
        {
            foreach (var (name, point, run) in NestingPoints())
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                Assert.AreEqual(GameSessionDisposition.Changed, session.ChangeHeroAlignment(session.Version, 300).Disposition);
                var attachee = PointRow(1, Scenery, point, 861);
                var (host, _) = Hosts(session, content, new Probe(), true, attachee);
                var ran = run(host, attachee, host.Pc, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{name}: {ran.Detail}");
                Assert.AreEqual(100, session.QueryHeroStoredStat(19), name);
                Assert.IsTrue(host.GlobalFlag(2363), $"{name}: the get stat after the adjust read the adjusted alignment");
                Assert.AreEqual(5, session.QueryStoryState(), name);
                Assert.IsTrue(host.GlobalFlag(2364), name);
            }
        });
    }

    // ARC-SCRIPT-4371: a destroy-point script that destroys its own object at its line does not run itself again (the nesting guard), and nothing is collected.
    [TestMethod]
    public void A_destroy_point_that_destroys_its_own_object_at_its_line_is_guarded()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var statue = Row(1, Scenery, 0, 0, destroy: 838);
            var (host, _) = Hosts(session, content, new Probe(), true, statue);
            var ran = host.RunDestroyPoint(AreaUseScriptHost.EntityId(statue), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2305));
            Assert.AreEqual(0, ran.Run!.Effects.ObjectStates.Count, "the destroy applied at its line, not collected");
        });
    }

    // ARC-SCRIPT-4378 (IAD4): a run refused after a line applied at its line keeps its effects, and the answer of its script stands as the original's does (it has no refusal: 0x441980 returns what the interpreter returned). Skip default stops the death, vetoes
    // the damage and keeps the object at its destroy point; run default lets each go on.
    [TestMethod]
    public void A_refused_run_that_applied_a_line_answers_as_its_script_does_at_dying_and_taking_damage()
    {
        WithContent(content =>
        {
            foreach (var (name, point, run, stops) in new (string, int, Func<AreaUseScriptHost, AreaObjectRecord, ScrObjectRef, ScrRuleProfile, AreaScriptedUse>, Func<AreaScriptedUse, bool>)[]
            {
                ("dying", ScrPoint.Dying, (h, r, who, p) => h.RunDying(AreaUseScriptHost.EntityId(r), who, p), AreaUseScriptHost.DyingStops),
                ("taking damage", ScrPoint.TakingDamage, (h, r, who, p) => h.RunTakingDamage(AreaUseScriptHost.EntityId(r), who, p), AreaUseScriptHost.TakingDamageVetoes),
            })
            {
                foreach (var (script, flag, answers) in new[] { (870, 2370, true), (871, 2371, false) })
                {
                    using var session = ConversationSessionFixture.CreateWithHero();
                    var attachee = PointRow(1, Scenery, point, script);
                    var (host, _) = Hosts(session, content, new Probe(), true, attachee);
                    var ran = run(host, attachee, host.Pc, session.Rules.Scripts);
                    Assert.IsTrue(ran.AppliedAtLine, $"{name} {script}: {ran.Detail}");
                    Assert.AreNotEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{name} {script}: the run is refused");
                    Assert.IsTrue(host.GlobalFlag(flag), $"{name} {script}: the flag applied at its line");
                    Assert.AreEqual(answers, stops(ran), $"{name} {script}: the script's own answer stands");
                }
                // A run refused before any line applied has no answer to read: the death and the damage go on.
                using var untouched = ConversationSessionFixture.CreateWithHero();
                var plain = PointRow(1, Scenery, point, 872);
                var (plainHost, _) = Hosts(untouched, content, new Probe(), true, plain);
                var first = run(plainHost, plain, plainHost.Pc, untouched.Rules.Scripts);
                Assert.IsFalse(first.AppliedAtLine, name);
                Assert.IsFalse(stops(first), $"{name}: nothing applied, no answer");
            }
        });
    }

    // ARC-SCRIPT-4378: a destroy point refused after a line applied keeps the object on skip default and lets the destroy go on with run default, so the point's script runs once and a later destroy attempt finds the object gone.
    [TestMethod]
    public void A_refused_destroy_point_that_applied_a_line_answers_as_its_script_does_and_runs_once()
    {
        WithContent(content =>
        {
            foreach (var (script, flag, gone) in new[] { (870, 2370, false), (871, 2371, true) })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var lever = Row(1, Scenery, 837, 0);
                var statue = Row(2, Scenery, 0, 0, destroy: script);
                var (host, _) = Hosts(session, content, new Probe(), true, lever, statue);
                var ran = host.RunUseScript(AreaUseScriptHost.EntityId(lever), host.Pc, host.ObjectRef(AreaUseScriptHost.EntityId(statue)), session.Rules.Scripts);
                Assert.IsTrue(host.GlobalFlag(flag), $"{script}: the destroy point ran");
                Assert.AreEqual(gone, Destroyed(session, statue), $"{script}: the answer stands ({ran.Detail})");
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{script}: the outer run applied ({ran.Detail})");
                if (gone)
                {
                    host.TakeDestroyPointRuns();
                    host.RunUseScript(AreaUseScriptHost.EntityId(lever), host.Pc, host.ObjectRef(AreaUseScriptHost.EntityId(statue)), session.Rules.Scripts);
                    Assert.AreEqual(0, host.TakeDestroyPointRuns().Count, "a repeated destroy of the gone object runs no point again");
                }
            }
        });
    }
}
