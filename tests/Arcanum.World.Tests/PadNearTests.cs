using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The pad's list of what is near the hero: what a pointer could name now and nothing else. Invented bodies whose pictures are plain boxes, no original data.</summary>
[TestClass]
public sealed class PadNearTests
{
    private const int Wall = 0, Portal = 1, Container = 2, Scenery = 3, Food = 9, Npc = 16, Trap = 17;
    private static readonly (long X, long Y) Hero = (50, 50);

    private static readonly ObjectDescriptionCatalog Catalog = ObjectDescriptionCatalog.Create(
        MesFile.Parse(Encoding.Latin1.GetBytes("{100}{Synthetic Thing}{101}{Synthetic Stranger}{103}{}")).File!);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, index.ToString("x64"), 100);

    private static AreaObjectRecord Row(int index, int type, int x, int y, uint flags = 0, int description = 100) =>
        new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, x, y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
            [Field(AreaHoverIndex.FlagsSlot, flags), .. type == Npc ? new[] { Field(ObjectDisplayName.DescriptionSlot, description), Field(ObjectDisplayName.CritterUnknownDescriptionSlot, 101) } : [Field(ObjectDisplayName.DescriptionSlot, description)]], true, true, true);

    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);

    // One cell is 100 pixels wide and high, so bodies of different cells never meet unless a test places them so.
    private static AreaDrawCommand Body(AreaObjectRecord row, TerrainRect? at = null) => BodyAt(row, (int)row.WorldX!.Value, (int)row.WorldY!.Value, at);

    private static AreaDrawCommand BodyAt(AreaObjectRecord row, int x, int y, TerrainRect? at = null) =>
        new(default, null!, row.Key, default, at ?? new(x * 100, y * 100, 40, 60), false, false, 4, x, y, 0, 0, 255, false);

    private sealed class Live(IReadOnlyList<AreaObjectRecord> rows, IReadOnlyList<AreaDrawCommand> bodies) : IPadNearLive, IAreaPickLive
    {
        public AreaHoverIndex Index { get; } = new(rows, bodies, Catalog);
        public List<AreaDrawCommand> Moved { get; } = [];
        public IReadOnlyList<AreaDrawCommand>? Moving => Moved;
        public IAreaPickLive Pick => this;
        public GameSessionOwner? Session { get; init; }
        public AreaSpellCastMap? CastMap { get; init; }
        public bool Accepts(AreaObjectKey creature, ulong mask) => AreaPointerPick.Settle(creature, Session, CastMap, null, mask, _ => false) is not null;
        public readonly HashSet<AreaObjectKey> Seen = [], Prowling = [];
        public int SightAsked;
        public bool? HeroSees(AreaObjectKey creature) { SightAsked++; return Prowling.Contains(creature) ? null : Seen.Contains(creature); }
        public (long X, long Y) HeroCell { get; set; } = Hero;
        public readonly HashSet<AreaObjectKey> Out = [], Unseen = [], Dead = [], Companions = [];
        public readonly HashSet<string> Tree = [];
        public readonly Dictionary<AreaObjectKey, (long X, long Y)> Walked = [];
        public PadScreenBox View { get; set; } = new(0, 0, 100_000, 100_000);
        public Func<int, int, bool> Roof { get; set; } = (_, _) => false;
        public Func<AreaDrawCommand, int, int, bool> Picture { get; set; } = (_, _, _) => true;
        public bool InPick(AreaDrawCommand body) => !Out.Contains(body.Identity!.Value);
        public bool Shown(AreaDrawCommand body) => !Unseen.Contains(body.Identity!.Value);
        public PadScreenBox OnScreen(AreaDrawCommand body) => new(Math.Max(View.Left, body.Destination.X), Math.Max(View.Top, body.Destination.Y),
            Math.Min(View.Right, body.Destination.X + body.Destination.Width), Math.Min(View.Bottom, body.Destination.Y + body.Destination.Height));
        public readonly HashSet<AreaObjectKey> Sunk = [];
        public bool Opaque(AreaDrawCommand body, int x, int y) => InBody(body, x, Sunk.Contains(body.Identity!.Value) ? y - AreaOverlayPartRules.WadingShift : y);
        private bool InBody(AreaDrawCommand body, int x, int y) => x >= body.Destination.X && x < body.Destination.X + body.Destination.Width
            && y >= body.Destination.Y && y < body.Destination.Y + body.Destination.Height && Picture(body, x, y);
        public bool RoofAt(int x, int y) => Roof(x, y);

        public bool AttackMapActive => true;
        public bool HeroInCombatMode { get; set; }
        public bool OtherCursorArmed { get; set; }
        public IReadOnlySet<string> FollowerTree() => Tree;
        public PickHideRules.Box? DeadBox() => new(0, 1000, 0, 1000);
        public (long X, long Y) LiveCell(AreaObjectRecord row) => Walked.TryGetValue(row.Key, out var cell) ? cell : (row.WorldX!.Value, row.WorldY!.Value);
        public bool IsCompanion(AreaObjectKey key) => Companions.Contains(key);
        public AreaPickTarget? Target(AreaObjectKey key) => Index.Row(key) is { Type: Npc } row ? new(Entity(key.SourceIndex), Dead.Contains(key), row) : null;
    }

    private static string Entity(int index) => "npc-" + index;

    private static Live World(params AreaObjectRecord[] rows) => new(rows, [.. rows.Select(row => Body(row))]);

    private static int[] Listed(Live live) => [.. new PadNear().Read(live).Select(thing => thing.Key.SourceIndex)];

    private static void AreListed(Live live, string why, params int[] expected) => CollectionAssert.AreEqual(expected, Listed(live), why + ": " + string.Join(",", Listed(live)));

    [TestMethod]
    public void The_things_within_five_steps_are_listed_nearest_first_with_name_and_kind()
    {
        var live = World(Row(1, Npc, 53, 50), Row(2, Container, 50, 51), Row(3, Food, 48, 48), Row(4, Portal, 55, 55), Row(5, Scenery, 50, 54), Row(6, Food, 56, 50), Row(7, Food, 50, 44), Row(8, Food, 52, 50));
        var near = new PadNear().Read(live);
        CollectionAssert.AreEqual(new[] { 2, 8, 3, 1, 5, 4 }, near.Select(t => t.Key.SourceIndex).ToArray(), "equal steps: the straight one first; six steps are out");
        CollectionAssert.AreEqual(new[] { PadNearKind.DoorOrChest, PadNearKind.Thing, PadNearKind.Thing, PadNearKind.Person, PadNearKind.Other, PadNearKind.DoorOrChest }, near.Select(t => t.Kind).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2, 2, 3, 4, 5 }, near.Select(t => t.Steps).ToArray());
        Assert.AreEqual("Synthetic Stranger", near[3].Name, "one the hero has not met");
        Assert.AreEqual("Synthetic Thing", near[0].Name);
        Assert.IsTrue(near.All(t => t.Name == live.Index.Name(t.Key)), "the names are the hover's");
        Assert.AreEqual(PadNearKind.Other, PadNear.KindOf(Trap));
    }

    [TestMethod]
    public void What_is_clicked_through_not_drawn_nameless_or_off_the_screen_is_never_listed()
    {
        // 1 scenery the pointer goes through; 2 a trap nobody knows, which the pick leaves out; 3 without a text; 4 a wall, which has no name; 5 right of the view; 6 is listed.
        var live = World(Row(1, Scenery, 51, 50, AreaHoverIndex.ClickThroughFlag), Row(2, Trap, 50, 51), Row(3, Container, 49, 50, description: 103), Row(4, Wall, 50, 49), Row(5, Food, 54, 50), Row(6, Food, 52, 50));
        live.Out.Add(Key(2));
        live.View = new(0, 0, 5400, 100_000);
        AreListed(live, "only the plain thing", 6);
        live.Out.Clear();
        live.View = new(0, 0, 5401, 100_000);
        AreListed(live, "the trap once it is spotted and drawn, the thing with one column on the screen", 2, 6, 5);
    }

    [TestMethod]
    public void A_hidden_creature_is_never_listed_and_a_sleeper_is()
    {
        using var f = AreaAiHostRebindTests.Open();
        var map = new AreaSpellCastMap(f.Session, AreaAiHostRebindTests.Map, AreaAiHostRebindTests.Sector(0, 0), [f.RowA, f.RowB], f.Combat, () => AreaAiHostRebindTests.HeroCell, () => null);
        var live = new Live([f.RowA], [Body(f.RowA)]) { Session = f.Session, CastMap = map, HeroCell = (f.RowA.WorldX!.Value - 1, f.RowA.WorldY!.Value) };
        void Write(SessionObjectFlagField field, int mask, bool on) => Assert.AreEqual(GameSessionFailure.None, f.Session.WriteObjectFlag(f.Session.Version, f.A, field, mask, on, dataHas: false).Failure);
        Assert.AreEqual(1, new PadNear().Read(live).Count);
        Write(SessionObjectFlagField.Object, SpellTargetObject.DontDraw, true);
        Assert.AreEqual(0, new PadNear().Read(live).Count, "hidden, though the view still offers its picture");
        Write(SessionObjectFlagField.Critter, SpellTargetObject.Sleeping, true);
        Assert.AreEqual(1, new PadNear().Read(live).Count, "the pointer names a hidden sleeper");
    }

    [TestMethod]
    public void What_a_roof_hides_is_never_listed_and_what_looks_out_from_under_it_is()
    {
        var live = World(Row(1, Npc, 51, 50), Row(2, Food, 50, 52));
        live.Roof = (_, y) => y < 5060;
        AreListed(live, "the person stands wholly behind the roof", 2);
        live.Roof = (_, y) => y < 5055;
        AreListed(live, "the feet are seen", 1, 2);
        live.Unseen.Add(Key(1));
        AreListed(live, "a creature the player does not see, though the pick would name it", 2);
    }

    [TestMethod]
    public void What_a_hidden_creature_stands_before_is_not_listed_as_the_pointer_does_not_name_it()
    {
        using var f = AreaAiHostRebindTests.Open();
        var chest = Row(1, Container, 61, 10);
        var map = new AreaSpellCastMap(f.Session, AreaAiHostRebindTests.Map, AreaAiHostRebindTests.Sector(0, 0), [f.RowA, f.RowB], f.Combat, () => AreaAiHostRebindTests.HeroCell, () => null);
        var live = new Live([chest, f.RowA], [Body(chest, new(5000, 1000, 40, 40)), Body(f.RowA, new(4990, 990, 80, 80))]) { Session = f.Session, CastMap = map, HeroCell = (60, 10) };
        Assert.AreEqual(f.RowA.Key, new PadNear().Read(live).Single().Key);
        Assert.AreEqual(GameSessionFailure.None, f.Session.WriteObjectFlag(f.Session.Version, f.A, SessionObjectFlagField.Object, SpellTargetObject.DontDraw, true, dataHas: false).Failure);
        Assert.AreEqual(0, new PadNear().Read(live).Count);
    }

    [TestMethod]
    public void What_only_another_body_hides_is_told_apart_from_what_nobody_could_name()
    {
        static (int[] Listed, int[] Covered) Read(Live live)
        {
            var near = new PadNear();
            var listed = near.Read(live).Select(thing => thing.Key.SourceIndex).ToArray();
            return (listed, [.. near.Covered.Select(thing => thing.Key.SourceIndex)]);
        }
        var (behind, front) = (Row(1, Npc, 51, 50), Row(2, Npc, 51, 50));
        Live Both() => World(behind, front);
        var (seen, covered) = Read(Both());
        CollectionAssert.AreEqual(new[] { 2 }, seen, string.Join(",", seen));
        CollectionAssert.AreEqual(new[] { 1 }, covered, "the one in front hides it: " + string.Join(",", covered));
        var roofed = Both(); roofed.Roof = (_, _) => true;
        Assert.AreEqual(0, Read(roofed).Covered.Length, "under a roof nobody could name it");
        var unseen = Both(); unseen.Unseen.Add(behind.Key);
        Assert.AreEqual(0, Read(unseen).Covered.Length, "nor an unseen one");
        var away = Both(); away.View = new(0, 0, 1, 1);
        Assert.AreEqual(0, Read(away).Covered.Length, "nor one off the screen");
    }

    [TestMethod]
    public void A_living_creature_that_only_bodies_cover_is_listed_when_the_hero_sees_it()
    {
        var foe = Row(1, Npc, 51, 50);
        foreach (var kind in new[] { Wall, Scenery, Container, Food, Npc })
        {
            var front = Row(2, kind, 52, 51);
            var live = new Live([foe, front], [Body(foe), Body(front, new(5000, 4900, 400, 400))]);
            Assert.IsFalse(Listed(live).Contains(1), $"behind {kind}, not seen by the hero");
            Assert.AreEqual(1, live.SightAsked);
            live.Seen.Add(foe.Key);
            var near = new PadNear();
            Assert.AreEqual(1, near.Read(live)[0].Key.SourceIndex, $"behind {kind}");
            Assert.AreEqual(0, near.Covered.Count(thing => thing.Key == foe.Key));
            Assert.IsNotNull(near.Body(foe.Key));
            Assert.IsTrue(new PadNear().Read(live, new(PadNearAsk.WholeView, null, _ => true)).Any(thing => thing.Key == foe.Key), "for a choice too");
        }
    }

    [TestMethod]
    public void Sight_alone_names_nobody_whom_the_player_may_not_know_of()
    {
        Live Behind(Action<Live> change, int type = Npc)
        {
            var (hidden, front) = (Row(1, type, 51, 50), Row(2, Scenery, 52, 51));
            var live = new Live([hidden, front], [Body(hidden), Body(front, new(5000, 4900, 400, 400))]);
            live.Seen.Add(hidden.Key);
            change(live);
            return live;
        }
        AreListed(Behind(_ => { }), "the hero sees him", 1, 2);
        var (hides, hidden) = (new PadNear(), Behind(_ => { }));
        hides.Read(hidden);
        Assert.IsTrue(hides.Hides(hidden, Key(1)), "listed, but the one in front hides him");
        Assert.IsFalse(hides.Hides(hidden, Key(2)));
        AreListed(Behind(live => live.Unseen.Add(Key(1))), "under a closed roof or invisible", 2);
        AreListed(Behind(live => live.Roof = (x, _) => x < 5140), "the roof is drawn over all of him", 2);
        AreListed(Behind(live => live.Out.Add(Key(1))), "away", 2);
        AreListed(Behind(live => live.View = new(5200, 0, 100_000, 100_000)), "off the screen", 2);
        AreListed(Behind(live => live.Dead.Add(Key(1))), "dead", 2);
        AreListed(Behind(_ => { }, Food), "a thing", 2);
        var free = World(Row(1, Npc, 51, 50), Row(2, Food, 53, 50));
        AreListed(free, "in plain sight", 1, 2);
        Assert.AreEqual(0, free.SightAsked, "the sight is asked only for what is covered");
    }

    [TestMethod]
    public void A_covered_creature_that_a_script_hides_is_not_listed_though_the_hero_would_see_it()
    {
        using var f = AreaAiHostRebindTests.Open();
        var front = Row(1, Scenery, 62, 11);
        var map = new AreaSpellCastMap(f.Session, AreaAiHostRebindTests.Map, AreaAiHostRebindTests.Sector(0, 0), [f.RowA, f.RowB], f.Combat, () => AreaAiHostRebindTests.HeroCell, () => null);
        var live = new Live([f.RowA, front], [Body(f.RowA, new(5000, 1000, 40, 40)), Body(front, new(4990, 990, 80, 80))]) { Session = f.Session, CastMap = map, HeroCell = (f.RowA.WorldX!.Value - 1, f.RowA.WorldY!.Value) };
        live.Seen.Add(f.RowA.Key);
        Assert.IsTrue(new PadNear().Read(live).Any(thing => thing.Key == f.RowA.Key));
        Assert.AreEqual(GameSessionFailure.None, f.Session.WriteObjectFlag(f.Session.Version, f.A, SessionObjectFlagField.Object, SpellTargetObject.DontDraw, true, dataHas: false).Failure);
        Assert.IsFalse(new PadNear().Read(live).Any(thing => thing.Key == f.RowA.Key));
    }

    // As the mouse without Alt (0x551F80): the companion on the hero's line of sight hides nobody there.
    [TestMethod]
    public void In_combat_mode_a_foe_behind_a_companion_or_a_body_is_listed_as_the_press_of_the_mouse_finds_him()
    {
        Live Stacked(bool combat, Action<Live> front)
        {
            var live = World(Row(1, Npc, 51, 50), Row(2, Npc, 51, 50));
            live.HeroInCombatMode = combat;
            front(live);
            return live;
        }
        foreach (var front in new Action<Live>[] { live => live.Companions.Add(Key(2)), live => live.Tree.Add(Entity(2)), live => live.Dead.Add(Key(2)) })
        {
            AreListed(Stacked(true, front), "in combat mode", 1, 2);
            AreListed(Stacked(true, live => { front(live); live.Prowling.Add(Key(1)); }), "one that prowls is not given away", 2);
            var armed = Stacked(true, live => { front(live); live.OtherCursorArmed = true; });
            Assert.IsTrue(new PadNear().Read(armed, new(PadNearAsk.WholeView, null, _ => true)).Any(thing => thing.Key == Key(1)), "for a spell too");
            AreListed(Stacked(false, front), "out of it the press takes the one in front", 2);
        }
        AreListed(Stacked(true, _ => { }), "behind another foe", 2);
        var both = Stacked(true, live => { live.Companions.Add(Key(1)); live.Companions.Add(Key(2)); });
        AreListed(both, "a companion behind a companion", 2);
        both.Seen.Add(Key(1));
        AreListed(both, "whom the hero sees", 1, 2);
    }

    // The pad keeps the thing in focus among the names while somebody passes before it: in the place it had.
    [TestMethod]
    public void A_covered_thing_can_be_had_with_the_list_in_its_own_place()
    {
        var (hidden, front) = (Row(1, Npc, 51, 50), Row(5, Npc, 51, 50));
        var live = World(hidden, front, Row(2, Food, 49, 49), Row(3, Food, 53, 50), Row(4, Npc, 50, 49));
        live.Companions.Add(Key(4));
        live.HeroInCombatMode = true;
        var near = new PadNear();
        int[] Of(int? key) => [.. near.With(key is { } index ? Key(index) : null).Select(thing => thing.Key.SourceIndex)];
        near.Read(live);
        CollectionAssert.AreEqual(new[] { 5, 2, 3, 4 }, Of(null), string.Join(",", Of(null)));
        CollectionAssert.AreEqual(new[] { 1, 5, 2, 3, 4 }, Of(1), string.Join(",", Of(1)));
        CollectionAssert.AreEqual(Of(null), Of(2), "one that is listed is there once");
        live.Companions.Add(Key(1)); near.Read(live);
        CollectionAssert.AreEqual(new[] { 5, 2, 3, 1, 4 }, Of(1), "in combat mode a follower after all who are none: " + string.Join(",", Of(1)));
    }

    [TestMethod]
    public void A_wading_body_covers_what_it_is_drawn_over()
    {
        // The creature's place ends where the thing's begins; it wades and is drawn lower, over the thing.
        var thing = Row(1, Food, 51, 50); var wader = Row(2, Npc, 51, 51);
        var live = new Live([thing, wader], [Body(thing, new(5100, 5100, 40, 10)), Body(wader, new(5090, 5040, 60, 60))]);
        AreListed(live, "dry", 1, 2);
        live.Sunk.Add(Key(2));
        AreListed(live, "wading", 2);
        live = new Live([thing, wader], [Body(thing, new(5100, 5100, 40, 10))]);
        live.Moved.Add(Body(wader, new(5090, 5040, 60, 60))); live.Sunk.Add(Key(2));
        AreListed(live, "wading and moved", 2);
    }

    [TestMethod]
    public void What_a_wall_hides_is_never_listed_until_the_wall_fades()
    {
        var wall = Row(1, Wall, 52, 52); var person = Row(2, Npc, 51, 51);
        var live = new Live([wall, person], [Body(person), Body(wall, new(5000, 5000, 400, 400))]);
        AreListed(live, "behind the wall");
        live.Out.Add(Key(1));
        AreListed(live, "the pointer goes through a faded wall, which itself is nothing", 2);
        live.Out.Clear();
        live.Picture = (body, x, _) => body.Identity != Key(1) || x > 5105;
        AreListed(live, "an arm beside the wall's edge", 2);
    }

    [TestMethod]
    public void Bodies_hide_each_other_in_the_order_they_are_drawn_wherever_they_come_from()
    {
        // A small thing and a big chest in one place of the picture, each as a body of the plan or a moved one.
        var small = Row(1, Food, 51, 50); var chest = Row(2, Container, 51, 51);
        AreaDrawCommand Small(int y) => BodyAt(small, 51, y, new(5110, 5010, 10, 10));
        AreaDrawCommand Chest() => Body(chest, new(5100, 5000, 40, 60));
        for (var moves = 0; moves < 4; moves++)
        {
            bool smallMoves = (moves & 1) != 0, chestMoves = (moves & 2) != 0;
            Live Placed(int y)
            {
                AreaDrawCommand[] plan = y < 51 ? [Small(y), Chest()] : [Chest(), Small(y)];
                var live = new Live([small, chest], plan);
                if (smallMoves) live.Moved.Add(Small(y));
                if (chestMoves) live.Moved.Add(Chest());
                return live;
            }
            AreListed(Placed(50), $"behind the chest, moved: {smallMoves}, {chestMoves}", 2);
            AreListed(Placed(52), $"before the chest, moved: {smallMoves}, {chestMoves}", 2, 1);
        }
    }

    [TestMethod]
    public void A_moved_body_counts_where_it_is_now_and_not_in_the_maps_data()
    {
        // 1 walked to the hero from afar, 2 walked away from beside him, 3 is a thing that lies elsewhere than its row says; 4 is a creature drawn a step behind the cell it stands on.
        var rows = new[] { Row(1, Npc, 90, 90), Row(2, Npc, 51, 50), Row(3, Food, 10, 10), Row(4, Npc, 80, 50) };
        var live = new Live(rows, [.. rows.Select(row => Body(row))]);
        live.Moved.AddRange([BodyAt(rows[0], 50, 52), BodyAt(rows[1], 70, 70), BodyAt(rows[2], 49, 50), BodyAt(rows[3], 56, 50)]);
        live.Walked[Key(1)] = (50, 52); live.Walked[Key(2)] = (70, 70); live.Walked[Key(4)] = (55, 50);
        AreListed(live, "where they stand now", 3, 1, 4);
        Assert.AreEqual((55L, 50L), new PadNear().Read(live)[2].Cell);
        live.Walked[Key(4)] = (57, 50);
        AreListed(live, "the cell it stands on decides", 3, 1);
    }

    [TestMethod]
    public void In_combat_mode_the_dead_and_the_companions_stay_in_the_list_after_the_living()
    {
        var live = World(Row(1, Npc, 51, 50), Row(2, Npc, 50, 52), Row(3, Npc, 50, 53), Row(4, Npc, 54, 50), Row(5, Npc, 50, 45));
        live.Dead.Add(Key(1)); live.Companions.Add(Key(2)); live.Tree.Add(Entity(3));
        AreListed(live, "out of combat by distance alone", 1, 2, 3, 4, 5);
        live.HeroInCombatMode = true;
        Assert.IsNotNull(AreaPickSparing.Spared(live, altHeld: false), "without Alt the pointer goes through them");
        AreListed(live, "the living foes first", 4, 5, 1, 2, 3);
        var near = new PadNear().Read(live);
        CollectionAssert.AreEqual(new[] { false, false, true, true, true }, near.Select(t => t.After).ToArray());
        CollectionAssert.AreEqual(new[] { false, false, false, true, true }, near.Select(t => t.Follower).ToArray());
        CollectionAssert.AreEqual(new[] { false, false, true, false, false }, near.Select(t => t.Dead).ToArray());
    }

    [TestMethod]
    public void A_thin_or_half_covered_picture_is_still_found()
    {
        var live = World(Row(1, Food, 51, 50));
        live.Picture = (_, x, y) => Math.Abs((x - 5100) * 60 - (y - 5000) * 40) < 80;
        AreListed(live, "a line across the picture", 1);
        live.Picture = (_, x, _) => x >= 5136;
        AreListed(live, "the last tenth of the picture", 1);
        live.Picture = (_, _, _) => false;
        AreListed(live, "an empty picture");
    }

    [TestMethod]
    public void The_list_of_another_map_forgets_the_places_of_the_one_before()
    {
        var near = new PadNear();
        Assert.AreEqual(1, near.Read(World(Row(1, Food, 51, 50))).Count);
        Assert.AreEqual(2, near.Read(World(Row(2, Food, 51, 50), Row(3, Food, 52, 50))).Count);
        near.Clear();
        Assert.AreEqual(1, near.Read(World(Row(1, Food, 51, 50))).Count);
        Assert.AreEqual(0, near.Read(World()).Count);
    }

    // A choice of a target asks the same list: as far as the view goes, only what its own test passes, and it sees through what the choice spares.
    [TestMethod]
    public void A_choice_reaches_the_whole_view_and_lists_only_what_its_test_passes()
    {
        var live = World(Row(1, Npc, 53, 50), Row(2, Container, 50, 51), Row(3, Npc, 70, 50), Row(4, Npc, 50, 95));
        CollectionAssert.AreEqual(new[] { 1, 3 }, new PadNear().Read(live, new(PadNearAsk.WholeView, null, key => key.SourceIndex != 2)).Select(t => t.Key.SourceIndex).ToArray(), "no chest, and nobody beyond any view");
        CollectionAssert.AreEqual(new[] { 2, 1 }, Listed(live), "what is near is as before");
        // Two bodies on the same pixels: the hind one has a name only when the pick sees through the fore one.
        Live Stacked() => new([Row(1, Npc, 52, 50), Row(2, Npc, 52, 50)], [Body(Row(1, Npc, 52, 50)), Body(Row(2, Npc, 52, 50))]);
        int[] Asked(Func<AreaObjectKey, bool>? spared) => [.. new PadNear().Read(Stacked(), new(PadNearAsk.WholeView, spared, key => spared?.Invoke(key) != true)).Select(t => t.Key.SourceIndex)];
        var fore = Asked(null);
        Assert.AreEqual(1, fore.Length, "one covers the other");
        CollectionAssert.AreEqual(new[] { 3 - fore[0] }, Asked(key => key.SourceIndex == fore[0]));
    }
}
