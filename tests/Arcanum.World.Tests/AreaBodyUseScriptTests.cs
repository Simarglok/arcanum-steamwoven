using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Arcanum.Session;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Buffers.Binary;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4205: the use script (point 1) of a looted body, run by the loot window's open (0x5724E5) and by the pick-pocket cursor (0x57A558); ledger LB1–LB6.</summary>
[TestClass]
public sealed class AreaBodyUseScriptTests
{
    private const int NpcType = 16, PcType = 15, ArmourType = 7;
    private const int TriggererIsPc = 3100, AttacheeIsNpc = 3101, ExtraIsPc = 3102;
    private const byte Triggerer = 0, Attachee = 1, Extra = 12, GlobalFlag = 4, Local = 2, Number = 3;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;

    private static AreaObjectRecord Npc(int index, int script) =>
        new(Key(index), 0, NpcType, 28359, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            new(31, script == 0 ? AreaPresence.Empty : AreaPresence.Array, AreaValueOrigin.Instance, null, script == 0 ? [] : [new(ScrPoint.Use, [0, 0, script])], null),
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null),
        ], true, true, true);

    private static AreaObjectRecord Item(int index) =>
        new(Key(index), 0, ArmourType, 0, "p", "p", "r", "s", AreaScope.Core, null, 10, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    // 0 a body with an item and a run-default script; 1 one whose script skips the default; 2 an empty body with a script; 3 a living NPC with one; 4 a body with no script; 9 a body whose script reads the extra object.
    private static readonly AreaObjectRecord[] Rows = [Npc(0, 960), Npc(1, 961), Npc(2, 961), Npc(3, 961), Npc(4, 0), Item(5), Item(6), Item(7), Item(8), Npc(9, 962), Item(10)];

    private static (GameSessionOwner Session, AreaInventoryHost Inventory) Start()
    {
        SessionSeedHolder Holder(int index, bool dead, params int[] items) => new(Entity(index), SessionHolderKind.Npc, dead, false, [SessionScriptPoint.Use], items.Select(Entity).ToArray());
        var seed = new SessionMapInventorySeed([Holder(0, true, 5), Holder(1, true, 6), Holder(2, true), Holder(3, false, 7), Holder(4, true, 8), Holder(9, true, 10)],
            Rows.Where(row => row.Type == ArmourType).Select(row => new SessionSeedItem(Entity(row.Key.SourceIndex), new(new(SessionItemType.Armor, 2800 + row.Key.SourceIndex, 4200, 34200), 10, 0, 0, null, []), null)).ToArray());
        var session = ConversationSessionFixture.CreateWithHero(1);
        var inventory = new AreaInventoryHost([new(1, seed, Rows.ToDictionary(row => Entity(row.Key.SourceIndex)))]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        return (session, inventory);
    }

    private static byte[] Program(params (int Condition, (byte Kind, int Value)[] If, int Action, (byte Kind, int Value)[] Operands, int Else)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
        {
            var l = lines[line];
            void Clause(int offset, int type, (byte Kind, int Value)[] operands)
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, type);
                for (var i = 0; i < operands.Length; i++) { slot[4 + i] = operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], operands[i].Value); }
            }
            Clause(0, l.Condition, l.If);
            Clause(44, l.Action, l.Operands);
            Clause(88, l.Else, []);
        }
        return bytes;
    }

    private static (int, (byte, int)[], int, (byte, int)[], int) Do(int action, params (byte, int)[] operands) => (0, [], action, operands, 0);

    // Sets the flag when the focus's object type is the value.
    private static (int, (byte, int)[], int, (byte, int)[], int)[] FlagIfType(byte focus, int type, int flag) =>
    [
        Do(ScrCatalogue.Action.GetObjectType, (focus, 0), (Local, 0)),
        (ScrCatalogue.Condition.Equal, [(Local, 0), (Number, type)], ScrCatalogue.Action.Assign, [(GlobalFlag, flag), (Number, 1)], ScrCatalogue.Action.DoNothing),
    ];

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-4205-");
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
            Write("scr/00960roles.scr", Program([.. FlagIfType(Triggerer, PcType, TriggererIsPc), .. FlagIfType(Attachee, NpcType, AttacheeIsNpc), Do(ScrCatalogue.Action.ReturnRunDefault)]));
            Write("scr/00962extra.scr", Program([.. FlagIfType(Extra, PcType, ExtraIsPc), Do(ScrCatalogue.Action.ReturnRunDefault)]));
            Write("scr/00961skip.scr", Program(Do(ScrCatalogue.Action.ReturnSkipDefault)));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content) =>
        new(session, 1, Rows, [], content, AreaScriptEmptyWorld.World);

    [TestMethod]
    public void AnUnseenBodyOpensNoWindowAndRunsNoScriptAndAnEmptyOneIsNotLookedAt()
    {
        var (session, _) = Start();
        using var owned = session;
        List<string> asked = [];
        AreaContainerOpen Press(int index, bool sees, bool stoned = false) => AreaContainerLoot.Body(session, 1, Entity(index), Rows[index], _ => { asked.Add("script"); return new(AreaScriptedUseOutcome.ContentUnavailable, null, [], null, "test"); },
            stoned, () => { asked.Add("look"); return sees; });
        Assert.AreEqual(AreaContainerOpenOutcome.UnseenBody, Press(0, sees: false).Outcome);
        CollectionAssert.AreEqual(new[] { "look" }, asked, "the script waits for the look (0x572370)");
        asked.Clear();
        Press(0, sees: true);
        CollectionAssert.AreEqual(new[] { "look", "script" }, asked);
        asked.Clear();
        Assert.AreEqual(AreaContainerOpenOutcome.Opened, Press(4, sees: true).Outcome);
        CollectionAssert.AreEqual(new[] { "look" }, asked);
        asked.Clear();
        Assert.AreEqual(AreaContainerOpenOutcome.EmptyBody, Press(2, sees: false).Outcome, "the line for an empty body asks for no sight (0x57CB10)");
        Assert.AreEqual(AreaContainerOpenOutcome.StonedBody, Press(4, sees: false, stoned: true).Outcome);
        Assert.AreEqual(0, asked.Count, "and the hero does not turn");
    }

    [TestMethod]
    public void AChoiceTakesABodyOutOfSightOnlyWhereTheHeroWalksToIt()
    {
        var (session, _) = Start();
        using var owned = session;
        AreaPickPocketStart Of(PickPocketOpen open, AwarenessReason sight) => new(open, "test") { Sight = sight };
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            session.SelectRules(mode);
            Assert.IsTrue(AreaPickPocket.Opens(session, Of(PickPocketOpen.Loot, AwarenessReason.Perceived)));
            Assert.AreEqual(mode == RuleMode.Steamwoven, AreaPickPocket.Opens(session, Of(PickPocketOpen.Loot, AwarenessReason.State)), mode.ToString());
            Assert.IsTrue(AreaPickPocket.Opens(session, Of(PickPocketOpen.Steal, AwarenessReason.Perceived)));
            Assert.IsFalse(AreaPickPocket.Opens(session, Of(PickPocketOpen.NotSeen, AwarenessReason.State)));
        }
    }

    private static bool Flag(GameSessionOwner session, int flag) =>
        session.Flags.Read(new(new(Guid.NewGuid()), session.FlagVersion, new FlagId(flag))).Value == true;

    private static AreaContainerOpen Open(GameSessionOwner session, AreaUseScriptHost host, int index, List<int>? asked = null) =>
        AreaContainerLoot.Body(session, 1, Entity(index), Rows[index], row => { asked?.Add(row.Key.SourceIndex); return host.Run(row, session.Rules.Scripts); });

    [TestMethod]
    public void The_loot_window_of_a_body_runs_its_use_script_with_the_player_as_triggerer_and_no_extra_object() => WithContent(content =>
    {
        var (session, _) = Start();
        using var owned = session;
        var host = Host(session, content);
        var open = Open(session, host, 0);
        Assert.AreEqual(AreaContainerOpenOutcome.Opened, open.Outcome, open.Detail);
        Assert.AreEqual(960, open.UseScript!.Run!.Script);
        Assert.IsTrue(Flag(session, TriggererIsPc), "the player is the triggerer");
        Assert.IsTrue(Flag(session, AttacheeIsNpc), "the body is the attachee");
        Assert.AreEqual(ScrStop.ReturnRunDefault, Open(session, host, 9).UseScript!.Run!.Stop, "no extra object at the window reads as no PC (ledger R6309-2)");
        Assert.IsFalse(Flag(session, ExtraIsPc));
    });

    [TestMethod]
    public void The_pick_pocket_cursor_runs_it_with_the_player_as_the_extra_object_too() => WithContent(content =>
    {
        var (session, _) = Start();
        using var owned = session;
        var host = Host(session, content);
        var ran = host.RunPickPocketCursorUse(Rows[9], session.Rules.Scripts);
        Assert.IsNull(AreaContainerLoot.UseScriptRefusal(ran), ran.Detail);
        Assert.IsTrue(Flag(session, ExtraIsPc), "the player is the extra object");
    });

    [TestMethod]
    public void A_skip_default_refuses_the_body_with_no_sound_and_an_empty_or_unscripted_body_asks_nothing() => WithContent(content =>
    {
        var (session, _) = Start();
        using var owned = session;
        var host = Host(session, content);
        var asked = new List<int>();
        var refused = Open(session, host, 1, asked);
        Assert.AreEqual((AreaContainerOpenOutcome.UseScriptStopped, false, true), (refused.Outcome, refused.LockedSound, refused.Body));
        Assert.AreEqual(AreaContainerOpenOutcome.UseScriptStopped, AreaContainerLoot.UseScriptRefusal(host.RunPickPocketCursorUse(Rows[1], session.Rules.Scripts))!.Outcome);
        Assert.AreEqual(AreaContainerOpenOutcome.EmptyBody, Open(session, host, 2, asked).Outcome, "an empty body runs no script and opens no window (0x57CB10, ARC-UI-4260)");
        Assert.AreEqual(AreaContainerOpenOutcome.StonedBody, AreaContainerLoot.Body(session, 1, Entity(4), Rows[4], null, stoned: true).Outcome, "a stoned body gets nothing, even before the empty test");
        Assert.AreEqual(AreaContainerOpenOutcome.StonedBody, AreaContainerLoot.Body(session, 1, Entity(2), Rows[2], null, stoned: true).Outcome);
        Assert.AreEqual(AreaContainerOpenOutcome.Opened, Open(session, host, 4, asked).Outcome);
        Assert.AreEqual(AreaContainerOpenOutcome.Unavailable, Open(session, host, 3, asked).Outcome, "a living NPC is no body");
        CollectionAssert.AreEqual(new[] { 1 }, asked);
        Assert.AreEqual(AreaContainerOpenOutcome.UseScriptUnsupported, AreaContainerLoot.Body(session, 1, Entity(0), Rows[0], null).Outcome, "no script host");
    });

    /// <summary>
    /// Opt-in check (DAT_ROOT = the game folder): the installed NPC use scripts are 3040 only, on one body the map data places dead with items on the main map, and that body's loot open runs it through the use-script host.
    /// </summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_body_use_script_runs_when_its_body_is_looted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        const int ScriptsField = 31, LocationField = 1;
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var placed = new List<(string Map, int Script, long Location)>();
        foreach (var map in catalog.Maps)
        {
            var objects = map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects);
            foreach (var critter in objects.Where(o => o.Type is PcType or NpcType))
                if (critter.Fields.TryGetValue(ScriptsField, out var scripts))
                    foreach (var element in scripts.Elements.Where(e => e.Key == ScrPoint.Use && e.Words.Count == 3 && e.Words[2] > 0))
                        placed.Add((map.Name.ToLowerInvariant(), (int)element.Words[2], critter.Fields[LocationField].Number!.Value));
        }
        var prototypes = ContentPrototypes.Open(stack);
        var defaults = prototypes.Numbers.Count(number => Arcanum.Data.Combat.CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields is { Object.Type: PcType or NpcType } fields
            && fields.Object.ScriptAttachments.Any(a => a.Script > 0 && a.Point == ScrPoint.Use));
        Assert.AreEqual(0, defaults, "no critter prototype has a use script");
        Assert.AreEqual(1, placed.Count, string.Join(",", placed));
        Assert.AreEqual(("arcanum1-024-fixed", 3040), (placed[0].Map, placed[0].Script));

        var at = new CellCoord((int)(placed[0].Location & 0xFFFFFFFF), (int)(placed[0].Location >> 32));
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var area = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None).Map!;
        var body = area.Seed.Holders.Single(h => area.Row(h.Entity) is { Type: NpcType } r && AreaUseScriptHost.LoadedSlot(r, ScrPoint.Use) is { Script: 3040 });
        Assert.IsTrue(body.Dead, "the map data places the NPC dead, so it can be looted");
        Assert.IsTrue(body.Items.Count > 0, "it holds items, so the window opens and runs the script");

        using var session = ConversationSessionFixture.CreateWithHero(1);
        var inventory = new AreaInventoryHost([area]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var row = area.Row(body.Entity);
        Assert.AreEqual(AreaInventoryTargetKind.DeadNpc, inventory.Target(session, 1, row.Key)?.Kind);
        using var content = ScriptContent.Over(stack);
        using var items = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var host = new AreaUseScriptHost(session, 1, [row], [], content, AreaScriptEmptyWorld.World with { PcCell = () => at, Item = items.ScriptItem, DropMap = () => new OpenDropMap(),
            Critter = number => Arcanum.Data.Combat.CombatFieldReader.ReadPrototype(prototypes.Read, number + AreaPrototypeItems.PrototypeOffset).Fields is { Object.Type: NpcType } });
        // The pick-pocket cursor's run first (0x57A558), then the loot window's (0x5724E5): the script's own global flag keeps its effects to one.
        var cursor = host.RunPickPocketCursorUse(row, session.Rules.Scripts);
        var after = session.QueryCreatedObjects(new(1)).Count;
        var open = AreaContainerLoot.Body(session, 1, body.Entity, row, r => host.Run(r, session.Rules.Scripts));
        var ran = open.UseScript!;
        TestContext.WriteLine($"cursor {cursor.Outcome} {cursor.Run?.Outcome} created {after}; open {open.Outcome} {open.Detail}; run {ran.Run?.Outcome} stop {ran.Run?.Stop} created {session.QueryCreatedObjects(new(1)).Count} items {body.Items.Count}");
        Assert.AreEqual((3040, 3040), (cursor.Run?.Script, ran.Run?.Script), ran.Detail);
        Assert.IsNull(AreaContainerLoot.UseScriptRefusal(cursor), cursor.Detail);
        Assert.AreEqual(AreaContainerOpenOutcome.Opened, open.Outcome, open.Detail);
        Assert.AreEqual((8, 8), (after, session.QueryCreatedObjects(new(1)).Count), "eight critters are created, by the first run only");
    }

    private sealed class OpenDropMap : Arcanum.Simulation.Items.IDropMap
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public CellCoord? Step(CellCoord from, int rotation) => rotation == 8 ? from : new(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y);
        public Arcanum.Simulation.Items.DropPath Path(CellCoord from, CellCoord to, Arcanum.Simulation.Items.DropOwner who)
        {
            var steps = new List<int>();
            for (var at = from; at != to; at = Step(at, steps[^1])!.Value) steps.Add(Array.IndexOf(Offsets, (Math.Sign(to.X - at.X), Math.Sign(to.Y - at.Y))));
            return new(steps.Count, 0, steps);
        }
        public bool HasCritter(CellCoord cell) => false;
    }

    public TestContext TestContext { get; set; } = null!;
}
