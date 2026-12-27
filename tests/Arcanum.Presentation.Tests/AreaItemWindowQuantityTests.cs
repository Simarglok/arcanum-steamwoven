using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-6458 (ledger OH15, 0x554F10 with 0x462410): the item window's quantity line names the units of the stack itself, whoever holds it: a merchant's, a container's,
/// one the session made, one on the ground and the hero's. The prototype's quantity is only a new stack's first value.</summary>
[TestClass]
public sealed class AreaItemWindowQuantityTests
{
    private const int Arrows = 7058, Bullets = 7059, Map = 14, PrototypeUnits = 10;
    private static readonly AreaGameBarTexts Texts = AreaGameBarTexts.Project("test");
    private static readonly SessionItemViewer Viewer = new(0, [SkillTraining.None, SkillTraining.None, SkillTraining.None, SkillTraining.None], 0);

    private static SessionItemKind Kind(int prototype) => new(SessionItemType.Ammo, prototype, 100, 200);
    private static SessionItemFacts Stack(int prototype, int type, int units) => new(Kind(prototype), 0, 0, 0, units, []) { AmmoType = type };

    private static GameSessionOwner Session(int map, int x, int y)
    {
        var hero = new SessionHeroDefinition(16086, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 1000, []);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), new(x, y), map, load).Owner!;
    }

    private static string? Second(AreaItemIcons icons, GameSessionOwner session, string entity, SessionItemKind kind) =>
        icons.Describe(kind, null, false, null, "stack", new(Viewer, Texts, session, entity)).Lines?.Second;

    [TestMethod]
    public void The_quantity_is_the_stack_s_own_for_every_holder()
    {
        var root = Directory.CreateTempSubdirectory("arc-ui-6458-");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat(new[] { Arrows, Bullets }.Select(number =>
                ($"proto\\{number:D6} - stack.pro", AreaOpeningShopTests.Prototype(number, 6, new() { [60] = PrototypeUnits, [61] = number - Arrows }))).ToArray()));
            using var icons = new AreaItemIcons(ContentStack.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Stack!);
            using var session = Session(Map, 100, 200);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(Map), new SessionMapInventorySeed(
                [new("smith", SessionHolderKind.Npc, false, false, [], ["smith-arrows"]), new("chest", SessionHolderKind.Container, false, false, [], ["chest-arrows"])],
                [
                    new("smith-arrows", Stack(Arrows, 0, 100), null), new("chest-arrows", Stack(Arrows, 0, 35), null),
                    new("ground-arrows", Stack(Arrows, 0, 7), new CellCoord(101, 200)),
                ])).Disposition);
            string Line(int units) => $"{Texts.Text(AreaItemWindowLines.QuantityMessage)}: {units}";

            Assert.AreEqual(Line(100), Second(icons, session, "smith-arrows", Kind(Arrows)), "a merchant's stack");
            Assert.AreEqual(Line(35), Second(icons, session, "chest-arrows", Kind(Arrows)), "a container's stack");
            Assert.AreEqual(Line(7), Second(icons, session, "ground-arrows", Kind(Arrows)), "a stack on the ground");

            var made = session.AddItemToNpc(session.Version, "smith", Kind(Bullets), _ => SessionInsertVerdict.Accepted, (1, 60)).Item!;
            Assert.AreEqual(Line(60), Second(icons, session, made, Kind(Bullets)), "a stack the session made for the merchant, as a restock does");
            Assert.AreEqual(3, session.SpendAmmo(session.Version, new SessionAmmoHolder("smith"), 0, 97).UnitsAfter);
            Assert.AreEqual(Line(3), Second(icons, session, "smith-arrows", Kind(Arrows)), "the units left");

            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, "ground-arrows", _ => SessionInsertVerdict.Accepted).Disposition);
            Assert.AreEqual(Line(7), Second(icons, session, "ground-arrows", Kind(Arrows)), "the hero's stack");
            Assert.AreEqual(Line(PrototypeUnits), Second(icons, session, "nobody-s", Kind(Arrows)), "a stack the session does not know shows its stored quantity");
        }
        finally { root.Delete(true); }
    }

    [TestMethod, TestCategory("RealData")]
    public void Every_stack_the_opening_shop_sells_shows_the_units_the_window_sells()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT = the installed game folder"); return; }
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var load = AreaShopMap.Load(TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]));
        Assert.AreEqual(AreaShopMapStatus.Ready, load.Status, load.Detail);
        var map = load.Map!;
        var session = Session(map.RuntimeMap, map.Start.X, map.Start.Y);
        using var shop = AreaShopSession.Open(session, map, AreaBarterData.Load(module).Data!, (entity, _) => entity, "merchant", out var refused) ?? throw new AssertFailedException(refused ?? "refused");
        using var icons = new AreaItemIcons(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var stacks = shop.Barter.View().Wares.Where(line => line.Kind.Type == SessionItemType.Ammo).ToArray();
        Assert.IsTrue(stacks.Length > 0, "the merchant sells ammunition");
        foreach (var line in stacks)
        {
            var row = line.Entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) ? null : map.Inventory.Row(line.Entity);
            var shown = icons.Describe(line.Kind, row, false, null, line.Entity, new(Viewer, Texts, session, line.Entity)).Lines?.Second;
            Console.WriteLine($"{line.Entity} prototype {line.Kind.Prototype} sells {line.Count}: {shown}");
            Assert.AreEqual($"{Texts.Text(AreaItemWindowLines.QuantityMessage)}: {line.Count}", shown, line.Entity);
        }
    }
}
