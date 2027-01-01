using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The test for the mastery of one college in Tulla on the installed game: the talk with the master, the medallion, the portal, the way over the test map and back (issue 6942). The hero and the foes stand where the map puts them; the fights are
/// set up as won. Numbers only, never original text.
/// </summary>
internal sealed class TullaMastery : IDisposable
{
    public const int Pending = 2411, Done = 2615, Tulla = 5031;
    private const int Unlock = 1, UnseenForce = 2, Shrink = 47;
    private static readonly CellCoord BeforePortal = new(470, 226), Portal = new(465, 221), Back = new(507, 221);
    private readonly int _tulla;

    public TullaMastery(string root, ulong seed = 1, int level = 30)
    {
        World = QuestWorld.Open(root, "tulla interior", BeforePortal, premade: "human-male");
        World.Session.RestoreRandom(new(seed, 0));
        World.MakeCaster(level);
        World.StartAi();
        World.Frames(5); World.EndTalk();
        _tulla = World.MapNumber;
    }

    public QuestWorld World { get; private set; }
    public GameSessionOwner Session => World.Session;
    public int Mastered => Session.QueryHeroSpellBook()!.MasteredCollege;
    public int Aptitude => Session.QueryHeroStats()!.GetEffective(CharacterStat.MagickTechAptitude);
    public void Dispose() => Session.Dispose();

    /// <summary>What the end of the test changes: the mastered college, the flags and reputations of the colleges, the pending test and the finished one.</summary>
    public string State => $"mastered {Mastered} flags {List(c => World.Flag(2412 + c))} reputations {List(c => Session.QueryReputations().Any(r => r.Reputation == 1026 + c))} pending {World.Flag(Pending)} done {World.Flag(Done)}";

    private static string List(Func<int, bool> has) => string.Join(",", Enumerable.Range(0, 16).Where(has));

    public static string StateOf(int mastered, string colleges, bool pending, bool done) => $"mastered {mastered} flags {colleges} reputations {colleges} pending {pending} done {done}";

    /// <summary>Set-up: the hero gets the experience it needs and buys the college's spells up to the rank, as the sheet does.</summary>
    public void Learn(int college, int rank)
    {
        Session.OpenHeroEditor();
        while (Session.QueryHeroSpellBook()!.Ranks[college] < rank)
        {
            for (var i = 0; i < 50 && Session.QueryHeroExperience()!.UnspentPoints < 5; i++) Session.AwardHeroExperience(Session.Version, 2000 + (Session.QueryHeroExperience()!.ToNextLevel ?? 0) * 4 / 3);
            var spent = Session.SpendHeroPoint(Session.Version, AdvancementTrack.College, college);
            Assert.AreEqual(GameSessionDisposition.Changed, spent.Disposition, $"college {college}: {spent.Failure}");
        }
        Session.CloseHeroEditor();
    }

    /// <summary>
    /// The talk with the master of the college, every open reply taken once at each line of the talk that the test needs: the first of <paramref name="wanted"/> that is offered, else the first reply. Returns the lines shown.
    /// </summary>
    public int[] Ask(int college, params int[] wanted)
    {
        World.EndTalk();
        World.Ask(World.EntityOf(1970 + college));
        Assert.IsNotNull(World.Dialog.Open, $"the master of college {college} talks");
        var lines = new List<int>(); var taken = new HashSet<int>();
        for (var turn = 0; turn < 30 && World.Dialog.Open is { } open; turn++)
        {
            lines.Add(open.CurrentNode.Value);
            var offered = open.Options.Where(o => o.Block is null).Select(o => o.ResponseId.Value).ToArray();
            var pick = wanted.FirstOrDefault(offered.Contains);
            if (pick == 0) pick = offered.FirstOrDefault(o => !taken.Contains(o));
            if (pick == 0) break;
            taken.Add(pick);
            World.Dialog.Choose(pick);
        }
        World.EndTalk();
        return [.. lines];
    }

    /// <summary>The replies the master shows on the opening line and which lead to its offer.</summary>
    public static int[] Offers(int college) => college switch { 5 => [260, 415], 9 => [107], 14 => [100], _ => [101] };

    /// <summary>The replies a hero says to come to the offer and to take it.</summary>
    public static int[] Yes(int college) => college switch
    {
        5 => [3, 7, 262, 331, 341, 345, 361, 371],
        9 => [20, 41, 53, 108, 113, 118],
        14 => [20, 39, 49, 101, 106, 111],
        _ => [20, 39, 49, 102, 107, 112],
    };

    public bool Medallion(int college) => Medallions(college).Length > 0;

    /// <summary>The hero's medallions of the college: one given again for a lost one first, then the master's own.</summary>
    public string[] Medallions(int college) => [.. Session.QueryMadeItems().Where(i => i.Kind.Name == 2832 + college).Select(i => i.Entity), .. Session.QueryPcInventory().Where(i => i.Kind.Name == 2832 + college).Select(i => i.Entity)];

    /// <summary>The reply of a hero who has not yet done the test.</summary>
    public static int NotYet(int college) => college == 5 ? 13 : 21;

    /// <summary>The lines that answer it.</summary>
    public static int NotYetAnswer(int college) => college switch { 5 => 410, 9 => 121, 14 => 114, _ => 115 };

    /// <summary>Set-up: the hero's medallion is gone, as one that lay on the ground too long.</summary>
    public void Lose(int college) =>
        Assert.AreEqual(GameSessionDisposition.Changed, Session.DestroyNamedItem(Session.Version, null, 2832 + college, World.Inventory.ItemScripts(Session)).Disposition, $"medallion {college}");

    /// <summary>Set-up: a medallion goes from one list to another (null: the hero's).</summary>
    public void Hand(int college, string? from, string? to)
    {
        var moved = Session.TransferNamedItem(Session.Version, from, to, 2832 + college, _ => SessionInsertVerdict.Accepted, World.Inventory.ItemScripts(Session));
        Assert.AreEqual(GameSessionDisposition.Changed, moved.Disposition, $"medallion {college} from {from} to {to}: {moved.Failure}");
    }

    /// <summary>Set-up: the five spells of the college and what else its test needs of the hero.</summary>
    public void LearnForTest(int college)
    {
        Learn(college, 5);
        // The doors of three tests need a strong caster (lock 50 and 100): more colleges.
        if (college is 2 or 6 or 7) for (var other = 0; other < 16 && Aptitude < 100; other++) if (other != college) Learn(other, 5);
        if (Aptitude < 30) Learn((college + 1) % 16, 1);
    }

    /// <summary>Set-up: the medallion as the unrepaired talk of an earlier game gave it to a hero with four spells: the fifth is bought for the talk and given back after it.</summary>
    public void TakeMedallionWithFourSpells(int college)
    {
        Learn(college, 4);
        Session.OpenHeroEditor();
        Assert.AreEqual(GameSessionDisposition.Changed, Session.SpendHeroPoint(Session.Version, AdvancementTrack.College, college).Disposition);
        Ask(college, Yes(college));
        Assert.AreEqual(GameSessionDisposition.Changed, Session.RefundHeroPoint(Session.Version, AdvancementTrack.College, college).Disposition);
        Session.CloseHeroEditor();
        Assert.AreEqual((true, 4), (Medallion(college), Session.QueryHeroSpellBook()!.Ranks[college]));
    }

    public void Wear(int college)
    {
        var medallion = Medallions(college)[0];
        var worn = Session.Equip(Session.Version, medallion, EquipmentSlot.Medallion, World.Inventory.Wearable(Session, medallion, null)!, (_, _) => true, World.Inventory.InsertCheck, World.Inventory.ItemScripts(Session));
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"medallion {college}: {worn.Failure}");
    }

    /// <summary>The hero walks on the tiles of the portal: true when their script sends it away.</summary>
    public bool WalkInPortal()
    {
        World.Place(BeforePortal);
        World.WalkTo(Portal);
        World.Frames(2);
        return World.PendingTransfer is not null;
    }

    /// <summary>Through the portal to the test of the college, over its map and back to Tulla.</summary>
    public void PassTest(int college)
    {
        Assert.IsTrue(WalkInPortal(), $"college {college}: the portal");
        ThroughPortal();
        WinFights();
        Cross();
        ThroughPortal();
        Assert.AreEqual((_tulla, Back), (World.MapNumber, World.HeroCell), $"college {college}: back in Tulla");
    }

    public void ThroughPortal()
    {
        World = World.ApplyTransfer();
        World.StartAi();
        World.Frames(3); World.EndTalk();
    }

    public void WinFights()
    {
        foreach (var npc in World.Area.Snapshot.Objects.Where(o => o.Type == 16).Select(AreaConversationState.EntityId).Where(id => World.CellOf(id) is not null && !World.Session.QueryNpcDead(id) && World.Ai.DeadCritter(id) != true).ToArray()) World.Slay(npc, null);
        World.Frames(5); World.EndTalk();
    }

    public CellCoord[] EndTiles => [.. World.Transfers!.ScriptTiles.Where(t => World.Transfers.TileScript(t)!.Script == 2698).Select(t => new CellCoord(checked((int)t.X), checked((int)t.Y)))];

    // ---- the way over a test map: walk, take keys, jump, open doors, and the two puzzles ----

    /// <summary>The hero comes to the end of the test map by what the map gives it.</summary>
    public void Cross()
    {
        var ends = EndTiles.ToHashSet();
        Assert.IsTrue(ends.Count > 0, "the test map has its end");
        var seen = new HashSet<CellCoord>(); var jumped = new HashSet<CellCoord>(); var pushed = false; var shrunk = false;
        for (var step = 0; step < 20; step++)
        {
            var reach = Reach();
            foreach (var cell in reach.Keys) seen.Add(ToWorld(cell));
            if (First(reach, ends.Contains) is { } end)
            {
                Walk(reach, end);
                Assert.IsNotNull(World.PendingTransfer, $"the end tile {World.HeroCell} sends the hero back");
                return;
            }
            if (TakeKeys(seen)) continue;
            if (First(reach, c => !jumped.Contains(c) && World.Transfers!.CellSite(new(c.X, c.Y)) is not null) is { } jump)
            {
                Walk(reach, jump);
                jumped.Add(ToWorld(jump));
                World.TakeJump(ToWorld(jump));
                continue;
            }
            if (OpenDoors(reach)) continue;
            if (!pushed && Stones.All(s => Stone(s.Name) is not null)) { pushed = true; PushStones(); continue; }
            if (!shrunk && World.Area.Snapshot.Objects.SingleOrDefault(o => o.Type == 3 && (o.WorldX, o.WorldY) == (114, 75)) is { } hole) { shrunk = true; ThroughHole(reach, hole.Key); continue; }
            break;
        }
        Assert.Fail($"map {World.MapNumber}: the hero stands at {World.HeroCell} and the end is not reached");
    }

    private Dictionary<CellCoord, CellCoord> Reach()
    {
        var grid = (AreaGridSession)World.Hero.Session!;
        var route = new AreaRouteSource(grid.Snapshot, grid.Chart, grid.Occupancy, () => grid.Portals?.Invoke(), () => true, dead: grid.Dead, knownTraps: grid.KnownTraps, fires: grid.Fires);
        var start = World.Chart.ToChart(new(World.HeroCell.X, World.HeroCell.Y));
        var from = new Dictionary<CellCoord, CellCoord> { [start] = start };
        var queue = new Queue<CellCoord>([start]);
        while (queue.TryDequeue(out var at))
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var to = RoutePlanner.Neighbor(at, direction);
                if (!from.ContainsKey(to) && route.Contains(to) && route.Assess(at, direction) == RouteStepVerdict.Open) { from[to] = at; queue.Enqueue(to); }
            }
        return from;
    }

    private CellCoord ToWorld(CellCoord cell) => World.Chart.ToWorld(cell) is var at ? new(checked((int)at.X), checked((int)at.Y)) : default;

    private CellCoord? First(Dictionary<CellCoord, CellCoord> reach, Func<CellCoord, bool> wanted) => reach.Keys.Where(c => wanted(ToWorld(c))).Cast<CellCoord?>().FirstOrDefault();

    // In hops of six tiles, so that no walk is longer than a player's click.
    private void Walk(Dictionary<CellCoord, CellCoord> reach, CellCoord end)
    {
        var path = new List<CellCoord>();
        for (var cell = end; cell != reach[cell]; cell = reach[cell]) path.Add(ToWorld(cell));
        path.Reverse();
        for (var i = Math.Min(5, path.Count - 1); i >= 0 && World.PendingTransfer is null; i = i == path.Count - 1 ? -1 : Math.Min(i + 6, path.Count - 1))
            Assert.IsTrue(World.WalkTo(path[i], 400) || World.PendingTransfer is not null, $"map {World.MapNumber}: the walk to {path[i]} stops at {World.HeroCell}");
        World.Frames(2);
    }

    private static bool Near(CellCoord a, CellCoord b, int range) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) <= range;

    // The keys of the containers and bodies the hero can stand beside.
    private bool TakeKeys(HashSet<CellCoord> seen)
    {
        var took = false;
        foreach (var holder in Session.QueryMapInventory(new(World.MapNumber))!.Holders.ToArray())
        {
            var at = World.CellOf(holder.Entity) ?? (World.Map.TryGetRow(holder.Entity, out var row) && row.WorldX is { } x ? new CellCoord(checked((int)x), checked((int)row.WorldY!.Value)) : null);
            if (at is not { } cell || !seen.Any(c => Near(c, cell, 1))) continue;
            foreach (var key in (Session.QueryHolderItems(holder.Entity) ?? []).Where(i => i.Facts.Kind.Type == SessionItemType.Key).ToArray())
                took |= Session.LootItem(Session.Version, holder.Entity, key.Entity, World.Inventory.InsertCheck, World.Inventory.ItemScripts(Session)).Disposition == GameSessionDisposition.Changed;
        }
        return took;
    }

    private bool OpenDoors(Dictionary<CellCoord, CellCoord> reach)
    {
        var opened = false;
        foreach (var door in World.Portals.All.Where(p => World.Portals.Decide(Session, p) == AreaPortalUse.Locked).ToArray())
        {
            if (First(reach, c => Near(c, new(checked((int)door.Cell.X), checked((int)door.Cell.Y)), 2)) is not { } side) continue;
            Walk(reach, side);
            Cast(Unlock, door.Entity);
            opened |= World.Portals.Decide(Session, door) != AreaPortalUse.Locked;
        }
        return opened;
    }

    // Set-up: the hero is rested and the cast costs nothing.
    private void Cast(int spell, string target)
    {
        World.UseSpells();
        Session.Heal(Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        var cast = World.HeroCast(spell, target, SpellLocation.None);
        Assert.IsTrue(cast.Started, $"spell {spell}: {cast.Why}");
        World.WaitUntil(() => !World.HeroCasting, 400);
        World.Frames(20);
    }

    /// <summary>The four stones of the conveyance test (names of the installed objects) and the tile of each, whose script answers.</summary>
    private static readonly (int Name, CellCoord Tile)[] Stones = [(6688, new(153, 152)), (6689, new(138, 152)), (6690, new(138, 137)), (6691, new(153, 137))];

    private string? Stone(int name) => World.Area.Snapshot.Objects.Where(o => o.Type == 16).Select(AreaConversationState.EntityId).SingleOrDefault(id => World.Combat.Fields(id)?.Object.Name == name);

    /// <summary>The stones stand on their tiles by Unseen Force alone; the hero is set beside each for the push.</summary>
    private void PushStones()
    {
        foreach (var (name, tile) in Stones)
        {
            var stone = Stone(name)!;
            for (var push = 0; push < 8 && World.CellOf(stone) is { } at && at != tile; push++)
            {
                World.Place(new(at.X - Math.Sign(tile.X - at.X), at.Y - Math.Sign(tile.Y - at.Y)));
                Cast(UnseenForce, stone);
                World.WaitUntil(() => !World.Knockbacks.Owns(stone), 200);
            }
            Assert.AreEqual(tile, World.CellOf(stone), $"stone {name}");
        }
        World.Frames(5);
    }

    /// <summary>The hole of the morph test takes only a small hero.</summary>
    private void ThroughHole(Dictionary<CellCoord, CellCoord> reach, AreaObjectKey hole)
    {
        var at = new CellCoord(114, 75);
        Cast(Shrink, SessionSpellCaster.Hero);
        Walk(reach, reach.Keys.OrderBy(c => Math.Max(Math.Abs(ToWorld(c).X - at.X), Math.Abs(ToWorld(c).Y - at.Y))).First());
        World.Transfers!.RequestUse(hole, new(World.HeroCell.X, World.HeroCell.Y));
        Assert.IsNotNull(World.PendingTransfer, "the small hero goes through");
        World.ApplyTransfer();
    }
}
