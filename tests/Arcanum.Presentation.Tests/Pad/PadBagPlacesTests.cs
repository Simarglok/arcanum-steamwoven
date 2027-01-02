using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The places the pad makes in a running game against those the mouse makes: two games alike, one played by the simulated pad, one by presses and releases in the original's window. Their saves are the same text.</summary>
[TestClass]
public sealed class PadBagPlacesTests
{
    private const int Map = 14;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly Guid Game = new("66050000-0000-4000-8000-000000000001"), Owner = new("66050000-0000-4000-8000-000000000002");

    private static GameSessionOwner Session()
    {
        var hero = new SessionHeroDefinition(16086, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 1000, []);
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Game, Owner, new(100, 200), Map, new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic")).Owner!;
        (string Id, int Width, int Height)[] things = [("crate", 2, 3), ("apple", 1, 1), ("staff", 1, 4), ("coat", 3, 3), ("pebble", 1, 1)];
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(Map), new SessionMapInventorySeed([], [.. things.Select((thing, i) => new SessionSeedItem(thing.Id,
            new(new(SessionItemType.Generic, 5001 + i, 10, 20), 0, 0, 0, null, []) { InventoryWidth = thing.Width, InventoryHeight = thing.Height }, new CellCoord(101 + i, 200)))])).Disposition);
        foreach (var thing in things) Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, thing.Id, Accept).Disposition, thing.Id);
        return session;
    }

    // The bag's window over a game: it does with a release what the client does.
    private sealed class Window(GameSessionOwner session) : IPadBagPort
    {
        private InventoryArrangeLayout _layout;
        public GameSessionFailure Last { get; private set; }

        public AreaInventoryView View => new([], null, null, []) { Grid = [.. session.QueryHeroGrid().Items.Select(item => new AreaGridItem(item.Entity, item.Slot, item.Width, item.Height, item.Entity))] };
        public AreaInventoryTexts Texts { get; } = AreaInventoryTexts.Project("test");

        public void Release(AreaInventoryDrop drop)
        {
            if (drop.Kind != AreaInventoryDropKind.GridMove) return;
            var kind = session.QueryPcInventory().First(item => item.Entity == drop.Held.Entity).Kind;
            Last = session.MoveHeroItem(session.Version, drop.Held.Entity, drop.GridSlot!.Value, new(kind, false, []), Accept).Failure;
        }

        public void Arrange()
        {
            session.ArrangeHeroGrid(session.Version, _layout);
            _layout = _layout == InventoryArrangeLayout.Horizontal ? InventoryArrangeLayout.Vertical : InventoryArrangeLayout.Horizontal;
        }

        public void Drag(int from, int to)
        {
            static AreaInventoryHit At(int cell) => AreaInventoryDrag.HitTest(AreaInventoryDrag.GridX + (cell % 10 + .5f) * AreaInventoryDrag.CellPixels, AreaInventoryDrag.GridY + (cell / 10 + .5f) * AreaInventoryDrag.CellPixels);
            Release(AreaInventoryDrag.Release(AreaInventoryDrag.Press(View, At(from))!, At(to)));
        }

        public void Order(PadBagOrder order, string item, EquipmentSlot? slot = null, int? cell = null, Func<AreaInventoryView, AreaMoveAnswers, string>? words = null)
        {
            if (order == PadBagOrder.Arrange) Arrange();
            else if (PadBagReleases.Of(order, item, slot, cell) is { } drop) Release(drop);
        }

        public SessionItemType? TypeOf(string item) => SessionItemType.Generic;
        public AreaItemDescription? Describe(string item, bool focused) => null;
        public void LookAway() { }
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5;
        public AreaItemUseFacts? UseFacts(string item) => null;
        public SessionRepairForecast? RepairForecast(string item) => null;
        public PadTurnFromHere Throw => default;
        public PadTurnFromHere Giving(string item) => default;
        public bool Fits(string item) => false;
        public void CancelChoice() { }
    }

    private static string Save(GameSessionOwner session) => GameSessionSnapshotCodec.Encode(session.Capture());
    private static string Places(Window window) => string.Join(" ", window.View.Grid.Select(item => $"{item.Entity}@{item.Slot}"));

    [TestMethod]
    public void The_pad_and_the_mouse_save_the_same_places()
    {
        using var played = Session();
        using var dragged = Session();
        Assert.AreEqual(Save(dragged), Save(played));
        var (pad, mouse) = (new Window(played), new Window(dragged));
        var game = new PadPageFrameTests.Game { Window = PadPageFrame.ScreenOf(PadTab.Inventory) };
        var frame = new PadPageFrame(game);
        PadStack stack = null!;
        stack = new(PadOriginalPage.Pages(() => { }, frame, new PadBagPage(pad, frame, choice: false, () => stack)));
        stack.Follow(game.Window);
        var hands = new PadDriver(stack).Wait(.05);
        void Same(string step)
        {
            Assert.AreEqual(Places(mouse), Places(pad), step);
            Assert.AreEqual(Save(dragged), Save(played), step);
        }
        void Take(string item) { stack.SetFocus("bag " + item); hands.Wait(.05).Press(R3); }
        int At(string item) => mouse.View.Grid.Single(thing => thing.Entity == item).Slot;

        var start = Places(pad);
        // Two to the right and five down; the mouse holds the thing by its lower right cell.
        Take("crate"); hands.Press(DpadRight, DpadRight, DpadDown, DpadDown, DpadDown, DpadDown, DpadDown, A);
        mouse.Drag(At("crate") + 21, At("crate") + 21 + 52);
        Same("the crate");
        Assert.AreNotEqual(start, Places(pad), "it moved");
        // Partly over its own cells.
        Take("coat"); hands.Press(DpadDown, A);
        mouse.Drag(At("coat"), At("coat") + 10);
        Same("the coat, over its own cells");
        // B, and a release outside of the grid.
        var before = Save(played);
        Take("staff"); hands.Press(DpadDown, DpadDown, B);
        mouse.Release(AreaInventoryDrag.Release(AreaInventoryDrag.Press(mouse.View, new(At("staff"), null))!, AreaInventoryHit.None));
        Same("back in its place");
        Assert.AreEqual(before, Save(played));
        // The button beside the bag, then the left stick: the two layouts of the game in turn.
        hands.Hold(ControllerButtons.L3, 1.1);
        mouse.Arrange();
        Same("in order, row by row");
        hands.Hold(L3, 1.6);
        mouse.Arrange();
        Same("in order, column by column");
    }

    [TestMethod]
    public void What_the_outline_says_is_what_the_game_answers_for_every_cell()
    {
        foreach (var item in new[] { "crate", "staff", "apple" })
        {
            using var session = Session();
            for (var slot = 0; slot < SessionHeroGrid.Slots; slot++)
            {
                var window = new Window(session);
                var thing = window.View.Grid.Single(placed => placed.Entity == item);
                if (slot % 10 + thing.Width > 10 || slot / 10 + thing.Height > 12) continue;
                var free = AreaInventoryDrag.InTheWay(window.View.Grid, thing, slot) is null;
                window.Order(PadBagOrder.Move, item, cell: slot);
                Assert.AreEqual(free, window.Last != GameSessionFailure.GridCellsTaken, $"{item} at {slot}");
            }
        }
    }
}
