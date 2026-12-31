using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-282 (PF1, PF2, PF3): the AI host's bow attack over invented rows, no original data: a human NPC at world cell (10, 20) with every basic skill at 8 points, wielding a bow (range 12, arrow
/// ammunition, projectile art 0x20000); the hero stands at (14, 20). At the attack's action frame the session decides the shot, the viewer is asked to fly it, and the host's strike lands its damage.
/// </summary>
[TestClass]
public sealed class AreaAiShotTests
{
    private const int BowPrototype = 6001;
    private static readonly SessionItemKind BowKind = new(SessionItemType.Weapon, BowPrototype, 4100, 4101);
    private static readonly CellCoord HeroCell = new(14, 20), NpcCell = new(10, 20);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    internal static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    // A bow (type 5) wielded (location 1004): weight 15, normal damage 2..6, range 12, arrow ammunition (type 0), projectile art 0x20000.
    private static AreaObjectRecord Item(int index, uint weaponFlags = 0, uint itemFlags = 0, int weight = 15, int worth = 1, int location = 1004, long useArt = 0x60000000, long toHit = 0, long missile = 0x20000) => new(Key(index), 0, 5, BowPrototype, "p", "p", "r", "s",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, itemFlags), Field(38, weight), Field(39, 0), Field(40, worth), Field(41, 0), Field(42, 0x60000000), Field(43, location), Field(44, useArt), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, weaponFlags), Field(61, toHit), Field(62, 0), Array(63, 2, 0, 0, 0, 0), Array(64, 6, 0, 0, 0, 0), Array(65, 0, 0, 0, 0, 0),
            Field(66, 10), Field(67, 0), Field(68, 12), Field(69, 0), Field(70, 0), Field(71, 0), Field(72, 0), Field(73, 1), Field(74, missile),
            Field(76, 0), Field(77, 0), Field(78, 0), Field(79, 0), Field(80, 0), Field(81, 0),
        ], true, true, true);

    // A human NPC (type 16, no monster flags) with every primary stat 20, level 1, throwing 5 points, 20 hit points, at world cell (10, 20).
    private static AreaObjectRecord Npc(int index, CellCoord? at = null, long faction = 0, long art = 0x20000000, (int X, int Y)? offset = null) => new(Key(index), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, (at ?? NpcCell).X, (at ?? NpcCell).Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, art), .. (offset is { } o ? new[] { Field(2, o.X), Field(3, o.Y) } : []), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
            Field(57, 0), Field(63, 0), Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, faction), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0),
            Array(92),
        ], true, true, true);


    internal sealed record Scene(GameSessionOwner Session, AreaAiHost Host, string Npc, string Bow);

    /// <summary>ARC-AI-1655: an item script host for the NPC pickup tests: one script (print line 1 with the entry type 6, then return run default or skip default) on item 2 at one point; the NPC line is answered as text.</summary>
    internal sealed class PickupScripts : ISessionItemScriptHost
    {
        public const int ScriptNumber = 700;
        public int Point { get; init; } = SessionScriptPoint.InsertItem;
        public Arcanum.Data.Scripts.ScrProgram Program { get; init; } = Make(skip: false);
        public List<string> Asked { get; } = [];

        public static Arcanum.Data.Scripts.ScrProgram Make(bool skip)
        {
            const int lineSize = 132;
            var actions = new[] { (Type: Arcanum.Data.Scripts.ScrCatalogue.Action.PrintLine, Operands: new[] { 1, 6 }),
                (Type: skip ? Arcanum.Data.Scripts.ScrCatalogue.Action.ReturnSkipDefault : Arcanum.Data.Scripts.ScrCatalogue.Action.ReturnRunDefault, Operands: System.Array.Empty<int>()) };
            var bytes = new byte[64 + actions.Length * lineSize];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), actions.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), actions.Length);
            for (var line = 0; line < actions.Length; line++)
            {
                // Always true, then the action; the false branch does nothing.
                var slot = bytes.AsSpan(64 + line * lineSize + 44, 44);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slot, actions[line].Type);
                for (var i = 0; i < actions[line].Operands.Length; i++)
                {
                    slot[4 + i] = (byte)Arcanum.Data.Scripts.ScrValueKind.Number;
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], actions[line].Operands[i]);
                }
            }
            var read = Arcanum.Data.Scripts.ScrProgram.Read(bytes);
            Assert.AreEqual(Arcanum.Data.Scripts.ScrReadStatus.Read, read.Status);
            return read.Program!;
        }

        public Arcanum.Scripting.Scr.ScrSlot? Slot(Arcanum.Scripting.Scr.ScrObjectRef attachee, int point) => point == Point && attachee.Code == Entity(2) ? new(ScriptNumber, 0, 0) : null;
        public Arcanum.Scripting.Scr.ScrScriptLookup Script(int number) => number == ScriptNumber ? Arcanum.Scripting.Scr.ScrScriptLookup.Of(Program) : Arcanum.Scripting.Scr.ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => false;
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(Arcanum.Scripting.Scr.ScrObjectRef attachee) => false;
        public Arcanum.Scripting.Scr.ScrDialogState DialogState(Arcanum.Scripting.Scr.ScrObjectRef attachee) => Arcanum.Scripting.Scr.ScrDialogState.Normal;
        public Arcanum.Scripting.Scr.ScrTrapCheck CheckTrapBeforeUse(Arcanum.Scripting.Scr.ScrObjectRef triggerer, Arcanum.Scripting.Scr.ScrObjectRef attachee) => Arcanum.Scripting.Scr.ScrTrapCheck.NoTrap;
        public bool IsTrapObject(Arcanum.Scripting.Scr.ScrObjectRef attachee) => false;
        public Arcanum.Scripting.Scr.ScrObjectRef? Player() => new(1, SessionEventKinds.PlayerEntity);
        public Arcanum.Scripting.Scr.ScrObjectRef? Leader(Arcanum.Scripting.Scr.ScrObjectRef critter) => null;
        public bool IsJilted(Arcanum.Scripting.Scr.ScrObjectRef critter) => false;
        public bool IsPc(Arcanum.Scripting.Scr.ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, "It hums for the hero.", "hero");
        public SessionPrintedLine PrintedLineForNpc(int script, int line)
        {
            Asked.Add("npc line");
            return new(SessionPrintedLineStatus.Shown, "It hums.", "npc");
        }
    }

    private sealed class NoScreen : IAreaRestockScreen
    {
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (0, 0);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    private static readonly CellCoord BystanderCell = new(12, 20);

    private sealed class Line(AreaObjectRecord? blocker) : ILineOfFireMap<AreaObjectRecord>
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public bool Contains(CellCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < 32 && tile.Y < 32;
        public CellCoord? Step(CellCoord from, int rotation) => new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y) is var next && Contains(next) ? next : null;
        // A wall (type 0) is an edge piece of the bystander's tile that stops the line (ARC-COMBAT-2538); any other blocker is an object on the tile.
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => blocker is { Type: 0 } && tile == BystanderCell ? [new(blocker, LineOfFirePieceKind.Solid, 0)] : [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => blocker is { Type: not 0 } && tile == BystanderCell ? [new(blocker, false, 0)] : [];
    }

    // ARC-COMBAT-1140: a container (type 2) on the bystander's cell that stops the line of fire.
    private static AreaObjectRecord Chest() => new(Key(5), 0, 2, 9999, "p", "p", "r", "s", AreaScope.Core, null, BystanderCell.X, BystanderCell.Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    // ARC-COMBAT-2538: a wall (type 0) on the bystander's cell that stops the line of fire.
    private static AreaObjectRecord Wall() => new(Key(6), 0, 0, 9999, "p", "p", "r", "s", AreaScope.Core, null, BystanderCell.X, BystanderCell.Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static AreaObjectAttackTarget ChestTarget(AreaObjectRecord row, int points = 6) => new("sector:1:5", row, DamageableObjectKind.Container,
        new SessionObjectTarget(new SessionMapId(1), "sector:1:5", new SessionObjectBaseline
        {
            Kind = DamageableObjectKind.Container, Points = points, Material = ObjectMaterial.Cloth, Cell = BystanderCell,
            Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0),
        }), null, null, null);

    internal static Scene Open(Func<string, string, SessionShot, CellCoord, CellCoord, bool>? launch, bool bystander = false, AreaObjectRecord? blockerRow = null,
        Func<AreaObjectRecord, AreaObjectAttackTarget?>? objectTarget = null, Func<string, AreaObjectRecord, SessionShot, CellCoord, CellCoord, bool>? launchAtObject = null,
        Action<string, AreaObjectRecord, AreaObjectAttackTarget?, SessionObjectAttackResult, AreaStrikeWeapon?>? struck = null,
        IReadOnlyList<(AreaObjectRecord Row, SessionSeedItem Seed)>? ground = null, string? junkPiles = null, long bowUseArt = 0x60000000, long faction = 0, bool bystanderOnLine = true,
        bool npcHome2 = false, int bowWeight = 15, Func<bool>? lootWindowOpen = null, ISessionItemScriptHost? itemScripts = null, (int Index, CellCoord At, IReadOnlyList<(AreaObjectRecord Row, SessionSeedItem Seed)> Items)? mapPile = null,
        int[]? slabRows = null, long npcArt = 0x20000000, long bowToHit = 0, Action<string, string, SessionHitScriptEvent>? hitScripts = null, Func<string, string?, bool>? takingDamage = null, uint bowFlags = 0, long bowMissile = 0x20000, (int X, int Y)? shooterOffset = null,
        Func<GameSessionOwner, AreaStepSnapshot, ILineOfFireMap<AreaObjectRecord>>? line = null)
    {
        var shooterRow = Npc(0, null, faction, npcArt, shooterOffset);
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var hero = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, []);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(1), HeroCell, NeighborDirection.XPlus), Hero: hero));
        var session = created.Owner ?? throw new AssertFailedException($"session {created.Failure}");
        if (junkPiles is not null)
        {
            // ARC-AI-1309: a save whose junk piles hold the items lying on their cells (the piles a drop there would have made), as AreaInventoryHostTests builds one.
            var snapshot = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture()).Replace("\"junkPiles\":[]", "\"junkPiles\":" + junkPiles)).Snapshot!;
            session.Dispose();
            session = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new OwnerEpoch(Guid.NewGuid()))).Owner!;
        }
        var rows = (bystander ? new[] { shooterRow, Item(1, bowFlags, useArt: bowUseArt, toHit: bowToHit, missile: bowMissile), Npc(3, BystanderCell, faction) } : new[] { Npc(0, art: npcArt, offset: shooterOffset), Item(1, bowFlags, useArt: bowUseArt, toHit: bowToHit, missile: bowMissile) }).Concat(ground?.Select(g => g.Row) ?? [])
            .Concat(Enumerable.Range(0, slabRows?.Length ?? 0).Select(i => Item(20 + i, weight: 1, location: 0)))
            .Concat(mapPile is { } piled ? [PileRow(piled.Index, piled.At), .. piled.Items.Select(i => i.Row)] : []).ToArray();
        // ARC-AI-1486: npcHome2 lists the NPC and its bow on map 2's seed only, as a companion carried from another map is (its home map's seed; the shown map's view does not list it).
        // ARC-AI-1654: slabRows fills the NPC's 10 x 12 grid from the top with slabs, each ten cells wide and as many rows tall as its entry (weight 1, so only the room can refuse).
        var slabs = new List<SessionSeedItem>();
        for (int i = 0, row = 0; slabRows is not null && i < slabRows.Length; row += slabRows[i], i++)
            slabs.Add(new(Entity(20 + i), new(BowKind with { Prototype = 9000 + i }, 1, 0, row * 10, null, []) { InventoryWidth = 10, InventoryHeight = slabRows[i] }, null));
        var npcHolder = new SessionSeedHolder(Entity(0), SessionHolderKind.Npc, false, false, [], [Entity(1), .. slabs.Select(slab => slab.Entity)]);
        var bow = new SessionSeedItem(Entity(1), new(BowKind, bowWeight, 0, 1004, null, []), null);
        SessionSeedHolder[] shownHolders = npcHome2 ? [] : bystander ? [npcHolder, new(Entity(3), SessionHolderKind.Npc, false, false, [], [])] : [npcHolder];
        // ARC-AI-1486: a junk pile of the map's data: a container row of prototype 3043 whose seed holder lists the items.
        if (mapPile is { } pileSeed) shownHolders = [.. shownHolders, new(Entity(pileSeed.Index), SessionHolderKind.Container, false, false, [], [.. pileSeed.Items.Select(i => i.Seed.Entity)])];
        var map = new AreaInventoryMap(1,
            new(shownHolders, [.. npcHome2 ? [] : new[] { bow }, .. npcHome2 ? [] : slabs, .. ground?.Select(g => g.Seed) ?? [], .. mapPile?.Items.Select(i => i.Seed) ?? []]),
            rows.Where(row => !npcHome2 || row.Key.SourceIndex is > 1 and < 20).ToDictionary(row => Entity(row.Key.SourceIndex)));
        var home2 = new AreaInventoryMap(2, new([npcHolder], [bow, .. slabs]), rows.Where(row => row.Key.SourceIndex <= 1 || row.Key.SourceIndex >= 20 && row.Key.SourceIndex < 30).ToDictionary(row => Entity(row.Key.SourceIndex)));
        var inventory = new AreaInventoryHost(npcHome2 ? [map, home2] : [map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 64; x++) for (var y = 0; y < 64; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
        var empty = AreaAiEmptyScene.On(1, new AreaChart(0, 0, new(0, 0), "TEST") { MinimumCell = -64, MaximumCell = 127 }, steps, bystander ? [new(Entity(0), shooterRow, NpcCell), new(Entity(3), Npc(3, BystanderCell, faction), BystanderCell)] : [new(Entity(0), Npc(0, offset: shooterOffset), NpcCell)], combat, () => HeroCell);
        var scene = empty with
        {
            LaunchShot = launch,
            LineOfFire = line is not null ? () => line(session, steps) : blockerRow is not null ? () => new Line(blockerRow) : bystander && bystanderOnLine ? () => new Line(Npc(3, BystanderCell)) : empty.LineOfFire,
            ObjectTarget = objectTarget, LaunchShotAtObject = launchAtObject, ObjectStruck = struck ?? empty.ObjectStruck, HitScripts = hitScripts ?? empty.HitScripts,
            TakingDamage = takingDamage ?? empty.TakingDamage, LootWindowOpen = lootWindowOpen ?? empty.LootWindowOpen,
            ItemScripts = itemScripts is null ? empty.ItemScripts : () => itemScripts,
        };
        // ARC-AI-1139: the restock host answers the NPC wield the AI gate's re-wield asks for (no barter data: the map's own rows are the items).
        var restock = new AreaRestockHost(session, inventory, null, new NoScreen());
        var host = new AreaAiHost(session, scene, new AreaEventWorld(() => combat, () => null, restock: () => restock), new AreaCombatWorld(1, () => [], _ => null));
        return new(session, host, Entity(0), Entity(1));
    }

    // Steps the host frame by frame (50 ms) until the NPC's run ends; the notices it gave.
    private static List<AreaAiNotice> Run(AreaAiHost host, string npc)
    {
        var notices = new List<AreaAiNotice>();
        for (var frame = 0; frame < 200 && (frame == 0 || host.RunOf(npc) is not null); frame++)
        {
            host.Frames().AdvanceHost(50);
            notices.AddRange(host.DrainNotices());
        }
        return notices;
    }

    // ARC-WORLD-124 (0x4AA0D0, ledger TP2): the alarm of a record 176 trap device. The NPC four tiles from the hero that perceives it is attacked by the hero through the attack event (it turns on the hero);
    // an NPC beyond the half-size 10 square is not asked, and a second call attacks the same NPC again (the original has no memory of its own).
    [TestMethod]
    public void The_trap_device_alarm_turns_the_critters_in_the_square_that_see_or_hear_the_hero_against_it()
    {
        var (_, host, npc, _) = Open(null, bystander: true);
        var alerted = host.TrapDeviceAlarm();
        CollectionAssert.IsSubsetOf(alerted.ToArray(), new[] { npc, Entity(3) });
        Assert.IsTrue(alerted.Contains(npc), "the NPC four tiles away perceives the hero");
        Assert.AreNotEqual(DangerState.None, host.Danger(npc).State, "it turned on the hero");
    }

    // ARC-COMBAT-3848 (0x434B00, BR2): an NPC's boomerang flies and, while it is away, the NPC starts no attack; the strike keeps the shot (it flies back) and its end clears the mark.
    [TestMethod]
    public void A_thrown_boomerang_returns_and_the_npc_starts_no_attack_while_it_is_away()
    {
        var launched = new List<SessionShot>();
        var (session, host, npc, _) = Open((_, _, shot, _, _) => { launched.Add(shot); return true; }, bowFlags: (uint)Arcanum.Data.Combat.CombatWeaponFlags.Boomerangs);
        for (var attempt = 0; attempt < 60 && launched.Count == 0; attempt++)
        {
            host.PerformAttack(npc, AiSchedulerRules.Pc);
            Run(host, npc);
        }
        Assert.AreEqual(1, launched.Count, host.TraceOf(npc)?.Hit ?? host.TraceOf(npc)?.Perform);
        Assert.IsTrue(session.QueryShotReturns(launched[0]) && session.QueryNpcBoomerangInFlight(npc));

        host.PerformAttack(npc, AiSchedulerRules.Pc);

        StringAssert.Contains(host.TraceOf(npc)!.Perform, nameof(AiStartRefusal.BoomerangInFlight));
        if (session.QueryNpcShot(launched[0])!.Value.Hit) host.LandShot(npc, launched[0], AiSchedulerRules.Pc);
        else Assert.IsTrue(session.ReturnShot(launched[0]));
        Assert.IsTrue(session.QueryNpcBoomerangInFlight(npc), "the mark stays until it is back");
        Assert.IsFalse(session.QueryShotReturns(launched[0]));
        Assert.IsTrue(session.EndShot(launched[0]));
        Assert.IsFalse(session.QueryNpcBoomerangInFlight(npc));
    }

    // ARC-MAGIC-5490 (ledger CPB4, CPB6): the NPC's line of fire past the pieces of a summoned wall (invented prototype, flags 0x4830): each on the line is 20 on the check, two are no clear shot (26), so the bow does not shoot
    // and the NPC goes for the hero; the cover goes with the piece.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void Summoned_pieces_on_the_line_cover_the_hero_from_the_NPC(RuleMode rules)
    {
        var pieces = new AreaCreatedPieces();
        AreaLineOfFire Line(GameSessionOwner session, AreaStepSnapshot steps) => new(steps, [], new HashSet<AreaObjectKey>(), new Dictionary<CellCoord, AreaObjectRecord>(), _ => false, _ => false, _ => null,
            pieces.Sceneries(session, 1, _ => new(3, 0x4830)));
        string Put(GameSessionOwner session, int step) => session.CreateObject(session.Version, SessionCreatedKind.Scenery, 4052, new(1),
            new(NpcCell.X + step * Math.Sign(HeroCell.X - NpcCell.X), NpcCell.Y + step * Math.Sign(HeroCell.Y - NpcCell.Y)), 0, 0, SessionCreatedObject.SummonedFlag).Object!.Entity;
        int? Cover(AreaAiHost host, string npc)
        {
            host.PerformAttack(npc, AiSchedulerRules.Pc);
            return Run(host, npc).FirstOrDefault(n => n.Kind == AreaAiNoticeKind.Hit)?.Result?.Resolution?.Difficulty?.Cover;
        }

        var (session, host, npc, _) = Open((_, _, _, _, _) => true, line: Line);
        session.SelectRules(rules);
        Assert.AreEqual(0, Cover(host, npc));
        (session, host, npc, _) = Open((_, _, _, _, _) => true, line: Line);
        session.SelectRules(rules);
        var first = Put(session, 1);
        Assert.IsTrue(host.Reach(npc, AiSchedulerRules.Pc).ClearLine);
        Assert.AreEqual(20, Cover(host, npc), "one piece");
        var second = Put(session, 2);
        Assert.IsFalse(host.Reach(npc, AiSchedulerRules.Pc).ClearLine, "two pieces are no clear shot");
        session.DestroyCreatedObject(session.Version, first);
        Assert.IsTrue(host.Reach(npc, AiSchedulerRules.Pc).ClearLine, "the cover goes with the piece");
        session.DestroyCreatedObject(session.Version, second);
        Put(session, 1); Put(session, 2); Put(session, 3);
        Assert.IsFalse(host.Reach(npc, AiSchedulerRules.Pc).ClearLine);
    }

    [TestMethod]
    public void A_bow_attack_launches_the_arrow_and_the_strike_lands_the_damage()
    {
        var launched = new List<(string Shooter, string Target, SessionShot Shot, CellCoord From, CellCoord To)>();
        var (session, host, npc, _) = Open((who, target, shot, from, to) => { launched.Add((who, target, shot, from, to)); return true; });
        SessionAttackResult? decided = null;
        for (var attempt = 0; attempt < 60 && launched.Count == 0; attempt++)
        {
            host.PerformAttack(npc, AiSchedulerRules.Pc);
            decided = Run(host, npc).FirstOrDefault(n => n.Kind == AreaAiNoticeKind.Hit)?.Result;
        }
        Assert.AreEqual(1, launched.Count, host.TraceOf(npc)?.Hit ?? host.TraceOf(npc)?.Perform);
        Assert.AreEqual((npc, AiSchedulerRules.Pc, NpcCell, HeroCell), (launched[0].Shooter, launched[0].Target, launched[0].From, launched[0].To));
        Assert.AreEqual(1, decided!.Shots.Count);
        Assert.IsNull(decided.Life, "the damage waits for the strike");
        Assert.AreEqual(1, session.QueryShotsInFlight().Count);

        var facts = session.QueryNpcShot(launched[0].Shot)!.Value;
        var before = session.QueryHeroLife()!.Status.HitPoints;
        var landed = host.LandShot(npc, launched[0].Shot, AiSchedulerRules.Pc);
        Assert.IsNotNull(landed);
        if (facts.Hit)
        {
            Assert.IsTrue(landed.Life is { HitPointDamage: > 0 }, "the carried hit lands");
            Assert.IsTrue(session.QueryHeroLife()!.Status.HitPoints < before);
        }
        else Assert.AreEqual(GameSessionFailure.InvalidAttack, landed.Failure, "a missed shot does not strike its own target");
        Assert.AreEqual(0, session.QueryShotsInFlight().Count, "the shot ends with its strike");
        Assert.IsTrue(host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Hit) == facts.Hit, "the strike is noticed as a hit");
    }

    [TestMethod]
    public void A_shot_the_viewer_cannot_fly_strikes_the_aimed_target_at_once()
    {
        var (session, host, npc, _) = Open((_, _, _, _, _) => false);
        var hit = false;
        for (var attempt = 0; attempt < 120 && !hit; attempt++)
        {
            host.PerformAttack(npc, AiSchedulerRules.Pc);
            hit = Run(host, npc).Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Result?.Life is { HitPointDamage: > 0 });
        }
        Assert.IsTrue(hit, "the damage landed at once");
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
    }

    [TestMethod]
    public void Without_a_flying_viewer_the_attack_lands_at_once()
    {
        var (session, host, npc, _) = Open(null);
        var hit = false;
        for (var attempt = 0; attempt < 120 && !hit; attempt++)
        {
            host.PerformAttack(npc, AiSchedulerRules.Pc);
            var notices = Run(host, npc);
            Assert.IsTrue(notices.Where(n => n.Kind == AreaAiNoticeKind.Hit).All(n => n.Result!.Shots.Count == 0));
            hit = notices.Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Result?.Life is { HitPointDamage: > 0 });
        }
        Assert.IsTrue(hit);
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
    }

    // ARC-COMBAT-4970 (ledger BP3): a critical miss strikes the attacker, so the critter that stops the line of fire gets no immediate pass; an ordinary hit or miss through it still does.
    [TestMethod]
    public void A_critical_miss_through_a_blocker_gives_the_blocker_no_pass()
    {
        var (_, host, npc, _) = Open(null, bystander: true);
        var (critical, passes, selfPasses) = (0, 0, 0);
        for (var attempt = 0; attempt < 800 && (critical < 2 || passes == 0); attempt++)
        {
            var before = host.TraceOf(Entity(3))?.Struck;
            host.Hit(npc, AiSchedulerRules.Pc);
            var result = host.DrainNotices().LastOrDefault(n => n.Kind == AreaAiNoticeKind.Hit)?.Result;
            var outcome = result?.Resolution?.Outcome;
            if (outcome == AttackOutcome.CriticalMiss) { critical++; if (AreaAiHost.SelfHitReached(result)) { selfPasses++; Assert.IsNotNull(host.TraceOf(npc)?.Struck, "the self-hit reached the shooter's own pass"); } Assert.AreEqual(before, host.TraceOf(Entity(3))?.Struck, "a critical miss struck the shooter: the blocker got no pass"); }
            else if (outcome is not null && host.TraceOf(Entity(3))?.Struck is not null) passes++;
        }
        Assert.IsTrue(critical > 0, "some roll turned on the shooter: " + host.TraceOf(npc)?.Hit);
        Assert.IsTrue(passes > 0, "an ordinary hit or miss through the blocker still passes to it");
    }

    // ARC-COMBAT-4970 (F1 of the review): the pass a critical miss owes the shooter, asked while its goal step is running (from the launch callback of the real step, AttemptAttack node 2 inside StepGoal), is deferred to the
    // step's end, runs once however often it is asked, and leaves the slot empty. The result is synthetic: the session's ranged critical miss has no damage step (ARC-COMBAT-2979), a melee one is not reachable in this fixture.
    [TestMethod]
    public void A_pass_owed_to_the_shooter_inside_its_goal_step_waits_for_the_steps_end_and_runs_once()
    {
        AreaAiHost? host = null;
        string npcId = "";
        var asked = 0;
        var (inside, slotInside) = (-1, (string?)null);
        var self = new AttackDamage(DamageRecipient.Attacker, DamageByType.Zero, DamageByType.Zero, 0, 0, 0, default, false, CriticalHitEffects.None, CriticalMissEffects.None, false, DamagePrevention.None);
        var resolution = new AttackResolution(AttackRefusal.None, AttackOutcome.CriticalMiss, AttackMissCause.None, HitLocation.Torso, false, false, null, null, null, FateUse.None, true, self, []);
        var critical = new SessionAttackResult(GameSessionDisposition.Changed, GameSessionFailure.None, resolution, null, null, null, null, GameSessionFailure.None, default!);
        var scene = Open((who, _, _, _, _) =>
        {
            if (asked++ > 0) return true;
            var before = host!.PassesRun;
            host.PassAfterHit(who, AiSchedulerRules.Pc, critical);
            host.PassAfterHit(who, AiSchedulerRules.Pc, critical); // a second attack of the same tick does not double it
            (inside, slotInside) = (host.PassesRun - before, host.PendingSelfPass);
            return true;
        });
        (host, npcId) = (scene.Host, scene.Npc);
        for (var attempt = 0; attempt < 60 && asked == 0; attempt++) { host.PerformAttack(npcId, AiSchedulerRules.Pc); Run(host, npcId); }
        Assert.IsTrue(asked > 0, host.TraceOf(npcId)?.Hit);
        Assert.AreEqual((0, npcId), (inside, slotInside), "inside the step the pass waits in the slot and none ran");
        Assert.IsNull(host.PendingSelfPass, "the slot is empty after the step");
        Assert.AreEqual(1, host.PassesRun, "the pass ran once, after the step, though it was asked twice");
        // Outside any step the same ask runs at once and leaves no slot.
        host.PassAfterHit(npcId, AiSchedulerRules.Pc, critical);
        Assert.IsNull(host.PendingSelfPass);
        Assert.AreEqual(2, host.PassesRun);
    }

    [TestMethod]
    public void A_critter_in_the_line_of_fire_is_struck_instead_of_the_target()
    {
        var launched = new List<(string Shooter, string Target, SessionShot Shot, CellCoord From, CellCoord To)>();
        var (session, host, npc, _) = Open((who, target, shot, from, to) => { launched.Add((who, target, shot, from, to)); return true; }, bystander: true);
        for (var attempt = 0; attempt < 80 && launched.Count == 0; attempt++)
        {
            host.Hit(npc, AiSchedulerRules.Pc);
            host.DrainNotices();
        }
        Assert.IsTrue(launched.Count > 0, host.TraceOf(npc)?.Hit);
        Assert.AreEqual((npc, Entity(3), NpcCell, BystanderCell), (launched[0].Shooter, launched[0].Target, launched[0].From, launched[0].To),
            "the arrow is shot at the critter that stops the line, not at the hero: " + host.TraceOf(npc)?.Hit);
    }

    // ARC-COMBAT-2743 (ARC-COMBAT-1934 review, 0x4ADE00, ledger RA7, AW18, VC56): the shooter's own pixel offset starts the line of fire of an NPC's shot. One tile to the +y side of the shooter (the projection of
    // +y is (40, 20) on the screen) the line from the cell (10, 20) to the hero's cell (14, 20) runs beside the blocker on (12, 20), so the blocker no longer stops it.
    private static readonly (int X, int Y) SideStep = (40, 20);

    [TestMethod]
    public void A_shooters_offset_moves_the_line_off_the_critter_that_would_take_the_shot()
    {
        foreach (var (offset, redirected) in new (int X, int Y)?[] { null, SideStep }.Select(o => (o, o is null)))
        {
            var launched = new List<(string Target, CellCoord To)>();
            var (_, host, npc, _) = Open((_, target, _, _, to) => { launched.Add((target, to)); return true; }, bystander: true, shooterOffset: offset);
            Assert.AreEqual(offset ?? (0, 0), host.ShooterOffset(npc));
            for (var attempt = 0; attempt < 80 && launched.Count == 0; attempt++) { host.Hit(npc, AiSchedulerRules.Pc); host.DrainNotices(); }
            Assert.IsTrue(launched.Count > 0, host.TraceOf(npc)?.Hit);
            Assert.AreEqual(redirected ? Entity(3) : AiSchedulerRules.Pc, launched[0].Target,
                redirected ? "from the tile centre the critter stands on the line and takes the shot (LineOfFireStruck)" : "a line that starts one tile to the side passes it: the hero keeps the shot");
        }
    }

    [TestMethod]
    public void A_shooters_offset_moves_the_line_off_the_object_that_would_take_the_shot()
    {
        foreach (var offset in new (int X, int Y)?[] { null, SideStep })
        {
            var chest = Chest();
            var target = ChestTarget(chest);
            var onObject = new List<AreaObjectRecord>();
            var onHero = new List<string>();
            var (_, host, npc, _) = Open((who, _, _, _, _) => { onHero.Add(who); return true; }, blockerRow: chest, objectTarget: row => row.Key == chest.Key ? target : null,
                launchAtObject: (_, blocker, _, _, _) => { onObject.Add(blocker); return true; }, shooterOffset: offset);
            for (var attempt = 0; attempt < 5 && onObject.Count + onHero.Count == 0; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
            Assert.AreEqual(offset is null ? (1, 0) : (0, 1), (onObject.Count, onHero.Count), host.TraceOf(npc)?.Hit);
        }
    }

    [TestMethod]
    public void A_shooters_offset_changes_the_reach_facts_clear_line()
    {
        foreach (var offset in new (int X, int Y)?[] { null, SideStep })
        {
            var (_, host, npc, _) = Open(null, bystander: true, shooterOffset: offset);
            Assert.AreEqual(offset is not null, host.Reach(npc, AiSchedulerRules.Pc).ClearLine, offset is null ? "the critter on the line blocks the shot" : "the line beside the critter is clear");
        }
    }

    // ARC-AI-1516 (EX14, VBG5, 0x4B2870/0x4B2690 → 0x4A9650): a missile that meets an object other than its aimed target raises the attack event with the accidental bit: a same-faction
    // bystander struck by a stray arrow records no who-hit-me-last (the shielded case); one of another faction does (the accidental bit only shields one faction).
    private static void ShootAtHeroAndStrike(AreaAiHost host, GameSessionOwner session, string npc, string struck, List<SessionShot> launched)
    {
        for (var attempt = 0; attempt < 80 && launched.Count == 0; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(1, launched.Count, host.TraceOf(npc)?.Hit);
        host.DrainNotices();
        Assert.IsNull(session.QueryDanger(struck).HitBy, "no event yet");
        var landed = host.LandShot(npc, launched[0], struck);
        Assert.IsNotNull(landed, host.TraceOf(npc)?.Hit);
        // ARC-UI-5858 (SN41): the strike's notice names the launcher the shot was made with, for its hit sound, and no shot in the air.
        var strike = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Hit);
        Assert.AreEqual((WeaponOf(session, host, npc), 0), (strike.StrikeWeapon?.Entity, strike.Result!.Shots.Count));
    }

    private static string? WeaponOf(GameSessionOwner session, AreaAiHost host, string npc) =>
        host.Scene.Combat.Worn(session, npc)!.First(item => item.Slot == EquipmentSlot.Weapon).Entity;

    // ARC-UI-5858: an NPC's arrow restored from a save has no item in the session (SavedFlights keeps none), as a shot it does not name: the strike sounds with the weapon in the shooter's hand, not as bare hands.
    [TestMethod]
    public void A_shot_whose_item_the_session_does_not_name_sounds_with_the_shooters_weapon()
    {
        var (session, host, npc, _) = Open(null);
        var restored = new SessionShot(4242);
        Assert.IsNull(session.QueryShotEndScripts(restored));
        Assert.AreEqual(WeaponOf(session, host, npc), host.StrikeWeaponOfShot(npc, restored)?.Entity);
    }

    [TestMethod]
    public void A_stray_arrow_on_an_ally_records_nobody_who_hit_it()
    {
        var launched = new List<SessionShot>();
        var (session, host, npc, _) = Open((_, _, shot, _, _) => { launched.Add(shot); return true; }, bystander: true, faction: 5, bystanderOnLine: false);
        Assert.IsTrue(host.FactionSame(npc, Entity(3)));
        ShootAtHeroAndStrike(host, session, npc, Entity(3), launched);
        Assert.AreEqual("None", host.TraceOf(Entity(3))?.Event, "the event ran to the reaction step");
        Assert.IsNull(session.QueryDanger(Entity(3)).HitBy, "the accidental event between one faction writes no who-hit-me-last");
    }

    [TestMethod]
    public void A_stray_arrow_on_a_stranger_still_records_the_shooter()
    {
        var launched = new List<SessionShot>();
        var (session, host, npc, _) = Open((_, _, shot, _, _) => { launched.Add(shot); return true; }, bystander: true, faction: 0, bystanderOnLine: false);
        Assert.IsFalse(host.FactionSame(npc, Entity(3)));
        ShootAtHeroAndStrike(host, session, npc, Entity(3), launched);
        Assert.AreEqual(npc, session.QueryDanger(Entity(3)).HitBy?.Entity, "another faction: the event writes the shooter");
    }

    // ARC-COMBAT-2164 (EX15, 0x4B3170): an attack that does not fly (no LaunchShot) whose line of fire a bystander stops. Steamwoven (the default) alerts the struck bystander with the accidental bit (a stranger still records the
    // attacker) and not the aimed hero; the Original setting alerts the aimed hero, deliberately, and not the bystander.
    [TestMethod]
    public void A_redirected_attack_that_does_not_fly_alerts_the_struck_blocker_in_Steamwoven()
    {
        var (session, host, npc, _) = Open(null, bystander: true, faction: 0);
        Assert.AreEqual(RuleMode.Steamwoven, session.Rules.Mode);
        host.Hit(npc, AiSchedulerRules.Pc);
        Assert.IsTrue(host.TraceOf(npc)?.Hit?.Contains("the line of fire struck"), host.TraceOf(npc)?.Hit);
        Assert.IsNotNull(host.TraceOf(Entity(3))?.Event, "the blocker's event ran");
        Assert.AreEqual(npc, session.QueryDanger(Entity(3)).HitBy?.Entity, "accidental between strangers still records the attacker");
        Assert.IsNull(host.TraceOf(AiSchedulerRules.Pc)?.Event, "the aimed hero got no event");
    }

    [TestMethod]
    public void A_redirected_attack_that_does_not_fly_alerts_the_aimed_target_in_Original()
    {
        var (session, host, npc, _) = Open(null, bystander: true, faction: 0);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SelectRules(RuleMode.Original));
        host.Hit(npc, AiSchedulerRules.Pc);
        Assert.IsTrue(host.TraceOf(npc)?.Hit?.Contains("the line of fire struck"), host.TraceOf(npc)?.Hit);
        Assert.IsNotNull(host.TraceOf(AiSchedulerRules.Pc)?.Event, "the aimed hero's event ran");
        Assert.IsNull(host.TraceOf(Entity(3))?.Event, "the blocker that took the hit got no event");
        Assert.IsNull(session.QueryDanger(Entity(3)).HitBy, "and records nobody");
    }

    // The hero's attack that does not fly: the viewer's StrikeBlocker asks the host for the notice (the aimed NPC 0 here, the blocker NPC 3).
    [TestMethod]
    public void The_hero_s_redirected_attack_alerts_the_blocker_in_Steamwoven_and_the_aimed_target_in_Original()
    {
        var (session, host, _, _) = Open(null, bystander: true, faction: 0);
        host.HeroBlockerAttacked(Entity(0), Entity(3));
        Assert.IsNotNull(host.TraceOf(Entity(3))?.Event, "Steamwoven: the blocker");
        Assert.IsNull(host.TraceOf(Entity(0))?.Event, "Steamwoven: not the aimed one");
        Assert.IsNotNull(session.QueryDanger(Entity(3)).HitBy);

        var (original, originalHost, _, _) = Open(null, bystander: true, faction: 0);
        original.SelectRules(RuleMode.Original);
        originalHost.HeroBlockerAttacked(Entity(0), Entity(3));
        Assert.IsNotNull(originalHost.TraceOf(Entity(0))?.Event, "Original: the aimed target");
        Assert.IsNull(originalHost.TraceOf(Entity(3))?.Event, "Original: not the blocker");
        Assert.IsNull(original.QueryDanger(Entity(3)).HitBy);

        var (none, noneHost, _, _) = Open(null, bystander: true, faction: 0);
        none.SelectRules(RuleMode.Original);
        noneHost.HeroBlockerAttacked(null, Entity(3));
        Assert.IsNull(noneHost.TraceOf(Entity(3))?.Event, "Original with no critter aimed: no event");
    }

    [TestMethod]
    public void The_blocker_notice_rule_names_the_victim_by_setting()
    {
        Assert.AreEqual(("b", AttackEventFlags.Accidental), HostilityRules.RangedBlockerNotice(CombatAnomalyProfile.Steamwoven, "a", "b"));
        Assert.AreEqual(("a", AttackEventFlags.None), HostilityRules.RangedBlockerNotice(CombatAnomalyProfile.Original, "a", "b"));
        Assert.AreEqual((null, AttackEventFlags.None), HostilityRules.RangedBlockerNotice(CombatAnomalyProfile.Original, null, "b"));
    }

    // Opens a fresh scene and shoots once at the line's blocker (the bystander is the shot's target) until the shot is decided as asked; the first shot of its scene, so the bystander has no earlier event.
    private static (GameSessionOwner Session, AreaAiHost Host, string Npc, SessionShot Shot) FirstShotOnBystander(bool hit, long faction)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var launched = new List<SessionShot>();
            var (session, host, npc, _) = Open((_, _, shot, _, _) => { launched.Add(shot); return true; }, bystander: true, faction: faction);
            host.Hit(npc, AiSchedulerRules.Pc);
            if (launched.Count == 1 && session.QueryNpcShot(launched[0]) is { } facts && facts.Hit == hit) return (session, host, npc, launched[0]);
        }
        throw new AssertFailedException("no first shot decided " + (hit ? "a hit" : "a miss"));
    }

    [TestMethod]
    public void The_aimed_target_of_a_shot_at_an_ally_is_a_deliberate_event_still()
    {
        var (session, host, npc, shot) = FirstShotOnBystander(hit: true, faction: 5);
        Assert.AreEqual(npc, session.QueryDanger(Entity(3)).HitBy?.Entity, "the line's blocker is the shot's target: a shot decided a hit raises its event at the shot, deliberate (EX15)");
        host.DrainNotices();
        Assert.IsNotNull(host.LandShot(npc, shot, Entity(3)));
        Assert.AreEqual(npc, session.QueryDanger(Entity(3)).HitBy?.Entity, "the strike of the aimed target stays recorded");
    }

    // ARC-COMBAT-1930 (0x4B3170 PF1, 0x4B2870 PF5/PF6, VC28, VCG9): a flying shot sends no attack event at the shot, and one decided a miss never strikes its aimed target: the aimed critter (here the hero) is not alerted at all;
    // one decided a hit raises its event at the shot (the arrival's time is the accepted deviation A).
    [TestMethod]
    public void A_flying_shot_raises_the_event_for_its_aimed_target_only_when_decided_a_hit()
    {
        // A bow with a to-hit penalty of 200 misses (the check has a floor), a plain bow hits at this range.
        foreach (var (bonus, wantHit) in new[] { (-200L, false), (0L, true) })
        {
            var decided = 0;
            for (var attempt = 0; attempt < 60 && decided < 3; attempt++)
            {
                var launched = new List<SessionShot>();
                var (session, host, npc, _) = Open((_, _, shot, _, _) => { launched.Add(shot); return true; }, bowToHit: bonus);
                host.Hit(npc, AiSchedulerRules.Pc);
                if (launched.Count != 1 || session.QueryNpcShot(launched[0]) is not { } facts || facts.Hit != wantHit) continue;
                decided++;
                Assert.AreEqual(wantHit, host.TraceOf(AiSchedulerRules.Pc)?.Event is not null,
                    wantHit ? "a shot decided a hit raised its event at the shot (the arrival's time is deviation A)" : "a shot decided a miss never strikes the hero: no event for it");
            }
            Assert.IsTrue(decided > 0, $"a shot decided a {(wantHit ? "hit" : "miss")} was seen");
        }
    }

    // ARC-COMBAT-1140 (RA4, RH5): a container that stops the line of fire takes the NPC's shot in place of the hero: the shot is decided a hit on it without a skill roll, the viewer is asked to fly it at the blocker,
    // and the strike (the host's, as where the flight ends) damages the container while the hero is not hurt.
    [TestMethod]
    public void An_object_in_the_line_of_fire_takes_the_shot_instead_of_the_target()
    {
        var chest = Chest();
        var target = ChestTarget(chest);
        var launched = new List<(string Shooter, AreaObjectRecord Blocker, SessionShot Shot, CellCoord From, CellCoord To)>();
        var (session, host, npc, _) = Open((_, _, _, _, _) => true, blockerRow: chest, objectTarget: row => row.Key == chest.Key ? target : null,
            launchAtObject: (who, blocker, shot, from, to) => { launched.Add((who, blocker, shot, from, to)); return true; });
        var heroHp = session.QueryHeroLife()!.Status.HitPoints;
        for (var attempt = 0; attempt < 5 && launched.Count == 0; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(1, launched.Count, host.TraceOf(npc)?.Hit);
        Assert.AreEqual((npc, chest.Key, NpcCell, HeroCell), (launched[0].Shooter, launched[0].Blocker.Key, launched[0].From, launched[0].To), "the arrow flies at the hero's tile and strikes the chest where it crosses it");
        Assert.IsTrue(session.QueryNpcShot(launched[0].Shot) is { Hit: true } facts && facts.Target == target.Entity, "decided a hit on the chest without the skill roll: " + host.TraceOf(npc)?.Hit);
        Assert.AreEqual(heroHp, session.QueryHeroLife()!.Status.HitPoints, "the hero is not struck");
        Assert.AreEqual(0, session.QueryObject(target.Object!).Damage, "the damage waits for the strike");

        var landed = host.LandShotOnObject(npc, launched[0].Shot, target, wall: false);
        Assert.IsTrue(landed is { Object.Damage: > 0 }, "the chest took the carried hit: " + host.TraceOf(npc)?.Hit);
        Assert.IsTrue(session.QueryObject(target.Object!).Damage > 0);
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
        Assert.AreEqual(heroHp, session.QueryHeroLife()!.Status.HitPoints);
    }

    // The host program of a strike: the session, its AI host and the map's objects; every other ask answers the default.
    public class StrikeLive : System.Reflection.DispatchProxy
    {
        internal GameSessionOwner Session = null!;
        internal AreaAiHost Ai = null!;
        internal AreaObjectTargets? Objects;
        internal readonly List<SessionObjectAttackResult> Struck = [];
        internal readonly List<AreaStrikeWeapon?> Weapons = [];
        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args)
        {
            if (method!.Name == "NpcObjectHit") { Struck.Add((SessionObjectAttackResult)args![3]!); Weapons.Add((AreaStrikeWeapon?)args[4]); }
            return method.Name switch
            {
                "get_Session" => Session, "get_Ai" or "get_AiBuilt" => Ai, "get_ObjectTargets" => Objects, "get_Map" => 1,
                _ => method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null,
            };
        }
    }

    // ARC-MAGIC-5736 (PF17), Original: an archer's second arrow strikes the scenery the first one broke and switched off; the map's objects name it no more, the arrow still does.
    [TestMethod]
    public void The_second_arrow_of_an_npc_strikes_a_scenery_the_first_switched_off()
    {
        var row = Chest() with { Type = 3 };
        var entity = AreaUseScriptHost.EntityId(row);
        var target = new AreaObjectAttackTarget(entity, row, DamageableObjectKind.Scenery,
            new SessionObjectTarget(new SessionMapId(1), entity, new SessionObjectBaseline { Kind = DamageableObjectKind.Scenery, Points = 1, Respawning = true, RespawnDelay = 10 }), null, null, null);
        var launched = new List<SessionShot>();
        var (session, host, npc, _) = Open((_, _, _, _, _) => true, blockerRow: row, objectTarget: r => r.Key == row.Key ? target : null, launchAtObject: (_, _, shot, _, _) => { launched.Add(shot); return true; });
        session.SelectRules(RuleMode.Original);
        for (var attempt = 0; attempt < 10 && launched.Count < 2; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(2, launched.Count, host.TraceOf(npc)?.Hit);
        var program = System.Reflection.DispatchProxy.Create<IProjectileLive, StrikeLive>();
        var live = (StrikeLive)(object)program;
        (live.Session, live.Ai) = (session, host);
        var flights = new AreaProjectileFlights(program);
        foreach (var shot in launched)
        {
            flights.Strike(new()
            {
                Shot = shot, Owner = session, Map = 1, Target = row, Object = target, Shooter = Npc(0, null, 0, 0x20000000, null), Destination = HeroCell, Art = null,
                Flight = ProjectileRules.Launch(NpcCell, HeroCell)!, State = new(true, false, 100),
            }, ProjectileStrikeKind.Target, row);
            Assert.AreEqual(SessionObjectCondition.Off, session.QueryObject(target.Object!).Condition);
            // The synthetic row has no combat fields, so the map's objects come in only now, when they name the scenery no more.
            live.Objects = new(1, [row], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
            Assert.IsNull(live.Objects.Target(session, row.Key));
        }
        CollectionAssert.AreEqual(new[] { ObjectBreak.SceneryRespawns, ObjectBreak.SceneryRespawns }, live.Struck.Select(r => r.Object!.Break).ToArray());
        Assert.IsTrue(live.Weapons.All(weapon => weapon?.Entity == WeaponOf(session, host, npc)), "ARC-UI-5858: both arrows sound as the bow's hit");
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
    }

    // ARC-COMBAT-2538 (RH5): a wall that stops the line of fire is struck without a roll and offers the weapon's hit scripts and its own taking-damage script, named by the wall's row, as the hero's strike on a wall does; the
    // arrow's strike (LandShotOnObject with the wall's row) offers them once more, at the landing, and a wall takes nothing whatever the script answers.
    [TestMethod]
    public void A_wall_in_the_line_of_fire_is_offered_the_hit_scripts_and_the_taking_damage_script()
    {
        var wall = Wall();
        var wallEntity = AreaUseScriptHost.EntityId(wall);
        var hits = new List<(string Attacker, string Victim, SessionHitScriptEvent Hit)>();
        var asked = new List<(string Victim, string? Attacker)>();
        var launched = new List<SessionShot>();
        var (session, host, npc, _) = Open((_, _, _, _, _) => true, blockerRow: wall, objectTarget: _ => null, launchAtObject: (_, _, shot, _, _) => { launched.Add(shot); return true; },
            hitScripts: (attacker, victim, hit) => hits.Add((attacker, victim, hit)), takingDamage: (victim, attacker) => { asked.Add((victim, attacker)); return false; });
        for (var attempt = 0; attempt < 5 && launched.Count == 0; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(1, launched.Count, host.TraceOf(npc)?.Hit);
        Assert.AreEqual(0, hits.Count + asked.Count, "a shot that flies asks at its strike");

        var landed = host.LandShotOnObject(npc, launched[0], null, wall: true, wallRow: wall);
        Assert.AreEqual(DamagePrevention.Wall, landed?.Resolution?.Damage?.Prevented, host.TraceOf(npc)?.Hit);
        Assert.AreEqual(1, hits.Count);
        Assert.AreEqual((npc, wallEntity), (hits[0].Attacker, hits[0].Victim));
        Assert.IsTrue(hits[0].Hit.Projectile);
        Assert.AreEqual(1, asked.Count);
        Assert.AreEqual((wallEntity, (string?)npc), asked[0]);
        Assert.IsFalse(landed!.Vetoed, "a wall takes nothing whatever the script says");
    }

    [TestMethod]
    public void A_wall_struck_at_once_is_offered_the_scripts_and_a_wall_with_no_row_none()
    {
        var wall = Wall();
        var hits = new List<string>();
        var asked = new List<string>();
        var (_, host, npc, _) = Open((_, _, _, _, _) => true, blockerRow: wall, objectTarget: _ => null, hitScripts: (_, victim, _) => hits.Add(victim), takingDamage: (victim, _) => { asked.Add(victim); return true; });
        for (var attempt = 0; attempt < 5 && hits.Count == 0; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual((1, 1), (hits.Count, asked.Count), host.TraceOf(npc)?.Hit);
        Assert.AreEqual((AreaUseScriptHost.EntityId(wall), AreaUseScriptHost.EntityId(wall)), (hits[0], asked[0]));
    }

    [TestMethod]
    public void A_shot_at_an_object_the_viewer_cannot_fly_strikes_it_at_once()
    {
        var chest = Chest();
        var target = ChestTarget(chest);
        var struck = new List<(string Shooter, AreaObjectRecord Row, AreaObjectAttackTarget? Target, SessionObjectAttackResult Result)>();
        var weapons = new List<string?>();
        var (session, host, npc, _) = Open((_, _, _, _, _) => true, blockerRow: chest, objectTarget: row => row.Key == chest.Key ? target : null,
            launchAtObject: (_, _, _, _, _) => false, struck: (who, row, info, result, weapon) => { weapons.Add(weapon?.Entity); struck.Add((who, row, info, result)); });
        for (var attempt = 0; attempt < 5 && struck.Count == 0; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(1, struck.Count, host.TraceOf(npc)?.Hit);
        Assert.AreEqual(WeaponOf(session, host, npc), weapons.Single(), "ARC-UI-5858: the launcher sounds");
        Assert.AreEqual((npc, chest.Key, target.Entity), (struck[0].Shooter, struck[0].Row.Key, struck[0].Target!.Entity));
        Assert.IsTrue(struck[0].Result.Object is { Damage: > 0 }, "it landed on the chest");
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
    }

    [TestMethod]
    public void Without_an_object_hook_or_for_an_item_the_target_keeps_the_shot()
    {
        var chest = Chest();
        var launched = new List<string>();
        var (_, host, npc, _) = Open((_, target, _, _, _) => { launched.Add(target); return true; }, blockerRow: chest);
        for (var attempt = 0; attempt < 5 && launched.Count == 0; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        CollectionAssert.AreEqual(new[] { AiSchedulerRules.Pc }, launched, "no object hook: the shot goes at the hero, whose check the blocked line fails");

        launched.Clear();
        var (_, host2, npc2, _) = Open((_, target, _, _, _) => { launched.Add(target); return true; }, blockerRow: chest, objectTarget: _ => null);
        for (var attempt = 0; attempt < 5 && launched.Count == 0; attempt++) host2.Hit(npc2, AiSchedulerRules.Pc);
        CollectionAssert.AreEqual(new[] { AiSchedulerRules.Pc }, launched, "an object the session does not damage keeps the shot at the target");
    }

    // ARC-AI-1139 (0x4B3170 → 0x4ADFF0): a companion's bow shot the ammunition check refuses (no arrows in its pack) marks it LOOK_FOR_AMMO, LOOK_FOR_WEAPON and CHECK_WEAPON; one that is no companion
    // spends no ammunition, is never refused and is marked with nothing.
    private const DangerFlags EmptyBowBits = DangerFlags.LookForAmmo | DangerFlags.LookForWeapon | DangerFlags.CheckWeapon;

    [TestMethod]
    public void A_companions_shot_without_arrows_marks_it_as_needing_ammunition_a_weapon_and_a_weapon_check()
    {
        var (session, host, npc, _) = Open(null);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        Assert.AreEqual(DangerFlags.None, session.QueryDanger(npc).Flags & EmptyBowBits);
        host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(EmptyBowBits, session.QueryDanger(npc).Flags & EmptyBowBits, host.TraceOf(npc)?.Hit);
        var notice = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Hit);
        Assert.AreEqual(AttackRefusal.OutOfAmmunition, notice.Result!.Resolution!.Refusal);
    }

    // The event of an attack that does not fly turns an idle victim before the damage, but comes after the ammunition check (0x4B3170, 0x4B65D0): a shot refused for want of arrows turns nobody.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Only_a_shot_that_is_made_turns_its_victim_before_the_damage(bool short_)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var (session, host, npc, _) = Open(null, bystander: true, bystanderOnLine: false, bowMissile: -1);
            var victim = Entity(3);
            if (short_) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
            var (from, to) = (host.Tile(victim)!.Value, host.Tile(npc)!.Value);
            host.Movers.Face(victim, host.Scene.Npcs.Single(n => n.Entity == victim).Row.Key, from, new(2 * from.X - to.X, 2 * from.Y - to.Y));
            var away = host.FacingOf(victim);
            var toward = AreaCombatHost.Facing(from, to);
            Assert.AreNotEqual(away, toward);
            var target = host.Scene.Combat.Critter(victim)!.Target;
            var left = session.QueryLife(target).View!.Status.HitPoints;
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, target, new LifeDamage { HitPoints = left - 1 }).Disposition);
            for (var spent = 0; spent < attempt; spent++) session.Roll("test.spend", 1, 100);
            host.Hit(npc, victim);
            var result = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Hit).Result!;
            if (short_)
            {
                Assert.AreEqual(AttackRefusal.OutOfAmmunition, result.Resolution!.Refusal);
                Assert.AreEqual(away, host.FacingOf(victim));
                return;
            }
            Assert.AreEqual(AttackRefusal.None, result.Resolution!.Refusal);
            if (!session.QueryNpcDeadByLife(victim)) continue;
            Assert.AreEqual(toward, host.FacingOf(victim), "felled, it lies facing the shooter");
            return;
        }
        Assert.Fail("no killing shot within the bounded run");
    }

    // ARC-COMBAT-2710: a refused ordinary attack gives exactly one AmmunitionRefused notice (the viewer's out-of-ammunition sound), after the hit's own notice; a served one gives none.
    [TestMethod]
    public void A_refused_ordinary_attack_notices_the_ammunition_refusal_once()
    {
        var (session, host, npc, _) = Open(null);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        host.Hit(npc, AiSchedulerRules.Pc);
        var notices = host.DrainNotices();
        Assert.AreEqual(1, notices.Count(n => n.Kind == AreaAiNoticeKind.AmmunitionRefused));
        Assert.AreEqual(npc, notices.Single(n => n.Kind == AreaAiNoticeKind.AmmunitionRefused).Npc);
    }

    [TestMethod]
    public void An_npc_without_a_pc_leader_is_never_marked_as_needing_ammunition()
    {
        var (session, host, npc, _) = Open((_, _, _, _, _) => false);
        for (var attempt = 0; attempt < 10; attempt++) host.Hit(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(DangerFlags.None, session.QueryDanger(npc).Flags & EmptyBowBits);
    }

    // ARC-AI-1139 (0x4A8570 → 0x465170): the host's part of the gate's weapon re-wield (the gate itself, its bit clearing and the order of its steps are the scheduler's, SchedulerRulesTests and AiSchedulerTests): the
    // empty bow of the marked companion goes to the pack (no arrows are carried), so no weapon is worn.
    [TestMethod]
    public void The_hosts_rewield_takes_the_empty_bow_of_a_marked_companion_off()
    {
        var (session, host, npc, bow) = Open(null);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        host.Hit(npc, AiSchedulerRules.Pc);
        host.DrainNotices();
        Assert.AreEqual(EmptyBowBits, session.QueryDanger(npc).Flags & EmptyBowBits);
        Assert.IsNull(session.QueryNpcWorn(npc), "the map data's inventory location wields the bow");
        host.ReWield(npc, allSlots: false);
        Assert.AreEqual(0, session.QueryNpcWorn(npc)!.Worn.Count, host.TraceOf(npc)?.Item);
        Assert.AreEqual(-1, session.QueryHolderItems(npc)!.Single(item => item.Entity == bow).Facts.InventoryLocation, "the bow went to the pack");
    }

    // ARC-AI-5508 (0x4C60C0): the host's combat values of a levelled follower come from its saved sheet, as the session's own attack reads them: apprentice in bow, which it was not as a recruit, makes the bow (speed 10) 5 faster,
    // so its attack costs 3 action points instead of 5.
    [TestMethod]
    public void A_levelled_followers_attack_cost_reads_the_training_of_its_saved_sheet()
    {
        var (session, host, npc, _) = Open(null);
        Assert.AreEqual(TurnBasedRules.AttackCost(10), host.AttackCost(npc), "the recruit has no training");
        var skills = new int[12];
        skills[(int)Arcanum.Simulation.Skills.Skill.Bow] = 5 | 1 << 6;
        var sheet = new AdvancementSheet(CharacterRace.Human, false, [20, 20, 20, 20, 20, 20, 20, 20], 0, 0, 9, 0, [.. skills], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 0, 0, 0);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.ForNpc(new SessionNpcAdvancement(npc, sheet, 0)), 5).Disposition);
        Assert.AreEqual(TurnBasedRules.AttackCost(15), host.AttackCost(npc));
        Assert.AreNotEqual(TurnBasedRules.AttackCost(10), TurnBasedRules.AttackCost(15));
    }

    // ARC-RENDER-1485 (0x465020): the weapon part the NPC's body shows follows what it wields. In combat mode it shows its bow (use-art subtype 4 here); the re-wield that takes the empty bow off shows bare hands (1), and the
    // viewer is told (the Rewield notice) so it draws the body again. A re-wield that changes nothing tells nothing.
    [TestMethod]
    public void The_hosts_rewield_changes_the_weapon_the_body_shows_and_tells_the_viewer()
    {
        var (session, host, npc, _) = Open(null, bowUseArt: 0x60000000 | 4 << 6);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetCombatMode(session.Version, SessionCombatant.Critter(npc), true, new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } }).Disposition);
        Assert.AreEqual((4, 0), host.ShownWeapon(npc), "it shows the bow it wields");
        host.Hit(npc, AiSchedulerRules.Pc);
        host.DrainNotices();
        host.ReWield(npc, allSlots: false);
        Assert.AreEqual((WeaponArtRules.Unarmed, 0), host.ShownWeapon(npc), "the empty bow is in the pack: bare hands");
        Assert.AreEqual(1, host.DrainNotices().Count(n => n.Kind == AreaAiNoticeKind.Rewield && n.Npc == npc));
        host.ReWield(npc, allSlots: false);
        Assert.IsFalse(host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Rewield), "nothing changed, nothing told");
    }

    // ARC-RENDER-3610 (WA11): a monster (class 12) and a unique NPC (13) art show the wielded weapon as a critter's does (4 here); an art
    // of another class has no weapon part.
    [TestMethod]
    [DataRow(0x20000000L, 4)]
    [DataRow(0xC1800000L, 4)]
    [DataRow(0xD0000000L, 4)]
    [DataRow(0x30000000L, 0)]
    public void A_monster_and_a_unique_npc_show_their_weapon_as_a_critter_does(long art, int weapon)
    {
        var (session, host, npc, _) = Open(null, bowUseArt: 0x60000000 | 4 << 6, npcArt: art);
        Assert.AreEqual((0, 0), host.ShownWeapon(npc), "none out of combat mode");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetCombatMode(session.Version, SessionCombatant.Critter(npc), true, new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } }).Disposition);
        Assert.AreEqual((weapon, 0), host.ShownWeapon(npc));
    }

    // ARC-WORLD-4179 (AC2): the gate's re-wield (CHECK_WIELD and CHECK_WEAPON both call ReWield; the gate's own steps and the flag clearing are the scheduler's, SchedulerRulesTests) of a companion whose
    // list is on its home map's seed, outside the shown window, finds its wielder: no refusal line, and the empty bow goes to the pack as it does in the shown window.
    [TestMethod]
    public void The_gates_rewield_of_a_follower_outside_the_shown_window_is_not_refused()
    {
        var (session, host, npc, bow) = Open(null, npcHome2: true);
        var lines = new List<string>();
        host.Log = lines.Add;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        host.ReWield(npc, allSlots: true);
        host.ReWield(npc, allSlots: false);
        Assert.AreEqual(0, lines.Count, string.Join("; ", lines));
        Assert.IsTrue(host.TraceOf(npc)!.Item!.StartsWith("rewield weapon ", StringComparison.Ordinal), host.TraceOf(npc)?.Item);
        Assert.IsNotNull(session.QueryNpcWorn(npc), "the follower was dressed from its home map's list");
    }

    // ARC-WORLD-4179 (AC1): a refused re-wield (no wielder for the NPC) prints one line with the NPC and the failure.
    [TestMethod]
    public void A_refused_rewield_prints_one_line_with_the_npc_and_the_failure()
    {
        var (_, host, _, _) = Open(null);
        var lines = new List<string>();
        host.Log = lines.Add;
        host.ReWield(Entity(9), allSlots: true);
        var line = lines.Single();
        StringAssert.Contains(line, Entity(9));
        StringAssert.Contains(line, "failure=");
    }

    [TestMethod]
    public void The_hosts_item_search_clears_each_look_for_bit_and_starts_no_pickup_and_a_full_rewield_is_traced()
    {
        var (session, host, npc, _) = Open(null);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForAmmo | DangerFlags.LookForArmor).Disposition);
        Assert.IsFalse(host.SearchItems(npc));
        Assert.AreEqual(DangerFlags.None, session.QueryDanger(npc).Flags & (DangerFlags.LookForAmmo | DangerFlags.LookForWeapon | DangerFlags.LookForArmor));
        host.ReWield(npc, allSlots: true);
        Assert.IsTrue(host.TraceOf(npc)!.Item!.StartsWith("rewield all "), host.TraceOf(npc)?.Item);
    }

    // ARC-AI-1309: the item search's ground. A loose weapon is a bow-shaped row (type 5) with the item flags and worth the search reads (fields 36 and 40) lying at a cell of the seed.
    internal static (AreaObjectRecord Row, SessionSeedItem Seed) Loose(int index, CellCoord at, uint flags = 0, int worth = 1, SessionItemType type = SessionItemType.Weapon, int weight = 3, int[]? scripts = null)
    {
        return (Item(index, 0, flags, weight, worth, -1), new SessionSeedItem(Entity(index), new(BowKind with { Type = type, Prototype = BowPrototype + index }, weight, 0, -1, type == SessionItemType.Ammo ? 5 : null, scripts ?? []) { AmmoType = type == SessionItemType.Ammo ? 0 : null }, at));
    }

    // ARC-AI-1486: a junk pile of the map's data (a container row of prototype 3043, as the Crash Site cave's) and the item it holds (a bow-shaped weapon with no cell of its own).
    private static AreaObjectRecord PileRow(int index, CellCoord at) => new(Key(index), 0, 2, SessionObjectFacts.JunkPilePrototypeFile, "p", "p", "r", "s", AreaScope.Core, null, at.X, at.Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x20000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 2),
            Array(30), Empty(31), Field(36, 0), Field(38, 0),
        ], true, true, true);

    private static (AreaObjectRecord Row, SessionSeedItem Seed) PileItem(int index, uint flags = 0) =>
        (Item(index, 0, flags, 3, 1, -1), new SessionSeedItem(Entity(index), new(BowKind with { Prototype = BowPrototype + index }, 3, 0, -1, null, []), null));

    private static readonly DangerFlags Looking = DangerFlags.LookForAmmo | DangerFlags.LookForWeapon | DangerFlags.LookForArmor;

    [TestMethod]
    public void The_hosts_ground_lists_the_loose_items_of_the_kind_in_the_square_with_their_distances_and_tests()
    {
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20)), Loose(3, new(11, 21)), Loose(4, new(40, 20)), Loose(5, new(12, 20), type: SessionItemType.Armor),
            Loose(6, new(10, 22), flags: 0x80000), Loose(7, new(10, 23), worth: 0), Loose(8, new(9, 20), flags: 0x10)]);
        var weapons = host.LooseItems(npc, AiGroundKind.Weapon, 10).ToDictionary(item => item.Id);
        CollectionAssert.AreEquivalent(new[] { Entity(2), Entity(3), Entity(6), Entity(7), Entity(8) }, weapons.Keys.ToArray(), "the armour and the far item are not in the weapon query");
        Assert.AreEqual((3L, 1L), (weapons[Entity(2)].Distance, weapons[Entity(3)].Distance));
        Assert.IsTrue(weapons[Entity(6)].NoNpcPickup && weapons[Entity(7)].Worthless && weapons[Entity(8)].NoDisplay);
        Assert.IsFalse(weapons[Entity(3)].NoDisplay || weapons[Entity(3)].NoNpcPickup || weapons[Entity(3)].Worthless || weapons[Entity(3)].CannotTake);
        CollectionAssert.AreEqual(new[] { Entity(5) }, host.LooseItems(npc, AiGroundKind.Armor, 10).Select(item => item.Id).ToArray());
        CollectionAssert.AreEquivalent(new[] { Entity(3), Entity(8) }, host.LooseItems(npc, AiGroundKind.Weapon, 1).Select(item => item.Id).ToArray(), "a square of half-size 1");
        Assert.AreEqual(0, host.JunkPiles(npc, 10).Count);
        Assert.IsNull(host.FirstInPile("junk:1", AiGroundKind.Weapon));
    }

    [TestMethod]
    public void An_item_too_heavy_for_the_npc_is_one_it_cannot_take()
    {
        var (_, host, npc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 100000)]);
        Assert.IsTrue(host.LooseItems(npc, AiGroundKind.Weapon, 10).Single().CannotTake);
    }

    // ARC-AI-1654 (the room test of 0x466510, 0x4664C0): an NPC whose 10 x 12 grid has no free place for the item's size cannot take it, whatever the weight; a stack it joins needs none.
    [TestMethod]
    public void An_item_that_finds_no_room_in_the_npcs_grid_is_one_it_cannot_take()
    {
        var (_, full, fullNpc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 1)], slabRows: [4, 4, 4]);
        Assert.IsTrue(full.LooseItems(fullNpc, AiGroundKind.Weapon, 10).Single().CannotTake, "twelve rows taken: no place for a 1 x 1 weapon");
        var (_, spare, spareNpc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 1)], slabRows: [4, 4, 3]);
        Assert.IsFalse(spare.LooseItems(spareNpc, AiGroundKind.Weapon, 10).Single().CannotTake, "a row of ten cells is left");
        var (_, carried, carriedNpc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 1)], slabRows: [4, 4, 4], npcHome2: true);
        Assert.IsTrue(carried.LooseItems(carriedNpc, AiGroundKind.Weapon, 10).Single().CannotTake, "a companion's list on its home map's seed is as full");
    }

    [TestMethod]
    public void An_npc_with_a_full_grid_does_not_start_or_finish_a_pickup_it_has_no_room_for()
    {
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 1)], slabRows: [4, 4, 4]);
        Assert.IsTrue(host.LooseItems(npc, AiGroundKind.Weapon, 10).Single().CannotTake);
        host.PickUp(npc, Entity(2));
        Assert.IsFalse(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(2)), "the refused pickup leaves the item on the ground");
        Assert.IsNotNull(session.QueryGroundItem(Entity(2)));
    }

    // ARC-AI-1486: a companion carried from another map lists on its home map's seed, which the shown map's view does not show; its carried weight still counts (0x466510 totals the holder's own list).
    [TestMethod]
    public void The_weight_of_a_listed_npc_counts_when_its_list_is_on_another_maps_seed()
    {
        var (_, shown, shownNpc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 1)], bowWeight: 100000);
        Assert.IsTrue(shown.LooseItems(shownNpc, AiGroundKind.Weapon, 10).Single().CannotTake, "control: the shown map's own NPC, overloaded by its bow");
        var (_, carried, carriedNpc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 1)], bowWeight: 100000, npcHome2: true);
        Assert.IsTrue(carried.LooseItems(carriedNpc, AiGroundKind.Weapon, 10).Single().CannotTake, "its list is on map 2's seed");
        var (_, light, lightNpc, _) = Open(null, ground: [Loose(2, new(11, 20), weight: 1)], npcHome2: true);
        Assert.IsFalse(light.LooseItems(lightNpc, AiGroundKind.Weapon, 10).Single().CannotTake, "a light list leaves room for it");
    }

    // ARC-AI-1486 (0x5E8800 lowered by an open loot window on a container, 0x5727B0 → 0x468190): no NPC starts a pickup while it is open, and one starts again once it closes.
    [TestMethod]
    public void No_npc_starts_a_pickup_while_a_loot_window_is_open_on_a_container()
    {
        var open = true;
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20))], lootWindowOpen: () => open);
        Assert.IsFalse(host.NpcPickupsOn);
        Assert.IsFalse(host.StartPickup(npc, Entity(2)), "the starter reads the switch");
        Assert.IsNull(host.RunOf(npc));
        open = false;
        Assert.IsTrue(host.NpcPickupsOn);
        Assert.IsTrue(host.StartPickup(npc, Entity(2)));
        Assert.AreEqual(Arcanum.Simulation.Goals.GoalType.PickupItem, host.RunOf(npc)!.Bottom.Goal);
    }

    // ARC-AI-1486: the map's own junk piles (containers of prototype 3043 named 3023) are searched as the session's are; the item leaves its container and the emptied pile dissolves at once (JP5).
    [TestMethod]
    public void The_search_reads_a_junk_pile_of_the_maps_data_and_passes_it_over_when_its_first_item_is_not_pickable()
    {
        var (session, host, npc, _) = Open(null, mapPile: (9, new(12, 22), [PileItem(10, flags: 0x80000), PileItem(11), PileItem(12)]));
        CollectionAssert.AreEqual(new[] { Entity(9) }, host.JunkPiles(npc, 10).ToArray());
        Assert.AreEqual(0, host.JunkPiles(npc, 1).Count, "a square of half-size 1 does not reach it");
        Assert.IsTrue(host.FirstInPile(Entity(9), AiGroundKind.Weapon) is { NoNpcPickup: true } first && first.Id == Entity(10), "the first weapon of the container's list");
        Assert.IsNull(host.FirstInPile(Entity(9), AiGroundKind.Armor));
        Assert.IsNull(host.FirstInPile(Entity(1), AiGroundKind.Weapon), "an item row is no pile");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        // The first item of the pile is NO_NPC_PICKUP: the search passes the pile over (SP21), no pickup starts.
        Assert.IsFalse(host.SearchItems(npc));
        Assert.IsNull(host.RunOf(npc));
    }

    [TestMethod]
    public void An_npc_takes_the_first_item_of_a_junk_pile_of_the_maps_data_and_a_pile_left_with_one_item_drops_it()
    {
        var (session, host, npc, _) = Open(null, mapPile: (9, new(12, 22), [PileItem(10), PileItem(11)]));
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        Assert.IsTrue(host.SearchItems(npc), host.TraceOf(npc)?.Item);
        Assert.AreEqual((Arcanum.Simulation.Goals.GoalType.PickupItem, Entity(10)), (host.RunOf(npc)!.Bottom.Goal, host.RunOf(npc)!.Bottom.Item));
        var notices = Run(host, npc);
        Assert.IsNull(host.RunOf(npc), host.TraceOf(npc)?.Item);
        Assert.IsTrue(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(10)), $"{host.TraceOf(npc)?.Item} {host.TraceOf(npc)?.Perform}");
        Assert.AreEqual(Entity(10), notices.Single(n => n.Kind == AreaAiNoticeKind.PickUp).Item);
        Assert.AreEqual(SessionObjectCondition.Destroyed, session.QueryObjectCondition(new(1), Entity(9), DamageableObjectKind.Container), "the removal checks the container: one item left, it goes");
        Assert.AreEqual((Entity(11), new CellCoord(12, 22)), session.QueryMapInventory(new SessionMapId(1))!.Ground.Select(g => (g.Item.Entity, g.Cell)).Single());
        Assert.AreEqual(0, host.JunkPiles(npc, 10).Count, "the pile is gone");
    }

    [TestMethod]
    public void An_open_container_window_stops_the_pile_pickup_and_fails_one_already_under_way_before_anything_moves()
    {
        var open = false;
        var (session, host, npc, _) = Open(null, mapPile: (9, new(12, 22), [PileItem(10)]), lootWindowOpen: () => open);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        open = true;
        Assert.IsFalse(host.SearchItems(npc), "the open window (0x460C20) stops the search at its start");
        Assert.IsNull(host.RunOf(npc));
        open = false;
        Assert.IsTrue(session.QueryDanger(npc).Flags.HasFlag(DangerFlags.LookForWeapon), "the open window (0x460C20) stops the search before it clears a bit");
        Assert.IsTrue(host.SearchItems(npc));
        open = true;
        var notices = Run(host, npc);
        Assert.IsNull(host.RunOf(npc), "the run ended");
        Assert.AreEqual("pickup " + Entity(10) + ": loot window open", host.TraceOf(npc)?.Item);
        Assert.IsFalse(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(10)), "the goal's end reads the switch (0x42AA70): the item stays in its pile");
        Assert.AreEqual(0, notices.Count(n => n.Kind == AreaAiNoticeKind.PickUp));
        Assert.AreEqual(SessionObjectCondition.Whole, session.QueryObjectCondition(new(1), Entity(9), DamageableObjectKind.Container));
        Assert.AreEqual(Entity(10), session.QueryHolderItems(Entity(9))!.Single().Entity);
        open = false;
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        Assert.IsTrue(host.SearchItems(npc), "once the window closes the search starts it again");
    }

    [TestMethod]
    public void The_marked_npc_walks_to_the_nearest_loose_weapon_picks_it_up_and_the_ground_loses_it()
    {
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20)), Loose(3, new(11, 21)), Loose(4, new(11, 20), flags: 0x80000)]);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, Looking).Disposition);
        Assert.IsTrue(host.SearchItems(npc), host.TraceOf(npc)?.Item);
        Assert.AreEqual(DangerFlags.LookForArmor, session.QueryDanger(npc).Flags & Looking, "the weapon and ammunition bits are cleared before their searches; the pickup ends the step and the armour bit stays");
        Assert.AreEqual((Arcanum.Simulation.Goals.GoalType.PickupItem, Entity(3)), (host.RunOf(npc)!.Bottom.Goal, host.RunOf(npc)!.Bottom.Item), "the nearest one that is not NO_NPC_PICKUP");
        var notices = Run(host, npc);
        Assert.IsNull(host.RunOf(npc), host.TraceOf(npc)?.Item);
        Assert.IsTrue(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(3)), $"{host.TraceOf(npc)?.Item} reason={host.TraceOf(npc)?.Reason} step={host.TraceOf(npc)?.Step} perform={host.TraceOf(npc)?.Perform}");
        var ground = session.QueryMapInventory(new SessionMapId(1))!.Ground.Select(g => g.Item.Entity).ToArray();
        CollectionAssert.AreEquivalent(new[] { Entity(2), Entity(4) }, ground);
        Assert.AreEqual(Entity(3), notices.Single(n => n.Kind == AreaAiNoticeKind.PickUp).Item);
        Assert.IsTrue(session.QueryDanger(npc).Flags.HasFlag(DangerFlags.CheckWield), "the insert asks for a re-wield");
    }

    // ARC-AI-4024 (0x4AC5C7, 0x4A8F90 with mask 0x7FE0): the non-combat perform's 1 in 100 pickup takes a generic item the three-kind search never asks for, with no look-for bit set; a loose
    // generic item, a pile's first item and the sleeping NPC's refusal.
    [TestMethod]
    public void The_roll_of_the_non_combat_perform_picks_up_a_loose_item_of_any_type_one_time_in_a_hundred()
    {
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20), type: SessionItemType.Generic)]);
        Assert.IsFalse(host.SearchItems(npc), "the three kinds never take a generic item");
        var rolls = 0;
        while (host.RunOf(npc) is null && rolls < 3000) { host.RollAnyItemPickup(npc); rolls++; }
        Assert.IsNotNull(host.RunOf(npc), $"no pickup in {rolls} rolls");
        Assert.IsTrue(rolls > 1, "a hit is the rare roll");
        Assert.AreEqual((Arcanum.Simulation.Goals.GoalType.PickupItem, Entity(2)), (host.RunOf(npc)!.Bottom.Goal, host.RunOf(npc)!.Bottom.Item));
        Run(host, npc);
        Assert.IsTrue(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(2)));
    }

    // The roll is the perform's tail (after the follow or the routine was applied), so its pickup run is the one left, for a companion and for a leaderless NPC.
    [TestMethod]
    public void The_perform_ends_with_the_roll_and_its_pickup_run_survives_the_follow_start()
    {
        foreach (var companion in new[] { false, true })
        {
            var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20), type: SessionItemType.Generic)]);
            if (companion) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
            var performs = 0;
            while (host.RunOf(npc)?.Bottom.Goal != Arcanum.Simulation.Goals.GoalType.PickupItem && performs < 3000) { host.Perform(npc); performs++; }
            Assert.AreEqual((Arcanum.Simulation.Goals.GoalType.PickupItem, Entity(2)), (host.RunOf(npc)?.Bottom.Goal, host.RunOf(npc)?.Bottom.Item), $"companion={companion} performs={performs}");
        }
    }

    [TestMethod]
    public void The_roll_of_the_non_combat_perform_takes_a_junk_piles_first_item_of_any_type()
    {
        var (session, host, npc, _) = Open(null, mapPile: (9, new(12, 22), [PileItem(10), PileItem(11)]));
        var rolls = 0;
        while (host.RunOf(npc) is null && rolls < 3000) { host.RollAnyItemPickup(npc); rolls++; }
        Assert.IsNotNull(host.RunOf(npc), $"no pickup in {rolls} rolls");
        Assert.AreEqual(Entity(10), host.RunOf(npc)!.Bottom.Item, "the first item of the pile");
        Run(host, npc);
        Assert.IsTrue(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(10)));
    }

    // ARC-AI-1655 (0x466640 end, 0x461810): the item's insert-item script (21) runs when the NPC picks the item up, with the NPC as the triggerer; its printed line goes out in the pickup notice, and an item with a script is
    // refused while the scene has no item script host.
    [TestMethod]
    public void An_item_with_an_insert_item_script_runs_it_at_the_npcs_pickup_and_the_notice_carries_its_line()
    {
        var scripts = new PickupScripts();
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20), scripts: [SessionScriptPoint.InsertItem])], itemScripts: scripts);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        Assert.IsTrue(host.SearchItems(npc), host.TraceOf(npc)?.Item);
        var notices = Run(host, npc);
        Assert.IsTrue(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(2)), host.TraceOf(npc)?.Item);
        var picked = notices.Single(n => n.Kind == AreaAiNoticeKind.PickUp);
        CollectionAssert.AreEqual(new[] { new SessionScriptMessage(PickupScripts.ScriptNumber, 1, 6, "It hums.") }, picked.Messages.ToArray());
        CollectionAssert.Contains(scripts.Asked, "npc line");

        var (blocked, noHost, blockedNpc, _) = Open(null, ground: [Loose(2, new(13, 20), scripts: [SessionScriptPoint.InsertItem])]);
        Assert.AreEqual(GameSessionDisposition.Changed, blocked.SetAiSupportBits(blocked.Version, blockedNpc, DangerFlags.LookForWeapon).Disposition);
        noHost.SearchItems(blockedNpc);
        Run(noHost, blockedNpc);
        Assert.IsFalse(blocked.QueryHolderItems(blockedNpc)!.Any(item => item.Entity == Entity(2)), "without a host the item stays: " + noHost.TraceOf(blockedNpc)?.Item);
    }

    // ARC-AI-1655: a get script (4) that answers skip default leaves the item on the ground; the notice says so and the item is not picked.
    [TestMethod]
    public void A_get_script_that_skips_the_default_leaves_the_item_where_it_lies()
    {
        var scripts = new PickupScripts { Point = SessionScriptPoint.Get, Program = PickupScripts.Make(skip: true) };
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20), scripts: [SessionScriptPoint.Get])], itemScripts: scripts);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        Assert.IsTrue(host.SearchItems(npc), host.TraceOf(npc)?.Item);
        var notices = Run(host, npc);
        Assert.IsFalse(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(2)));
        CollectionAssert.Contains(session.QueryMapInventory(new SessionMapId(1))!.Ground.Select(g => g.Item.Entity).ToArray(), Entity(2));
        Assert.AreEqual(0, notices.Count(n => n.Kind == AreaAiNoticeKind.PickUp));
        Assert.AreEqual(1, notices.Count(n => n.Kind == AreaAiNoticeKind.PickUpDeclined));
        Assert.AreEqual(1, notices.First(n => n.Kind == AreaAiNoticeKind.PickUpDeclined).Messages.Count);
    }

    [TestMethod]
    public void The_search_looks_for_the_kind_of_the_bit_that_is_set_and_an_empty_ground_starts_nothing()
    {
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(11, 20), type: SessionItemType.Armor)]);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        Assert.IsFalse(host.SearchItems(npc), "no weapon lies there");
        Assert.IsNull(host.RunOf(npc));
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForArmor).Disposition);
        Assert.IsTrue(host.SearchItems(npc));
        Assert.AreEqual(Entity(2), host.RunOf(npc)!.Bottom.Item);
    }

    [TestMethod]
    public void A_pickup_whose_item_was_taken_meanwhile_ends_without_a_move()
    {
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(13, 20))]);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        Assert.IsTrue(host.SearchItems(npc));
        Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, Entity(2), AreaInventoryHost.DiagnosticInsertCheck).Disposition);
        Run(host, npc);
        Assert.IsNull(host.RunOf(npc));
        Assert.IsFalse(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(2)));
        Assert.AreEqual($"pickup {Entity(2)}: not there", host.TraceOf(npc)?.Item, "the goal's end found nothing and charged nothing");
    }

    [TestMethod]
    public void The_search_takes_the_first_item_of_the_kind_of_a_junk_pile_when_no_loose_item_qualifies()
    {
        // A pile on (11, 20) holds a weapon, a pile on (12, 20) an item NO_NPC_PICKUP: the first pile's first weapon is taken.
        var piles = "[{\"entity\":\"junk:1\",\"map\":1,\"x\":11,\"y\":20,\"items\":[{\"entity\":\"" + Entity(2) + "\",\"slot\":0,\"width\":1,\"height\":1}]},"
            + "{\"entity\":\"junk:2\",\"map\":1,\"x\":12,\"y\":20,\"items\":[{\"entity\":\"" + Entity(3) + "\",\"slot\":0,\"width\":1,\"height\":1}]}]";
        var (session, host, npc, _) = Open(null, ground: [Loose(2, new(11, 20)), Loose(3, new(12, 20), flags: 0x80000)], junkPiles: piles);
        Assert.AreEqual(0, host.LooseItems(npc, AiGroundKind.Weapon, 10).Count, "an item in a pile is no loose item");
        CollectionAssert.AreEqual(new[] { "junk:1", "junk:2" }, host.JunkPiles(npc, 10).ToArray());
        Assert.AreEqual(Entity(2), host.FirstInPile("junk:1", AiGroundKind.Weapon) is { } found ? found.Id : null, "its distance is not read for a pile's item");
        Assert.IsNull(host.FirstInPile("junk:1", AiGroundKind.Armor));
        Assert.IsTrue(host.FirstInPile("junk:2", AiGroundKind.Weapon) is { NoNpcPickup: true });
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAiSupportBits(session.Version, npc, DangerFlags.LookForWeapon).Disposition);
        Assert.IsTrue(host.SearchItems(npc), host.TraceOf(npc)?.Item);
        Assert.AreEqual(Entity(2), host.RunOf(npc)!.Bottom.Item);
        var notices = Run(host, npc);
        Assert.IsTrue(session.QueryHolderItems(npc)!.Any(item => item.Entity == Entity(2)), $"{host.TraceOf(npc)?.Item} reason={host.TraceOf(npc)?.Reason}");
        Assert.AreEqual(Entity(2), notices.Single(n => n.Kind == AreaAiNoticeKind.PickUp).Item);
        CollectionAssert.AreEqual(new[] { Entity(3) }, session.QueryJunkPiles().SelectMany(pile => pile.Items).Select(item => item.Entity).ToArray());
    }
}
