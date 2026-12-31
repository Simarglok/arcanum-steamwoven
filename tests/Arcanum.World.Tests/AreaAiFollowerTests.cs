using Arcanum.Scripting.Dialog;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Messages;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World;
using Arcanum.Simulation.Goals;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-115 (NPC AI slice I9, the host part): the AI host runs the hero's companion over invented rows, no original data: two human
/// NPCs with every primary stat 20 and 20 hit points, bare-handed, an enemy (0) at world cell (10, 20) and the hero's companion (1) at
/// (13, 21); the hero stands at (14, 20). The enemy's T0 record blocks its cell in the step evidence. The companion's cell is its own walk's (a fake that steps it at once). The attack events tell
/// the hero's followers (0x4A9B80): a companion joins the hero's fight, walks up through its own walk and strikes through the session.
/// ARC-WORLD-117: the viewer's attack and back-off orders go through the host (the target, the combat facts, the AI pass after each order).
/// ARC-WORLD-119: a free companion (released or cursed) is run as any leaderless NPC; a leave ends its run (FO20) and the curse's attack
/// event runs through the host before the former follower's pass.
/// </summary>
[TestClass]
public sealed class AreaAiFollowerTests
{
    private const string Pc = AiSchedulerRules.Pc;
    private static readonly CellCoord HeroCell = new(14, 20), EnemyCell = new(10, 20), CompanionCell = new(13, 21);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    private const int HealingPrototype = 8000, Uses = 3;
    private static readonly SessionItemKind Healing = new(SessionItemType.Generic, HealingPrototype, 6000, 6001);

    // A human NPC (type 16, no monster flags unless given) with every primary stat 20, level 1, 20 hit points, at the world cell; heal 5
    // points when it heals.
    internal static AreaObjectRecord Npc(int index, CellCoord cell, int heal = 0, uint critterFlags = 0, int alignment = 0, int charisma = 20, bool fleeSpell = false, bool book = false, uint npcFlags = 0, int faction = 0, int constitution = 20, int origin = 0, int socialClass = 0, int reactionBase = 0, CharacterRace race = CharacterRace.Human) => new(Key(index), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, cell.X, cell.Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, critterFlags), Field(37, 0), Array(38, 20, 20, constitution, 20, 20, 20, 20, charisma, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, alignment, 0, 0, fleeSpell ? 5 : 0, 0, 0, 20, 1, (int)race),
            Array(39, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, heal, 0), Array(40), fleeSpell || book ? Array(41, SpellBook()) : Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
            Field(57, 0), Field(63, 0), Field(69, npcFlags), Field(71, 0), Field(74, 10), Field(75, 10), Field(80, origin), Field(81, faction), Field(82, 0), Field(84, reactionBase), Field(85, socialClass), Field(89, 0),
            Array(92),
        ], true, true, true);

    // The spell book field (41): rank 1 in the invented spell's college, no mastery, no tech degrees.
    private static long[] SpellBook() => [.. Enumerable.Range(0, 25).Select(i => i == AreaHealerCastTests.Spell / 5 ? 1L : i == 16 ? 0xFFFFFFFFL : 0L)];

    // A generic item (type 14) with the healing flag (generic flags 0x08), usage bonus 10 and three uses, in the pack (location 0).
    private static AreaObjectRecord Item(int index, uint flags = 0x1, int aiAction = 0) => new(Key(index), 0, 14, HealingPrototype, "p", "p", "r", "s",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, flags), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 0), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, aiAction),
            Field(59, 0x08), Field(60, 10), Field(61, Uses),
        ], true, true, true);

    /// <summary>The companion's own walk as the host sees it: a step moves it at once, a turn is counted.</summary>
    private sealed class Walks(AreaAiNpc companion) : IAreaAiFollowers
    {
        public readonly Dictionary<string, CellCoord> Cells = new() { [companion.Entity] = companion.Origin };
        public int Steps, Turns, Jumps;
        public IReadOnlyList<AreaAiNpc> Npcs { get; } = [companion];

        public bool Step(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false)
        {
            Steps++;
            Cells[entity] = next;
            return true;
        }

        public void Face(string entity, CellCoord toward) => Turns++;
        public readonly List<string> Ended = [];
        public void EndWalk(string entity) => Ended.Add(entity);

        public bool Jump(string entity, CellCoord cell)
        {
            Jumps++;
            Cells[entity] = cell;
            return true;
        }
    }

    private static readonly List<object> HomeSources = [];

    private sealed class HomeSource(AreaInventoryMap home) : Arcanum.World.IMapRecordSource
    {
        public int Reads;
        public Arcanum.World.MapRecordsLoad Load(int runtimeMap, CancellationToken token)
        {
            Reads++;
            return runtimeMap == home.RuntimeMap ? new(home, string.Empty) : new(null, "unreadable");
        }
    }

    private static HomeSource NewSource(AreaInventoryMap home)
    {
        var source = new HomeSource(home);
        HomeSources.Add(source);
        return source;
    }

    private sealed record Scene(GameSessionOwner Session, AreaAiHost Host, Walks Walks, string Enemy, string Companion)
    {
        public AreaCombatHost Combat { get; init; } = null!;
        public AreaInventoryHost Inventory { get; init; } = null!;
        public AreaStepSnapshot Steps { get; init; } = null!;
    }

    private static Scene Open(bool companionWaits = false, bool followers = true, CellCoord? companionAt = null, CellCoord? corner = null,
        CellCoord? companionHome = null, bool healer = false, uint enemyFlags = 0, bool free = false, bool visitor = false, bool onDemand = false, bool homeless = false, string? dialogPartner = null, Action<string>? dialogEnded = null, Func<string, int?>? alertedSound = null,
        PartyConsentFacts? joinFacts = null, Func<string, PartyConsentFacts?>? followFacts = null, AiParameterTable? table = null, CellCoord? enemyAt = null, bool enemyLed = false, int companionAlignment = 0, bool spells = false, int companionCharisma = 20, int companionConstitution = 20,
        Func<AreaAiNpc, AreaAiAttackArtRequest, AreaAiAttackArt?>? attackArt = null, bool fleeSpell = false,
        bool fleeItem = false, bool fightItem = false, bool healerRank = false,
        uint enemyNpcFlags = 0, int enemyFaction = 0, Arcanum.Simulation.Reputation.ReputationCatalog? reputations = null, bool openLine = false, int enemyOrigin = 0, int enemyClass = 0, int companionOrigin = 0, int enemyReaction = 0, CharacterRace enemyRace = CharacterRace.Human,
        ILineOfFireMap<AreaObjectRecord>? line = null, (CellCoord Tile, int Edge)? wall = null, RuleMode mode = RuleMode.Steamwoven, AreaCombatWorld? round = null, Func<bool>? heroSwitchedOff = null, bool turnBased = false)
    {
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var hero = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, []);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(1), HeroCell, NeighborDirection.XPlus), Hero: hero) { Reputations = reputations });
        var session = created.Owner ?? throw new AssertFailedException($"session {created.Failure}");
        var start = companionAt ?? CompanionCell;
        var enemy = enemyAt ?? EnemyCell;
        // A healer companion holds a healing item (2) and has heal 5 points.
        // ARC-DEV-075: a visitor is a companion of another home map (2): it has no holder or row on this map, its record is its home map's,
        // given to the resolver (visitor) or read from a source on demand with the session naming the home (onDemand).
        var rows = healer ? new[] { Npc(0, enemy, critterFlags: enemyFlags), Npc(1, start, 5, alignment: companionAlignment, charisma: companionCharisma, book: healerRank), Item(2) }
            : visitor ? new[] { Npc(0, enemy, critterFlags: enemyFlags) } : new[] { Npc(0, enemy, critterFlags: enemyFlags, fleeSpell: fleeSpell, npcFlags: enemyNpcFlags, faction: enemyFaction, origin: enemyOrigin, socialClass: enemyClass, reactionBase: enemyReaction, race: enemyRace), Npc(1, start, alignment: companionAlignment, charisma: companionCharisma, constitution: companionConstitution, origin: companionOrigin) };
        // ARC-AI-3608: the enemy's item with the valid-AI-action flag (0x200000) and the AI action 0, the flee list.
        if (fleeItem) rows = [.. rows, Item(3, 0x200001)];
        // ARC-AI-3663: the same item with the AI action 3, the offensive list.
        if (fightItem) rows = [.. rows, Item(3, 0x200001, (int)AiActionList.Offensive)];
        var enemyItem = fleeItem || fightItem;
        SessionSeedHolder[] holders = visitor ? [new(Entity(0), SessionHolderKind.Npc, false, false, [], [])]
            : [new(Entity(0), SessionHolderKind.Npc, false, false, [], enemyItem ? [Entity(3)] : []), new(Entity(1), SessionHolderKind.Npc, false, false, [], healer ? [Entity(2)] : [])];
        var map = new AreaInventoryMap(1,
            new(holders,
                healer ? [new SessionSeedItem(Entity(2), new(Healing, 1, 0, 0, null, []), null)]
                    : enemyItem ? [new SessionSeedItem(Entity(3), new(Healing, 1, 0, 0, null, []), null)] : []),
            rows.ToDictionary(row => Entity(row.Key.SourceIndex)));
        var home = new AreaInventoryMap(2, new([new SessionSeedHolder(Entity(1), SessionHolderKind.Npc, false, false, [], [])], []),
            new Dictionary<string, AreaObjectRecord> { [Entity(1)] = Npc(1, new(3, 4)) });
        var inventory = new AreaInventoryHost(visitor && !onDemand && !homeless ? [map, home] : [map], records: visitor && onDemand ? NewSource(home) : null);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        if (visitor && onDemand)
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(2), AreaCompanionPlacement.MapKey(Entity(1)), 1).Disposition);
        // ARC-AI-1515: a follower that joined by the check (not forced) can be refused by a later follow check; a forced one is accepted at once.
        Assert.AreEqual(GameSessionDisposition.Changed, (joinFacts is null ? session.ForceJoinParty(session.Version, Entity(1)) : session.JoinParty(session.Version, Entity(1), joinFacts, force: false)).Disposition);
        // ARC-AI-1531: the party took a map NPC of the host (a mind-controlled one) without the viewer's companion group: it is led, yet not in the follower source.
        if (enemyLed) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Entity(0)).Disposition);
        if (companionWaits) Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, Entity(1)).Disposition);
        // ARC-WORLD-119: a companion released before the host is built.
        if (free) Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, Entity(1), new PartyLeave(Force: true)).Disposition);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 32; x++) for (var y = 0; y < 32; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        // The enemy's own T0 record blocks its cell in the step evidence, as a critter's does in the map data: the companion's step
        // test toward it must not read it as an object in its way (the record is the walk's occupant test, not the terrain's).
        var objects = new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>
        {
            [new(EnemyCell.X, EnemyCell.Y)] = [new(Key(0), new(EnemyCell.X, EnemyCell.Y), 16, CardinalTraversalCoverage.Supported,
                CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")],
        };
        // The companion's own T0 record on its home cell, blocking it in the step evidence as a critter's does.
        if (companionHome is { } h) objects[new(h.X, h.Y)] = [new(Key(1), new(h.X, h.Y), 16, CardinalTraversalCoverage.Supported,
            CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")];
        // A scenery object (type 5) blocking a corner cell.
        if (corner is { } c) objects[new(c.X, c.Y)] = [new(Key(9), new(c.X, c.Y), 5, CardinalTraversalCoverage.Supported,
            CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")];
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            objects, wall is not { } w ? new Dictionary<AreaStepCell, AreaStepWallEdge[]>()
                : new() { [new(w.Tile.X, w.Tile.Y)] = [new(Key(9), new(w.Tile.X, w.Tile.Y), w.Edge, false, AreaStepEdgeRule.Block, "TEST", RawRotation: 0)] });
        var walks = new Walks(new(Entity(1), Npc(1, start, healer ? 5 : 0, alignment: companionAlignment), start));
        // ARC-SCRIPT-1996: a cast host over the same rows (the healer talk's spell of a companion), as the viewer builds it: an invented healing spell, the host forward-referenced for the movers.
        AreaAiHost? built = null;
        SessionSpellCaster? caster = null;
        if (spells || fleeSpell)
        {
            var spellMap = new AreaSpellCastMap(session, 1, steps, [rows[0], rows[1]], combat, () => HeroCell, () => null,
                placed: () => { var all = built?.Movers.All.ToDictionary(m => m.Key, m => ((long X, long Y)?)(m.Cell.X, m.Cell.Y)) ?? []; all[Key(1)] = (walks.Cells[Entity(1)].X, walks.Cells[Entity(1)].Y); return all; });
            caster = new SessionSpellCaster(session, n => n == AreaHealerCastTests.Spell ? AreaHealerCastTests.Record(fleeSpell ? 5 : -1) : null, spellMap, new AreaEventWorld(() => combat, () => null, ai: () => built));
        }
        var empty = AreaAiEmptyScene.On(1, new AreaChart(0, 0, new(0, 0), "TEST"), steps, [new(Entity(0), Npc(0, enemy, critterFlags: enemyFlags, fleeSpell: fleeSpell, npcFlags: enemyNpcFlags, faction: enemyFaction, origin: enemyOrigin, socialClass: enemyClass, reactionBase: enemyReaction, race: enemyRace), enemy)], combat, () => HeroCell);
        var scene = empty with
        {
            HeroTurnBased = () => turnBased, LineOfFire = line is not null ? () => line : openLine ? () => new ClearLine() : empty.LineOfFire, ConversationPartner = dialogPartner is null ? empty.ConversationPartner : () => dialogPartner,
            HeroSwitchedOff = heroSwitchedOff ?? empty.HeroSwitchedOff, ConversationEnded = dialogEnded ?? empty.ConversationEnded, AlertedSound = alertedSound ?? empty.AlertedSound, Spells = caster is null ? empty.Spells : () => caster,
            AttackArt = attackArt ?? empty.AttackArt,
            Shared = empty.Shared with
            {
                Companions = () => [(Entity(1), Key(1), walks.Cells[Entity(1)])], Followers = followers ? walks : null,
                NpcSheet = entity => combat.Fields(entity) is { } fields ? AreaAdvancement.Npc(entity, fields, _ => null) : null,
                FollowFacts = followFacts ?? empty.Shared.FollowFacts, Parameters = table,
            },
        };
        if (mode != RuleMode.Steamwoven) session.SelectRules(mode);
        var host = new AreaAiHost(session, scene, new AreaEventWorld(() => combat, () => null), round ?? new AreaCombatWorld(1, () => [], _ => null));
        built = host;
        return new(session, host, walks, Entity(0), Entity(1)) { Combat = combat, Inventory = inventory, Steps = steps };
    }

    // ARC-SCRIPT-2008: the healer companion's scene for the conversation host's test: the hero's session, the AI host that runs the companion and its record key.
    internal static (GameSessionOwner Session, AreaAiHost Host, string Companion, AreaObjectKey Key, AreaInventoryHost Inventory) OpenHealerScene()
    {
        var scene = Open(healer: true, spells: true, healerRank: true);
        return (scene.Session, scene.Host, scene.Companion, Key(1), scene.Inventory);
    }

    // The same scene for a talk whose speaker's state changes under it: the enemy (free) and the companion with their combat facts.
    internal static (GameSessionOwner Session, AreaAiHost Host, AreaCombatHost Combat, AreaInventoryHost Inventory, (string Entity, AreaObjectKey Key) Free, (string Entity, AreaObjectKey Key) Companion) OpenTalkScene(RuleMode mode)
    {
        var scene = Open(healer: true, mode: mode);
        return (scene.Session, scene.Host, scene.Combat, scene.Inventory, (scene.Enemy, Key(0)), (scene.Companion, Key(1)));
    }

    // Steps the host frame by frame (50 ms) until the run of the NPC ends (a fidget run it then holds in combat mode counts as ended, ARC-COMBAT-4061); the notices it gave.
    private static List<AreaAiNotice> Run(AreaAiHost host, string npc)
    {
        var notices = new List<AreaAiNotice>();
        var now = 0L;
        for (var frame = 0; frame < 400 && (frame == 0 || ActsOn(host, npc)); frame++)
        {
            host.Frames().AdvanceHost(50); now += 50;
            notices.AddRange(host.DrainNotices());
        }
        Assert.IsFalse(ActsOn(host, npc), $"the run of {npc} ended: {host.TraceOf(npc)?.Step}");
        return notices;
    }

    private static bool ActsOn(AreaAiHost host, string npc) => host.RunOf(npc) is { Bottom.Goal: not Arcanum.Simulation.Goals.GoalType.Fidget };

    [TestMethod]
    public void Out_of_danger_a_companion_heals_the_hurt_hero_with_its_healing_item_through_the_heal_skill()
    {
        var (session, host, _, _, companion) = Open(healer: true, attackArt: (_, wanted) => new(wanted.Animation, 0, 0, 9, 8, 7));
        var item = Entity(2);
        Assert.AreEqual(item, host.HealingItem(companion));
        Assert.IsFalse(host.Heal(companion), "nobody is hurt");
        var max = session.QueryHeroLife()!.Status.MaxHitPoints;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = max / 2 }).Disposition);
        var hurt = session.QueryHeroLife()!.Status.HitPoints;

        // The heal step's targets: the companion itself (unhurt), then its PC leader, whom the heal skill's rung takes (0x4A8AA0, SP2).
        Assert.IsTrue(host.Heal(companion), "the heal step chose");
        StringAssert.Contains(host.TraceOf(companion)!.Item, $"heal {Pc} {AiHealStep.HealSkill} spell=-1 item={item}");
        host.Perform(companion);
        Assert.AreEqual(GoalType.UseSkill, host.RunOf(companion)?.Bottom.Goal, $"perform starts goal 33: {host.TraceOf(companion)?.Perform}");
        Assert.IsTrue(host.Holds(companion), "the skill run holds the companion's own walk");
        for (var frame = 0; frame < 40 && host.ActionPose(companion, host.NowMs) is null; frame++) host.Frames().AdvanceHost(50);
        Assert.AreEqual(12, host.ActionPose(companion, host.NowMs)?.Play.Art.Animation, "the companion's body plays its skill clip");
        Assert.AreEqual(hurt, session.QueryHeroLife()!.Status.HitPoints, "and has not healed yet: the heal comes with the action frame");
        var heal = Run(host, companion).Single(n => n.Kind == AreaAiNoticeKind.Skill).Heal
            ?? throw new AssertFailedException(host.TraceOf(companion)?.Skill ?? "no heal");
        Assert.AreEqual(GameSessionDisposition.Changed, heal.Disposition, $"{heal.Failure}");
        Assert.IsTrue(heal.ItemDestroyed || heal.UsesLeft is Uses - 1, "the heal spends a use of the companion's item");
        var after = session.QueryHeroLife()!.Status.HitPoints;
        Assert.IsTrue(heal.Check!.Success ? after > hurt : after == hurt, $"a success heals the hero, a failure does not: {hurt} -> {after}");
        Assert.IsFalse(host.Holds(companion), "after the run its own walk follows again");
    }

    // Ledger TH6: the round's start interrupts every run on the map; a follower's walk behind its leader is the group's, so the host ends it there, once a round, also for a follower the scan did not list.
    // A cast attempt outlives the start (priority 4), the walk under it does not.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_start_of_a_round_ends_the_followers_own_walk_once(bool casting)
    {
        var (session, host, walks, _, companion) = Open();
        if (casting) Leftover(host, companion, GoalType.AttemptSpell);
        host.ObserveRound();
        Assert.AreEqual(0, walks.Ended.Count, "no round");
        var round = new AreaCombatWorld(1, () => [new(SessionCombatant.Hero, HeroCell, 0, null)], _ => new SessionCombatantFacts { Speed = 10, Life = new LifeFacts() });
        Assert.AreEqual(GameSessionFailure.None, session.StartCombatRound(session.Version, round).Failure);
        host.ObserveRound();
        host.ObserveRound();
        CollectionAssert.AreEqual(new[] { companion }, walks.Ended);
        if (casting) Assert.AreEqual(GoalType.AttemptSpell, host.RunOf(companion)?.Top.Goal, "the attempt goes on");
    }

    // ARC-COMBAT-5628: the party's walk stands still in a round, so a follower out of danger more than 4 tiles from its leader starts the follow goal in its own turn, outside combat mode.
    [TestMethod]
    public void In_its_own_turn_of_a_round_a_companion_left_behind_starts_the_follow_goal()
    {
        var (session, host, walks, _, companion) = Open();
        walks.Cells[companion] = new(HeroCell.X + 6, HeroCell.Y);
        host.Perform(companion);
        Assert.IsNull(host.RunOf(companion), "outside a round its own walk follows");
        var round = new AreaCombatWorld(1, () => [new(SessionCombatant.Critter(companion), walks.Cells[companion], 0, null), new(SessionCombatant.Hero, HeroCell, 0, null)],
            _ => new SessionCombatantFacts { Speed = 10, Life = new LifeFacts() });
        Assert.AreEqual(GameSessionFailure.None, session.StartCombatRound(session.Version, round).Failure);
        Assert.AreEqual(SessionCombatant.Critter(companion), session.QueryCombatRound()!.Actor);
        host.Perform(companion);
        Assert.AreEqual(GoalType.Follow, host.RunOf(companion)?.Bottom.Goal, host.TraceOf(companion)?.Perform);
        Assert.IsTrue(host.Holds(companion) && host.FastWalk(companion));
        // Ledger ES11: a landing on the same map retires the host: the walk ends, a lasting effect on the companion goes on.
        var candy = new AreaEyeCandyHost(session, _ => new(0x1100, Arcanum.Data.Magic.SpellEyeCandyFlags.Foreground | Arcanum.Data.Magic.SpellEyeCandyFlags.Animates | Arcanum.Data.Magic.SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0),
            (_, _) => new(4, 2, 100, 0, true, true), (low, _) => low);
        Assert.IsTrue(candy.Play(companion, 11, 0, 7));
        host.Retire();
        Assert.AreEqual((GoalType.EyeCandy, 7), session.QueryGoals().RunsOf(companion).Select(r => (r.Bottom.Goal, r.Top.EyeCandy!.Tag)).Single());
    }

    [TestMethod]
    public void The_dialog_reply_steps_hostile_check_asks_alive_and_kill_on_sight_toward_the_hero()
    {
        // ARC-DEV-193 (0x413130 → 0x45D8D0, 0x4AE120). The fixture has no AI parameter rows, so the hostile reaction is 0 and the speaker's
        // reaction of -7 turns on the hero (REACTION); the other answers are the check's own rules.
        var scene = Open();
        Assert.IsTrue(scene.Host.HostileToHero(scene.Enemy), $"{HostilityRules.KillOnSight(scene.Host, scene.Enemy, Pc, Arcanum.Simulation.Combat.CombatAnomalyProfile.Original)}");
        Assert.IsFalse(scene.Host.HostileToHero("nobody"), "an unknown NPC counts as not alive, as the original's null object");
        Assert.IsFalse(scene.Host.HostileToHero(scene.Companion), "a follower of the hero is no one's kill-on-sight");
        var target = scene.Combat.Build(scene.Session, scene.Enemy).Combat?.Target ?? throw new AssertFailedException("the enemy has no combat build");
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.Kill(scene.Session.Version, target).Disposition);
        Assert.IsFalse(scene.Host.HostileToHero(scene.Enemy), "a dead NPC is not asked");
    }

    [TestMethod]
    public void A_npc_that_surrendered_to_the_hero_still_opens_its_dialog()
    {
        // ARC-AI-5477 (0x412FD0 → 0x4AE120, ledger DSH5): kill-on-sight answers no before any reason when the NPC has surrendered to the candidate (an NPC of the Pit talks only then).
        var scene = Open();
        using var f = AreaReactionConversationTests.Fixture.Create("{1}{Well?}{}{}{}{}{}" + "{2}{Go on.}{}{1}{}{0}{}");
        f.Host.NpcHostile = _ => scene.Host.HostileToHero(scene.Enemy);
        Assert.AreEqual(Arcanum.Scripting.Dialog.DialogEndKind.HostileRefusal, f.Host.Begin(f.Speaker).Conversation!.End?.Kind, "hostile before the surrender");
        Assert.IsTrue(f.Host.EndReaction());
        var set = scene.Session.SetDangerState(scene.Session.Version, new SessionDangerRequest { Entity = scene.Enemy, State = DangerState.Surrender, Target = SessionCombatant.Hero });
        Assert.AreEqual(DangerState.Surrender, scene.Session.QueryDanger(scene.Enemy).State, $"setup: {set.Disposition} {set.Failure}");
        var talk = f.Host.Begin(f.Speaker).Conversation!;
        Assert.IsNull(talk.End);
        Assert.AreEqual("Well?", talk.NpcLine!.Text);
        Assert.AreEqual(1, talk.Options.Count);
        Assert.IsTrue(f.Host.EndReaction());
    }

    // ARC-AI-5461 (0x45D110, 0x4C21E0): 1001 makes the hero a member of faction 6 and lifts the reaction, so only the kill-on-sight flag can turn an NPC on the hero; 1002 grants nothing.
    private static readonly Arcanum.Simulation.Reputation.ReputationCatalog Membership =
        Arcanum.Simulation.Reputation.ReputationCatalog.Create([new(1001, [0, 6, 0], [new(100, 0, 0)]), new(1002, [], [new(100, 0, 0)])])!;
    private const uint KillOnSightFlag = 0x100;

    // An AI parameter row 0 whose alignment gap (field 11) never makes an NPC hostile.
    internal static AiParameterTable CalmTable() =>
        AiParameterTable.Create(Arcanum.Data.Messages.MesFile.Parse(System.Text.Encoding.ASCII.GetBytes("{0}{0 0 0 0 0 0 0 0 0 0 0 5000 5000 0 0 0 0}")).File!, null);

    // Nothing stands in the way of a look or a sound.
    private sealed class ClearLine : ILineOfFireMap<AreaObjectRecord>
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public bool Contains(CellCoord tile) => tile.X is >= 0 and < 32 && tile.Y is >= 0 and < 32;
        public CellCoord? Step(CellCoord from, int rotation) => new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y) is var next && Contains(next) ? next : null;
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => [];
    }

    private static void Reputation(GameSessionOwner session, int number, bool held) => Assert.AreEqual(GameSessionDisposition.Changed,
        (held ? session.AddReputation(session.Version, number) : session.RemoveReputation(session.Version, number)).Disposition);

    [TestMethod]
    public void A_kill_on_sight_npc_spares_the_hero_only_while_a_reputation_grants_its_faction()
    {
        var (session, host, _, enemy, _) = Open(enemyNpcFlags: KillOnSightFlag, enemyFaction: 6, reputations: Membership, table: CalmTable());
        Assert.IsTrue(host.HostileToHero(enemy), "before");
        Reputation(session, 1002, true);
        Assert.IsTrue(host.HostileToHero(enemy), "a reputation that grants no faction changes nothing");
        Reputation(session, 1001, true);
        Assert.IsFalse(host.HostileToHero(enemy), "a member of its faction");
        Reputation(session, 1001, false);
        Assert.IsTrue(host.HostileToHero(enemy), "after the loss");

        Reputation(session, 1001, true);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), MapChangeKey.ForEntity(enemy, AreaUseScriptHost.FactionProperty), 7).Disposition);
        Assert.IsTrue(host.HostileToHero(enemy), "a script moved the NPC to another faction");
    }

    [TestMethod]
    [DataRow(7)]
    [DataRow(0)]
    public void A_kill_on_sight_npc_of_another_faction_or_none_attacks_the_hero_with_the_reputation(int faction)
    {
        var (session, host, _, enemy, _) = Open(enemyNpcFlags: KillOnSightFlag, enemyFaction: faction, reputations: Membership, table: CalmTable());
        Assert.IsTrue(host.HostileToHero(enemy));
        Reputation(session, 1001, true);
        Assert.IsTrue(host.HostileToHero(enemy));
        Reputation(session, 1001, false);
        Assert.IsTrue(host.HostileToHero(enemy));
    }

    [TestMethod]
    [DataRow(6, true)]
    [DataRow(7, false)]
    public void An_npc_of_the_granted_faction_protects_the_hero_and_refuses_to_attack_the_hero(int faction, bool member)
    {
        // The freed companion (1) is the stranger who fights the hero.
        var (session, host, _, npc, stranger) = Open(free: true, enemyFaction: faction, reputations: Membership, openLine: true);
        var rules = session.Rules.Combat;
        void Outsider(string when)
        {
            Assert.AreEqual(Protection.No, HostilityRules.Protect(host, npc, Pc), when);
            Assert.AreEqual(UpsetReason.None, HostilityRules.Upset(host, npc, Pc, stranger, rules), when);
            Assert.AreNotEqual(WitnessResponse.ReactToAttacker, HostilityRules.Witness(host, npc, stranger, Pc, Loudness.Loud).Response, when);
            Assert.AreNotEqual(WitnessResponse.ReactToVictim, HostilityRules.Witness(host, npc, Pc, stranger, Loudness.Loud).Response, when);
        }
        Outsider("before");
        Reputation(session, 1001, true);
        if (member)
        {
            Assert.AreEqual(Protection.Faction, HostilityRules.Protect(host, npc, Pc));
            Assert.AreEqual(UpsetReason.Faction, HostilityRules.Upset(host, npc, Pc, stranger, rules));
            Assert.AreEqual(WitnessResponse.ReactToAttacker, HostilityRules.Witness(host, npc, stranger, Pc, Loudness.Loud).Response, "the hero is attacked");
            Assert.AreEqual(WitnessResponse.ReactToVictim, HostilityRules.Witness(host, npc, Pc, stranger, Loudness.Loud).Response, "the hero attacks a stranger");
        }
        else Outsider("with the reputation of another faction");
        Reputation(session, 1001, false);
        Outsider("after");
    }

    [TestMethod]
    [DataRow(6, true)]
    [DataRow(7, false)]
    public void A_stray_hit_of_the_hero_provokes_only_an_npc_outside_the_granted_faction(int faction, bool member)
    {
        foreach (var held in new[] { false, true })
        {
            var (session, host, _, npc, _) = Open(free: true, enemyFaction: faction, reputations: Membership, table: CalmTable());
            if (held) Reputation(session, 1001, true);
            host.HeroStrayAttacked(npc);
            var danger = session.QueryDanger(npc);
            Assert.AreEqual(held && member, danger.State == DangerState.None, $"held={held} state={danger.State} hit-by={danger.HitBy} event={host.TraceOf(npc)?.Event} reaction={host.TraceOf(npc)?.Reaction}");
            if (held && member) Assert.IsNull(danger.HitBy);
        }
    }

    [TestMethod]
    public void The_reputation_of_the_hero_does_not_make_the_companion_a_member()
    {
        var (session, host, _, enemy, companion) = Open(enemyFaction: 6, reputations: Membership);
        Reputation(session, 1001, true);
        Assert.IsTrue(host.FactionSame(enemy, Pc) && host.FactionSame(Pc, enemy));
        Assert.IsFalse(host.FactionSame(enemy, companion) || host.FactionSame(companion, enemy), "two NPCs never ask the hero's reputations");
    }

    // ARC-AI-5474 (0x4AE3A0, 0x4ADCC0, 0x45D320): the enemy (0) is the asked NPC, the freed companion (1) its neighbour.
    private const int GuardClass = 5;

    private static void SetOrigin(GameSessionOwner session, string npc, int origin) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), SessionNpcOrigin.Key(npc), origin).Disposition);

    [TestMethod]
    [DataRow(GuardClass, 4, 4, true, true, DisplayName = "a guard of the same origin")]
    [DataRow(GuardClass, 4, 7, false, false, DisplayName = "a guard of another origin")]
    [DataRow(GuardClass, 0, 0, false, false, DisplayName = "a guard, no origins")]
    [DataRow(1, 4, 4, false, true, DisplayName = "no guard, the same origin")]
    public void A_guard_protects_its_own_origin_and_every_npc_refuses_to_attack_it(int socialClass, int origin, int other, bool protects, bool refuses)
    {
        var (session, host, _, npc, neighbour) = Open(free: true, enemyClass: socialClass, enemyOrigin: origin, companionOrigin: other, openLine: true);
        Assert.AreEqual((origin, other, 0), (host.Find(npc)!.Origin, host.Find(neighbour)!.Origin, host.Find(Pc)!.Origin), "the hero has no origin");
        Assert.AreEqual(protects ? Protection.Origin : Protection.No, HostilityRules.Protect(host, npc, neighbour));
        Assert.AreEqual(Protection.No, HostilityRules.Protect(host, npc, Pc));
        // A leader argument that is not the target's, so the missing-leader party match of the Original setting (HS9) stays out.
        Assert.AreEqual(refuses ? UpsetReason.Origin : UpsetReason.None, HostilityRules.Upset(host, npc, neighbour, Pc, session.Rules.Combat));
        Assert.AreEqual(UpsetReason.None, HostilityRules.Upset(host, npc, Pc, neighbour, session.Rules.Combat));

        var heroAttacks = HostilityRules.Witness(host, npc, Pc, neighbour, Loudness.Loud).Response;
        var heroAttacked = HostilityRules.Witness(host, npc, neighbour, Pc, Loudness.Loud).Response;
        if (protects) Assert.AreEqual((WitnessResponse.ReactToAttacker, WitnessResponse.ReactToVictim), (heroAttacks, heroAttacked));
        else
        {
            Assert.AreNotEqual(WitnessResponse.ReactToAttacker, heroAttacks);
            Assert.AreNotEqual(WitnessResponse.ReactToVictim, heroAttacked);
        }
    }

    [TestMethod]
    public void The_origin_a_dialog_wrote_replaces_the_map_datas_for_the_hostility_rules()
    {
        var (session, host, _, npc, neighbour) = Open(free: true, enemyClass: GuardClass, enemyOrigin: 4, companionOrigin: 4);
        Assert.AreEqual(Protection.Origin, HostilityRules.Protect(host, npc, neighbour));
        SetOrigin(session, neighbour, 7);
        Assert.AreEqual(7, host.Find(neighbour)!.Origin);
        Assert.AreEqual(Protection.No, HostilityRules.Protect(host, npc, neighbour));
        SetOrigin(session, npc, 7);
        Assert.AreEqual(Protection.Origin, HostilityRules.Protect(host, npc, neighbour));
        SetOrigin(session, npc, 0);
        Assert.AreEqual(Protection.No, HostilityRules.Protect(host, npc, neighbour), "a written 0 is no origin, not the map data's");
    }

    [TestMethod]
    public void An_origin_written_on_another_map_goes_with_the_companion()
    {
        var (session, host, _, _, companion) = Open(companionOrigin: 4);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(2), SessionNpcOrigin.Key(companion), 9).Disposition);
        Assert.AreEqual(9, host.Find(companion)!.Origin);
    }

    // ARC-AI-5475 (0x4C0CE0, 0x4C1AC0): 1001 counts for every NPC, 1002 for the origin 4 only, 1003 for the origin 4 and the faction 6. The NPC's base reaction is 0 and the calm table's line is 0.
    private static readonly Arcanum.Simulation.Reputation.ReputationCatalog Local =
        Arcanum.Simulation.Reputation.ReputationCatalog.Create([new(1001, [0, 0, 0], [new(30, 0, 0)]), new(1002, [0, 0, 0], [new(-40, 4, 0)]), new(1003, [0, 0, 0], [new(50, 4, 6)])])!;

    [TestMethod]
    [DataRow(4, 6, -10, 40, DisplayName = "the origin and the faction of the effects")]
    [DataRow(4, 7, -10, -10, DisplayName = "the origin only")]
    [DataRow(5, 6, 30, 30, DisplayName = "another origin")]
    [DataRow(0, 6, 30, 30, DisplayName = "no origin")]
    public void A_reputation_tied_to_an_origin_counts_in_the_hostile_reaction_of_its_npcs(int origin, int faction, int bad, int good)
    {
        var (session, host, _, npc, _) = Open(enemyFaction: faction, enemyOrigin: origin, reputations: Local, table: CalmTable());
        var none = host.HostilityReaction(npc, Pc);
        Reputation(session, 1001, true);
        Assert.AreEqual(none + 30, host.HostilityReaction(npc, Pc));
        Assert.IsFalse(host.HostileToHero(npc));
        Reputation(session, 1002, true);
        Assert.AreEqual((none + bad, none + bad), (host.HostilityReaction(npc, Pc), host.StandardReaction(npc)));
        Assert.AreEqual(bad < 0, host.HostileToHero(npc), "over the line");
        Reputation(session, 1003, true);
        Assert.AreEqual(none + good, host.HostilityReaction(npc, Pc));
        Assert.AreEqual(good < 0, host.HostileToHero(npc), "and back");
    }

    [TestMethod]
    public void The_ai_and_the_dialog_read_one_reputation_sum_for_an_npc_whatever_the_session_wrote()
    {
        var (session, host, _, npc, _) = Open(enemyFaction: 7, enemyOrigin: 4, reputations: Local, table: CalmTable());
        var talk = new AreaConversationState(session, new(1), [npc], 50, scopes: [(4, 7)]);
        var (ai, dialog) = (host.StandardReaction(npc)!.Value, talk.Reaction(0));
        foreach (var number in new[] { 1001, 1002, 1003 }) Reputation(session, number, true);
        void Same(int sum, string when) => Assert.AreEqual((sum, sum), (host.StandardReaction(npc)!.Value - ai, talk.Reaction(0) - dialog), when);
        Same(-10, "the map data's origin and faction");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), MapChangeKey.ForEntity(npc, AreaUseScriptHost.FactionProperty), 6).Disposition);
        Same(40, "a script's faction, during the talk");
        SetOrigin(session, npc, 5);
        Same(30, "a dialog's origin");
        SetOrigin(session, npc, 0);
        Same(30, "a written 0");
    }

    // ARC-AI-5567 (0x4C0D00 reads the NPC's facts itself): a talk, the AI and the event world give one effective reaction for one NPC.
    [TestMethod]
    [DataRow(35, CharacterRace.Orc, 0u, 0u)]
    [DataRow(35, CharacterRace.Orc, 0x20000u, 0u)]
    [DataRow(80, CharacterRace.Elf, 0u, 0x8u)]
    [DataRow(-20, CharacterRace.Dwarf, 0u, 0u)]
    public void The_dialog_and_the_ai_read_one_reaction_of_an_npc_the_hero_has_not_met(int reaction, CharacterRace race, uint npcFlags, uint critterFlags)
    {
        var (session, host, _, npc, _) = Open(enemyReaction: reaction, enemyRace: race, enemyNpcFlags: npcFlags, enemyFlags: critterFlags, table: CalmTable());
        var row = Npc(0, EnemyCell, critterFlags: critterFlags, npcFlags: npcFlags, reactionBase: reaction, race: race);
        var talk = new AreaConversationState(session, new(1), [npc], 50, rows: [row]);
        var plain = npcFlags == 0 && critterFlags == 0;
        var expected = reaction + (plain ? Arcanum.Simulation.Reaction.ReactionRules.RaceReaction(race, CharacterRace.Human) + session.QueryHeroReactionFacts()!.ReactionModifier : 0);
        Assert.AreEqual((expected, expected), (talk.Reaction(0), host.StandardReaction(npc)!.Value));
        Assert.IsFalse(talk.MetBefore(0));

        // Met: the remembered value stands in for the base, the race and the flags go on counting.
        Assert.AreEqual(GameSessionDisposition.Changed, talk.BeginReaction(0).Disposition);
        Assert.AreEqual(DialogCommandResult.Applied, talk.Execute(new ReactionCommand(AreaConversationState.Npc(0), AreaConversationState.PcParticipant, DialogReactionMode.Adjust, 7)));
        Assert.AreEqual(GameSessionDisposition.Changed, talk.EndReaction(0).Disposition);
        Assert.AreEqual((expected + 7, expected + 7, reaction + 7), (talk.Reaction(0), host.StandardReaction(npc)!.Value, session.QueryReactionRecord(npc)!.Value.Remembered));
    }

    // The monstrous test reads the critter flags the session holds (Create Undead's), for the talk as for the AI.
    [TestMethod]
    public void A_written_undead_flag_takes_the_race_term_off_in_the_dialog_too()
    {
        var (session, host, _, npc, _) = Open(enemyReaction: 40, enemyRace: CharacterRace.Orc, table: CalmTable());
        var talk = new AreaConversationState(session, new(1), [npc], 50, rows: [Npc(0, EnemyCell, reactionBase: 40, race: CharacterRace.Orc)]);
        Assert.AreNotEqual(40, talk.Reaction(0));
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Critter, 0x4, true).Disposition);
        Assert.AreEqual((40, 40), (talk.Reaction(0), host.StandardReaction(npc)!.Value));
    }

    [TestMethod]
    public void A_speaker_without_a_readable_row_keeps_the_profiles_human()
    {
        var (session, _, _, npc, _) = Open();
        var human = new Arcanum.Simulation.Reaction.ReactionNpcFacts(50, CharacterRace.Human, false, false);
        Assert.AreEqual(human, new AreaConversationState(session, new(1), [npc], 50).NpcFactsFor(0), "no row");
        Assert.AreEqual(human, new AreaConversationState(session, new(1), [npc], 50, rows: [Npc(0, EnemyCell) with { EffectiveFields = [] }]).NpcFactsFor(0), "a row that does not read");
        Assert.AreEqual(human, new AreaConversationState(session, new(1), [npc], 50, rows: [Npc(0, EnemyCell, reactionBase: 1_000_001)]).NpcFactsFor(0), "a base out of range");
        Assert.ThrowsExactly<ArgumentException>(() => new AreaConversationState(session, new(1), [npc], 50, rows: []));
    }

    // ARC-SCRIPT-1135 (CF4): the dialog so action's goal start: goal 69 toward the hero on a led follower, a duplicate and a not-led or foreign NPC start nothing.
    [TestMethod]
    public void The_spread_out_start_runs_goal_69_on_a_led_follower_once_and_nothing_for_others()
    {
        var scene = Open();
        Assert.IsFalse(scene.Host.StartSpreadOut(scene.Enemy), "an NPC that is not a follower of this host");
        Assert.IsFalse(scene.Host.StartSpreadOut("nobody"));
        Assert.AreEqual(0, scene.Session.QueryGoals().RunsOf(scene.Companion).Length);

        Assert.IsTrue(scene.Host.StartSpreadOut(scene.Companion), scene.Host.TraceOf(scene.Companion)?.Perform);
        var run = scene.Session.QueryGoals().RunsOf(scene.Companion).Single();
        Assert.AreEqual((GoalType.SpreadOut, Pc), (run.Bottom.Goal, run.Bottom.Target));
        Assert.IsTrue(scene.Host.Holds(scene.Companion), "the goal run holds the companion's own walk");

        Assert.IsFalse(scene.Host.StartSpreadOut(scene.Companion), "a second start is a duplicate");
        Assert.AreEqual(1, scene.Session.QueryGoals().RunsOf(scene.Companion).Length);
    }

    // ARC-SCRIPT-1421 (OL8, CF4): the follower order Spread out starts goal 69 through the host when the flag is newly set (0x45F600 -> 0x436960); a repeated order only keeps the flag.
    [TestMethod]
    public void The_spread_out_order_starts_goal_69_once_when_the_flag_is_newly_set()
    {
        var scene = Open();
        var facts = new CompanionOrderFacts(scene.Companion, "Virgil", 4, false, Consent(50));
        CompanionOrderRequest Order() => new(CompanionOrderType.SpreadOut, CompanionOrderAddressing.All, [facts]);

        var first = AreaCompanionOrders.Send(scene.Session, Order(), scene.Host);
        Assert.IsTrue(first.Outcomes.Single().StartSpreadGoal, first.Disposition.ToString());
        Assert.IsTrue(scene.Session.QueryCompanion(scene.Companion).SpreadOut);
        var run = scene.Session.QueryGoals().RunsOf(scene.Companion).Single();
        Assert.AreEqual((GoalType.SpreadOut, Pc), (run.Bottom.Goal, run.Bottom.Target));

        var again = AreaCompanionOrders.Send(scene.Session, Order(), scene.Host);
        Assert.IsFalse(again.Outcomes.Single().StartSpreadGoal, "the flag was set already");
        Assert.AreEqual(1, scene.Session.QueryGoals().RunsOf(scene.Companion).Length);
    }

    // ARC-SCRIPT-1423: a map NPC that joined the hero after the host was built (join then spread out in one talk) is the host's own NPC until the next regroup and still gets goal 69.
    [TestMethod]
    public void The_spread_out_start_runs_goal_69_on_a_map_npc_that_joined_after_the_host_was_built()
    {
        var scene = Open();
        Assert.IsFalse(scene.Host.StartSpreadOut(scene.Enemy), "not led yet");
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ForceJoinParty(scene.Session.Version, scene.Enemy).Disposition);
        Assert.IsTrue(scene.Host.StartSpreadOut(scene.Enemy), scene.Host.TraceOf(scene.Enemy)?.Perform);
        var run = scene.Session.QueryGoals().RunsOf(scene.Enemy).Single();
        Assert.AreEqual((GoalType.SpreadOut, Pc), (run.Bottom.Goal, run.Bottom.Target));
        Assert.IsFalse(scene.Host.StartSpreadOut(scene.Enemy), "the equal run is kept");
        Assert.AreEqual(1, scene.Session.QueryGoals().RunsOf(scene.Enemy).Length);
    }

    [TestMethod]
    public void The_spread_out_start_needs_a_leader_so_a_released_follower_gets_no_goal()
    {
        var scene = Open(free: true);
        Assert.IsFalse(scene.Host.StartSpreadOut(scene.Companion));
        Assert.AreEqual(0, scene.Session.QueryGoals().RunsOf(scene.Companion).Length);
    }

    // Ledger R5767-1 (0x4A8940 over the leader's followers, 0x4A8AA0): the healer itself and the hero are unhurt, so the skill goes to the other companion.
    [TestMethod]
    public void Out_of_danger_a_companion_heals_another_companion_of_the_hero_and_spends_one_use_of_its_item()
    {
        var (session, host, _, other, companion) = Open(healer: true, enemyLed: true);
        var life = host.FollowerLifeTargets().Single(target => target.Entity == other);
        Assert.IsFalse(host.Heal(companion), "nobody is hurt");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = session.QueryLife(life).View!.Status.MaxHitPoints / 3 }).Disposition);
        var hurt = session.QueryLife(life).View!.Status.HitPoints;
        Assert.IsTrue(host.Heal(companion), $"the heal step chose: {host.Find(other)?.HealthPercent} %, followers {string.Join(",", host.Followers(Pc))}");
        StringAssert.Contains(host.TraceOf(companion)!.Item, $"heal {other} {AiHealStep.HealSkill} spell=-1 item={Entity(2)}");
        host.Perform(companion);
        var heal = Run(host, companion).Single(n => n.Kind == AreaAiNoticeKind.Skill && n.Npc == companion).Heal ?? throw new AssertFailedException(host.TraceOf(companion)?.Skill ?? "no heal");
        Assert.AreEqual(GameSessionDisposition.Changed, heal.Disposition, $"{heal.Failure}");
        Assert.IsTrue(heal.ItemDestroyed || heal.UsesLeft is Uses - 1, "the heal spends one use");
        Assert.AreEqual(heal.Check!.Success, session.QueryLife(life).View!.Status.HitPoints > hurt);
    }

    // ARC-WORLD-2117 (0x4AABE0 → 0x45DE00 → 0x4B0EE0): the danger setter reads the DIRECT leader's charisma, an NPC leader's too: FLEE under a leader of charisma 20 or more becomes COMBAT_FOCUS, under a lesser one stays FLEE.
    [TestMethod]
    public void An_npc_led_by_a_companion_flees_only_when_the_companions_charisma_is_below_twenty()
    {
        foreach (var (charisma, expected) in new[] { (20, DangerState.CombatFocus), (19, DangerState.Flee) })
        {
            var scene = Open(enemyAt: new(4, 20), companionCharisma: charisma);
            var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
            Assert.AreEqual(charisma, host.LeaderCharisma(enemy), "the direct leader's effective charisma");
            Assert.IsTrue(host.SpellFlee(enemy, companion), $"charisma {charisma}: {host.TraceOf(enemy)?.Setter}");
            Assert.AreEqual(expected, session.QueryDanger(enemy).State, $"charisma {charisma}");
        }
    }

    // ARC-WORLD-2596 (0x57B7F0 step (b), 0x441260; ledger SWB9, VC20): the rest step heals the hero's whole follower tree, a follower of a follower included, in the walk's order.
    [TestMethod]
    public void The_rest_step_heals_the_hero_a_companion_and_an_npc_under_the_companion()
    {
        var scene = Open(enemyAt: new(4, 20));
        var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
        Assert.AreEqual(1, host.FollowerLifeTargets().Count, "before the join only the companion");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        var targets = host.FollowerLifeTargets();
        CollectionAssert.AreEqual(new[] { companion, enemy }, targets.Select(target => target.Entity).ToArray(), "the direct follower, then its own tree");
        int Damage(string entity) => session.QueryLife(targets.Single(target => target.Entity == entity)).View!.Record.State.HitPointDamage;
        foreach (var entity in new[] { companion, enemy })
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, targets.Single(target => target.Entity == entity), new LifeDamage { HitPoints = 5 }).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 5 }).Disposition);
        var hurt = (Damage(companion), Damage(enemy), session.QueryHeroLife()!.Record.State.HitPointDamage);
        Assert.IsTrue(hurt.Item1 > 0 && hurt.Item2 > 0 && hurt.Item3 > 0, $"{hurt}");
        var healed = AreaRestParty.Step(session, host, 2, heal: true);
        Assert.AreEqual(3, healed.Healed, "the hero, the companion and the NPC under it");
        Assert.IsTrue(Damage(companion) < hurt.Item1 && Damage(enemy) < hurt.Item2, "both followers lost hit-point damage");
        Assert.IsTrue(session.QueryHeroLife()!.Record.State.HitPointDamage < hurt.Item3);
    }

    // ARC-WORLD-5400 (0x57B7F0 in the ping 0x45B370; ledger VH16): the hour's poison ticks act after the heal and the end tests, also after the step that ended the rest.
    [TestMethod]
    public void A_poisoned_sleeper_and_follower_are_healed_before_the_hours_tick_and_the_last_tick_follows_the_end()
    {
        var rest = PoisonedRest(wait: false);
        var (scene, live, flow, tested) = rest;
        int Left(SessionLifeTarget target) => scene.Session.QueryLife(target).View!.Status.HitPoints;
        var follower = scene.Host.FollowerLifeTargets().Single();
        Assert.AreEqual((1, 1), (Left(SessionLifeTarget.Hero), Left(follower)), "a tick of 2 before the heal would kill both");
        flow.Press(1);
        live.NowMs += AreaRestFade.DurationMs;
        flow.Tick();
        Assert.HasCount(1, tested);
        Assert.IsGreaterThan(2, tested[0].Hero);
        Assert.AreEqual((tested[0].Hero - 2, tested[0].Follower - 2), (Left(SessionLifeTarget.Hero), Left(follower)), "one late tick each, after the heal");
        Assert.IsNotNull(flow.Run);

        live.NowMs += AreaRestRun.StepGapMs;
        flow.Tick();
        Assert.IsNull(flow.Run);
        Assert.EndsWith($"end={AreaRestEnd.Done}", flow.Log[^1]);
        Assert.HasCount(2, tested);
        Assert.AreEqual((tested[1].Hero - 2, tested[1].Follower - 2), (Left(SessionLifeTarget.Hero), Left(follower)), "the last hour's tick fired in the same frame, after the rest ended");
    }

    // The wait window heals nothing: the tick after the first step's tests kills the hero, and the next step's test ends the rest (0x45D8D0), 200 ms later.
    [TestMethod]
    public void A_sleeper_killed_by_the_hours_tick_ends_the_rest_at_the_next_step()
    {
        var (scene, live, flow, _) = PoisonedRest(wait: true);
        flow.Press(4);
        live.NowMs += AreaRestFade.DurationMs;
        flow.Tick();
        Assert.IsTrue(scene.Session.QueryHeroLife()!.Status.IsDead);
        Assert.EndsWith($"end={AreaRestEnd.Continue}", flow.Log[^1]);
        Assert.IsTrue(flow.Dark);
        live.NowMs += AreaRestRun.StepGapMs;
        flow.Tick();
        Assert.EndsWith($"end={AreaRestEnd.Died}", flow.Log[^1]);
        Assert.IsNull(flow.Run);
        Assert.IsFalse(flow.Dark, "the cover fades in long before the death's 5 s are over");
    }

    // An open rest window over the scene's session: the hero and the companion have 1 hit point left and poison of 250 (2 hit points a tick). `Tested` holds the hit points the end tests saw.
    private static (Scene Scene, AreaRestFlowTests.Live Live, AreaRestFlow Flow, List<(int Hero, int Follower)> Tested) PoisonedRest(bool wait)
    {
        var scene = Open(enemyAt: new(4, 20), companionConstitution: 8); // a constitution of 20 takes no poison
        var session = scene.Session;
        var follower = scene.Host.FollowerLifeTargets().Single();
        foreach (var target in new[] { SessionLifeTarget.Hero, follower })
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetPoisonLevel(session.Version, target, 250).Disposition);
            var left = session.QueryLife(target).View!.Status.HitPoints;
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, target, new LifeDamage { HitPoints = left - 1 }).Disposition);
        }
        var tested = new List<(int, int)>();
        var live = new AreaRestFlowTests.Live
        {
            Session = session, WaitTown = wait,
            SessionJump = (ms, step) => scene.Host.Frames().Jump(ms, step),
            SessionHeal = heal =>
            {
                var healed = AreaRestParty.Step(session, scene.Host, AreaRestRules.GroundHealKind, heal);
                tested.Add((session.QueryHeroLife()!.Status.HitPoints, session.QueryLife(follower).View!.Status.HitPoints));
                return healed;
            },
        };
        var flow = new AreaRestFlow(live, new());
        flow.Open();
        return (scene, live, flow, tested);
    }

    // ARC-WORLD-2117: the leader read is the direct one, never the chain: an NPC led by a companion that is led by the hero reads the companion's charisma, a leaderless NPC reads none.
    [TestMethod]
    public void The_leader_charisma_is_the_direct_leaders_and_none_without_a_leader()
    {
        var scene = Open(enemyAt: new(4, 20), companionCharisma: 12);
        var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
        Assert.IsNull(host.LeaderCharisma(enemy), "no leader");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        Assert.AreEqual(12, host.LeaderCharisma(enemy), "the companion's charisma, not the hero's (the chain's top)");
        Assert.AreEqual(8, host.LeaderCharisma(companion), "the hero's effective charisma for its follower");
    }

    // ARC-WORLD-2117 (0x45DFC0 unforced): an NPC-led follower's unforced leave is refused under an NPC leader of charisma 20 or more or under mind control, and goes through below 20.
    [TestMethod]
    public void An_unforced_leave_of_an_npc_led_follower_reads_the_npc_leaders_charisma()
    {
        var strong = Open(enemyAt: new(4, 20), companionCharisma: 20);
        Assert.AreEqual(GameSessionDisposition.Changed, strong.Session.ForceJoinLeader(strong.Session.Version, strong.Enemy, strong.Companion).Disposition);
        Assert.AreEqual(GameSessionFailure.LeaveRefused, strong.Host.LeaveUnforced(strong.Enemy, false).Failure);
        Assert.AreEqual(strong.Companion, strong.Host.Leader(strong.Enemy), "still led");
        var weak = Open(enemyAt: new(4, 20), companionCharisma: 19);
        Assert.AreEqual(GameSessionDisposition.Changed, weak.Session.ForceJoinLeader(weak.Session.Version, weak.Enemy, weak.Companion).Disposition);
        Assert.AreEqual(GameSessionFailure.LeaveRefused, weak.Host.LeaveUnforced(weak.Enemy, true).Failure, "mind control");
        Assert.AreEqual(GameSessionDisposition.Changed, weak.Host.LeaveUnforced(weak.Enemy, false).Disposition);
        Assert.IsNull(weak.Host.Leader(weak.Enemy));
    }

    // ARC-WORLD-2127 (0x4AA7A0): the wait timer's leader facts are the direct NPC leader's (its effective charisma and Persuasion training, the follower's wait index); none without a leader or under the hero.
    [TestMethod]
    public void The_wait_facts_of_a_follower_of_an_npc_are_the_npc_leaders()
    {
        var scene = Open(enemyAt: new(4, 20), companionCharisma: 12);
        var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
        Assert.IsNull(host.LeaderWaitFacts(enemy), "no leader");
        Assert.IsNull(host.LeaderWaitFacts(companion), "the hero leads the companion: the caller's hero-side facts stand");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        var facts = host.LeaderWaitFacts(enemy);
        Assert.IsNotNull(facts);
        Assert.AreEqual((12, PersuasionTraining.None, false), (facts.LeaderCharisma, facts.LeaderPersuasion, facts.MindControlled), "the companion's charisma, not the hero's");
    }

    // ARC-WORLD-2135 (0x4AD950, "another leader"): the dialog join of an NPC another NPC leads carries that leader's effective charisma; the check refuses it at the hero's charisma (8 here) or more and the join under
    // the hero goes through below it. Without an NPC leader (none, or the hero) the host names none.
    [TestMethod]
    public void The_dialog_join_facts_of_a_follower_of_an_npc_carry_the_npc_leaders_charisma()
    {
        foreach (var (charisma, accepted) in new[] { (8, false), (7, true) })
        {
            var scene = Open(enemyAt: new(4, 20), companionCharisma: charisma);
            var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
            Assert.IsNull(host.OtherLeaderCharisma(enemy), "no leader");
            Assert.IsNull(host.OtherLeaderCharisma(companion), "the hero leads the companion: no other leader");
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
            Assert.AreEqual(charisma, host.OtherLeaderCharisma(enemy));
            // The roster's facts (the dialog host's, AreaConversation.PartyPort) carry the value, and none when it names no other leader (the session then refuses facts of an NPC-led NPC that name none).
            var npcFacts = new AreaCompanionFacts(1, 1, new(-1000, 2001, 2001, 30), 1, 0, 6);
            Assert.AreEqual(charisma, AreaCompanionRoster.Facts(npcFacts, 0, 100, otherLeaderCharisma: host.OtherLeaderCharisma(enemy)).OtherLeaderCharisma);
            Assert.IsNull(AreaCompanionRoster.Facts(npcFacts, 0, 100).OtherLeaderCharisma);
            var rejected = session.JoinParty(session.Version, enemy, AreaCompanionRoster.Facts(npcFacts, 0, 100), false);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InvalidConsentFacts), (rejected.Disposition, rejected.Failure), "facts naming no other leader for an NPC-led NPC");
            var facts = Consent(100) with { OtherLeaderCharisma = host.OtherLeaderCharisma(enemy), NpcLevel = 1 };
            var result = session.JoinParty(session.Version, enemy, facts with { Thresholds = new(-1000, 2001, 2001, 30) }, false);
            if (accepted)
            {
                Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
                Assert.IsNull(host.OtherLeaderCharisma(enemy), "the hero leads it now");
            }
            else
                Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ConsentRefused, (FollowConsent?)FollowConsent.AlreadyInGroup), (result.Disposition, result.Failure, result.Consent));
        }
    }

    // ARC-WORLD-2127 (0x4AA8C0 → 0x4AD950): the host reads the NPC leader's side and the follower's AI row and the unforced unwait runs the follow check against the leader. Both critters are level 1, alignment 0:
    // with the level gate (AI field 8) 0 the follower's level reaches the leader's plus the gate and the check refuses it (nothing changes); with a gate of 5 it passes, twice, and the follower joins again, not forced.
    [TestMethod]
    public void The_unforced_unwait_of_a_follower_waiting_under_an_npc_runs_the_follow_check_against_the_leader()
    {
        foreach (var (gate, accepted) in new[] { (0, false), (5, true) })
        {
            var scene = Open(enemyAt: new(4, 20), companionCharisma: 12, table: ParameterAt(8, gate));
            var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
            Assert.IsNull(host.UnwaitUnforced(enemy), "no NPC leader: no facts");
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, enemy, host.LeaderWaitFacts(enemy)).Disposition);
            var facts = host.LeaderUnwaitFacts(enemy);
            Assert.IsNotNull(facts, "the leader's stats and the follower's AI row are readable");
            Assert.AreEqual((PersuasionTraining.None, 0, 1, 3, 0, 1, gate, false), (facts.LeaderPersuasion, facts.LeaderAlignment, facts.LeaderLevel, facts.MaxFollowers, facts.NpcAlignment, facts.NpcLevel, facts.Thresholds.LevelGate,
                facts.MindControlAccepted), "the companion's side (charisma 12 gives 3 followers) and the follower's");
            var result = host.UnwaitUnforced(enemy);
            Assert.IsNotNull(result);
            if (accepted)
            {
                Assert.AreEqual((GameSessionDisposition.Changed, FollowConsent.Accepted), (result.Value.Disposition, result.Value.Consent));
                Assert.IsFalse(session.QueryCompanion(enemy).WaitFlag);
                CollectionAssert.AreEqual(new[] { enemy }, session.QueryFollowers(companion).ToArray());
            }
            else
            {
                Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ConsentRefused, (FollowConsent?)FollowConsent.LowLevel), (result.Value.Disposition, result.Value.Failure, result.Value.Consent));
                Assert.IsTrue(session.QueryCompanion(enemy).WaitFlag, "a refusal keeps it waiting");
                Assert.AreEqual(companion, host.Leader(enemy));
            }
        }
    }

    // ARC-AI-2624 (0x45DC90 flag 0, ledger PP5, PP13): an NPC thief's base alignment after a steal that moved coins is the hero's step: a good victim lowers it by half the twentieth, truncated; an evil
    // victim lowers an equally evil thief only; the entry the host writes is the stored base the readers see.
    [TestMethod]
    public void A_steal_lowers_the_npc_thiefs_base_alignment_by_the_pick_pocket_step()
    {
        var scene = Open(enemyAt: new(4, 20), companionCharisma: 12, companionAlignment: 40, table: ParameterAt(8, 5));
        var (host, enemy, companion) = (scene.Host, scene.Enemy, scene.Companion);
        host.LowerThiefAlignment(companion, 60);
        Assert.AreEqual(39, host.AlignmentOf(companion), "a = 60: -trunc(trunc(60 / 20) / 2) = -1");
        host.LowerThiefAlignment(companion, 400);
        Assert.AreEqual(29, host.AlignmentOf(companion), "a = 400: -10");
        host.LowerThiefAlignment(companion, 10);
        Assert.AreEqual(29, host.AlignmentOf(companion), "a = 10: the step truncates to 0, nothing changes");
        host.LowerThiefAlignment(enemy, -30);
        Assert.AreEqual(0, host.AlignmentOf(enemy), "an evil victim and a thief at 0, above it: no change");
    }

    // ARC-WORLD-2148 (0x4B0490 for stat 0x13): the alignment the follow check reads is the stat getter's: the stored base, then the changes of stat 19 in the effect list the session holds, clamped. The leader's facts carry
    // its charisma for the dialog's outer check.
    [TestMethod]
    public void The_follow_check_reads_an_npcs_alignment_with_the_effects_on_it_and_the_leaders_charisma()
    {
        var scene = Open(enemyAt: new(4, 20), companionCharisma: 12, companionAlignment: 40, table: ParameterAt(8, 5));
        var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
        Assert.AreEqual((40, 0), (host.AlignmentOf(companion), host.AlignmentOf(enemy)), "the stored bases");
        Assert.IsNull(host.AlignmentOf("oid:critter:elsewhere"));
        var leaderTarget = scene.Combat.Build(session, companion).Combat?.Target ?? throw new AssertFailedException("the companion has no combat build");
        var followerTarget = scene.Combat.Build(session, enemy).Combat?.Target ?? throw new AssertFailedException("the enemy has no combat build");
        EffectChange Align(EffectChangeOperator op, int value) => new(EffectAttributeKind.Stat, AreaCompanionData.AlignmentStat, op, value);
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, leaderTarget, new SessionEffectDefinition(150, [Align(EffectChangeOperator.Add, 100)]), EffectCause.Spell).Failure);
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, followerTarget, new SessionEffectDefinition(151, [Align(EffectChangeOperator.Add, -3000)]), EffectCause.Spell).Failure);
        Assert.AreEqual((140, -1000), (host.AlignmentOf(companion), host.AlignmentOf(enemy)), "base plus the effect, clamped to the stat's range");
        // ARC-COMBAT-5721 (0x55EC90): the NPC's sheet shows the same value divided by ten.
        foreach (var npc in new[] { companion, enemy })
        {
            var fields = scene.Combat.Fields(npc) ?? throw new AssertFailedException("no fields");
            var loaded = AreaAdvancement.Npc(session, npc, fields, _ => null) ?? throw new AssertFailedException("no sheet");
            Assert.AreEqual(host.AlignmentOf(npc)!.Value / 10, AreaNpcSheet.Build(session, "npc", fields, loaded, null, null, null, AreaHoverIndex.TextProfile)!.View.Alignment, npc);
        }
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, enemy, host.LeaderWaitFacts(enemy)).Disposition);
        var facts = host.LeaderUnwaitFacts(enemy);
        Assert.IsNotNull(facts);
        Assert.AreEqual((140, -1000, 12), (facts.LeaderAlignment, facts.NpcAlignment, facts.LeaderCharisma));
    }

    // ARC-AI-2155 (0x4B0490 for stats 0x11 and 0x13, every hostility reader): the facts the kill-on-sight, good-follower, target-choice and morale readers take carry the NPC's level and alignment with the effect list
    // laid over the stored values (clamped), and the hero's carry its stored alignment instead of 0.
    [TestMethod]
    public void Hostility_facts_carry_the_level_and_alignment_the_stat_getter_gives()
    {
        var scene = Open(enemyAt: new(4, 20), companionCharisma: 12, companionAlignment: 40, table: ParameterAt(8, 5));
        var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
        var before = host.Find(companion) ?? throw new AssertFailedException("no facts");
        Assert.AreEqual(40, before.Alignment, "the stored base");
        var target = scene.Combat.Build(session, companion).Combat?.Target ?? throw new AssertFailedException("the companion has no combat build");
        EffectChange Change(int stat, EffectChangeOperator op, int value) => new(EffectAttributeKind.Stat, stat, op, value);
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, target,
            new SessionEffectDefinition(152, [Change(AreaCompanionData.AlignmentStat, EffectChangeOperator.Add, 100), Change(AreaCompanionData.LevelStat, EffectChangeOperator.Add, 3)]), EffectCause.Spell).Failure);
        var after = host.Find(companion) ?? throw new AssertFailedException("no facts");
        Assert.AreEqual((140, before.Level + 3), (after.Alignment, after.Level), "base plus the effect");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ChangeHeroAlignment(session.Version, 250).Disposition);
        Assert.AreEqual((250, 250), (session.QueryHero()?.Alignment, host.Find(Pc)?.Alignment), "the hero's stored alignment, not 0");
        Assert.AreEqual((0, 0), (host.AlignmentOf(enemy), host.Find(enemy)?.Alignment), "an NPC with no effect keeps its stored alignment");
    }

    // 0x4AE0A0 over 0x441260: who follows a companion counts for the hero's party with its level, and stands on the town map (0x566130).
    [TestMethod]
    public void An_npc_led_by_the_heros_companion_counts_in_the_heros_party_and_has_its_marker_on_the_town_map()
    {
        var (session, host, _, enemy, companion) = Open();
        PartyStrength Heros() => MoraleRules.Party(host, Pc, session.Rules.Combat);
        IReadOnlyList<(long X, long Y)> Markers(int map = 1) => AreaTownFollowers.Cells(session, map, null, host);
        Assert.AreEqual(2, Heros().Size);
        CollectionAssert.AreEqual(new[] { (13L, 21L) }, Markers().ToArray());
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        CollectionAssert.AreEqual(new[] { companion, enemy }, host.FollowerTree(Pc).ToArray());
        CollectionAssert.AreEqual(new[] { companion }, host.Followers(Pc).ToArray());
        Assert.AreEqual(new PartyStrength(3, host.Find(Pc)!.Level + host.Find(companion)!.Level + host.Find(enemy)!.Level), Heros());
        CollectionAssert.AreEqual(new[] { (13L, 21L), (10L, 20L) }, Markers().ToArray(), "in the order of the tree");
        Assert.AreEqual(0, Markers(2).Count, "another map");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, enemy).Disposition);
        Assert.AreEqual(2, Heros().Size, "one that waits left the array");
        Assert.AreEqual(1, Markers().Count);
    }

    // 0x4A8940: the healer's targets hold who follows another companion, and its own follower.
    [TestMethod]
    public void A_companion_heals_who_follows_it()
    {
        var (session, host, _, enemy, companion) = Open(healer: true);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        var life = host.FollowerLifeTargets().Single(target => target.Entity == enemy);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = session.QueryLife(life).View!.Status.MaxHitPoints / 3 }).Disposition);
        Assert.IsTrue(host.Heal(companion));
        StringAssert.Contains(host.TraceOf(companion)!.Item, $"heal {enemy} ");
    }

    // ARC-WORLD-1840 (#1322): an NPC leads followers as in the original: the host answers the direct leader (0x45DE00), the chain's player character (0x45DDA0) and the followers of any
    // critter, one faction holds a leader and its followers, and a leave of an NPC leader ends the follower's run as the hero's leave does.
    [TestMethod]
    public void An_npc_led_by_the_heros_companion_has_it_as_leader_the_hero_at_the_top_and_follows_it()
    {
        var scene = Open(enemyAt: new(4, 20));
        var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
        Assert.IsNull(host.Leader(enemy));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        Assert.AreEqual(companion, host.Leader(enemy));
        Assert.AreEqual(Pc, host.PcLeader(enemy), "the companion's leader is the hero");
        Assert.AreEqual(Pc, host.Leader(companion));
        CollectionAssert.AreEqual(new[] { enemy }, host.Followers(companion).ToArray());
        Assert.IsTrue(host.FactionSame(enemy, companion) && host.FactionSame(companion, enemy) && host.FactionSame(Pc, enemy), "the leader, its follower and the hero at the top");
        Assert.IsTrue(host.CatchUp(enemy).HasPcLeader, "the chain query (0x45DDA0) reaches the hero through the companion: ARC-WORLD-2116");
        // Its tick's perform starts the follow goal toward its own leader, not the hero.
        Fire(scene, enemy);
        var run = session.QueryGoals().RunsOf(enemy).Single();
        Assert.AreEqual((GoalType.Follow, companion), (run.Bottom.Goal, run.Bottom.Target), $"{host.TraceOf(enemy)?.Perform}");
        // The leave: no leader, no PC at the top, and the next look ends its run.
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, enemy, new PartyLeave(Force: true)).Disposition);
        Assert.IsNull(host.Leader(enemy));
        Assert.IsNull(host.PcLeader(enemy));
        CollectionAssert.AreEqual(new[] { enemy }, host.ObserveLeaves().ToArray());
        Assert.AreEqual(0, session.QueryGoals().RunsOf(enemy).Length);
    }

    // ARC-COMBAT-4118 (ledger ATB38; 0x4AA990, and 0x4AA8C0 → 0x45DE90 refusing at its own check): a leader handle cleared without a leave interrupts nothing, so the host's look at the leaves ends no run of the
    // former waiter: a wait that runs out under the hero or under an NPC leader, and an unwait under an NPC leader whose join refuses.
    [TestMethod]
    public void A_wait_that_runs_out_and_a_refused_unwait_end_no_run_of_the_former_waiter()
    {
        foreach (var way in new[] { "hero expiry", "NPC leader expiry", "refused join" })
        {
            var scene = Open(enemyAt: new(4, 20), companionCharisma: 12, table: ParameterAt(8, 0));
            var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
            var waiter = way == "hero expiry" ? companion : enemy;
            if (waiter == enemy) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition, way);
            host.ObserveLeaves();
            // Wait index 0: the timer is due at once.
            Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, waiter, new PartyWaitFacts(0, PersuasionTraining.None, 10, false)).Disposition, way);
            host.ObserveLeaves();
            var run = Leftover(host, waiter, GoalType.AttemptSpell);
            if (way == "refused join")
            {
                // The unwait's own check passes by mind control; the join checks again without it and the level gate (0) refuses.
                var facts = host.LeaderUnwaitFacts(enemy) ?? throw new AssertFailedException("no unwait facts");
                var result = session.UnwaitNpcLed(session.Version, enemy, facts with { MindControlAccepted = true, MindControlAcceptedAfterUnlink = false });
                Assert.AreEqual((GameSessionDisposition.Changed, (FollowConsent?)FollowConsent.LowLevel), (result.Disposition, result.Consent), way);
            }
            else
            {
                Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, 10).Disposition, way);
                var pass = session.ProcessEvents(host);
                Assert.AreEqual(GameSessionFailure.None, pass.Failure, way);
                Assert.AreEqual(waiter, pass.Waits.Single().Entity, way);
            }
            Assert.IsTrue(session.QueryCompanion(waiter) is { WaitFlag: false, Standing: CompanionStanding.Free }, way);
            Assert.IsNull(host.Leader(waiter), way);
            Assert.AreEqual(0, host.ObserveLeaves().Count, $"{way}: no leave");
            Assert.IsTrue(Alive(host, run), $"{way}: {host.TraceOf(waiter)?.Event}; {host.TraceOf(waiter)?.Step}");
        }
    }

    // ARC-WORLD-2116 (0x4AD4D0 → 0x43E770): an NPC of the map led through the hero's companion, more than thirty tiles from the hero, is moved onto the hero's cell (the chain's PC, not its immediate leader), and a
    // waiting leader does not hold it back; a waiting NPC-led follower (the flag) stays where it waits.
    [TestMethod]
    public void An_npc_led_through_a_companion_far_from_the_hero_catches_up_onto_the_hero()
    {
        var far = Open(enemyAt: new(60, 20), companionWaits: true);
        var (session, host, enemy, companion) = (far.Session, far.Host, far.Enemy, far.Companion);
        Assert.IsFalse(host.CatchUp(enemy).HasPcLeader, "no leader yet");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        var facts = host.CatchUp(enemy);
        Assert.IsTrue(facts.HasPcLeader && facts.Active && !facts.Waiting && facts.LeaderDistance > AiSchedulerRules.ActivityRange, $"{facts}: the leader waits, the follower is tested alone");
        var tick = Fire(far, enemy);
        Assert.IsTrue(tick.Steps.HasFlag(AiTickSteps.CaughtUp), $"{tick.Steps}");
        Assert.AreEqual(HeroCell, host.Tile(enemy), "it stands on the hero's cell, not the leader's");
        Assert.AreEqual(0, host.DistanceToPc(enemy));
        Assert.AreEqual(0, far.Walks.Jumps, "the follower source did not move it: the NPC mover did");
        var landed = host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.Entered && n.Npc == enemy).ToArray();
        Assert.AreEqual(HeroCell, landed.Single().Cell!.Value, "the landing tile's script is told");

        // A follower of the NPC that waits under it (the wait keeps the leader, so the chain still reaches the hero) stays where it waits.
        var waiting = Open(enemyAt: new(60, 20));
        Assert.AreEqual(GameSessionDisposition.Changed, waiting.Session.ForceJoinLeader(waiting.Session.Version, waiting.Enemy, waiting.Companion).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, waiting.Session.WaitParty(waiting.Session.Version, waiting.Enemy).Disposition);
        Assert.IsTrue(waiting.Host.CatchUp(waiting.Enemy).Waiting);
        Assert.IsFalse(Fire(waiting, waiting.Enemy).Steps.HasFlag(AiTickSteps.CaughtUp));
        Assert.AreEqual(new CellCoord(60, 20), waiting.Host.Tile(waiting.Enemy));
    }

    // ARC-AI-5476 (0x4A9650 → 0x4A9B80, 0x4A9C00): the followers of both sides are told with the event's accidental bit, with which the rule does nothing; the same event without the bit makes them fight.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_heros_stray_shot_leaves_its_companion_out_of_the_fight(RuleMode mode)
    {
        var (session, host, _, enemy, companion) = Open();
        session.SelectRules(mode);
        host.HeroStrayAttacked(enemy);
        Assert.AreEqual("None", host.TraceOf(enemy)?.Event, "the struck NPC's own event ran to its end");
        Assert.AreEqual(SessionCombatant.Hero, session.QueryDanger(enemy).HitBy, "the struck stranger still records the hero");
        Assert.AreEqual($"told Attacker Accidental {enemy}", host.TraceOf(companion)?.Event);
        Assert.AreEqual((DangerState.None, (string?)null), (session.QueryDanger(companion).State, session.QueryDanger(companion).Focus?.Entity), "the companion does not join over a stray hit");
        Assert.IsFalse(host.Holds(companion), "it goes on following");

        host.HeroAttacked(enemy);
        Assert.AreEqual((DangerState.CombatFocus, enemy), (session.QueryDanger(companion).State, session.QueryDanger(companion).Source?.Entity), "a deliberate attack still brings it in");
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void An_npcs_stray_shot_at_the_hero_leaves_the_heros_companion_out_of_the_fight(RuleMode mode)
    {
        var (session, host, _, enemy, companion) = Open();
        session.SelectRules(mode);
        host.AttackEvent(enemy, Pc, AttackEventFlags.Accidental);
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Hero), "the struck hero still responds");
        Assert.AreEqual($"told Victim Accidental {enemy}", host.TraceOf(companion)?.Event);
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State, "the companion does not join over a stray hit");

        host.AttackEvent(enemy, Pc);
        Assert.AreEqual((DangerState.CombatFocus, enemy), (session.QueryDanger(companion).State, session.QueryDanger(companion).Source?.Entity), "a deliberate attack still brings it in");
    }

    [TestMethod]
    public void The_followers_of_an_npc_the_heros_stray_shot_struck_do_not_turn_on_the_hero()
    {
        var (session, host, _, enemy, companion) = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, companion, enemy).Disposition);
        host.HeroStrayAttacked(enemy);
        Assert.AreEqual($"told Victim Accidental {Pc}", host.TraceOf(companion)?.Event);
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State);
    }

    // ARC-WORLD-2116 (0x4A9B80): the attack event tells the followers of any leader; here the attacker is an NPC that leads the companion, so the companion, a follower of that NPC, is told about the hero.
    [TestMethod]
    public void An_npc_attacker_tells_its_own_npc_led_followers()
    {
        var (session, host, _, enemy, companion) = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, companion, enemy).Disposition);
        CollectionAssert.AreEqual(new[] { companion }, host.Followers(enemy).ToArray());
        host.PerformAttack(enemy, Pc);
        Run(host, enemy);
        StringAssert.StartsWith(host.TraceOf(companion)!.Event, "told Attacker", host.TraceOf(companion)?.Event);
    }

    // The NPC's tick, fired through the session's event pass with the host as its world: an immediate tick due 1 ms ahead, the clock moved 10 ms.
    private static AiTickResult Fire(Scene scene, string entity)
    {
        var session = scene.Session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleAiTick(session.Version,
            new SessionAiTickRequest { Entity = entity, Start = SessionAiTickStart.Immediate, DistanceToPc = scene.Host.DistanceToPc(entity) }).Disposition);
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed,
            session.JumpClocks(session.QueryClockSnapshot().Token, 10).Disposition);
        var pass = session.ProcessEvents(scene.Host);
        Assert.AreEqual(GameSessionFailure.None, pass.Failure);
        return pass.AiTicks.Single(f => f.Entity == entity).Tick ?? throw new AssertFailedException("the tick did not run");
    }

    // ARC-DEV-105 (MIG9 S5, 0x4AD4D0): the far branch of a following companion's tick.
    [TestMethod]
    public void A_following_companion_more_than_thirty_tiles_off_catches_up_onto_the_hero_on_its_tick()
    {
        var far = Open(companionAt: new(60, 20));
        var facts = far.Host.CatchUp(far.Companion);
        Assert.IsTrue(facts.HasPcLeader && facts.Active && !facts.Waiting && !facts.Paralyzed, $"{facts}");
        Assert.IsTrue(facts.LeaderDistance > AiSchedulerRules.ActivityRange);
        var tick = Fire(far, far.Companion);
        Assert.IsTrue(tick.Steps.HasFlag(AiTickSteps.CaughtUp), $"{tick.Steps}");
        Assert.AreEqual(AiTickNext.Delay, tick.Next);
        Assert.AreEqual(1, far.Walks.Jumps);
        Assert.AreEqual(HeroCell, far.Walks.Cells[far.Companion], "it stands on the hero's cell");
        Assert.AreEqual(0, far.Host.DistanceToPc(far.Companion));
        // ARC-DEV-328 (B25): the catch-up's move notifies the landing tile's script (0x4AD4D0 → 0x43E770 → 0x444270).
        var landed = far.Host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.Entered).ToArray();
        Assert.AreEqual((far.Companion, HeroCell), (landed.Single().Npc, landed.Single().Cell!.Value));

        // Near the hero nothing moves, a waiting companion stays where it waits, and a free one has no PC leader.
        var near = Open();
        Assert.IsFalse(Fire(near, near.Companion).Steps.HasFlag(AiTickSteps.CaughtUp));
        var waiting = Open(companionAt: new(60, 20), companionWaits: true);
        Assert.IsTrue(waiting.Host.CatchUp(waiting.Companion).Waiting);
        Assert.IsFalse(Fire(waiting, waiting.Companion).Steps.HasFlag(AiTickSteps.CaughtUp));
        Assert.AreEqual(0, waiting.Walks.Jumps);
        var free = Open(companionAt: new(60, 20), free: true);
        Assert.IsFalse(free.Host.CatchUp(free.Companion).HasPcLeader);
    }

    // ARC-AI-1531 (VBG18, 0x4AD4D0): a led NPC the follower source does not hold cannot reach the catch-up. The AI host counts it as gone (AiLifeTarget: an NPC the hero leads that the
    // source lacks is the companions', not the host's own), so the tick finds it dead and never asks the catch-up; and it has no tile of the host's (the scene leaves a led NPC out of its rows),
    // so its distance is -1. Here the host was built with the NPC before the party took it (the joined-since case, the only way a led NPC sits in the host's rows).
    [TestMethod]
    public void A_led_npc_the_follower_source_does_not_hold_is_gone_to_the_tick_so_the_catch_up_is_never_reached()
    {
        var far = Open(enemyAt: new(60, 20), enemyLed: true);
        Assert.IsTrue(far.Host.CatchUp(far.Enemy).HasPcLeader, "the session says the party leads it");
        Assert.IsFalse(far.Walks.Npcs.Any(n => n.Entity == far.Enemy), "the follower source does not hold it");
        Assert.IsNull(far.Host.AiLifeTarget(far.Enemy), "the host counts it as gone");
        var tick = Fire(far, far.Enemy);
        Assert.AreEqual(AiTickSteps.None, tick.Steps, "no animations interrupted, no catch-up");
        Assert.AreEqual(0, far.Walks.Jumps);
        Assert.AreEqual(new CellCoord(60, 20), far.Host.Tile(far.Enemy), "it stays where it stood");
        Assert.AreEqual(0, far.Host.DrainNotices().Count(n => n.Kind == AreaAiNoticeKind.Entered));
        // A free NPC of the host far away has no PC leader: no catch-up either.
        var free = Open(enemyAt: new(60, 20));
        Assert.IsFalse(Fire(free, free.Enemy).Steps.HasFlag(AiTickSteps.CaughtUp));
    }

    // ARC-DEV-105 (MIG9 S5, RL16, RL17): a map with a sector cache starts a heartbeat chain only in a loaded sector; a map without one keeps
    // the delayed first tick of every living NPC.
    [TestMethod]
    public void With_a_sector_cache_the_host_starts_no_chain_for_an_npc_of_an_unloaded_sector()
    {
        var map = new SessionMapId(1);
        var plain = Open();
        Assert.AreEqual(0, plain.Host.ScheduleTicks());
        Assert.IsNotNull(plain.Session.QueryAiTick(plain.Enemy), "no cache: every sector counts as loaded");

        var scene = Open();
        var opened = AreaResidency.Open(scene.Session, map, new(MapResidentRowsStatus.Ready, [new(scene.Enemy, SessionResidentKind.Npc, EnemyCell)], string.Empty),
            new(16, 16), null);
        Assert.AreEqual(SectorsOpenStatus.Open, opened.Sectors);
        Assert.AreEqual(GameSessionFailure.None, scene.Session.TouchSectors(scene.Session.Version, map, [new(200, 200)]).Failure);
        Assert.IsFalse(scene.Session.QuerySectorLoaded(map, ResidentSector.Of(EnemyCell))!.Value);
        Assert.AreEqual(0, scene.Host.ScheduleTicks());
        Assert.IsNull(scene.Session.QueryAiTick(scene.Enemy), "its sector was never loaded: no chain");
        Assert.IsNotNull(scene.Session.QueryAiTick(scene.Companion), "the companion the host runs starts its own, as a created object");

        // The sector's fold starts the chain; a later call leaves the pending tick alone.
        Assert.AreEqual(GameSessionFailure.None, scene.Session.TouchSectors(scene.Session.Version, map, [EnemyCell]).Failure);
        var folded = scene.Session.QueryAiTick(scene.Enemy);
        Assert.IsNotNull(folded);
        Assert.AreEqual(0, scene.Host.ScheduleTicks());
        Assert.AreEqual(folded, scene.Session.QueryAiTick(scene.Enemy));
    }

    // The viewer's order to every follower in reach, with the host's combat facts of the companion (AreaCompanionOrders.Facts).
    private static SessionCompanionOrderResult Order(Scene scene, CompanionOrderType type, SessionCombatant? target = null, bool withHost = true,
        Action<CompanionOrderOutcome>? goals = null, Action<CompanionOrderOutcome, AreaOrderSpeech>? speak = null)
    {
        var consent = new PartyConsentFacts(false, PersuasionTraining.None, 8, 0, 3, null, 50, new(-20, 300, 200, 5), 0, 3, 5);
        var facts = new CompanionOrderFacts(scene.Companion, "companion", 1, false, consent, Combat: scene.Host.OrderFacts(scene.Companion));
        return AreaCompanionOrders.Send(scene.Session, new(type, CompanionOrderAddressing.All, [facts]) { Target = target }, withHost ? scene.Host : null, goals, speak);
    }

    // The original: an order of no type is only the follower's AI pass (0x4C31A0, call 0x4C389D), which is all that is left of a preset said by a hero who is out.
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void A_preset_of_a_hero_who_is_out_leaves_the_follower_only_its_AI_pass(bool unconscious, bool sleeping)
    {
        var scene = Open();
        var words = new BroadcastKeywords([("stop", CompanionOrderType.BackOff)]) { Presets = ["", "", "", "", "#stop", ""] };
        var voice = new AreaOrderVoice(_ => (AreaBroadcastKeywordsStatus.Ready, words, ""), _ => (AreaSleepFilterStatus.Ready, new SleepSpeechFilter("z", []), ""));
        var spoken = voice.Speak("module", new(CompanionOrderType.BackOff, CompanionOrderAddressing.All, []), unconscious, sleeping, CompanionOrderRuleProfile.Original, _ => null).Request!;
        var facts = new CompanionOrderFacts(scene.Companion, "companion", 1, false, Consent(50), Combat: scene.Host.OrderFacts(scene.Companion));
        var outcome = AreaCompanionOrders.Send(scene.Session, spoken with { Followers = [facts] }, scene.Host).Outcomes.Single();
        Assert.AreEqual(CompanionOrderEffect.NoOrder, outcome.Effect);
        Assert.IsNull(outcome.Stop);
        Assert.IsNotNull(outcome.Pass, "its AI pass ran");
    }

    [TestMethod]
    public void The_attack_orders_target_is_the_highlighted_objects_entity()
    {
        var scene = Open();
        Assert.AreEqual(SessionCombatant.Critter(scene.Enemy), AreaCompanionOrders.Target(scene.Combat, scene.Session, 1, Key(0)));
        Assert.IsNull(AreaCompanionOrders.Target(scene.Combat, scene.Session, 1, null), "nothing highlighted: no target (FO3)");
        Assert.IsNull(AreaCompanionOrders.Target(scene.Combat, scene.Session, 1, Key(7)), "an object without a session entity");
        Assert.IsNull(AreaCompanionOrders.Target(scene.Combat, scene.Session, 2, Key(0)), "another map's");
        Assert.AreEqual(SessionCombatant.Hero, AreaCompanionOrders.Target(scene.Combat, scene.Session, 1, Key(9), hero: Key(9)), "the hero's body, marked by a maintain slot");
        Assert.AreEqual(SessionCombatant.Critter(scene.Enemy), AreaCompanionOrders.Target(scene.Combat, scene.Session, 1, Key(0), hero: Key(9)));
        Assert.IsNull(AreaCompanionOrders.Target(scene.Combat, scene.Session, 1, null, hero: Key(9)), "nothing highlighted is not the hero");
    }

    [TestMethod]
    public void An_attack_order_through_the_host_locks_the_companion_and_its_ai_pass_starts_the_attack()
    {
        var scene = Open();
        var (session, host, walks, enemy, companion) = scene;
        var outcome = Order(scene, CompanionOrderType.Attack, AreaCompanionOrders.Target(scene.Combat, scene.Session, 1, Key(0))).Outcomes.Single();
        Assert.AreEqual((CompanionOrderEffect.AttackLocked, true), (outcome.Effect, outcome.Locked), $"{outcome.Effect} {outcome.Failure}");
        var danger = session.QueryDanger(companion);
        Assert.AreEqual((DangerState.CombatFocus, SessionCombatant.Critter(enemy)), (danger.State, danger.Focus), "the ordered attack event's lock (FO3)");
        Assert.IsTrue((danger.Flags & DangerFlags.TargetLocked) != 0);

        // FO1: the follower's AI pass right after its order, through the host: perform starts the attack on the locked target.
        var pass = outcome.Pass ?? throw new AssertFailedException("no AI pass");
        Assert.AreEqual(GameSessionFailure.None, pass.Failure);
        Assert.IsTrue(pass.Pass is { Performed: true }, $"the pass performed: gate {pass.Pass?.Gate?.Stop}");
        var run = host.RunOf(companion) ?? throw new AssertFailedException($"no run: {host.TraceOf(companion)?.Perform}");
        Assert.AreEqual((GoalType.Attack, enemy), (run.Bottom.Goal, run.Bottom.Target));
        Assert.IsTrue(host.Holds(companion));
        StringAssert.Contains(AreaCompanionOrders.Describe(outcome), "pass=performed");

        var notices = Run(host, companion);
        Assert.IsTrue(walks.Steps >= 2, $"it walked up through its own walk ({walks.Steps} steps)");
        Assert.IsTrue(notices.Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == companion && n.Target == enemy), "it strikes the ordered target");
    }

    [TestMethod]
    public void An_attack_order_without_a_target_or_on_the_party_does_nothing_but_the_pass()
    {
        var scene = Open();
        var none = Order(scene, CompanionOrderType.Attack).Outcomes.Single();
        Assert.AreEqual(CompanionOrderEffect.NoTarget, none.Effect);
        Assert.IsNotNull(none.Pass, "the AI pass still runs (FO1)");
        Assert.IsNull(scene.Host.RunOf(scene.Companion), "out of danger the pass's follow is the companion's own walk");
        var party = Order(scene, CompanionOrderType.Attack, SessionCombatant.Critter(scene.Companion)).Outcomes.Single();
        Assert.AreEqual(CompanionOrderEffect.PartyTarget, party.Effect, "outside combat mode the hero's party is refused (FO4)");
        Assert.AreEqual(DangerState.None, scene.Session.QueryDanger(scene.Companion).State);
    }

    [TestMethod]
    public void Without_the_host_an_attack_order_lifts_the_stop_but_fails_and_runs_no_pass()
    {
        var scene = Open();
        Assert.AreEqual(CompanionOrderEffect.Stopped, Order(scene, CompanionOrderType.BackOff, withHost: false).Outcomes.Single().Effect);
        Assert.IsTrue((scene.Session.QueryDanger(scene.Companion).Flags & DangerFlags.NoAttack) != 0, "back off set NO_ATTACK");
        var outcome = Order(scene, CompanionOrderType.Attack, SessionCombatant.Critter(scene.Enemy), withHost: false).Outcomes.Single();
        Assert.AreEqual(CompanionOrderEffect.Failed, outcome.Effect);
        Assert.IsTrue((scene.Session.QueryDanger(scene.Companion).Flags & DangerFlags.NoAttack) == 0, "the attack order lifted it (FO9)");
        Assert.IsNull(outcome.Pass);
        Assert.AreEqual(DangerState.None, scene.Session.QueryDanger(scene.Companion).State);
    }

    [TestMethod]
    public void Back_off_through_the_host_stops_the_fight_and_releases_the_companion_to_its_walk()
    {
        var scene = Open();
        var (session, host, _, enemy, companion) = scene;
        Order(scene, CompanionOrderType.Attack, SessionCombatant.Critter(enemy));
        host.Frames().StepDue();
        Assert.IsNotNull(host.RunOf(companion), "the ordered attack runs");

        var outcome = Order(scene, CompanionOrderType.BackOff).Outcomes.Single();
        Assert.AreEqual(CompanionOrderEffect.Stopped, outcome.Effect, $"{outcome.Failure}");
        Assert.IsTrue(outcome.Stop is { Interrupted: true, NoAttack: true }, "peace with its focus, the interrupt and NO_ATTACK (FO5)");
        var danger = session.QueryDanger(companion);
        Assert.AreEqual(DangerState.None, danger.State);
        Assert.IsTrue((danger.Flags & DangerFlags.NoAttack) != 0);
        Assert.IsTrue(outcome.Pass?.Pass is { Gate.Passed: true }, $"the stop's interrupt came first: the pass's gate finds it idle ({outcome.Pass?.Pass?.Gate?.Stop})");
        Assert.IsNull(host.RunOf(companion), "the attack run ended");
        Assert.IsFalse(host.Holds(companion), "its own walk follows the hero again");
    }

    [TestMethod]
    public void The_start_of_a_journey_ends_the_followers_fight_and_its_end_lets_it_fight_again()
    {
        var scene = Open();
        var (session, host, _, enemy, companion) = scene;
        Order(scene, CompanionOrderType.Attack, SessionCombatant.Critter(enemy));
        host.Frames().StepDue();
        Assert.IsNotNull(host.RunOf(companion), "the follower fights");
        Assert.AreEqual(SessionCombatant.Critter(enemy), session.QueryDanger(companion).Focus);

        var stop = host.StopPartyAttacks();
        Assert.IsTrue(stop.Steps.Single() is { Interrupted: true, NoAttack: true } step && step.Entity == companion, $"{stop.Disposition} {stop.Failure}");
        var danger = session.QueryDanger(companion);
        Assert.AreEqual((DangerState.None, null, true), (danger.State, danger.Focus, danger.Flags.HasFlag(DangerFlags.NoAttack)));
        Assert.IsNull(host.RunOf(companion), "the attack run ended");

        SessionDangerResult Fight() => session.SetDangerState(session.Version, new SessionDangerRequest { Entity = companion, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(enemy), Facts = host.OrderFacts(companion).Setter });
        Assert.AreEqual(DangerState.None, Fight().Transition!.Value.Applied, "NO_ATTACK refuses a new fight on the way");
        Assert.AreEqual(GameSessionDisposition.Changed, session.AllowAttacking(session.Version, SessionCombatant.Hero).Disposition);
        Assert.AreEqual(DangerState.CombatFocus, Fight().Transition!.Value.Applied, "after the journey it fights");
    }

    [TestMethod]
    public void The_start_of_a_journey_stops_the_other_followers_when_ones_combat_facts_do_not_read()
    {
        const string ghost = "oid:unread";
        var scene = Open();
        var (session, host, _, enemy, companion) = scene;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, ghost).Disposition);
        var living = new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } };
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetCombatMode(session.Version, SessionCombatant.Critter(ghost), true, living).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetDangerState(session.Version, new SessionDangerRequest { Entity = ghost, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(enemy), CombatMode = living }).Disposition);
        Order(scene, CompanionOrderType.Attack, SessionCombatant.Critter(enemy));

        var stop = host.StopPartyAttacks();
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InvalidDangerFacts), (stop.Disposition, stop.Failure), "the host has no record of it");
        Assert.AreEqual(companion, stop.Steps.Single().Entity);
        Assert.IsTrue(session.QueryDanger(companion) is { Focus: null } danger && danger.Flags.HasFlag(DangerFlags.NoAttack));
        Assert.IsNull(host.RunOf(companion));
    }

    [TestMethod]
    public void The_start_of_a_journey_without_followers_stops_nobody()
    {
        var scene = Open(free: true);
        var stop = scene.Host.StopPartyAttacks();
        Assert.AreEqual((GameSessionDisposition.NoChange, GameSessionFailure.None, 0), (stop.Disposition, stop.Failure, stop.Steps.Count));
    }

    // A line-of-fire map with one wall piece or one crate on it.
    private sealed class CornerLine((CellCoord Tile, int Edge)? wall, CellCoord? crate) : ILineOfFireMap<AreaObjectRecord>
    {
        private readonly ClearLine _open = new();
        public bool Contains(CellCoord tile) => _open.Contains(tile);
        public CellCoord? Step(CellCoord from, int rotation) => _open.Step(from, rotation);
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) =>
            wall == (tile, edge) ? [new LineOfFirePiece<AreaObjectRecord>(Npc(9, tile), LineOfFirePieceKind.Solid, 0)] : [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) =>
            crate == tile ? [new LineOfFireObject<AreaObjectRecord>(Npc(9, tile), false, 0)] : [];
    }

    // The attacker stands at (x + 1, y + 1) of its target; the wall on the edge between the target's tile and (x, y + 1) stops the diagonal line, the tile (x + 1, y) is open.
    [TestMethod]
    public void An_attacker_at_a_wall_corner_steps_to_a_free_cell_and_strikes_in_Steamwoven_and_stands_in_Original()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            foreach (var hostile in new[] { false, true })
            {
                var struck = hostile ? HeroCell : EnemyCell;
                var start = new CellCoord(struck.X + 1, struck.Y + 1);
                var wall = (new CellCoord(struck.X, struck.Y + 1), 7);
                var (session, host, walks, enemy, companion) = Open(companionAt: hostile ? null : start, enemyAt: hostile ? start : null, line: new CornerLine(wall, null), wall: wall, mode: mode);
                var (attacker, target) = hostile ? (enemy, Pc) : (companion, enemy);
                var name = $"{mode} {(hostile ? "an enemy of the hero" : "a companion")}";
                Assert.IsTrue(host.AttackFacts(attacker, target).ForeignBlocker, name + ": the wall is in the line");
                host.PerformAttack(attacker, target);
                var hit = Run(host, attacker).Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == attacker && n.Target == target);
                Assert.AreEqual((mode == RuleMode.Steamwoven, mode == RuleMode.Steamwoven ? new CellCoord(struck.X + 1, struck.Y) : start), (hit, host.Tile(attacker)!.Value), $"{name}: {host.TraceOf(attacker)?.Step}");
                if (hit) continue;
                // The next attack runs the same way.
                host.PerformAttack(attacker, target);
                Run(host, attacker);
                Assert.AreEqual(start, host.Tile(attacker), name);
            }
    }

    [TestMethod]
    public void In_a_round_the_step_round_the_corner_is_paid_and_Original_ends_the_subturn()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var start = new CellCoord(EnemyCell.X + 1, EnemyCell.Y + 1);
            var wall = (new CellCoord(EnemyCell.X, EnemyCell.Y + 1), 7);
            var critter = SessionCombatant.Critter(Entity(1));
            var world = new AreaCombatWorld(1, () => [new(SessionCombatant.Hero, HeroCell, 0, null), new(critter, start, 0, null), new(SessionCombatant.Critter(Entity(0)), EnemyCell, 0, null)],
                entity => new SessionCombatantFacts { Speed = entity == Entity(1) ? 20 : 7, Life = new LifeFacts() });
            var (session, host, walks, enemy, companion) = Open(companionAt: start, line: new CornerLine(wall, null), wall: wall, mode: mode, round: world);
            Assert.AreEqual(GameSessionFailure.None, session.StartCombatRound(session.Version, world).Failure);
            for (var i = 0; i < 3 && session.QueryCombatRound()!.Actor != critter; i++) session.EndCombatTurn(session.Version, session.QueryCombatRound()!.Actor, world);
            Assert.AreEqual(critter, session.QueryCombatRound()!.Actor, "the companion's subturn");
            var points = session.QueryCombatRound()!.ActionPoints;
            host.ObserveRound(); // the round's start ends the runs of its participants
            host.PerformAttack(companion, enemy);
            var swung = false;
            for (var frame = 0; frame < 100 && !swung && ActsOn(host, companion); frame++)
            {
                host.Frames().AdvanceGame(400);
                swung = host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Swing && n.Npc == companion);
            }
            var left = session.QueryCombatRound() is { } round && round.Actor == critter ? round.ActionPoints : 0;
            Assert.AreEqual((mode == RuleMode.Steamwoven, mode == RuleMode.Steamwoven ? 1 : 0), (swung, walks.Steps), $"{mode}: {host.TraceOf(companion)?.Perform} {host.TraceOf(companion)?.Step}");
            Assert.AreEqual(mode == RuleMode.Steamwoven ? points - TurnBasedRules.StepCost(true, 20) - host.AttackCost(companion) : 0, left, $"{mode}: {points} points before");
        }
    }

    [TestMethod]
    public void A_companion_told_to_wait_makes_no_way_round_a_corner()
    {
        var start = new CellCoord(EnemyCell.X + 1, EnemyCell.Y + 1);
        var wall = (new CellCoord(EnemyCell.X, EnemyCell.Y + 1), 7);
        var (_, host, _, enemy, companion) = Open(companionWaits: true, companionAt: start, line: new CornerLine(wall, null), wall: wall);
        host.PerformAttack(companion, enemy);
        Run(host, companion);
        Assert.AreEqual(start, host.Tile(companion));
    }

    // The Crash Site's case: a thing on a side tile of the corner stops no blow at a target beside the attacker (0x43FE00, the last step), in both rule modes.
    [TestMethod]
    public void A_thing_beside_the_corner_does_not_keep_a_companion_from_striking()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var start = new CellCoord(EnemyCell.X + 1, EnemyCell.Y + 1);
            var crate = new CellCoord(EnemyCell.X, EnemyCell.Y + 1);
            var (_, host, walks, enemy, companion) = Open(companionAt: start, corner: crate, line: new CornerLine(null, crate), mode: mode);
            host.PerformAttack(companion, enemy);
            Assert.IsTrue(Run(host, companion).Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == companion && n.Target == enemy), $"{mode}: {host.TraceOf(companion)?.Step}");
            Assert.AreEqual(0, walks.Steps, $"{mode}: from where it stood");
        }
    }

    [TestMethod]
    public void The_stops_interrupt_ends_the_attack_run_only_of_a_follower_with_a_focus()
    {
        var scene = Open();
        var (session, host, _, enemy, companion) = scene;
        host.PerformAttack(companion, enemy);
        Assert.IsNotNull(host.RunOf(companion));
        Assert.IsFalse(host.StopPartyAttacks().Steps.Single().Interrupted, "no focus to stop");
        Assert.IsNotNull(host.RunOf(companion));

        Assert.AreEqual(GameSessionDisposition.Changed, session.AllowAttacking(session.Version, SessionCombatant.Hero).Disposition);
        Order(scene, CompanionOrderType.Attack, SessionCombatant.Critter(enemy));
        Assert.IsTrue(host.StopPartyAttacks().Steps.Single().Interrupted);
        Assert.IsNull(host.RunOf(companion), "the attack (priority 3) ends");
    }

    // 0x4AA4A0: the interrupt at priority 3 comes before the combat-mode exit, and its end nodes crouch a concealed follower (0x42B090), which the toggle (0x4B3F80) then refuses to take out.
    [TestMethod]
    [DataRow(CompanionOrderType.BackOff, true)]
    [DataRow(CompanionOrderType.BackOff, false)]
    [DataRow(null, true)]
    [DataRow(null, false)]
    public void A_stop_leaves_a_concealed_follower_crouched_in_combat_mode_and_takes_another_out_of_it(CompanionOrderType? order, bool concealed)
    {
        var scene = Open(companionAt: new(EnemyCell.X + 1, EnemyCell.Y));
        var (session, host, _, enemy, companion) = scene;
        Fights(scene, concealed);

        var step = order is { } type ? Order(scene, type).Outcomes.Single().Stop! : host.StopPartyAttacks().Steps.Single();
        Assert.AreEqual((true, !concealed, true), (step.Interrupted, step.LeftCombatMode, step.NoAttack));
        Assert.IsNull(host.RunOf(companion));
        Assert.AreEqual((concealed, concealed ? AiExecutorRules.ConcealedAnimation : 0), (session.QueryCombatMode(SessionCombatant.Critter(companion)), host.ShownAnimation(companion)));
        Assert.IsTrue(session.QueryDanger(companion) is { State: DangerState.None, Focus: null } danger && danger.Flags.HasFlag(DangerFlags.NoAttack));
    }

    // R6892-3: an order of the portrait menu given while the follower itself has the turn, in the middle of its attack: Stay Close interrupts nothing, Back Off, Spread Out and Wait end the attack; while another has it no order starts a run or costs a point.
    [TestMethod]
    [DataRow(CompanionOrderType.StayClose, true, true)]
    [DataRow(CompanionOrderType.SpreadOut, true, false)]
    [DataRow(CompanionOrderType.BackOff, true, false)]
    [DataRow(CompanionOrderType.Wait, true, false)]
    [DataRow(CompanionOrderType.StayClose, false, false)]
    [DataRow(CompanionOrderType.SpreadOut, false, false)]
    [DataRow(CompanionOrderType.BackOff, false, false)]
    [DataRow(CompanionOrderType.Wait, false, false)]
    public void An_order_on_the_followers_own_turn_ends_its_attack_as_the_original_does_and_on_anothers_starts_nothing(CompanionOrderType order, bool own, bool goesOn)
    {
        var start = new CellCoord(EnemyCell.X + 1, EnemyCell.Y);
        var critter = SessionCombatant.Critter(Entity(1));
        var world = new AreaCombatWorld(1, () => [new(SessionCombatant.Hero, HeroCell, 0, null), new(critter, start, 0, null), new(SessionCombatant.Critter(Entity(0)), EnemyCell, 0, null)],
            entity => new SessionCombatantFacts { Speed = entity == Entity(1) ? 20 : 7, Life = new LifeFacts() });
        var scene = Open(companionAt: start, round: world);
        var (session, host, _, enemy, companion) = scene;
        Fights(scene, concealed: false);
        Assert.AreEqual(GameSessionFailure.None, session.StartCombatRound(session.Version, world).Failure);
        for (var i = 0; i < 6 && session.QueryCombatRound()!.Actor == critter != own; i++) session.EndCombatTurn(session.Version, session.QueryCombatRound()!.Actor, world);
        Assert.AreEqual(own, session.QueryCombatRound()!.Actor == critter);
        host.ObserveRound();
        if (own) host.PerformAttack(companion, enemy);
        Assert.AreEqual(own, ActsOn(host, companion), "setup: it attacks in its own turn alone");
        var (run, points, actor) = (host.RunOf(companion)?.Handle, session.QueryCombatRound()!.ActionPoints, session.QueryCombatRound()!.Actor);

        var outcome = Order(scene, order).Outcomes.Single();

        Assert.AreEqual(GameSessionFailure.None, outcome.Failure);
        var after = host.RunOf(companion);
        Assert.AreEqual(goesOn, run is not null && after?.Handle == run && ActsOn(host, companion), $"{after?.Bottom.Goal} {host.TraceOf(companion)?.Perform}");
        if (!own) Assert.IsFalse(ActsOn(host, companion), $"{after?.Bottom.Goal}");
        Assert.AreEqual((actor, points), (session.QueryCombatRound()!.Actor, session.QueryCombatRound()!.ActionPoints), "the order itself costs nothing and passes no turn");
        if (order == CompanionOrderType.BackOff) Assert.IsFalse(session.QueryCombatMode(critter), "it leaves combat mode, whoever has the turn");
        if (order == CompanionOrderType.Wait) Assert.AreEqual(CompanionStanding.Waiting, session.QueryCompanion(companion).Standing);
        if (order == CompanionOrderType.SpreadOut) Assert.AreEqual((true, true), (session.QueryCompanion(companion).SpreadOut, outcome.StartSpreadGoal), "the AI pass after the order (0x4A84F0) may choose over the spread-out goal, whose priority is 2");
    }

    // 0x4D3E20: the interrupt at level 5 (0x4D3D60) comes before the combat-mode exit too.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_change_of_map_keeps_a_concealed_fighting_follower_in_combat_mode_and_takes_another_out_of_it(bool concealed)
    {
        var scene = Open(companionAt: new(EnemyCell.X + 1, EnemyCell.Y));
        var (session, host, _, _, companion) = scene;
        Fights(scene, concealed);
        host.LeaveCombatModeForAnotherMap([companion]);
        Assert.IsNull(host.RunOf(companion));
        Assert.AreEqual((concealed, concealed ? AiExecutorRules.ConcealedAnimation : 0), (session.QueryCombatMode(SessionCombatant.Critter(companion)), host.ShownAnimation(companion)));
    }

    // The companion in an ordered attack run, in combat mode and out of the crouch; under a sneaking hero its concealment flag stays.
    private static void Fights(Scene scene, bool concealed)
    {
        var (session, host, _, enemy, companion) = scene;
        if (concealed) session.ToggleHeroConcealment(session.Version);
        Order(scene, CompanionOrderType.Attack, SessionCombatant.Critter(enemy));
        for (var i = 0; i < 20 && (host.ShownAnimation(companion) == AiExecutorRules.ConcealedAnimation || !session.QueryCombatMode(SessionCombatant.Critter(companion))); i++) host.Frames().AdvanceGame(48);
        Assert.IsNotNull(host.RunOf(companion), "setup: the attack runs");
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Critter(companion)), $"setup: in combat mode ({host.TraceOf(companion)?.Perform} {host.TraceOf(companion)?.Step})");
        Assert.AreNotEqual(AiExecutorRules.ConcealedAnimation, host.ShownAnimation(companion), "setup: it stands or steps");
        Assert.AreEqual(concealed, session.IsConcealed(SessionCombatant.Critter(companion)));
    }

    [TestMethod]
    public void The_heal_skill_check_reads_the_healers_flags_not_the_targets()
    {
        // An undead and mechanical NPC (critter flags 0x20000004) as the target: the check (0x4AE570, HI2) still accepts it.
        var (_, host, _, enemy, companion) = Open(healer: true, enemyFlags: 0x20000004);
        Assert.IsTrue(host.HealSkillAccepts(companion, Entity(2), enemy), "the target's critter flags are not read");
        Assert.IsTrue(host.HealSkillAccepts(companion, Entity(2), Pc));
        Assert.IsFalse(host.HealSkillAccepts(enemy, Entity(2), companion), "the healer's are");
    }

    // ARC-COMBAT-2769: a companion's attack run asks the viewer for the attack ART of its body like an NPC's (0x432700), and the host keeps its play (the pose the viewer draws the companion in).
    // The drawing itself (the viewer drew the companion's stand only) is the ai-follower smoke's check; this holds the host half it relies on.
    [TestMethod]
    public void A_companions_attack_run_asks_for_its_attack_art_and_the_host_plays_it()
    {
        var asked = new List<(string Npc, AreaAiAttackArtRequest Wanted)>();
        var (_, host, _, enemy, companion) = Open(attackArt: (npc, wanted) =>
        {
            asked.Add((npc.Entity, wanted));
            return new AreaAiAttackArt(wanted.Animation, wanted.Weapon, wanted.Shield, 9, 5, 15);
        });
        host.HeroAttacked(enemy);
        host.Perform(companion);
        AreaAiNotice? swing = null;
        for (var frame = 0; frame < 400 && swing is null; frame++)
        {
            host.Frames().AdvanceHost(50);
            swing = host.DrainNotices().FirstOrDefault(n => n.Kind == AreaAiNoticeKind.Swing && n.Npc == companion);
        }
        Assert.IsNotNull(swing, "the companion swings at the enemy");
        Assert.IsTrue(asked.Any(a => a.Npc == companion), $"the companion's attack asked for its attack ART: {string.Join(", ", asked)}");
        Assert.IsNotNull(swing!.Play?.Art, "the swing carries the ART the host timed the attack with");
        Assert.IsNotNull(host.AttackPose(companion, host.NowMs), "the host holds the companion's attack pose for the viewer's drawing");
    }

    [TestMethod]
    public void The_heros_attack_tells_its_companion_which_joins_walks_up_and_strikes()
    {
        var (session, host, walks, enemy, companion) = Open();
        CollectionAssert.AreEqual(new[] { companion }, host.RunCompanions.ToArray());
        Assert.IsFalse(host.Holds(companion), "no fight yet: its own walk follows the hero");

        host.HeroAttacked(enemy);
        var danger = session.QueryDanger(companion);
        Assert.AreEqual(DangerState.CombatFocus, danger.State, $"the attacker's follower reacts to the victim (case 5): {host.TraceOf(companion)?.Event} {host.TraceOf(companion)?.Reaction}");
        Assert.AreEqual(enemy, danger.Source?.Entity, "it fights the hero's victim");
        StringAssert.StartsWith(host.TraceOf(companion)!.Event, "told Attacker ReactToAttack");
        Assert.IsTrue(host.Holds(companion), "a fighting companion is held: it follows nothing");

        host.Perform(companion);
        var run = host.RunOf(companion) ?? throw new AssertFailedException($"no run: {host.TraceOf(companion)?.Perform}");
        Assert.AreEqual((GoalType.Attack, enemy), (run.Bottom.Goal, run.Bottom.Target), "the attack starter's goal on the enemy");

        var notices = Run(host, companion);
        Assert.IsTrue(walks.Steps >= 2, $"it walked up through its own walk ({walks.Steps} steps)");
        Assert.IsTrue(AiExecutorRules.Distance(walks.Cells[companion], EnemyCell) <= 1, "it stands next to the enemy");
        Assert.IsTrue(notices.Any(n => n.Kind == AreaAiNoticeKind.Swing && n.Npc == companion && n.Target == enemy), "it swings at the enemy");
        var hit = notices.Single(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == companion).Result ?? throw new AssertFailedException("no hit result");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, hit.Disposition, $"the session's NPC hit step: {hit.Failure}");
        Assert.AreEqual(AttackRefusal.None, hit.Resolution!.Refusal);
        Assert.IsTrue(walks.Turns > 0, "it turned toward the enemy through its own walk");
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Critter(companion)), "the attempt-attack goal put it into combat mode (AH2)");
    }

    [TestMethod]
    public void An_npc_striking_the_hero_ends_the_heros_dialog()
    {
        // ARC-DEV-271 (GT140): 0x4A9AD0 calls the dialog-end callback (0x5678D0(PC, 0)) when a critter attacks the PC, whoever the dialog partner is.
        var ended = new List<string>();
        // (The hero is in combat mode before the hit already: the swing's start puts a PC target there, 0x42B9C0; the dialog end and the combat mode share the attack event's response.)
        var (session, host, _, enemy, _) = Open(dialogPartner: Entity(7), dialogEnded: ended.Add);
        host.PerformAttack(enemy, Pc);
        Run(host, enemy);
        CollectionAssert.AreEqual(new[] { Entity(7) }, ended, "the strike ended the hero's dialog with its partner");
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Hero), "and the hero entered combat mode");
    }

    [TestMethod]
    public void The_idle_restart_gives_the_hero_a_fidget_in_combat_mode_outside_a_round_and_not_otherwise()
    {
        // ARC-DEV-272 (TH8, TH9): 0x4B4320 starts a fidget for the hero too; here it is the notice an NPC's fidget is.
        var (session, host, _, _, _) = Open();
        var handle = new GoalHandle(1, 1);
        host.IdleRestart(Pc, handle);
        Assert.IsFalse(host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Fidget), "not in combat mode");
        session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        host.IdleRestart(Pc, handle);
        Assert.IsTrue(host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Fidget && n.Npc == Pc), "in combat mode, outside a round");
    }

    [TestMethod]
    public void An_npc_striking_the_hero_ends_no_dialog_when_none_is_open()
    {
        var ended = new List<string>();
        var (_, host, _, enemy, _) = Open(dialogEnded: ended.Add);
        host.PerformAttack(enemy, Pc);
        Run(host, enemy);
        Assert.AreEqual(0, ended.Count);
    }

    [TestMethod]
    public void The_heros_own_attack_ends_no_dialog()
    {
        var ended = new List<string>();
        var (_, host, _, enemy, _) = Open(dialogPartner: Entity(7), dialogEnded: ended.Add);
        host.HeroAttacked(enemy);
        Assert.AreEqual(0, ended.Count, "the victim is an NPC, not the PC");
    }

    [TestMethod]
    public void An_npc_striking_the_hero_tells_the_victims_follower()
    {
        var (session, host, _, enemy, companion) = Open();
        host.PerformAttack(enemy, Pc);
        var notices = Run(host, enemy);
        Assert.IsTrue(notices.Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == enemy), "the enemy struck at the hero");
        var danger = session.QueryDanger(companion);
        Assert.AreEqual((DangerState.CombatFocus, enemy), (danger.State, danger.Source?.Entity),
            $"the victim's follower reacts to the attacker: {host.TraceOf(companion)?.Event} {host.TraceOf(companion)?.Reaction}");
        StringAssert.StartsWith(host.TraceOf(companion)!.Event, "told Victim ReactToAttack");
    }

    [TestMethod]
    public void A_visiting_companion_is_found_by_identity_and_reaches_the_rules()
    {
        // ARC-DEV-075 (MIG2): Virgil, a companion of home map 2 carried to the shown map 1, is described by his home map's record: he is found,
        // stands in scans' squares and in the flee test's party, as any NPC of the shown map.
        var (_, host, _, enemy, companion) = Open(visitor: true);
        var found = host.Find(companion);
        Assert.IsNotNull(found, "his record is his home map's, by identity");
        Assert.AreEqual(HostilityKind.Npc, found.Kind);
        Assert.AreEqual(1, host.RunCompanions.Count);
        CollectionAssert.Contains(host.Square(enemy, 20).ToList(), companion, "a scan's or noise's square holds him");
        CollectionAssert.Contains(host.Followers(Pc).ToList(), companion, "the flee test's party counts him");
        Assert.IsNotNull(host.AiLifeTarget(companion), "his combat values build");
    }

    [TestMethod]
    public void A_visiting_companion_joins_the_heros_fight_walks_up_and_strikes()
    {
        var (session, host, walks, enemy, companion) = Open(visitor: true);
        host.HeroAttacked(enemy);
        var danger = session.QueryDanger(companion);
        Assert.AreEqual((DangerState.CombatFocus, enemy), (danger.State, danger.Source?.Entity),
            $"the hero's follower is told of the attack: {host.TraceOf(companion)?.Event} {host.TraceOf(companion)?.Reaction}");
        StringAssert.StartsWith(host.TraceOf(companion)!.Event, "told Attacker ReactToAttack");
        Assert.IsTrue(host.Holds(companion), "a fighting companion is held: it follows nothing");

        host.Perform(companion);
        var run = host.RunOf(companion) ?? throw new AssertFailedException($"no run: {host.TraceOf(companion)?.Perform}");
        Assert.AreEqual((GoalType.Attack, enemy), (run.Bottom.Goal, run.Bottom.Target));
        var notices = Run(host, companion);
        Assert.IsTrue(walks.Steps >= 2, $"he walked up through his own walk ({walks.Steps} steps)");
        var hit = notices.Single(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == companion).Result ?? throw new AssertFailedException("no hit result");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, hit.Disposition, $"the session's NPC hit step: {hit.Failure}");
        Assert.AreEqual(AttackRefusal.None, hit.Resolution!.Refusal);
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Critter(companion)), "the attempt-attack goal put him into combat mode");
    }

    [TestMethod]
    public void An_npc_striking_the_hero_tells_a_visiting_follower_and_the_npc_can_fight_him()
    {
        var (session, host, _, enemy, companion) = Open(visitor: true);
        host.PerformAttack(enemy, Pc);
        Assert.IsTrue(Run(host, enemy).Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == enemy), "the enemy struck at the hero");
        var danger = session.QueryDanger(companion);
        Assert.AreEqual((DangerState.CombatFocus, enemy), (danger.State, danger.Source?.Entity),
            $"the victim's follower reacts to the attacker: {host.TraceOf(companion)?.Event} {host.TraceOf(companion)?.Reaction}");
        StringAssert.StartsWith(host.TraceOf(companion)!.Event, "told Victim ReactToAttack");

        // The shown map's NPC attacks the visitor: the target resolves (his cell is his own walk's, his build is his home map's).
        host.PerformAttack(enemy, companion);
        var hit = Run(host, enemy).Last(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == enemy && n.Target == companion).Result
            ?? throw new AssertFailedException("no hit result");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, hit.Disposition, $"the session's NPC hit step on the visitor: {hit.Failure}");
        Assert.AreEqual(AttackRefusal.None, hit.Resolution!.Refusal);
    }

    [TestMethod]
    public void A_companion_of_a_home_map_this_run_never_loaded_is_run_through_the_resolvers_on_demand_read()
    {
        var (session, host, _, enemy, companion) = Open(visitor: true, onDemand: true);
        Assert.AreEqual(0, ((HomeSource)HomeSources[^1]).Reads, "nothing read the home map before the AI host asked");
        Assert.IsNotNull(host.Find(companion));
        Assert.AreEqual(1, ((HomeSource)HomeSources[^1]).Reads, "the AI host's own question read the home map once");
        // ARC-RENDER-3126: the heartbeat's cheap question answers as Find does.
        foreach (var id in new[] { AiSchedulerRules.Pc, enemy, companion, "oid:nobody" }) Assert.AreEqual(host.Find(id) is not null, host.Knows(id), id);
        host.HeroAttacked(enemy);
        Assert.AreEqual(DangerState.CombatFocus, session.QueryDanger(companion).State, $"{host.TraceOf(companion)?.Event}");
        CollectionAssert.Contains(host.Square(enemy, 20).ToList(), companion);
    }

    [TestMethod]
    public void A_companion_whose_home_cannot_be_read_stays_out_of_the_rules_instead_of_stopping_the_game()
    {
        // The ARC-DEV-065 fault (the follower rule met an object the world could not describe) stays closed for the one case left: no record.
        var (session, host, _, enemy, companion) = Open(visitor: true, homeless: true);
        Assert.IsNull(host.Find(companion), "no reachable map lists him");
        Assert.IsFalse(host.Knows(companion), "ARC-RENDER-3126: Knows answers as Find does");
        Assert.AreEqual(1, host.RunCompanions.Count, "his walk is still the host's follower walk");
        host.PerformAttack(enemy, Pc);
        Assert.IsTrue(Run(host, enemy).Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == enemy), "the enemy struck at the hero");
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State, "he is not told of the attack");
        Assert.IsNull(host.TraceOf(companion)?.Event);
        host.HeroAttacked(enemy);
        CollectionAssert.DoesNotContain(host.Square(enemy, 20).ToList(), companion);
        CollectionAssert.DoesNotContain(host.Followers(Pc).ToList(), companion);
    }

    [TestMethod]
    public void A_waiting_companion_is_not_told_and_a_peaceful_one_follows_by_its_own_walk()
    {
        var (session, host, walks, enemy, companion) = Open(companionWaits: true);
        host.HeroAttacked(enemy);
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State, "tell followers skips waiting NPCs (0x4411C0)");
        Assert.IsFalse(host.Holds(companion));

        var (_, peaceful, _, _, follower) = Open();
        peaceful.Perform(follower);
        Assert.IsNull(peaceful.RunOf(follower), "the follow goal is the companion's own walk's, not the host's");
        Assert.AreEqual("Follow by its own walk", peaceful.TraceOf(follower)?.Perform);
        Assert.IsFalse(peaceful.Holds(follower));
        Assert.AreEqual(0, walks.Steps);
    }

    [TestMethod]
    public void Without_followers_in_the_scene_the_companion_is_not_run()
    {
        var (session, host, _, enemy, companion) = Open(followers: false);
        Assert.AreEqual(0, host.RunCompanions.Count);
        host.HeroAttacked(enemy);
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State, "only the companions the host runs are told");
        Assert.IsFalse(host.Holds(companion));
    }

    [TestMethod]
    public void Next_to_the_enemy_past_a_corner_object_it_is_in_range_and_there_is_no_route()
    {
        // The companion stands diagonally next to the enemy, a scenery object on one corner of the diagonal: the range test counts only walls
        // (0x425840, ledger R6276-4), and the approach gives no route for a target next to the walker (AP2), as in the original.
        var (_, host, _, enemy, companion) = Open(companionAt: new(11, 21), corner: new(11, 20));
        Assert.IsTrue(host.FirstStepClear(companion, enemy, false), "the object on the corner does not count");
        Assert.IsNull(host.PlanPath(companion, new AiPathRequest(AiPathKind.Attack, enemy, null, 1, false, false)), "no route next to the target (AP2)");
        // Without the corner object the diagonal is clear: the enemy's own T0 record on its cell does not block (AP1, the target no-block).
        var (_, open, _, _, next) = Open(companionAt: new(11, 21));
        Assert.IsTrue(open.FirstStepClear(next, enemy, false));
    }

    [TestMethod]
    public void A_door_that_does_not_open_is_in_the_way_of_the_range_test_in_Steamwoven_only()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            // Two tiles from the enemy on a straight line, a locked door on the first tile's edge.
            var at = new CellCoord(EnemyCell.X, EnemyCell.Y + 2);
            var edge = (int)Arcanum.Simulation.Navigation.RoutePlanner.Toward(at, EnemyCell);
            var (_, host, _, enemy, companion) = Open(companionAt: at, wall: (at, edge), mode: mode);
            foreach (var flight in new[] { false, true }) Assert.AreEqual(mode == RuleMode.Original, host.FirstStepClear(companion, enemy, flight), $"{mode}, flight {flight}");
        }
    }

    [TestMethod]
    public void After_its_fight_the_companion_is_released_to_its_own_walk()
    {
        var (session, host, _, enemy, companion) = Open(companionAt: new(11, 20));
        host.HeroAttacked(enemy);
        host.Perform(companion);
        Assert.IsTrue(host.Holds(companion));
        Run(host, companion);
        Assert.IsTrue(host.Holds(companion), "still fighting: its danger state is not NONE");
        // The fight ends: the setter's NONE (as the danger update's calm-down asks it).
        var calm = session.SetDangerState(session.Version, new SessionDangerRequest { Entity = companion, State = DangerState.None });
        Assert.AreNotEqual(GameSessionDisposition.Rejected, calm.Disposition, calm.Failure.ToString());
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State);
        Assert.IsFalse(host.Holds(companion), "in state NONE without a run its own walk follows the hero again");
        host.Perform(companion);
        Assert.IsNull(host.RunOf(companion));
        Assert.AreEqual("Follow by its own walk", host.TraceOf(companion)?.Perform);
    }

    [TestMethod]
    public void The_companions_step_onto_its_own_home_record_is_not_refused()
    {
        // The planner moves a companion's T0 record (it stands elsewhere); the step test must agree, or the route is planned and refused
        // step by step for ever. A map NPC's record on its cell still blocks a walker's step there (the enemy at (10, 20)).
        var (_, host, _, enemy, companion) = Open(companionAt: new(13, 21), companionHome: new(12, 21));
        Assert.AreEqual(AiStepBlock.Clear, host.StepBlocked(companion, new(12, 21), false), "its own home record does not block it");
        var (_, other, _, wolf, next) = Open(companionAt: new(11, 21));
        Assert.AreEqual(AiStepBlock.Occupied, other.StepBlocked(next, EnemyCell, false), "the living enemy on its cell (LivingCritterOn)");
        Assert.IsNotNull(enemy); Assert.IsNotNull(wolf);
    }

    [TestMethod]
    public void Out_of_combat_mode_an_NPCs_walk_plans_through_a_living_critter_under_Original_only()
    {
        // ARC-AI-3997 (ledger LR14): the enemy's record stands on (10, 20), between the companion on (9, 20) and the tiles east of it.
        var from = new CellCoord(9, 20);
        var walk = new AiPathRequest(AiPathKind.ToTile, null, new CellCoord(12, 20), 0, false, false);
        var ontoCritter = new AiPathRequest(AiPathKind.ToTile, null, EnemyCell, 0, false, false);
        var approach = new AiPathRequest(AiPathKind.Attack, Pc, null, 1, false, false);
        var (session, host, _, _, companion) = Open(companionAt: from);
        CollectionAssert.DoesNotContain(host.PlanPath(companion, walk)!.Steps.ToArray(), EnemyCell, "Steamwoven plans around it");
        // A diagonal step past the critter's record: its corner closes the step.
        Assert.AreEqual(AiStepBlock.CannotStart, host.StepBlocked(companion, new(10, 19), false));
        session.SelectRules(RuleMode.Original);
        CollectionAssert.Contains(host.PlanPath(companion, walk)!.Steps.ToArray(), EnemyCell, "Original passes it outside combat mode");
        Assert.AreEqual(AiStepBlock.Clear, host.StepBlocked(companion, new(10, 19), false), "the step's terrain test passes the corner critter too");
        Assert.AreEqual(AiStepBlock.Occupied, host.StepBlocked(companion, EnemyCell, false), "the cell stepped onto, the path's last step");
        Assert.IsNull(host.PlanPath(companion, ontoCritter), "a living critter on the goal refuses the plan (DC2)");
        CollectionAssert.DoesNotContain(host.PlanPath(companion, approach)!.Steps.ToArray(), EnemyCell, "the attack's approach never asks to pass (0x4280D0)");
        Assert.IsNotNull(host.EnterCombatMode(companion));
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Critter(companion)));
        CollectionAssert.DoesNotContain(host.PlanPath(companion, walk)!.Steps.ToArray(), EnemyCell, "in its own combat mode they block");
    }

    [TestMethod]
    public void A_written_hold_holds_the_step_start_and_an_entangled_critter_plans_no_path()
    {
        // ARC-DEV-302 (GT148, GT149): the AI host reads the flags the spells wrote over the NPC's data.
        var (session, host, _, enemy, companion) = Open(companionAt: new(11, 21));
        var toTile = new AiPathRequest(AiPathKind.ToTile, null, new CellCoord(14, 22), 0, false, false);
        Assert.IsNotNull(host.PlanPath(companion, toTile));
        Assert.AreEqual(AiStepBlock.Clear, host.StepBlocked(companion, new(12, 21), false));
        Assert.IsTrue(host.Active(companion));
        Assert.AreEqual(GameSessionDisposition.Changed,
            session.WriteObjectFlag(session.Version, companion, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true).Disposition);
        Assert.AreEqual(AiStepBlock.Held, host.StepBlocked(companion, new(12, 21), false));
        Assert.IsTrue(host.Paralysed(companion));
        Assert.IsFalse(host.Active(companion), "paralysed (0x45D790)");
        Assert.IsNotNull(host.PlanPath(companion, toTile), "a paralysed critter still plans");
        session.WriteObjectFlag(session.Version, companion, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, false);
        session.WriteObjectFlag(session.Version, companion, SessionObjectFlagField.Spell, SessionSpellCaster.EntangledSpellFlag, true);
        Assert.AreEqual(AiStepBlock.Clear, host.StepBlocked(companion, new(12, 21), false), "entangled is not tested at the step start");
        Assert.IsTrue(host.Active(companion), "entangled is not in can-act");
        Assert.IsNull(host.PlanPath(companion, toTile), "the path set-up refuses an entangled critter");
        Assert.AreEqual(0, host.InterruptForHold(companion), "no run to end");
        Assert.AreEqual(0, host.InterruptForHold("oid:none"), "not a critter this host runs");
        Assert.IsNotNull(enemy);
    }

    // ---- ARC-WORLD-119: free companions ----

    [TestMethod]
    public void A_free_companion_is_run_as_any_leaderless_npc()
    {
        var (session, host, walks, enemy, companion) = Open(free: true);
        Assert.IsFalse(session.QueryCompanion(companion).LedByPc);
        CollectionAssert.AreEqual(new[] { companion }, host.RunCompanions.ToArray(), "the host runs the free companion too");
        host.Perform(companion);
        Assert.AreEqual("Routine", host.TraceOf(companion)?.Perform, "out of danger, without a leader: the routine, no follow");
        // ARC-DEV-170 (B06): the routine is the unforced route steps now; the fixture's row stores the standpoint (0, 0) far from the companion, so the free companion walks back to it
        // (goal 7), as a former follower walks to its standpoint in the original. That walk is the host's own run, which holds the companion; interrupted, its own walk is free again.
        Assert.AreEqual(GoalType.MoveNearTile, host.RunOf(companion)?.Bottom.Goal, "route: " + host.TraceOf(companion)?.Route);
        host.InterruptAnimations(companion);
        Assert.IsNull(host.RunOf(companion));
        Assert.IsFalse(host.Holds(companion));

        host.HeroAttacked(enemy);
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State, "no longer the hero's follower: not told (0x4A9B80)");

        // The enemy strikes it: as any victim it reacts to its attacker (here a flight, the morale rule's answer for these rows). ARC-DEV-292: the strike also gives it its immediate AI pass
        // (0x4B52FC), whose danger update takes a flight on to a surrender (FLEE -> SURRENDER on the next fleeing pass, A4), so the state after the hit may be either.
        host.PerformAttack(enemy, companion);
        Run(host, enemy);
        var danger = session.QueryDanger(companion);
        Assert.IsTrue(danger.State is DangerState.Flee or DangerState.CombatFocus or DangerState.Surrender && danger.Source?.Entity == enemy,
            $"the victim reacts to the attack: {danger.State} {host.TraceOf(companion)?.Event} {host.TraceOf(companion)?.Reaction}");
        Assert.IsTrue(host.Holds(companion), "a companion in danger is held: its walk goes where the host steps it");

        // In COMBAT_FOCUS on the enemy (as a danger update's fight sets it) perform starts the attack, which it walks up and strikes
        // through its own walk.
        var focus = session.SetDangerState(session.Version, new SessionDangerRequest { Entity = companion, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(enemy) });
        Assert.AreNotEqual(GameSessionDisposition.Rejected, focus.Disposition, focus.Failure.ToString());
        host.Perform(companion);
        var run = host.RunOf(companion) ?? throw new AssertFailedException($"no run: {host.TraceOf(companion)?.Perform}");
        Assert.AreEqual((GoalType.Attack, enemy), (run.Bottom.Goal, run.Bottom.Target));
        var enemyBefore = host.Tile(enemy)!.Value;
        var notices = Run(host, companion);
        Assert.IsTrue(notices.Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Npc == companion && n.Target == enemy), "it strikes the enemy");
        // ARC-DEV-292: the struck enemy gets its immediate pass at the hit and may step at once, so the cell it stood on when the companion set out is the one the strike is read against.
        Assert.AreEqual(1, AiExecutorRules.Distance(walks.Cells[companion], enemyBefore), "from the cell next to it, where its own walk stands");
    }

    [TestMethod]
    public void The_curse_through_the_host_frees_the_follower_ends_its_run_and_runs_the_attack_event_before_its_pass()
    {
        var scene = Open();
        var (session, host, _, enemy, companion) = scene;
        host.HeroAttacked(enemy);
        host.Perform(companion);
        Assert.AreEqual(enemy, host.RunOf(companion)?.Bottom.Target, "it fights the hero's victim");

        // The order's host part sees the leave first: by its goals (right after the look) the run on the enemy has ended (FO20).
        var runAtGoals = (GoalType?)GoalType.Attack;
        var outcome = Order(scene, CompanionOrderType.Curse, goals: _ => runAtGoals = host.RunOf(companion)?.Bottom.Goal).Outcomes.Single();
        Assert.AreEqual(CompanionOrderEffect.Cursed, outcome.Effect, $"{outcome.Failure}");
        Assert.IsNull(runAtGoals, "the leave's interrupt ended the run inside the order, before the attack event and the pass");
        Assert.IsFalse(session.QueryCompanion(companion).LedByPc, "the curse's leave (FO2)");
        StringAssert.Contains(AreaCompanionOrders.Describe(outcome), "curse-attack");
        // The hero's attack event on it (loudness 1, no flags): the former follower, no longer the hero's, reacts to it (here a flight
        // from the stronger hero) and its pass runs after the event; the leave's interrupt had ended its run on the enemy (FO20).
        StringAssert.StartsWith(host.TraceOf(companion)?.Reaction, "Weigh Flee", "it reacted to the hero's attack, not as the attacker's follower");
        var danger = session.QueryDanger(companion);
        Assert.IsTrue(danger.State is DangerState.Flee or DangerState.Surrender && danger.Source?.IsHero == true,
            $"it flees the hero: {danger.State} {danger.Source?.Entity} {host.TraceOf(companion)?.Event} {host.TraceOf(companion)?.Setter}");
        Assert.IsTrue(outcome.Pass?.Pass is { Performed: true }, $"the pass after the event performed: {outcome.Pass?.Pass?.Gate?.Stop}");
        StringAssert.StartsWith(host.TraceOf(companion)?.Perform, "Flee", "the pass's perform is the flight's");
        Assert.AreNotEqual(enemy, host.RunOf(companion)?.Bottom.Target, "the run on the enemy is gone");
        Assert.IsTrue(host.RunCompanions.Contains(companion), "the host still runs it, now as a free NPC");
        Assert.AreEqual(0, host.ObserveLeaves().Count, "the leave was seen once, inside the order");

        // Without the host the curse frees the follower and runs no attack event.
        var other = Open();
        var bare = Order(other, CompanionOrderType.Curse, withHost: false).Outcomes.Single();
        Assert.AreEqual((CompanionOrderEffect.Cursed, (SessionAiResult?)null), (bare.Effect, bare.Pass));
        Assert.AreEqual(DangerState.None, other.Session.QueryDanger(other.Companion).State);
    }

    // ARC-UI-2085 (0x4C31A0 case 7): the curse's race line is said after the leave and before the attack event, once, through both paths of the order.
    [TestMethod]
    public void The_curse_says_its_race_line_after_the_leave_and_before_the_attack_event()
    {
        var scene = Open();
        var (session, host, _, _, companion) = scene;
        var said = new List<string>();
        Order(scene, CompanionOrderType.Curse, speak: (outcome, speech) =>
        {
            said.Add($"{speech} {outcome.Entity} led={session.QueryCompanion(companion).LedByPc} danger={session.QueryDanger(companion).State}");
        });
        CollectionAssert.AreEqual(new[] { $"CurseRace {companion} led=False danger=None" }, said, "after the leave, before the hero's attack event reached it");
        Assert.AreNotEqual(DangerState.None, session.QueryDanger(companion).State, "the attack event followed");

        // Without the host the line is said all the same (no event follows).
        var bare = Open();
        var bareSaid = new List<AreaOrderSpeech>();
        Order(bare, CompanionOrderType.Curse, withHost: false, speak: (_, speech) => bareSaid.Add(speech));
        CollectionAssert.AreEqual(new[] { AreaOrderSpeech.CurseRace }, bareSaid);

        // A refused leave (no outcome with the insult) says nothing: other orders never name the race line.
        var other = Open();
        var none = new List<AreaOrderSpeech>();
        Order(other, CompanionOrderType.Wait, speak: (_, speech) => none.Add(speech));
        Assert.AreEqual(0, none.Count);
    }

    // ARC-UI-2085 (0x4C31A0 case 4): the move order says the acknowledgement when its please-move goal started, the refusal when it did not (a busy follower).
    [TestMethod]
    public void The_move_order_says_its_acknowledgement_or_refusal_by_whether_goal_68_started()
    {
        var scene = Open();
        var (_, host, _, enemy, companion) = scene;
        var said = new List<(AreaOrderSpeech Speech, GoalType? Goal)>();
        Order(scene, CompanionOrderType.Move, speak: (_, speech) => said.Add((speech, host.RunOf(companion)?.Bottom.Goal)));
        CollectionAssert.AreEqual(new[] { (AreaOrderSpeech.MoveAcknowledge, (GoalType?)GoalType.PleaseMove) }, said, "an idle follower steps aside");

        // A follower with a main run is busy: the starter refuses, the refusal line is said and the run stays.
        var busy = Open();
        busy.Host.HeroAttacked(enemy);
        busy.Host.Perform(busy.Companion);
        Assert.IsNotNull(busy.Host.RunOf(busy.Companion));
        var refused = new List<(AreaOrderSpeech Speech, GoalType? Goal)>();
        Order(busy, CompanionOrderType.Move, speak: (_, speech) => refused.Add((speech, busy.Host.RunOf(busy.Companion)?.Bottom.Goal)));
        Assert.AreEqual(AreaOrderSpeech.MoveRefusal, refused.Single().Speech);
        Assert.AreNotEqual(GoalType.PleaseMove, refused.Single().Goal);

        // Without the host nothing is asked and nothing is said.
        var bare = Open();
        var none = new List<AreaOrderSpeech>();
        Order(bare, CompanionOrderType.Move, withHost: false, speak: (_, speech) => none.Add(speech));
        Assert.AreEqual(0, none.Count);
    }

    [TestMethod]
    public void A_leave_outside_an_order_ends_the_leavers_run_and_so_does_a_join()
    {
        var (session, host, _, enemy, companion) = Open();
        host.HeroAttacked(enemy);
        host.Perform(companion);
        host.PerformAttack(enemy, companion);
        Assert.IsNotNull(host.RunOf(companion));
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, companion, new PartyLeave(Force: true)).Disposition);
        host.Frames().StepDue();
        Assert.IsNull(host.RunOf(companion), "the leave's interrupt at priority 5 ended its run (FO20)");
        Assert.AreEqual("left the hero", host.TraceOf(companion)?.Event);
        Assert.IsNotNull(host.RunOf(enemy), "another NPC's run goes on");

        // ARC-COMBAT-4112 (ATB37): a join ends a free companion's run too: 0x45DE90 calls 0x45EE30 with its leader's concealment, whatever it is, and 0x45EE90 interrupts at level 5.
        var (joining, freeHost, _, wolf, loner) = Open(free: true);
        freeHost.PerformAttack(loner, wolf);
        Assert.IsNotNull(freeHost.RunOf(loner));
        Assert.AreEqual(GameSessionDisposition.Changed, joining.ForceJoinParty(joining.Version, loner).Disposition);
        Assert.IsNull(freeHost.RunOf(loner), "the join ended its run at the write");
        Assert.AreEqual(0, freeHost.ObserveLeaves().Count, "a join is no leave");
        freeHost.Frames().StepDue();
        freeHost.PerformAttack(loner, wolf);
        Assert.IsNotNull(freeHost.RunOf(loner), "setup: it runs again");
        Assert.AreEqual(GameSessionDisposition.Changed, joining.LeaveParty(joining.Version, loner, new PartyLeave(Force: true)).Disposition);
        CollectionAssert.AreEqual(new[] { loner }, freeHost.ObserveLeaves().ToArray(), "a leave after the join is answered too");
    }

    private sealed class OpenPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    private static GoalHandle Leftover(AreaAiHost host, string owner, GoalType goal)
    {
        var started = host.Session.StartGoal(new(owner, GoalStarters.NoInterrupt, new GoalFrame(goal)), new OpenPorts());
        Assert.IsTrue(started.Started, $"{goal}: {started.Failure} {started.Outcome}");
        return started.Handle!.Value;
    }

    private static bool Alive(AreaAiHost host, GoalHandle handle) => host.Session.QueryGoals().TryGet(handle, out var run) && !run.Done;

    /// <summary>
    /// ARC-DEV-135 (MIG13 S5): the follower's own walk interrupts what a fight left at level 3 by the table's rule (a walk ends, a spell attempt, priority 4, goes on), and
    /// a leave interrupts at level 5 (a spell attempt ends there, a dying run, priority 5, refuses).
    /// </summary>
    [TestMethod]
    public void The_follower_branch_interrupts_a_leftover_run_at_level_3_by_the_tables_rule()
    {
        // ARC-AI-1523: the leader is far (past 4 tiles), so the follow starter takes its start path, which is the one that interrupts.
        var (session, host, _, _, companion) = Open(companionAt: new(60, 20));
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State);
        var attempt = Leftover(host, companion, GoalType.AttemptSpell);
        host.Perform(companion);
        Assert.AreEqual("Follow by its own walk", host.TraceOf(companion)?.Perform);
        Assert.IsTrue(Alive(host, attempt), "level 3 does not end a spell attempt (priority 4): it goes on");
        Assert.IsTrue(host.Holds(companion), "so the host still holds the walk");

        // Free of it, a walk (priority 2) left from the fight is ended by the same interrupt.
        host.Session.KillGoals(companion);
        host.Session.DrainGoalEnds();
        var walk = Leftover(host, companion, GoalType.MoveToTile);
        host.Perform(companion);
        Assert.AreEqual("Follow by its own walk", host.TraceOf(companion)?.Perform);
        Assert.IsFalse(Alive(host, walk), "a walk is ended at level 3");
        Assert.IsNull(host.RunOf(companion));
        Assert.IsFalse(host.Holds(companion), "and its own walk follows the hero again");
    }

    /// <summary>
    /// ARC-AI-1523 (VBG12, 0x4346A0): the follow starter interrupts only on its start path; with the leader near (4 tiles, 7 spread out) or a follow run kept it ends nothing, so a companion's
    /// please-move (68) goes on instead of being ended by the follower branch (the far case, where the starter starts, is the level-3 test above).
    /// </summary>
    [TestMethod]
    public void A_follow_that_keeps_the_run_or_finds_the_leader_near_does_not_interrupt_a_please_move()
    {
        var (session, host, _, _, companion) = Open();
        Assert.AreEqual(DangerState.None, session.QueryDanger(companion).State);
        var move = Leftover(host, companion, GoalType.PleaseMove);
        host.Perform(companion);
        StringAssert.Contains(host.TraceOf(companion)!.Perform, "Follow by its own walk");
        Assert.IsTrue(Alive(host, move), "the leader is near: the follow starter ends nothing, the please-move goes on");
        Assert.IsTrue(host.Holds(companion), "so the host still holds the walk until the move is done");
    }

    [TestMethod]
    public void A_follow_that_finds_an_equal_run_queued_does_not_interrupt_the_companions_run()
    {
        // The leader is far; a follow run of the companion stands (the starter's duplicate test, AlreadyQueued): the starter keeps it and ends nothing.
        var (_, host, _, _, companion) = Open(companionAt: new(60, 20));
        var follow = Leftover(host, companion, GoalType.Follow);
        host.Perform(companion);
        StringAssert.Contains(host.TraceOf(companion)!.Perform, "Follow by its own walk");
        Assert.IsTrue(Alive(host, follow), "an equal follow run is kept, no interrupt");
    }

    [TestMethod]
    public void A_leave_interrupts_at_level_5_which_ends_a_spell_attempt_and_leaves_a_dying_run()
    {
        var (session, host, _, _, companion) = Open();
        host.ObserveLeaves();
        var attempt = Leftover(host, companion, GoalType.AttemptSpell);
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, companion, new PartyLeave(Force: true)).Disposition);
        CollectionAssert.AreEqual(new[] { companion }, host.ObserveLeaves().ToArray(), "level 5 ends a priority 4 run (5 > 4)");
        Assert.IsFalse(Alive(host, attempt));

        var (other, otherHost, _, _, leaver) = Open();
        otherHost.ObserveLeaves();
        var dying = Leftover(otherHost, leaver, GoalType.Dying);
        Assert.AreEqual(GameSessionDisposition.Changed, other.LeaveParty(other.Version, leaver, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(0, otherHost.ObserveLeaves().Count, "a priority 5 run refuses level 5: nothing was freed");
        Assert.IsTrue(Alive(otherHost, dying), "it goes on");
        StringAssert.Contains(otherHost.TraceOf(leaver)?.Step, "interrupt 5 refused");
    }

    /// <summary>
    /// ARC-DEV-129: the follower smoke's pick of a follower: the heal skill check refuses an undead (critter flag 0x4) or mechanical
    /// (0x20000000) healer (0x4AE570), and the danger setter's rule 1 keeps an invulnerable (object flag 0x400000) or nigh-invulnerable
    /// (critter flag 2 0x200) NPC out of a fight (0x4AABE0); a plain human fits.
    /// </summary>
    [TestMethod]
    public void TheSmokeFollowerMustHealAndFight()
    {
        Assert.IsTrue(AreaAiHost.CanHealAndFight(0, 0, 0));
        Assert.IsTrue(AreaAiHost.HealSkillUsable(0));
        Assert.IsFalse(AreaAiHost.HealSkillUsable(0x4), "undead");
        Assert.IsFalse(AreaAiHost.HealSkillUsable(0x20000000), "mechanical");
        Assert.IsFalse(AreaAiHost.CanHealAndFight(0, 0x4, 0), "an undead follower never heals");
        Assert.IsFalse(AreaAiHost.CanHealAndFight(0x400000, 0, 0), "an invulnerable NPC never fights");
        Assert.IsFalse(AreaAiHost.CanHealAndFight(0, 0, 0x200), "a nigh-invulnerable NPC never fights");
        Assert.IsTrue(AreaAiHost.CanHealAndFight(0x100, 0x8, 0x2), "flags the rules do not read leave it fit");
    }

    [TestMethod]
    public void A_fleeing_npc_casts_its_flee_list_spell_on_itself_instead_of_that_passs_flight_and_flees_the_next_pass()
    {
        // ARC-AI-3608 (0x4AAF50, 0x4AC180): the FLEE path's chooser over the flee list sets SPELL_FLEE and the cast is the pass's action; the next pass clears the bit and flees.
        var scene = Open(fleeSpell: true);
        Assert.IsTrue(scene.Host.SpellFlee(scene.Enemy, Pc), "the enemy flees from the hero");

        scene.Host.UpdateDanger(scene.Enemy);
        var danger = scene.Session.QueryDanger(scene.Enemy);
        Assert.IsTrue(danger.Flags.HasFlag(DangerFlags.SpellFlee), scene.Host.TraceOf(scene.Enemy)?.Spell);
        scene.Host.Perform(scene.Enemy);
        Assert.AreEqual(DangerState.Flee, scene.Session.QueryDanger(scene.Enemy).State, "no perform fleeing: the cast is the pass's action");
        var runs = scene.Session.QuerySpellRuns();
        var magic = Enumerable.Range(0, SpellRunTable.Slots).Select(slot => runs[slot]).OfType<SpellRun>().Single(r => r.Spell == AreaHealerCastTests.Spell);
        Assert.AreEqual(scene.Enemy, magic.Target?.Id, "aimed at the NPC itself: " + scene.Host.TraceOf(scene.Enemy)?.Perform);

        scene.Host.UpdateDanger(scene.Enemy);
        Assert.IsFalse(scene.Session.QueryDanger(scene.Enemy).Flags.HasFlag(DangerFlags.SpellFlee), "the next pass clears the bit and chooses nothing");
        scene.Host.Perform(scene.Enemy);
        Assert.AreEqual(DangerState.Surrender, scene.Session.QueryDanger(scene.Enemy).State, "perform fleeing: " + scene.Host.TraceOf(scene.Enemy)?.Perform);
    }

    [TestMethod]
    public void A_fleeing_npc_uses_its_flee_list_item_at_once_sets_the_bit_and_flees_in_the_same_pass()
    {
        // ARC-AI-3608 (0x4ABF10 item entry → 0x462CC0): the item is used inside the step, the bit is set and the pass record stays empty, so perform flees.
        var scene = Open(fleeItem: true);
        Assert.IsTrue(scene.Host.SpellFlee(scene.Enemy, Pc), "the enemy flees from the hero");
        // ARC-AI-3663: the use starts a fresh item line, without the re-wield's of before.
        scene.Host.ReWield(scene.Enemy, allSlots: true);
        StringAssert.StartsWith(scene.Host.TraceOf(scene.Enemy)?.Item, "rewield ");
        scene.Host.UpdateDanger(scene.Enemy);
        Assert.IsTrue(scene.Session.QueryDanger(scene.Enemy).Flags.HasFlag(DangerFlags.SpellFlee), scene.Host.TraceOf(scene.Enemy)?.Spell);
        var line = scene.Host.TraceOf(scene.Enemy)?.Item;
        StringAssert.StartsWith(line, "flee item");
        StringAssert.Contains(line, "used at once");
        Assert.IsFalse(line!.Contains("rewield"), line);
        scene.Host.Perform(scene.Enemy);
        Assert.AreEqual(DangerState.Surrender, scene.Session.QueryDanger(scene.Enemy).State, "perform fleeing: " + scene.Host.TraceOf(scene.Enemy)?.Perform);
    }

    [TestMethod]
    public void A_fighting_npcs_item_used_at_once_starts_a_fresh_item_line()
    {
        // ARC-AI-3663: the FIGHT path's offensive-list item (0x4ABC20 → 0x4ABF10): its item line holds nothing of an earlier pass.
        var scene = Open(fightItem: true);
        scene.Host.SetNoFlee(scene.Enemy);
        scene.Host.HeroAttacked(scene.Enemy);
        Assert.AreEqual(DangerState.CombatFocus, scene.Session.QueryDanger(scene.Enemy).State, scene.Host.TraceOf(scene.Enemy)?.Event);
        string? line = null;
        // The spell chance is a roll, so passes run until one reaches the list.
        for (var pass = 0; pass < 100 && line?.Contains("used at once") != true; pass++)
        {
            scene.Host.ReWield(scene.Enemy, allSlots: true);
            scene.Host.UpdateDanger(scene.Enemy);
            line = scene.Host.TraceOf(scene.Enemy)?.Item;
        }
        StringAssert.StartsWith(line, "fight item", scene.Host.TraceOf(scene.Enemy)?.Spell);
        StringAssert.Contains(line, "used at once");
        Assert.IsFalse(line!.Contains("rewield"), line);
    }

    [TestMethod]
    public void A_foe_in_sight_about_to_begin_a_turn_based_fight_keeps_its_item_for_its_own_turn()
    {
        var scene = Open(fightItem: true, openLine: true, turnBased: true);
        scene.Host.SetNoFlee(scene.Enemy);
        scene.Host.HeroAttacked(scene.Enemy);
        Assert.IsTrue(scene.Host.SeeToward(Pc, scene.Enemy).Excess == 0, "setup: the hero sees it");
        for (var pass = 0; pass < 100; pass++)
        {
            scene.Host.UpdateDanger(scene.Enemy);
            Assert.AreNotEqual(true, scene.Host.TraceOf(scene.Enemy)?.Item?.Contains("used at once"), "pass " + pass);
        }
    }

    [TestMethod]
    public void A_fleeing_npc_without_a_flee_list_entry_sets_no_bit_and_flees()
    {
        var scene = Open();
        Assert.IsTrue(scene.Host.SpellFlee(scene.Enemy, Pc), "the enemy flees from the hero");
        scene.Host.UpdateDanger(scene.Enemy);
        Assert.IsFalse(scene.Session.QueryDanger(scene.Enemy).Flags.HasFlag(DangerFlags.SpellFlee));
        scene.Host.Perform(scene.Enemy);
        Assert.AreEqual(DangerState.Surrender, scene.Session.QueryDanger(scene.Enemy).State);
    }

    [TestMethod]
    public void A_killed_npc_stops_fleeing_and_focuses_on_its_killer_through_the_kill_notice()
    {
        // ARC-AI-1134 (ledger DY3, DY7; 0x45DA20 → 0x4AA1B0, 0x4AF170): the session writes the combat focus := killer and tells the host, which runs the kill notification.
        var scene = Open();
        scene.Session.KillNotice = request => scene.Host.NoticeKill(request.Victim, request.Killer);
        Assert.IsTrue(scene.Host.SpellFlee(scene.Enemy, Pc), "the enemy flees from the hero");
        Assert.AreEqual(DangerState.Flee, scene.Session.QueryDanger(scene.Enemy).State);
        var target = scene.Combat.Build(scene.Session, scene.Enemy).Combat?.Target ?? throw new AssertFailedException("the enemy has no combat build");
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.Kill(scene.Session.Version, target, SessionSpellCaster.Hero).Disposition);
        var danger = scene.Session.QueryDanger(scene.Enemy);
        Assert.AreEqual(DangerState.None, danger.State, "the kill notification's stop fleeing asked the setter for none");
        Assert.AreEqual(SessionCombatant.Hero, danger.Focus, "the dead NPC's combat focus is its killer");
        Assert.IsFalse(scene.Host.NoticeKill(Pc, null), "the hero is no NPC of the kill's branch");
        Assert.IsFalse(scene.Host.NoticeKill("oid:unknown", Pc), "an NPC this host does not run is left alone");
    }

    [TestMethod]
    public void Set_no_flee_first_stops_the_fleeing_and_ends_the_flee_goals()
    {
        // ARC-AI-1513 (ledger VB2-7; 0x4AF1D0 → 0x4AF170): an NPC in FLEE goes to NONE through the setter, its flee goals end, then NO_FLEE is set, in one revision.
        var scene = Open();
        Assert.IsTrue(scene.Host.SpellFlee(scene.Enemy, Pc), "the enemy flees from the hero");
        var flee = Leftover(scene.Host, scene.Enemy, GoalType.Flee);
        var revision = scene.Session.Version.Revision;
        scene.Host.SetNoFlee(scene.Enemy);
        var danger = scene.Session.QueryDanger(scene.Enemy);
        Assert.AreEqual(DangerState.None, danger.State, "the stop fleeing asked the setter for none");
        Assert.IsTrue(danger.Flags.HasFlag(DangerFlags.NoFlee), "then NO_FLEE");
        Assert.IsFalse(Alive(scene.Host, flee), "the flee goal was interrupted");
        Assert.AreEqual(revision + 1, scene.Session.Version.Revision, "one revision for the setter and the bit");
        Assert.IsFalse(scene.Host.SpellFlee(scene.Enemy, Pc) && scene.Session.QueryDanger(scene.Enemy).State == DangerState.Flee, "a flee request now becomes combat focus (setter rule 2)");

        // An NPC that is not fleeing: only the bit is written; its flee run (a leftover of another state) is not touched, as the original's stop fleeing acts in FLEE only.
        var other = Open();
        var leftover = Leftover(other.Host, other.Enemy, GoalType.Flee);
        var before = other.Session.QueryDanger(other.Enemy).State;
        other.Host.SetNoFlee(other.Enemy);
        Assert.AreEqual(before, other.Session.QueryDanger(other.Enemy).State, "the state is unchanged");
        Assert.IsTrue(other.Session.QueryDanger(other.Enemy).Flags.HasFlag(DangerFlags.NoFlee));
        Assert.IsTrue(Alive(other.Host, leftover), "no flee goal is ended outside FLEE");
        other.Host.SetNoFlee(Pc);
        other.Host.SetNoFlee("oid:unknown");
    }

    [TestMethod]
    public void Stop_fleeing_ends_the_flee_goals_only_of_an_npc_that_was_in_flee()
    {
        // Issue #1595 (ledger VA14, MR12; 0x4AF170): the listing tests the state first (CMP 0x10 at 0x4AF189, JNZ to the epilogue), so the setter's NONE and the flee-goal interrupt are the FLEE state's only.
        // The fear effect's end (SpellStopFleeing) and the kill notification (NoticeKill) are the callers.
        foreach (var kill in new[] { false, true })
        {
            bool Stop(Scene scene) => kill ? scene.Host.NoticeKill(scene.Enemy, null) : scene.Host.SpellStopFleeing(scene.Enemy);
            var fleeing = Open();
            Assert.IsTrue(fleeing.Host.SpellFlee(fleeing.Enemy, Pc), "the enemy flees from the hero");
            var flee = Leftover(fleeing.Host, fleeing.Enemy, GoalType.Flee);
            Assert.IsTrue(Stop(fleeing));
            Assert.AreEqual(DangerState.None, fleeing.Session.QueryDanger(fleeing.Enemy).State, $"in FLEE the setter is asked for none (kill {kill})");
            Assert.IsFalse(Alive(fleeing.Host, flee), $"an NPC in FLEE loses its flee goal (kill {kill})");

            var other = Open();
            var before = other.Session.QueryDanger(other.Enemy).State;
            Assert.AreNotEqual(DangerState.Flee, before);
            var leftover = Leftover(other.Host, other.Enemy, GoalType.Flee);
            Assert.IsTrue(Stop(other));
            Assert.AreEqual(before, other.Session.QueryDanger(other.Enemy).State, $"the state is unchanged (kill {kill})");
            Assert.IsTrue(Alive(other.Host, leftover), $"an NPC in another state keeps its flee goal (kill {kill})");
        }
        Assert.IsFalse(Open().Host.SpellStopFleeing(Pc), "the hero is no NPC");
    }

    [TestMethod]
    public void The_reactions_setter_asks_for_no_alerted_sound_so_the_attack_goal_carries_none()
    {
        // ARC-RENDER-1126 (0x4A92D0, 0x4AABE0, 0x4296D0): only the danger update's setter call asks for the alerted sound (its pass record's bark slot, the host's UpdateDanger);
        // the attack reaction's setter call passes none (its caller gives the setter no bark slot), so even with a scene that has a sound for the NPC the attack goal carries none and the approach plays nothing.
        var (session, host, _, enemy, companion) = Open(alertedSound: entity => entity == Entity(1) ? 4242 : null);
        host.HeroAttacked(enemy);
        Assert.AreEqual(DangerState.CombatFocus, session.QueryDanger(companion).State, "the companion fights the hero's victim");
        // The reaction's setter asked for no sound: the pass's perform starts the attack with none.
        host.Perform(companion);
        Assert.IsNull(host.RunOf(companion)?.Bottom.Sound, "no alerted sound without the danger update's call");
        var plain = Run(host, companion);
        Assert.IsFalse(plain.Any(n => n.Kind == AreaAiNoticeKind.Sound), "nothing played");
    }

    // ARC-AI-1515 (0x4A9650, follower branch of the PC attacker, VBG4): the hero's hit on its own follower changes the reaction by AI parameter 9 and runs the
    // follow check (limit ignored); a refusal makes it leave with NPC flag 0x20 and its refusal line; a follower that stays says the accidental line one time in three.
    private static readonly FollowThresholds Thresholds = new(DislikeReaction: 40, MaxAlignmentAbove: 100, MaxAlignmentBelow: 100, LevelGate: 10);
    private static PartyConsentFacts Consent(int reaction) => new(false, PersuasionTraining.None, 8, 0, 1, null, reaction, Thresholds, 0, 1, 2);
    private static AiParameterTable Parameter9(int value) => ParameterAt(9, value);
    private static AiParameterTable ParameterAt(int field, int value)
    {
        var row = string.Join(' ', Enumerable.Range(0, 17).Select(i => i == field ? value : 0));
        return AiParameterTable.Create(MesFile.Parse(System.Text.Encoding.ASCII.GetBytes("{0}{" + row + "}")).File!, null);
    }

    private static Scene OpenFollowerHit(int reaction, int param9 = 5) =>
        Open(joinFacts: Consent(100), followFacts: entity => Consent(reaction), table: Parameter9(param9));

    private static void AssertLeft(Scene scene, bool left)
    {
        var record = scene.Session.QueryCompanion(scene.Companion);
        Assert.AreEqual(left, !record.LedByPc, $"the follower {(left ? "left" : "stayed")}: {scene.Host.TraceOf(scene.Companion)?.FollowerHit}");
        Assert.AreEqual(left, record.Jilted, "the leave sets JILTED (NPC flag 0x20)");
    }

    [TestMethod]
    public void A_melee_or_ranged_hit_on_a_follower_that_refuses_to_follow_makes_it_leave_jilted_with_the_refusal_line()
    {
        // The hero's melee swing, its ranged missile and its thrown item all raise the same attack event through HeroAttacked.
        var scene = OpenFollowerHit(reaction: 40);
        Assert.IsTrue(scene.Session.QueryCompanion(scene.Companion).LedByPc);
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: true);
        StringAssert.Contains(scene.Host.TraceOf(scene.Companion)!.FollowerHit!, "reaction-changed=True");
        StringAssert.Contains(scene.Host.TraceOf(scene.Companion)!.FollowerHit!, "left jilted, refusal lines 1800-1899 (Dislike)");
    }

    [TestMethod]
    public void An_area_spell_that_catches_a_follower_runs_the_same_check_through_the_spell_notice()
    {
        var scene = OpenFollowerHit(reaction: 40);
        scene.Host.SpellAttacked(Pc, scene.Companion);
        AssertLeft(scene, left: true);
        StringAssert.Contains(scene.Host.TraceOf(scene.Companion)!.FollowerHit!, "refusal lines 1800-1899");
    }

    [TestMethod]
    public void A_follower_that_passes_the_check_stays_and_says_the_accidental_line_one_time_in_three()
    {
        var spoke = 0;
        var scene = OpenFollowerHit(reaction: 100);
        for (var hit = 0; hit < 60; hit++)
        {
            scene.Host.HeroAttacked(scene.Companion);
            AssertLeft(scene, left: false);
            var trace = scene.Host.TraceOf(scene.Companion)!.FollowerHit!;
            StringAssert.Contains(trace, "reaction-changed=True");
            StringAssert.Contains(trace, "stays (Accepted)");
            if (trace.Contains("accidental-attack lines 2300-2399")) spoke++;
        }
        Assert.IsTrue(spoke is > 5 and < 40, $"one time in three of 60 hits: {spoke}");
    }

    // ARC-AI-1585 (AC2): the accidental follower path (an arrow or a spell stray the hero let fly: FollowerAccidental) changes no reaction but still runs the follow check.
    [TestMethod]
    public void A_stray_hit_on_a_follower_changes_no_reaction_and_the_follower_that_passes_the_check_stays()
    {
        var scene = OpenFollowerHit(reaction: 100);
        scene.Host.HeroStrayAttacked(scene.Companion);
        AssertLeft(scene, left: false);
        var trace = scene.Host.TraceOf(scene.Companion)!.FollowerHit!;
        StringAssert.StartsWith(trace, "accidental reaction-changed=False");
        StringAssert.Contains(trace, "stays (Accepted)");
        Assert.IsNull(scene.Session.QueryReactionRecord(scene.Companion)?.Remembered, "no parameter 9 was added or taken");
    }

    [TestMethod]
    public void A_stray_hit_on_a_follower_that_refuses_to_follow_still_makes_it_leave_jilted()
    {
        var scene = OpenFollowerHit(reaction: 40);
        scene.Host.HeroStrayAttacked(scene.Companion);
        AssertLeft(scene, left: true);
        var trace = scene.Host.TraceOf(scene.Companion)!.FollowerHit!;
        StringAssert.StartsWith(trace, "accidental reaction-changed=False");
        StringAssert.Contains(trace, "left jilted, refusal lines 1800-1899 (Dislike)");
    }

    // ARC-AI-1585 (AC2): in Steamwoven a deliberate hit takes parameter 9 off the follower's reaction (the original adds it): the check reads the lowered reaction, so a follower
    // that stood above its dislike limit leaves after enough hits. The facts here read the session's remembered reaction (baseline 0, the limit −12, parameter 9 of 5).
    [TestMethod]
    public void The_parameter_9_loss_of_a_deliberate_hit_drives_a_follower_below_its_dislike_limit_and_it_leaves()
    {
        var thresholds = new FollowThresholds(DislikeReaction: -12, MaxAlignmentAbove: 100, MaxAlignmentBelow: 100, LevelGate: 10);
        Scene? opened = null;
        var scene = Open(joinFacts: Consent(100),
            followFacts: entity => new PartyConsentFacts(false, PersuasionTraining.None, 8, 0, 1, null, opened!.Session.QueryReactionRecord(entity)?.Remembered ?? 0, thresholds, 0, 1, 2),
            table: Parameter9(5));
        opened = scene;
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: false);
        Assert.AreEqual(-5, scene.Session.QueryReactionRecord(scene.Companion)?.Remembered, "5 off the baseline");
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: false);
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: true);
        StringAssert.Contains(scene.Host.TraceOf(scene.Companion)!.FollowerHit!, "refusal lines 1800-1899 (Dislike)");
    }

    // ARC-AI-1585 (AC1): the lines are said through the host's line speaker (the viewer floats them): the refusal line range of the reason, the accidental line range 2300-2399.
    private static List<(string Speaker, LoyaltyLines Lines)> Listen(Scene scene)
    {
        var said = new List<(string, LoyaltyLines)>();
        scene.Host.FollowerSpeaks = (speaker, lines) => said.Add((speaker, lines));
        return said;
    }

    [TestMethod]
    public void A_follower_that_leaves_after_a_hit_says_the_refusal_line_of_its_reason()
    {
        var scene = OpenFollowerHit(reaction: 40);
        var said = Listen(scene);
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: true);
        CollectionAssert.AreEqual(new[] { (scene.Companion, new LoyaltyLines(1800, 1899)) }, said);
    }

    [TestMethod]
    public void A_paralysed_follower_that_leaves_says_no_refusal_line()
    {
        var scene = OpenFollowerHit(reaction: 40);
        var said = Listen(scene);
        Assert.AreEqual(GameSessionDisposition.Changed,
            scene.Session.WriteObjectFlag(scene.Session.Version, scene.Companion, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true).Disposition);
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: true);
        Assert.AreEqual(0, said.Count, "the can-speak test fails: no line");
    }

    [TestMethod]
    public void A_follower_that_stays_after_a_stray_hit_says_the_accidental_line_one_time_in_three()
    {
        var scene = OpenFollowerHit(reaction: 100);
        var said = Listen(scene);
        for (var hit = 0; hit < 60; hit++)
        {
            scene.Host.HeroStrayAttacked(scene.Companion);
            AssertLeft(scene, left: false);
        }
        Assert.IsTrue(said.Count is > 5 and < 40, $"one time in three of 60 hits: {said.Count}");
        Assert.IsTrue(said.All(line => line == (scene.Companion, new LoyaltyLines(2300, 2399))));
    }

    [TestMethod]
    public void A_paralysed_follower_that_stays_after_a_hit_says_no_accidental_line()
    {
        var scene = OpenFollowerHit(reaction: 100);
        var said = Listen(scene);
        scene.Session.WriteObjectFlag(scene.Session.Version, scene.Companion, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
        for (var hit = 0; hit < 60; hit++) scene.Host.HeroStrayAttacked(scene.Companion);
        Assert.AreEqual(0, said.Count);
    }

    [TestMethod]
    public void Without_a_line_speaker_a_hit_follower_leaves_and_stays_as_before_and_says_nothing()
    {
        var left = OpenFollowerHit(reaction: 40);
        left.Host.HeroAttacked(left.Companion);
        AssertLeft(left, left: true);
        var stays = OpenFollowerHit(reaction: 100);
        for (var hit = 0; hit < 20; hit++) stays.Host.HeroStrayAttacked(stays.Companion);
        AssertLeft(stays, left: false);
    }

    [TestMethod]
    public void A_forced_follower_is_accepted_by_the_check_whatever_its_reaction()
    {
        // The check accepts a forced follower before the reaction step (0x4AD950); the session test holds the refused leave (extraordinary charisma).
        var forced = Open(followFacts: entity => Consent(0), table: Parameter9(5));
        forced.Host.HeroAttacked(forced.Companion);
        AssertLeft(forced, left: false);
        StringAssert.Contains(forced.Host.TraceOf(forced.Companion)!.FollowerHit!, "stays (Accepted)");
    }

    [TestMethod]
    public void Without_follow_facts_the_hit_changes_the_reaction_only()
    {
        var scene = Open(joinFacts: Consent(100), table: Parameter9(5));
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: false);
        StringAssert.Contains(scene.Host.TraceOf(scene.Companion)!.FollowerHit!, "follow check: no facts");
    }

    [TestMethod]
    public void A_free_former_follower_is_no_follower_so_the_hit_runs_no_check()
    {
        var scene = Open(free: true, followFacts: entity => Consent(0), table: Parameter9(5));
        scene.Host.HeroAttacked(scene.Companion);
        Assert.IsFalse(scene.Session.QueryCompanion(scene.Companion).Jilted);
        Assert.IsNull(scene.Host.TraceOf(scene.Companion)?.FollowerHit);
        Assert.IsNotNull(scene.Host.TraceOf(scene.Companion)?.Event, "the hit reached the host's attack event");
    }

    // ARC-AI-1517 (0x4A9650 → 0x45EE30, VBG6): the attack event unconceals the victim's PC group whoever attacks.
    [TestMethod]
    public void An_npcs_hit_on_the_sneaking_hero_ends_the_heros_and_its_followers_concealment()
    {
        var scene = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ToggleHeroConcealment(scene.Session.Version).Disposition);
        Assert.IsTrue(scene.Session.IsConcealed(SessionCombatant.Hero) && scene.Session.IsConcealed(SessionCombatant.Critter(scene.Companion)));
        scene.Host.SpellAttacked(scene.Enemy, Pc);
        Assert.IsFalse(scene.Session.IsConcealed(SessionCombatant.Hero), "the hero stops prowling");
        Assert.IsFalse(scene.Session.IsConcealed(SessionCombatant.Critter(scene.Companion)), "and so does its follower");
        Assert.AreEqual(0, scene.Session.QueryConcealment().Npcs.Count);
    }

    [TestMethod]
    public void An_npcs_hit_on_a_sneaking_follower_ends_the_whole_groups_concealment()
    {
        var scene = Open();
        scene.Session.ToggleHeroConcealment(scene.Session.Version);
        scene.Host.SpellAttacked(scene.Enemy, scene.Companion);
        Assert.IsFalse(scene.Session.IsConcealed(SessionCombatant.Hero), "the victim's PC leader stops prowling");
        Assert.IsFalse(scene.Session.IsConcealed(SessionCombatant.Critter(scene.Companion)));
    }

    [TestMethod]
    public void The_script_attack_action_ends_the_concealment_too_in_one_revision()
    {
        var scene = Open();
        scene.Session.ToggleHeroConcealment(scene.Session.Version);
        var revision = scene.Session.Version.Revision;
        scene.Host.ScriptAttack(scene.Enemy, Pc);
        Assert.IsFalse(scene.Session.IsConcealed(SessionCombatant.Hero));
        Assert.IsFalse(scene.Session.IsConcealed(SessionCombatant.Critter(scene.Companion)));
        Assert.AreEqual(revision + 1, scene.Session.Version.Revision, "the concealment ended in one revision of its own (a PC victim writes nothing else)");
    }

    [TestMethod]
    public void A_hit_on_a_hero_that_is_not_sneaking_leaves_the_concealment_state_empty()
    {
        var scene = Open();
        scene.Host.SpellAttacked(scene.Enemy, Pc);
        Assert.AreEqual((false, 0), (scene.Session.QueryConcealment().Hero, scene.Session.QueryConcealment().Npcs.Count));
    }

    // ARC-AI-1516 (EX14, 0x4A9650 step 12): the hero's stray missile on a non-follower NPC is an accidental event: its reaction toward the hero drops by 10 in place of the deliberate hit's lowering
    // to AI parameter 10, and the event is not the follower branch (the free former follower stands for the NPC no one leads).
    [TestMethod]
    public void The_heros_stray_missile_on_an_npc_that_follows_nobody_lowers_its_reaction_by_ten()
    {
        var scene = Open(free: true, followFacts: entity => Consent(0), table: Parameter9(5));
        Assert.IsNull(scene.Session.QueryReactionRecord(scene.Companion)?.Remembered, "nothing remembered yet");
        scene.Host.HeroStrayAttacked(scene.Companion);
        Assert.AreEqual("None", scene.Host.TraceOf(scene.Companion)?.Event, "the event ran to the reaction step");
        Assert.AreEqual(-10, scene.Session.QueryReactionRecord(scene.Companion)?.Remembered, "the accidental hit costs 10");
        Assert.IsNull(scene.Host.TraceOf(scene.Companion)?.FollowerHit, "no follower branch");
    }

    // ARC-AI-1522 (ledger VB2-3, 0x4AA300 → 0x44E050 and 0x44E0E0): the spell's peace ends the NPC's attack run at the head's party and each follower's attack run at the NPC.
    [TestMethod]
    public void Peace_with_a_follower_ends_the_npcs_attack_run_at_the_hero_its_head()
    {
        var (_, host, _, enemy, companion) = Open();
        host.PerformAttack(enemy, Pc);
        host.PerformAttack(companion, enemy);
        Assert.AreEqual((GoalType.Attack, Pc), (host.RunOf(enemy)?.Bottom.Goal, host.RunOf(enemy)?.Bottom.Target), "the enemy attacks the hero");
        Assert.IsTrue(host.SpellPeace(enemy, companion), host.TraceOf(enemy)?.Setter);
        Assert.IsNull(host.RunOf(enemy), "the head of the companion is the hero: the attack at the hero ends");
        Assert.IsNull(host.RunOf(companion), "the follower's attack at the NPC ends too");
    }

    // ARC-MAGIC-1169 (E1-f, ledger AR1-AR4, 0x451700 → 0x4A9560 → 0x4A94C0): the AI redirect turns the NPCs of the target's vicinity on it: the attack event with the target as attacker, then focus and who-hit-me-last := the target.
    [TestMethod]
    public void The_spells_ai_redirect_turns_the_npcs_near_its_target_on_it_and_honours_the_critter_flag()
    {
        var (session, host, _, enemy, companion) = Open(enemyFlags: 0x8);
        var target = SessionCombatant.Critter(companion);
        Assert.IsNull(session.QueryDanger(enemy).Focus);
        Assert.AreEqual(0, host.SpellRedirect(companion, 0x10, -1), "no candidate holds the critter flag asked for: none redirected");
        Assert.IsNull(session.QueryDanger(enemy).Focus);
        Assert.AreEqual(1, host.SpellRedirect(companion, 0x8, -1), "the animal enemy is redirected (the hero is no NPC, the target is skipped)");
        Assert.AreEqual((target, target), (session.QueryDanger(enemy).Focus, session.QueryDanger(enemy).HitBy), host.TraceOf(enemy)?.Setter);
        Assert.IsNull(host.SpellRedirect("oid:nobody", 0, -1), "a target this host does not know");
    }

    [TestMethod]
    public void Peace_with_the_hero_ends_the_enemys_attack_at_a_follower_and_the_followers_attack_at_it()
    {
        var (_, host, _, enemy, companion) = Open();
        host.PerformAttack(enemy, companion);
        host.PerformAttack(companion, enemy);
        Assert.IsNotNull(host.RunOf(enemy));
        Assert.IsNotNull(host.RunOf(companion));
        Assert.IsTrue(host.SpellPeace(enemy, Pc), host.TraceOf(enemy)?.Setter);
        Assert.IsNull(host.RunOf(enemy), "the enemy's attack at a member of the hero's party ends");
        Assert.IsNull(host.RunOf(companion), "the follower's attack at the charmed NPC ends");
    }

    [TestMethod]
    public void Peace_leaves_a_followers_attack_at_another_target()
    {
        var (_, host, _, enemy, companion) = Open();
        host.PerformAttack(companion, Pc);
        var before = host.RunOf(companion);
        Assert.IsNotNull(before);
        Assert.IsTrue(host.SpellPeace(enemy, Pc), host.TraceOf(enemy)?.Setter);
        Assert.AreEqual(before!.Handle, host.RunOf(companion)?.Handle, "the follower's run does not aim at the NPC: left");
    }

    // ARC-AI-1527 (FR-DIALOG-003, VB4-1..VB4-5): the followers' comment lines. The host chooses the comment and names the speaker and the message range; the viewer reads the line text and floats it.
    private static TauntFacts HitFacts(bool critical = true) => new()
    {
        TauntsOn = true, AttackerIsPc = true, Struck = true, StruckInPcParty = false, Hit = true, Critical = critical, StruckIsAimed = true,
    };

    [TestMethod]
    public void The_attack_end_asks_the_taunt_and_a_following_companion_says_the_critical_hit_comment_in_about_half_the_cases()
    {
        var (_, host, _, _, companion) = Open();
        var said = new List<(string Speaker, LoyaltyLines Lines)>();
        host.FollowerSpeaks = (speaker, lines) => said.Add((speaker, lines));
        for (var i = 0; i < 200; i++) host.AttackEnded(HitFacts());
        Assert.IsTrue(said.Count is > 40 and < 160, $"random(1, 2) lets about half of the 200 hits comment ({said.Count})");
        Assert.IsTrue(said.All(line => line.Speaker == companion && line.Lines == new LoyaltyLines(2400, 2499)), "the only follower speaks the critical hit range 2400-2499");
        said.Clear();
        for (var i = 0; i < 200; i++) host.AttackEnded(HitFacts() with { TauntsOn = false });
        for (var i = 0; i < 200; i++) host.AttackEnded(HitFacts(critical: false));
        for (var i = 0; i < 200; i++) host.AttackEnded(HitFacts() with { StruckInPcParty = true });
        for (var i = 0; i < 200; i++) host.AttackEnded(HitFacts() with { Hit = false });
        for (var i = 0; i < 200; i++) host.AttackEnded(HitFacts() with { StruckIsAimed = false });
        Assert.AreEqual(0, said.Count, "the option off, a plain hit, a struck party member, a miss and a stray hit (no record flag 0x8) say nothing");
    }

    [TestMethod]
    public void The_stray_taunt_kind_speaks_its_own_range_and_a_waiting_companion_is_no_taunter()
    {
        var (_, host, _, _, _) = Open();
        var said = new List<LoyaltyLines>();
        host.FollowerSpeaks = (_, lines) => said.Add(lines);
        for (var i = 0; i < 200; i++) host.AttackEnded(HitFacts() with { StruckIsAimed = false, StrayFlag = true });
        Assert.IsTrue(said.Count > 0 && said.All(lines => lines == new LoyaltyLines(2500, 2599)), "kind 1: a hit on another object under record flag 0x8");
        var (_, waiting, _, _, _) = Open(companionWaits: true);
        var none = 0;
        waiting.FollowerSpeaks = (_, _) => none++;
        for (var i = 0; i < 200; i++) waiting.AttackEnded(HitFacts());
        Assert.AreEqual(0, none, "a waiting companion is not in the hero's follower array");
    }

    [TestMethod]
    public void A_dead_companion_has_no_share_in_the_draw_of_the_comment_and_is_not_in_the_party_the_flee_test_counts()
    {
        var (session, host, _, _, companion) = Open();
        CollectionAssert.AreEqual(new[] { companion }, host.Followers(AiSchedulerRules.Pc).ToArray());
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(companion, new LifeFacts(), LifeState.Unharmed)).Disposition);
        Assert.IsTrue(Enumerable.Range(0, 100).All(_ => host.AttackEnded(HitFacts()) is null));
        Assert.AreEqual(0, host.Followers(AiSchedulerRules.Pc).Count);
    }

    [TestMethod]
    public void A_hit_that_takes_a_follower_from_a_fifth_of_its_hit_points_or_more_to_below_makes_it_say_the_near_death_line()
    {
        var (_, host, _, enemy, companion) = Open();
        var said = new List<(string Speaker, LoyaltyLines Lines)>();
        host.FollowerSpeaks = (speaker, lines) => said.Add((speaker, lines));
        Assert.AreEqual(new FollowerComment(companion, new LoyaltyLines(5500, 5599)), host.Hurt(companion, 10, 3, 20, died: false), "50 % to 15 %");
        CollectionAssert.AreEqual(new[] { (companion, new LoyaltyLines(5500, 5599)) }, said);
        Assert.IsNull(host.Hurt(companion, 20, 10, 20, died: false), "still above a fifth");
        Assert.IsNull(host.Hurt(companion, 3, 2, 20, died: false), "already below it");
        Assert.IsNull(host.Hurt(companion, 10, 0, 20, died: true), "a killed follower floats nothing (FO16)");
        Assert.IsNull(host.Hurt(enemy, 10, 3, 20, died: false), "an NPC without a PC leader");
        Assert.IsNull(host.Hurt(Pc, 10, 3, 20, died: false), "the hero has no leader");
        Assert.AreEqual(1, said.Count);
    }

    [TestMethod]
    public void The_complaint_of_a_follower_whose_leader_attacks_a_creature_it_cannot_stand_says_the_upset_line_of_its_reason()
    {
        // The follower is good (alignment above 0) and the victim's alignment is at least parameter 12 (0 here): the reason GOOD, lines 4900-4999.
        var (_, host, _, enemy, companion) = Open(companionAlignment: 5);
        var said = new List<(string Speaker, LoyaltyLines Lines)>();
        host.FollowerSpeaks = (speaker, lines) => said.Add((speaker, lines));
        host.HeroAttacked(enemy);
        CollectionAssert.AreEqual(new[] { (companion, new LoyaltyLines(4900, 4999)) }, said, $"{host.TraceOf(companion)?.Event}");
        StringAssert.Contains(host.TraceOf(companion)!.Event, "Complain Good");
    }

    // ARC-AI-5476 (0x4A9C00): the accidental bit takes the complaint away with its line and its -5.
    [TestMethod]
    public void A_stray_hit_on_a_creature_the_follower_cannot_stand_to_see_attacked_brings_no_complaint()
    {
        var (session, host, _, enemy, companion) = Open(companionAlignment: 5);
        var said = new List<(string Speaker, LoyaltyLines Lines)>();
        host.FollowerSpeaks = (speaker, lines) => said.Add((speaker, lines));
        host.HeroStrayAttacked(enemy);
        Assert.AreEqual($"told Attacker UpsetIgnored Good {enemy}", host.TraceOf(companion)?.Event);
        Assert.AreEqual(0, said.Count);
        Assert.IsNull(session.QueryReactionRecord(companion)?.Remembered, "its reaction toward the hero keeps");
    }

    // ARC-DEV-2367 (NLD7, 0x414370 → 0x418780): under an NPC leader the upset line is picked with the leader as listener (the bark path, the speech turns to it); under the hero nothing changes (the PC-listener path above).
    [TestMethod]
    public void The_complaint_of_a_follower_of_an_npc_leader_is_barked_with_the_leader_as_listener()
    {
        var (session, host, _, enemy, companion) = Open(companionAlignment: 5);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, companion, enemy).Disposition);
        var barked = new List<(string Speaker, LoyaltyLines Lines, string? Listener)>();
        var floated = new List<LoyaltyLines>();
        host.AiBarks = (speaker, lines, listener) => barked.Add((speaker, lines, listener));
        host.FollowerSpeaks = (_, lines) => floated.Add(lines);
        // The attack event (not the attack start, which already puts the hero into combat mode and so makes the upset ignored) of the NPC leader on the hero.
        host.SpellAttacked(enemy, Pc);
        StringAssert.Contains(host.TraceOf(companion)!.Event, "Complain Good");
        CollectionAssert.AreEqual(new[] { (companion, new LoyaltyLines(4900, 4999), (string?)enemy) }, barked.Where(b => b.Speaker == companion).ToArray());
        Assert.AreEqual(0, floated.Count, "not the PC-listener path");
    }

    // R6900-1 (0x414370 → 0x4AD800): the follower the hero talks with says no upset line to its NPC leader; without the talk it can.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    public void The_upset_line_to_an_npc_leader_is_said_out_of_a_talk_and_not_in_one(RuleMode mode, bool talks)
    {
        var opened = Open(companionAlignment: 5, dialogPartner: talks ? Entity(1) : null, mode: mode);
        var (session, host, _, enemy, companion) = opened;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, companion, enemy).Disposition);
        var canSpeak = new AreaCanSpeak(() => session, () => opened.Combat, () => host, _ => false);
        var free = new List<bool>();
        host.AiBarks = (speaker, lines, listener) =>
        {
            if (speaker != companion || lines != new LoyaltyLines(4900, 4999)) return;
            Assert.AreEqual(enemy, listener);
            free.Add(canSpeak.LineFree(session, new AreaSpeaker(1, Npc(1, CompanionCell, alignment: 5), 0, 0, 0), listener, refusesFightOrFlee: false));
        };
        host.SpellAttacked(enemy, Pc);
        CollectionAssert.AreEqual(new[] { !talks }, free, host.TraceOf(companion)?.Event);
    }

    // ARC-AI-1677 (AC2, 0x413A90): the refusal range of each reason the hit's follow check can give. The check ignores the follower limit and refuses facts that name another leader, so
    // the reasons "already grouped", "limit reached" and "not allowed" cannot come out of a hit (below); the range table itself is held by CompanionLoyaltyRulesTests.
    public static IEnumerable<object[]> HitRefusalReasons()
    {
        yield return [FollowConsent.TooGood, -200, 1, 100, 1600];
        yield return [FollowConsent.TooBad, 200, 1, 100, 1700];
        yield return [FollowConsent.Dislike, 0, 1, 40, 1800];
        yield return [FollowConsent.LowLevel, 0, 50, 100, 2900];
    }

    [TestMethod]
    [DynamicData(nameof(HitRefusalReasons))]
    public void A_hit_follower_refused_for_each_reachable_reason_says_the_refusal_line_range_of_that_reason(FollowConsent reason, int npcAlignment, int npcLevel, int reaction, int first)
    {
        var facts = Consent(reaction) with { NpcAlignment = npcAlignment, NpcLevel = npcLevel };
        var scene = Open(joinFacts: Consent(100), followFacts: entity => facts, table: Parameter9(5));
        var said = Listen(scene);
        scene.Host.HeroAttacked(scene.Companion);
        AssertLeft(scene, left: true);
        CollectionAssert.AreEqual(new[] { (scene.Companion, new LoyaltyLines(first, first + 99)) }, said);
        StringAssert.Contains(scene.Host.TraceOf(scene.Companion)!.FollowerHit!, $"left jilted, refusal lines {first}-{first + 99} ({reason})");
    }

    [TestMethod]
    public void The_reasons_a_hit_cannot_give_leave_the_follower_in_place_and_say_no_refusal_line()
    {
        // Facts that name another leader are refused by the session (the check's own input), so there is no "already grouped" refusal from a hit.
        var other = Open(joinFacts: Consent(100), followFacts: entity => Consent(100) with { OtherLeaderCharisma = 30 }, table: Parameter9(5));
        var otherSaid = Listen(other);
        other.Host.HeroAttacked(other.Companion);
        AssertLeft(other, left: false);
        StringAssert.Contains(other.Host.TraceOf(other.Companion)!.FollowerHit!, "check refused (InvalidConsentFacts)");
        Assert.AreEqual(0, otherSaid.Count);
        // The follower limit is ignored (0x4AD950's flag 1): a full party or a leader that may lead none refuses nothing.
        var full = Open(joinFacts: Consent(100), followFacts: entity => Consent(100) with { MaxFollowers = 0 }, table: Parameter9(5));
        var fullSaid = Listen(full);
        for (var hit = 0; hit < 30; hit++) full.Host.HeroStrayAttacked(full.Companion);
        AssertLeft(full, left: false);
        Assert.IsTrue(fullSaid.Count > 0, "30 stray hits at one in three say something");
        Assert.IsTrue(fullSaid.All(line => line.Lines == new LoyaltyLines(2300, 2399)), "only the accidental line, never a refusal");
    }

    // ARC-AI-1677 (AC1): the draws of one line. The host rolls one in three (1..3) only for a follower that stays (0x4CEF00, before the active test) and then asks the speaker, whose pick is the next draw
    // (0x418780: the viewer's DialogFollowerComment, label dialog.greeting.line); a leave draws nothing before the pick. The session's sequence is seeded: the next roll is arranged by reading ahead
    // (RestoreRandom), so the test knows which of the three the host's roll will be. The speaker here makes the pick's draw itself, as the viewer's does.
    private static void ArrangeNextRoll(GameSessionOwner session, int min, int max, Func<int, bool> wanted)
    {
        var state = session.QueryRandom();
        for (var skip = 0; skip < 500; skip++)
        {
            var at = state with { Draws = state.Draws + skip };
            Assert.IsTrue(session.RestoreRandom(at));
            if (!wanted(session.Roll("probe.next", min, max).Roll!.Value)) continue;
            Assert.IsTrue(session.RestoreRandom(at));
            return;
        }
        Assert.Fail("no draw of the wanted value within 500 draws");
    }

    private static List<(long Draws, LoyaltyLines Lines, long AfterPick)> RecordDraws(Scene scene)
    {
        var calls = new List<(long, LoyaltyLines, long)>();
        scene.Host.FollowerSpeaks = (_, lines) =>
        {
            var at = scene.Session.QueryRandom().Draws;
            scene.Session.Roll("dialog.greeting.line", 0, 99);
            calls.Add((at, lines, scene.Session.QueryRandom().Draws));
        };
        return calls;
    }

    [TestMethod]
    public void A_follower_that_stays_draws_the_one_in_three_roll_first_and_the_line_pick_after_it()
    {
        var scene = OpenFollowerHit(reaction: 100);
        var calls = RecordDraws(scene);
        ArrangeNextRoll(scene.Session, 1, 3, roll => roll == 1);
        var before = scene.Session.QueryRandom().Draws;
        scene.Host.HitFollower(scene.Companion, deliberate: false);
        CollectionAssert.AreEqual(new[] { (before + 1, new LoyaltyLines(2300, 2399), before + 2) }, calls, "the roll (1 of 1..3) is one draw, the speaker's pick the next");
        Assert.AreEqual(before + 2, scene.Session.QueryRandom().Draws);

        ArrangeNextRoll(scene.Session, 1, 3, roll => roll != 1);
        calls.Clear();
        before = scene.Session.QueryRandom().Draws;
        scene.Host.HitFollower(scene.Companion, deliberate: false);
        Assert.AreEqual(0, calls.Count, "a roll of 2 or 3 says nothing");
        Assert.AreEqual(before + 1, scene.Session.QueryRandom().Draws, "the roll alone is drawn: no pick");
    }

    [TestMethod]
    public void An_inactive_follower_that_stays_draws_the_roll_but_no_pick()
    {
        var scene = OpenFollowerHit(reaction: 100);
        var calls = RecordDraws(scene);
        scene.Session.WriteObjectFlag(scene.Session.Version, scene.Companion, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
        ArrangeNextRoll(scene.Session, 1, 3, roll => roll == 1);
        var before = scene.Session.QueryRandom().Draws;
        scene.Host.HitFollower(scene.Companion, deliberate: false);
        Assert.AreEqual(0, calls.Count);
        Assert.AreEqual(before + 1, scene.Session.QueryRandom().Draws, "the roll comes before the active test (0x4A9650), so it is drawn");
    }

    [TestMethod]
    public void A_follower_that_leaves_draws_nothing_before_the_line_pick()
    {
        var scene = OpenFollowerHit(reaction: 40);
        var calls = RecordDraws(scene);
        var before = scene.Session.QueryRandom().Draws;
        scene.Host.HitFollower(scene.Companion, deliberate: false);
        AssertLeft(scene, left: true);
        CollectionAssert.AreEqual(new[] { (before, new LoyaltyLines(1800, 1899), before + 1) }, calls, "no roll: the pick is the first draw");
    }

    // The raise's follow check over the host's own fields (ledger R6500-1, R6500-2): the row allows 100 of alignment and dislikes at 60, which the reaction of 50 passes once the hero's healing lifted it to 70.
    [TestMethod]
    [DataRow(100, RuleMode.Steamwoven, true)]
    [DataRow(101, RuleMode.Steamwoven, false)]
    [DataRow(101, RuleMode.Original, false)]
    public void A_raised_companion_stays_or_says_why_it_leaves(int alignment, RuleMode mode, bool stays)
    {
        var scene = Open(table: Follow(60, 100, 100, 30), companionAlignment: alignment, mode: mode);
        WorldAssembly.BindKillNotice(scene.Session, scene.Host, 1);
        var said = new List<(string, LoyaltyLines)>();
        scene.Host.FollowerSpeaks = (npc, lines) => said.Add((npc, lines));
        var npc = AreaReactionFacts.Npc(scene.Session, scene.Companion, scene.Combat.Fields(scene.Companion)!)!;
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.SetReaction(scene.Session.Version, scene.Companion, npc, scene.Session.QueryHeroReactionFacts(0, 0)!, 50).Disposition);
        var target = scene.Combat.Build(scene.Session, scene.Companion).Combat!.Target;
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.Kill(scene.Session.Version, target).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.Heal(scene.Session.Version, target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }, healer: SessionSpellCaster.Hero).Disposition);
        Assert.AreEqual(stays, scene.Session.QueryCompanion(scene.Companion).LedByPc);
        Assert.AreEqual(70, scene.Host.StandardReaction(scene.Companion));
        CollectionAssert.AreEqual(stays || mode == RuleMode.Original ? [] : new[] { (scene.Companion, new LoyaltyLines(1700, 1799)) }, said);
    }

    // The reasons of the AI host for which a follower's pass does not come to the loyalty step (0x4AC380 after the gate 0x4A8570 and the goal test 0x423300, ledger OL18, OL19).
    [TestMethod]
    public void A_followers_pass_misses_the_loyalty_step_while_it_fights_runs_a_goal_talks_or_cannot_act_but_not_while_it_is_paralysed()
    {
        var (session, host, _, enemy, companion) = Open();
        Assert.IsFalse(host.PassMissesLoyalty(companion), "it stands by the hero");
        foreach (var goal in new[] { GoalType.Fidget, GoalType.AttemptSpell })
        {
            Leftover(host, companion, goal);
            Assert.IsTrue(host.PassMissesLoyalty(companion), $"{goal} is a goal of the action class");
            host.Session.KillGoals(companion);
            Assert.IsFalse(host.PassMissesLoyalty(companion), $"{goal} is gone");
        }
        // Every goal with a descriptor: the no-interrupt flag alone decides (0x423300), so goal 32 counts and the spread out does not.
        foreach (var descriptor in GoalDescriptors.All)
        {
            Leftover(host, companion, descriptor.Type);
            Assert.AreEqual((!descriptor.NoInterrupt, !descriptor.NoInterrupt), (host.PassMissesLoyalty(companion), host.AnimationRunning(companion)), $"{descriptor.Type}");
            Assert.AreEqual(!descriptor.NoInterrupt, host.RunOf(companion) is not null, $"{descriptor.Type}");
            host.Session.KillGoals(companion);
        }
        void Flag(SessionObjectFlagField field, int flag, bool on) => session.WriteObjectFlag(session.Version, companion, field, flag, on);
        Flag(SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
        Assert.IsFalse(host.PassMissesLoyalty(companion), "the gate lets a paralysed one pass");
        Flag(SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag, true);
        Assert.IsTrue(host.PassMissesLoyalty(companion), "stoned");
        Flag(SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag, false);
        Assert.IsFalse(host.PassMissesLoyalty(companion));
        session.SetDangerState(session.Version, new SessionDangerRequest { Entity = companion, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(enemy) });
        Assert.IsTrue(host.PassMissesLoyalty(companion), "in danger");

        var talking = Open(dialogPartner: Entity(1));
        Assert.IsTrue(talking.Host.PassMissesLoyalty(talking.Companion), "the hero talks with it");
    }

    // While a journey over the world map switches the hero off, the gate 0x4A8570 ends every pass (R5757-6), so the companions' frame that goes on under the map runs no loyalty step.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_follower_that_no_longer_consents_neither_leaves_nor_speaks_during_a_journey_and_does_both_after_it(RuleMode mode)
    {
        var travelling = true;
        var scene = Open(joinFacts: Consent(100), mode: mode, heroSwitchedOff: () => travelling);
        var said = Listen(scene);
        // Its thresholds ask for a reaction no hero reaches: every loyalty step of it refuses the hero.
        var template = new AreaCompanionTemplate(new(1, Npc(1, CompanionCell), 0, CompanionCell.X, CompanionCell.Y), new(0, 0, Thresholds with { DislikeReaction = 2001 }, 1, 0, 0), new(1),
            CompanionCell, CompanionCell, [], new Dictionary<AreaVisualKey, AreaVisualRecord>());
        var group = AreaCompanionGroup.Create([template], scene.Steps, new AreaChart(0, 0, new(0, 0), "TEST"), scene.Session, new(1), SimulationTime.At(0));
        Assert.AreEqual(scene.Companion, group.Companions.Single().Entity);
        var pc = new AreaGridSession(scene.Steps, SimulationTime.At(0), StepDuration.Of(1), chart: new AreaChart(0, 0, new(0, 0), "TEST"), start: HeroCell).State;
        var talk = new AreaConversationState(scene.Session, new(1), [scene.Companion], 50);

        // Twenty seconds of the journey, past the longest delay between two passes.
        for (var second = 0; second <= 20; second++)
            Assert.AreEqual(0, AreaCompanionFrame.Loyalty(group, scene.Session, pc, SimulationTime.At(second), talk, scene.Host).Count, $"second {second} of the journey");
        AssertLeft(scene, left: false);
        Assert.AreEqual(0, said.Count, "and says nothing on the way");

        travelling = false;
        var left = AreaCompanionFrame.Loyalty(group, scene.Session, pc, SimulationTime.At(26), talk, scene.Host).Single();
        Assert.AreEqual(LoyaltyStepKind.Left, left.Result.Step!.Value.Kind, "the first pass after the journey");
        AssertLeft(scene, left: true);
        CollectionAssert.AreEqual(new[] { (scene.Companion, new LoyaltyLines(1800, 1899)) }, said);
    }

    // ARC-AI-1677 (AC3, 0x4AC380): the loyalty step's own leave (not the hero's hit) says the refusal line of its reason after JILTED is set, when the follower is active.
    private static (LoyaltyStepResult Step, Scene Scene, List<(string Speaker, LoyaltyLines Lines)> Said) LoyaltyLeave(int reaction, Action<Scene>? arrange = null)
    {
        var scene = OpenFollowerHit(reaction);
        var said = Listen(scene);
        arrange?.Invoke(scene);
        var result = scene.Session.RunLoyaltyStep(scene.Session.Version, scene.Companion, Consent(reaction), actionGoalRunning: false);
        return (result.Step!.Value, scene, said);
    }

    [TestMethod]
    public void A_follower_that_leaves_by_the_loyalty_step_says_the_refusal_line_of_its_reason()
    {
        var (step, scene, said) = LoyaltyLeave(reaction: 40);
        Assert.AreEqual(LoyaltyStepKind.Left, step.Kind);
        AssertLeft(scene, left: true);
        Assert.AreEqual(new LoyaltyLines(1800, 1899), scene.Host.SayLoyaltyLeave(scene.Companion, step));
        CollectionAssert.AreEqual(new[] { (scene.Companion, new LoyaltyLines(1800, 1899)) }, said);
    }

    [TestMethod]
    public void A_paralysed_follower_that_leaves_by_the_loyalty_step_says_nothing()
    {
        var (step, scene, said) = LoyaltyLeave(reaction: 40, arrange: scene =>
            scene.Session.WriteObjectFlag(scene.Session.Version, scene.Companion, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true));
        Assert.AreEqual(LoyaltyStepKind.Left, step.Kind);
        Assert.IsNull(scene.Host.SayLoyaltyLeave(scene.Companion, step));
        Assert.AreEqual(0, said.Count);
    }

    [TestMethod]
    public void A_loyalty_step_that_does_not_leave_says_no_refusal_line()
    {
        var scene = OpenFollowerHit(reaction: 100);
        var said = Listen(scene);
        var step = scene.Session.RunLoyaltyStep(scene.Session.Version, scene.Companion, Consent(100), actionGoalRunning: false).Step!.Value;
        Assert.AreNotEqual(LoyaltyStepKind.Left, step.Kind);
        Assert.IsNull(scene.Host.SayLoyaltyLeave(scene.Companion, step));
        Assert.AreEqual(0, said.Count);
    }

    // ARC-AI-1685 (0x4AC380 → 0x414290): a stay with a leader-check warning says the warning line of its range, when the follower is active.
    private static LoyaltyStepResult Warned(LeaderWarning warning) =>
        new(LoyaltyStepKind.Stayed, FollowConsent.Accepted, false, warning, CompanionLoyalty.None);

    [TestMethod]
    [DataRow(LeaderWarning.TooGood, 5200, 5299)]
    [DataRow(LeaderWarning.TooBad, 5300, 5399)]
    [DataRow(LeaderWarning.LowReaction, 5400, 5499)]
    public void A_follower_with_a_loyalty_warning_says_the_line_of_its_range(LeaderWarning warning, int first, int last)
    {
        var scene = OpenFollowerHit(reaction: 100);
        var said = Listen(scene);
        Assert.AreEqual(new LoyaltyLines(first, last), scene.Host.SayLoyaltyWarning(scene.Companion, Warned(warning)));
        CollectionAssert.AreEqual(new[] { (scene.Companion, new LoyaltyLines(first, last)) }, said);
    }

    [TestMethod]
    public void A_paralysed_follower_with_a_loyalty_warning_says_nothing()
    {
        var scene = OpenFollowerHit(reaction: 100);
        var said = Listen(scene);
        scene.Session.WriteObjectFlag(scene.Session.Version, scene.Companion, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
        Assert.IsNull(scene.Host.SayLoyaltyWarning(scene.Companion, Warned(LeaderWarning.TooGood)));
        Assert.AreEqual(0, said.Count);
    }

    [TestMethod]
    public void A_loyalty_step_without_a_warning_says_no_warning_line()
    {
        var scene = OpenFollowerHit(reaction: 100);
        var said = Listen(scene);
        Assert.IsNull(scene.Host.SayLoyaltyWarning(scene.Companion, Warned(LeaderWarning.None)));
        Assert.AreEqual(0, said.Count);
    }

    [TestMethod]
    public void A_loyalty_warning_is_not_said_when_nobody_listens()
    {
        var scene = OpenFollowerHit(reaction: 100);
        Assert.IsNull(scene.Host.SayLoyaltyWarning(scene.Companion, Warned(LeaderWarning.LowReaction)));
    }

    [TestMethod]
    public void The_best_follower_chooser_scores_the_hero_first_and_a_follower_replaces_it_only_with_a_strictly_higher_score()
    {
        // ARC-COMBAT-1777 (0x4C9050, ledger PL5): the host lists the hero's followers it runs as skill users and picks by the session's score.
        var (_, host, _, _, companion) = Open();
        var users = host.FollowerSkillUsers();
        Assert.AreEqual(companion, users.Single().Loaded.Entity);
        Assert.IsTrue(users.Single().LedByPc);
        Assert.IsNull(host.ChooseSkillUser(user => user is null ? 20 : 20), "a tie keeps the hero");
        Assert.IsNull(host.ChooseSkillUser(user => user is null ? 20 : 19), "a lower score keeps the hero");
        Assert.AreEqual(companion, host.ChooseSkillUser(user => user is null ? 20 : 21)?.Loaded.Entity, "a strictly higher score wins");
        Assert.AreEqual(companion, host.ChooseSkillUser(user => user is null ? -5 : -4)?.Loaded.Entity, "negative scores compare the same way");
        Assert.IsNull(host.ChooseSkillUser(user => user is null ? null : 99), "a hero that cannot be scored keeps the job");
        Assert.IsNull(host.ChooseSkillUser(user => user is null ? 1 : null), "a follower that cannot be scored is left out");
    }

    [TestMethod]
    public void A_follower_the_host_does_not_run_is_no_candidate_and_a_chosen_follower_starts_its_pick_lock_goal()
    {
        var (_, host, _, _, companion) = Open(followers: false);
        Assert.AreEqual(0, host.FollowerSkillUsers().Count, "no follower source, no candidate");
        Assert.IsFalse(host.StartPickLocks(companion, "door:1", null), "the host does not run it");
        var (_, running, _, _, runner) = Open();
        Assert.IsNull(running.FirstLockpicks(runner), "it holds no lockpicks");
        Assert.IsTrue(running.StartPickLocks(runner, "door:1", null), $"goal 40 with skill 14 starts: {running.TraceOf(runner)?.Perform}");
        var run = running.RunOf(runner);
        // ARC-COMBAT-1878 (0x571CB0 → 0x4352C0): both branches of the follower's lock pick are the use-item-with-skill goal (40), not the timed pick-lock goal 33; with no lockpicks it has no item.
        Assert.AreEqual((Arcanum.Simulation.Goals.GoalType.UseItemWithSkill, "door:1", AiExecutorRules.PickLocksSkill, (string?)null), (run!.Bottom.Goal, run.Bottom.Target, run.Bottom.Skill, run.Bottom.Item));
    }

    [TestMethod]
    public void A_followers_pick_locks_use_with_an_item_starts_a_fresh_item_line()
    {
        // ARC-AI-3822: the use appends to the item line, so it starts its own. The healing kit stands in for lockpicks: its skill use appends to the line.
        var (_, host, _, _, companion) = Open(healer: true);
        host.ReWield(companion, allSlots: true);
        StringAssert.StartsWith(host.TraceOf(companion)?.Item, "rewield ");
        for (var use = 0; use < 2; use++) host.StartPickLocks(companion, "door:1", Entity(2));
        var line = host.TraceOf(companion)!.Item!;
        StringAssert.StartsWith(line, "pick-locks item " + Entity(2));
        Assert.IsFalse(line.Contains("rewield", StringComparison.Ordinal), line);
        Assert.AreEqual(line.IndexOf(" with ", StringComparison.Ordinal), line.LastIndexOf(" with ", StringComparison.Ordinal), line);
        StringAssert.Contains(line, " with " + Entity(2));
    }

    [TestMethod]
    public void The_chooser_lists_the_followers_of_a_follower_after_the_direct_ones()
    {
        // ARC-COMBAT-1878 (0x441260): the all-followers list recurses into each follower's own array: an NPC under the companion is a candidate too, after the companion.
        var scene = Open(enemyAt: new(4, 20));
        var (session, host, enemy, companion) = (scene.Session, scene.Host, scene.Enemy, scene.Companion);
        CollectionAssert.AreEqual(new[] { companion }, host.FollowerSkillUsers().Select(user => user.Loaded.Entity).ToArray(), "before the join only the companion");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, enemy, companion).Disposition);
        CollectionAssert.AreEqual(new[] { companion, enemy }, host.FollowerSkillUsers().Select(user => user.Loaded.Entity).ToArray(), "the direct follower, then its own follower");
        Assert.IsFalse(host.FollowerSkillUsers().Single(user => user.Loaded.Entity == enemy).LedByPc, "the NPC under a companion is not led by the PC itself");
        Assert.AreEqual(enemy, host.ChooseSkillUser(user => user is null ? 5 : user.Loaded.Entity == enemy ? 9 : 6)?.Loaded.Entity, "the follower of a follower can be the best");
        Assert.IsTrue(host.StartPickLocks(enemy, "door:1", null), $"the host runs it as its own NPC: {host.TraceOf(enemy)?.Perform}");
    }

    // ARC-SCRIPT-1996 (ledger HLR7, HLR8, HLR10, HLR11): the healer talk's host answers for a companion, which the host runs through its follower list and not its NPC list.
    [TestMethod]
    public void The_healer_talk_answers_for_a_companion_the_hero_leads_and_starts_its_service_and_spell()
    {
        var (session, host, _, _, companion) = Open(healer: true, spells: true);
        var facts = host.HealerFacts(companion) ?? throw new AssertFailedException("a companion the host runs has healer facts");
        Assert.IsTrue(facts.LedByPc && !facts.NoPcLeader, "the hero leads the companion: the dialog serves at once and asks no price and no free flag (0x45DE00 is the PC)");
        Assert.IsTrue(facts.SkillAllowed, "the companion holds a healing item the skill test accepts");
        Assert.IsNull(host.HealerFacts(Pc), "the hero is no healer here");
        Assert.IsNull(host.HealerFacts(Entity(9)), "an object the host does not run stays null");

        // The skill service: goal 33 on the hero with the companion's item.
        Assert.IsTrue(host.HealerService(companion), "the skill service starts for a companion");
        var run = host.RunOf(companion) ?? throw new AssertFailedException("no run: " + host.TraceOf(companion)?.Perform);
        Assert.AreEqual((GoalType.UseSkill, Pc), (run.Bottom.Goal, run.Bottom.Target), "goal 33 on the hero");

        // The spell (a fresh map, as the talk offers one of the two): the cast host's invocation with the companion as the caster, at the normal cost (no free flag, the hero leads it).
        (session, host, _, _, companion) = Open(healer: true, spells: true);
        Assert.IsTrue(host.HealerCast(companion, AreaHealerCastTests.Spell, free: facts.NoPcLeader), "the cast starts for a companion");
        var cast = host.RunOf(companion)?.Bottom ?? throw new AssertFailedException("no cast run: " + host.TraceOf(companion)?.Cast);
        var magic = session.QuerySpellRuns()[cast.SpellRun ?? -1] ?? throw new AssertFailedException("no magic run");
        Assert.AreEqual((AreaHealerCastTests.Spell, Pc), (magic.Spell, magic.Target?.Id), "the healing spell aimed at the hero");
        Assert.AreEqual((Arcanum.Simulation.Magic.SpellRunFlags)0, magic.Flags & Arcanum.Simulation.Magic.SpellRunFlags.Free, "no free flag for a companion the hero leads");
    }

    // The queue test of the cast (0x455C30) reads the first run only in the original, so a spread out in a lower slot would start the cast beside the one that plays (ledger R6693-5).
    [TestMethod]
    public void A_cast_queues_under_the_playing_one_with_a_spread_out_in_the_lower_slot()
    {
        var (session, host, _, _, companion) = Open(healer: true, spells: true);
        Leftover(host, companion, GoalType.SpreadOut);
        Assert.IsTrue(host.HealerCast(companion, AreaHealerCastTests.Spell, free: true));
        Assert.IsTrue(host.HealerCast(companion, AreaHealerCastTests.Spell, free: true));
        CollectionAssert.AreEqual(new[] { 1, 2 }, session.QueryGoals().RunsOf(companion).Select(r => r.Frames.Length).ToArray(), host.TraceOf(companion)?.Cast);
        Assert.AreEqual(GoalType.SpreadOut, session.QueryGoals().FirstRunOf(companion)!.Bottom.Goal);
        Assert.AreEqual(2, host.RunOf(companion)!.Frames.Count(f => f.Goal == GoalType.CastSpell));
    }

    [TestMethod]
    public void The_healer_talk_asks_the_price_of_a_free_companion()
    {
        var (_, host, _, _, companion) = Open(healer: true, free: true, spells: true);
        var facts = host.HealerFacts(companion) ?? throw new AssertFailedException("a free companion the host runs has healer facts");
        Assert.IsTrue(facts.NoPcLeader && !facts.LedByPc, "no PC leads a released companion: the dialog asks the price and the free flag");
        Assert.IsTrue(host.HealerCast(companion, AreaHealerCastTests.Spell, free: true));
        Assert.IsNotNull(host.RunOf(companion), "the free cast starts too");
    }

    // ARC-WORLD-2130 (0x4AC380 → 0x4AD950, 0x45DFC0): the loyalty step of an NPC-led follower. The thresholds are the follower's AI row fields 5-8 (reaction, alignment above, alignment below, level gap).
    private static AiParameterTable Follow(int dislike, int above, int below, int gate)
    {
        var row = string.Join(' ', Enumerable.Range(0, 17).Select(i => i switch { 5 => dislike, 6 => above, 7 => below, 8 => gate, _ => 0 }));
        return AiParameterTable.Create(MesFile.Parse(System.Text.Encoding.ASCII.GetBytes("{0}{" + row + "}")).File!, null);
    }

    private static (Scene Scene, string Enemy, string Companion) OpenLed(AiParameterTable table, int leaderAlignment = 0, int charisma = 19)
    {
        var scene = Open(enemyAt: new(4, 20), companionCharisma: charisma, companionAlignment: leaderAlignment, table: table);
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ForceJoinLeader(scene.Session.Version, scene.Enemy, scene.Companion).Disposition);
        return (scene, scene.Enemy, scene.Companion);
    }

    [TestMethod]
    public void The_follow_check_of_an_npc_led_follower_reads_the_leaders_own_reaction_alignment_and_level()
    {
        // A non-PC leader gives the fixed reaction 50: refused at an AI field 5 of 50 or more, kept at 49.
        var dislike = OpenLed(Follow(50, 2000, 2000, 1000));
        Assert.AreEqual(FollowConsent.Dislike, dislike.Scene.Host.NpcLedConsent(dislike.Enemy, dislike.Companion, forced: false));
        var kept = OpenLed(Follow(49, 2000, 2000, 1000));
        Assert.AreEqual(FollowConsent.Accepted, kept.Scene.Host.NpcLedConsent(kept.Enemy, kept.Companion, forced: false));
        // The leader's alignment above the follower's by more than field 6 is "too good"; at or below it, a gap above field 7 is "too bad" (field 7 of -1 makes an equal alignment too bad).
        var good = OpenLed(Follow(0, 100, 2000, 1000), leaderAlignment: 101);
        Assert.AreEqual(FollowConsent.TooGood, good.Scene.Host.NpcLedConsent(good.Enemy, good.Companion, forced: false));
        var edge = OpenLed(Follow(0, 100, 2000, 1000), leaderAlignment: 100);
        Assert.AreEqual(FollowConsent.Accepted, edge.Scene.Host.NpcLedConsent(edge.Enemy, edge.Companion, forced: false));
        var bad = OpenLed(Follow(0, 2000, -1, 1000));
        Assert.AreEqual(FollowConsent.TooBad, bad.Scene.Host.NpcLedConsent(bad.Enemy, bad.Companion, forced: false));
        // Both are level 20 here: a level gap of 0 refuses ("low level"), a forced follower is accepted whatever the thresholds say.
        var level = OpenLed(Follow(0, 2000, 2000, 0));
        Assert.AreEqual(FollowConsent.LowLevel, level.Scene.Host.NpcLedConsent(level.Enemy, level.Companion, forced: false));
        Assert.AreEqual(FollowConsent.Accepted, level.Scene.Host.NpcLedConsent(level.Enemy, level.Companion, forced: true));
        // A leader this host cannot read (another map) gives no check at all.
        Assert.IsNull(level.Scene.Host.NpcLedConsent(level.Enemy, "oid:critter:elsewhere", forced: false));
    }

    [TestMethod]
    public void A_refused_npc_led_follower_leaves_jilted_unless_the_leaders_charisma_is_twenty_or_more()
    {
        var weak = OpenLed(Follow(50, 2000, 2000, 1000), charisma: 19);
        Assert.AreEqual(FollowConsent.Dislike, weak.Scene.Host.NpcLoyaltyStep(weak.Enemy, weak.Companion, forced: false));
        Assert.IsNull(weak.Scene.Host.Leader(weak.Enemy), "it left");
        Assert.IsTrue(weak.Scene.Session.QueryCompanion(weak.Enemy).Jilted);
        var strong = OpenLed(Follow(50, 2000, 2000, 1000), charisma: 20);
        Assert.AreEqual(FollowConsent.Dislike, strong.Scene.Host.NpcLoyaltyStep(strong.Enemy, strong.Companion, forced: false));
        Assert.AreEqual(strong.Companion, strong.Scene.Host.Leader(strong.Enemy), "an extraordinary leader keeps it");
        Assert.IsFalse(strong.Scene.Session.QueryCompanion(strong.Enemy).Jilted);
        var accepted = OpenLed(Follow(0, 2000, 2000, 1000), charisma: 19);
        Assert.AreEqual(FollowConsent.Accepted, accepted.Scene.Host.NpcLoyaltyStep(accepted.Enemy, accepted.Companion, forced: false));
        Assert.AreEqual(accepted.Companion, accepted.Scene.Host.Leader(accepted.Enemy));
    }

    // 0x4AC380 gives 0x413A90 and the float callback the follower as speaker and its leader, whoever that is, as listener.
    [TestMethod]
    public void The_refusal_line_of_a_follower_that_leaves_an_npc_leader_is_said_to_that_leader()
    {
        (List<(string Speaker, LoyaltyLines Lines, string? Listener)> Barked, string Follower, string Leader) Step(int charisma, bool paralysed = false)
        {
            var (scene, follower, leader) = OpenLed(Follow(50, 2000, 2000, 1000), charisma: charisma);
            var barked = new List<(string Speaker, LoyaltyLines Lines, string? Listener)>();
            var toHero = Listen(scene);
            scene.Host.AiBarks = (speaker, lines, listener) => barked.Add((speaker, lines, listener));
            if (paralysed) scene.Session.WriteObjectFlag(scene.Session.Version, follower, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
            Assert.AreEqual(FollowConsent.Dislike, scene.Host.NpcLoyaltyStep(follower, leader, forced: false));
            Assert.AreEqual(0, toHero.Count, "not the path whose listener is the hero");
            return (barked, follower, leader);
        }

        var left = Step(charisma: 19);
        CollectionAssert.AreEqual(new[] { (left.Follower, new LoyaltyLines(1800, 1899), (string?)left.Leader) }, left.Barked);
        Assert.AreEqual(0, Step(charisma: 20).Barked.Count, "an extraordinary leader keeps it: no line");
        Assert.AreEqual(0, Step(charisma: 19, paralysed: true).Barked.Count, "an inactive follower leaves in silence");
    }

    [TestMethod]
    public void The_loyalty_check_of_the_pass_skips_a_follow_start_and_runs_no_step_for_a_hero_led_or_forced_follower()
    {
        var led = OpenLed(Follow(50, 2000, 2000, 1000));
        led.Scene.Host.LoyaltyCheck(led.Enemy, followStarted: true);
        Assert.AreEqual(led.Companion, led.Scene.Host.Leader(led.Enemy), "the follow request just started the follow goal");
        led.Scene.Host.LoyaltyCheck(led.Enemy, followStarted: false);
        Assert.AreEqual(led.Companion, led.Scene.Host.Leader(led.Enemy), "a joined-by-script follower is forced: accepted");
        led.Scene.Host.LoyaltyCheck(led.Companion, followStarted: false);
        Assert.AreEqual(Pc, led.Scene.Host.Leader(led.Companion), "the hero's follower is the party's step, not the host's");
    }

    /// <summary>The sheet of a follower (0x5597C0 → 0x424070 at level 4): its walk after the leader, which is the group's and no run of the table, ends too; a spread out, which may not be interrupted, keeps its steps.</summary>
    [TestMethod]
    public void The_opening_sheet_ends_the_followers_own_walk_but_not_a_spread_out()
    {
        var (session, host, walks, enemy, companion) = Open();
        host.InterruptForSheet(enemy);
        host.InterruptForSheet(companion);
        CollectionAssert.AreEqual(new[] { enemy, companion }, walks.Ended.ToArray(), "asked once per open; the group passes by one that is no companion");

        Assert.IsTrue(host.StartSpreadOut(companion), host.TraceOf(companion)?.Perform);
        var spread = host.RunsOf(companion).Single();
        foreach (var given in new[] { 0, 1 }) // before its one step is given, and after
        {
            Assert.AreEqual(SessionGoalFailure.None, session.ReplaceGoalFrames(spread.Handle, [spread.Bottom with { Path = [CompanionCell with { X = CompanionCell.X + 1 }], PathIndex = given }]), "it walks the follower");
            host.InterruptForSheet(companion);
            Assert.AreEqual(GoalType.SpreadOut, host.RunsOf(companion).Single().Bottom.Goal, "left running");
            Assert.HasCount(2, walks.Ended, $"and its walk goes on, steps given {given}");
        }
    }
}
