using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Presentation.Tests.AreaNewCharacterTests;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-WORLD-6857 (FR-CHAR-007, ledger OS4, AM1–AM3): a background's ammunition is one pile of its prototype in the opening kit, and
/// the session of the kit holds its units, also after a save.</summary>
[TestClass]
public sealed class OpeningKitSession6857Tests
{
    private const int Bullets = 7000;

    // The fixture's kit files with the background's second item (7000) as bullets, 10 in one.
    private static Func<int, PrototypeFile> WithBullets(int type = 1, int units = 10) => number => number == Bullets + PremadeHeroReader.PrototypeOffset
        ? new(PrototypeFileStatus.Found, AreaOpeningShopTests.Prototype(number, 6, new() { [21] = 3006, [22] = Bullets, [60] = units, [61] = type })) : AreaOpeningShopTests.KitFiles()(number);

    [TestMethod]
    public void The_background_s_ammunition_folds_into_one_pile_between_the_other_items()
    {
        var (_, hero) = ElfWoman(WithBullets());
        var kit = AreaStartingHero.WithKit(hero, 40, [6049, Bullets, Bullets, 8133, Bullets], out var skipped, out var detail) ?? throw new AssertFailedException(detail ?? "kit");
        Assert.AreEqual(0, skipped);
        CollectionAssert.AreEqual(new[] { 6069, 7020, 8153 }, kit.Definition!.Kit.Select(item => item.Kind.Prototype).ToArray(), "a fold makes no item of its own");
        Assert.AreEqual(new SessionKitAmmunition(1, 30), kit.Definition.Kit[1].Ammunition);
        Assert.AreEqual((3, null), (kit.KitWear!.Count, kit.KitWear[1]), "the tables follow the folded kit");
        using var session = AreaNewCharacterTests.Session(kit);
        CollectionAssert.AreEqual(new[] { new SessionAmmoRecord("kit:2", 1, 30) }, session.QueryHeroAmmo().ToArray());
        Assert.IsNull(AreaNewCharacter.WieldStart(session, kit.KitWear!));
        Assert.AreEqual("kit:3", session.QueryEquipment().Worn.Single(worn => worn.Slot == EquipmentSlot.Armor).Entity);

        // A load reads the generic start and rebuilds the tables from the session's kit, the pile among it.
        var rebuilt = AreaStartingHero.WithSessionKit(hero, session.QueryKitItemsAnywhere(), out detail) ?? throw new AssertFailedException(detail ?? "kit");
        CollectionAssert.AreEqual(kit.KitWear!.ToArray(), rebuilt.KitWear!.ToArray());
    }

    [TestMethod]
    public void Ammunition_the_session_cannot_count_refuses_the_kit_with_its_reason()
    {
        foreach (var (files, items) in new[] { (WithBullets(type: 4), new[] { Bullets }), (WithBullets(units: -1), [Bullets]), (WithBullets(units: int.MaxValue), [Bullets, Bullets]) })
        {
            var (_, hero) = ElfWoman(files);
            Assert.IsNull(AreaStartingHero.WithKit(hero, 0, items, out _, out var detail));
            Assert.AreEqual("kit prototype 7020 ammunition out of bounds", detail);
        }
    }

    // The installed original (opt-in): every background the window offers to a race and gender starts the game, from the opening shop and
    // without it, and the session holds all the background gives, also after a save and load.
    [TestMethod, TestCategory("RealData")]
    public void Every_offered_background_starts_the_game_with_all_it_gives()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var load = AreaStartingHero.Load(module, AreaStartingHero.NewCharacter);
        Assert.AreEqual(AreaHeroStatus.Ready, load.Status, load.Detail);
        var map = AreaShopMap.Load(TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"])).Map!;
        var data = AreaBarterData.Load(module).Data!;
        using var content = AreaContentRoot.OpenScripts(module).Content;
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);

        var offered = new SortedSet<int>();
        var ammunition = new SortedSet<string>(StringComparer.Ordinal);
        var refusals = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var gender in new[] { CharacterGender.Male, CharacterGender.Female })
            foreach (var race in Enum.GetValues<CharacterRace>().Where(race => CharacterCreationRules.Allows(race, gender)))
            {
                var creation = new AreaNewCharacter(load);
                if (gender == CharacterGender.Female) creation.Press(AreaNewCharacterButton.GenderNext, CharacterCreationRuleProfile.Steamwoven);
                for (var i = 0; creation.Race != race && i < 32; i++) creation.Press(AreaNewCharacterButton.RaceNext, CharacterCreationRuleProfile.Steamwoven);
                Assert.AreEqual((race, gender), (creation.Race, creation.Gender));
                var seen = new HashSet<int>();
                while (seen.Add(creation.Background))
                {
                    offered.Add(creation.Background);
                    if (Start(creation, fromShop: true) is { } shopRefused) refusals.Add($"{creation.Background} shop: {shopRefused}");
                    if (Start(creation, fromShop: false) is { } refused) refusals.Add($"{creation.Background} direct: {refused}");
                    creation.Press(AreaNewCharacterButton.BackgroundNext, CharacterCreationRuleProfile.Steamwoven);
                }
            }
        Assert.AreEqual("", string.Join('\n', refusals));
        Assert.AreEqual(67, offered.Count, "the blocks offered to one character or another");
        Assert.AreEqual("71:7059x50", string.Join(' ', ammunition), "the one background with ammunition: its five entries are one pile");

        string? Start(AreaNewCharacter creation, bool fromShop)
        {
            using var editor = new AreaCreationEditor(creation, AreaNewCharacterTests.Session(creation.Hero(out _)!));
            if (AreaOpeningKit.Make(editor, out var detail) is not { } kit) return "no kit: " + detail;
            if (kit.Skipped > 0) return "skipped items";
            var created = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), new(map.Start.X, map.Start.Y), map.RuntimeMap, kit.Hero);
            if (created.Owner is not { } owner) return "no session: " + created.Failure;
            using var session = owner;
            owner.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
            if (creation.Apply(owner, load.Effects!) is { } background) return background;
            if (fromShop)
            {
                using var shop = AreaShopSession.Open(owner, map, data, (entity, _) => entity, "merchant", out var refused, effects: load.Effects, scriptContent: () => content);
                if (shop is null) return refused;
                if (shop.Start(kit.Hero.KitWear!, new(1), new(500, 600)) is { } start) return start;
                return Holds(shop.Take(), kit);
            }
            return AreaNewCharacter.WieldStart(owner, kit.Hero.KitWear!) ?? Holds(owner, kit);
        }

        string? Holds(GameSessionOwner owner, AreaOpeningKit kit)
        {
            using var held = owner;
            var before = Contents(owner, kit);
            if (before is not null) return before;
            var snapshot = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(owner.Capture())).Snapshot;
            if (snapshot is null) return "the save does not read";
            var restored = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, owner.QueryClockSnapshot().ProfileBinding, new(Guid.NewGuid()), owner.Limits));
            if (restored.Owner is not { } loaded) return "the save does not load: " + restored.Failure;
            using (loaded) return Contents(loaded, kit) is { } lost ? "after the load " + lost : null;
        }

        // What the item list of the data gives, by prototype: one item an entry, an ammunition prototype's entries as units.
        string? Contents(GameSessionOwner owner, AreaOpeningKit kit)
        {
            var held = owner.QueryHeroKit();
            foreach (var entry in kit.Items.GroupBy(basic => basic + PremadeHeroReader.PrototypeOffset))
            {
                var items = held.Where(item => item.Kind.Prototype == entry.Key).ToArray();
                if (CombatFieldReader.ReadPrototype(load.KitPrototypes!, entry.Key).Fields?.Ammo is { } ammo)
                {
                    if (items.Length != 1 || owner.QueryAmmo(items[0].Entity)?.Units != ammo.Quantity * entry.Count()) return $"{entry.Key}: {items.Length} piles";
                    ammunition.Add($"{kit.Background}:{entry.Key}x{ammo.Quantity * entry.Count()}");
                }
                else if (items.Length != entry.Count()) return $"{entry.Key}: {items.Length} of {entry.Count()}";
            }
            return owner.QueryGold() == kit.Gold ? null : $"gold {owner.QueryGold()} of {kit.Gold}";
        }
    }
}
