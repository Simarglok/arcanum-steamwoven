using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Presentation.Tests.AreaNewCharacterTests;

namespace Arcanum.Presentation.Tests;

/// <summary>A new character (ledger CM3, R6849-1, ARC-WORLD-6849) starts at full hit points and fatigue whatever its background raises: the
/// editor's draft, the direct start and the opening shop's session.</summary>
[TestClass]
public sealed class AreaNewCharacterWholeTests
{
    // Background effect 86 as a rule that raises both maxima by their stats, or one that lowers them.
    private static Func<int, EffectRule?> Background(int change) => number => number == 86
        ? new(number, true, [.. new[] { CharacterStat.Strength, CharacterStat.Constitution, CharacterStat.Willpower }.Select(stat =>
            new EffectChange(EffectAttributeKind.Stat, (int)stat, EffectChangeOperator.Add, change))])
        : Effect(number);

    private static (int HitPoints, int Fatigue) Damage(GameSessionOwner owner)
    {
        var state = owner.QueryLife(SessionLifeTarget.Hero).View!.Record.State;
        return (state.HitPointDamage, state.FatigueDamage);
    }

    private static (int HitPoints, int Fatigue) DamageOfTheEffect(AreaHeroLoad hero, BackgroundChoice choice, Func<int, EffectRule?> effects)
    {
        using var owner = AreaNewCharacterTests.Session(hero);
        var effect = effects(choice.Effect) is { } rule ? SessionEffectDefinition.FromRule(rule) : new SessionEffectDefinition(choice.Effect, []);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetHeroBackground(owner.Version, choice, effect).Disposition);
        return Damage(owner);
    }

    [TestMethod]
    public void A_background_that_raises_the_maxima_leaves_the_draft_and_the_started_game_whole()
    {
        var effects = Background(3);
        var (creation, hero) = ElfWoman();
        var alone = DamageOfTheEffect(hero, creation.Chosen!, effects);
        Assert.IsTrue(alone is { HitPoints: > 0, Fatigue: > 0 }, "the effect alone still wounds and tires (0x4E9F70)");

        var draft = AreaNewCharacterTests.Session(hero);
        Assert.IsNull(creation.ApplyChoices(draft, effects));
        using var editor = new AreaCreationEditor(creation, draft);
        Assert.AreEqual((0, 0), Damage(draft), "the draft the editor shows");
        // Strength, constitution, willpower and the bought hit points and fatigue, some taken back.
        foreach (var row in new[] { 2, 3, 7, 0, 1 }) Assert.IsTrue(editor.PressStat(row, spend: true).Changed, $"row {row}");
        foreach (var row in new[] { 2, 0 }) Assert.IsTrue(editor.PressStat(row, spend: false).Changed, $"row {row}");
        Assert.AreEqual((0, 0), Damage(draft), "after the presses");

        var kit = AreaOpeningKit.Make(editor, out var detail) ?? throw new AssertFailedException(detail ?? "kit");
        foreach (var load in new[] { hero, kit.Hero })
        {
            using var started = AreaNewCharacterTests.Session(load);
            Assert.IsNull(creation.Apply(started, effects));
            Assert.AreEqual((0, 0), Damage(started), "the started game");
            Assert.AreEqual(creation.Background, started.QueryHeroBackground());
        }
    }

    [TestMethod]
    public void A_background_that_lowers_the_maxima_leaves_no_damage_either()
    {
        var (creation, hero) = ElfWoman();
        using var started = AreaNewCharacterTests.Session(hero);
        Assert.IsNull(creation.Apply(started, Background(-3)));
        Assert.AreEqual((0, 0), Damage(started));
    }

    [TestMethod]
    public void The_character_sheet_of_the_running_game_heals_nothing()
    {
        var (creation, hero) = ElfWoman();
        using var started = AreaNewCharacterTests.Session(hero);
        Assert.IsNull(creation.Apply(started, Background(3)));
        started.ApplyDamage(started.Version, SessionLifeTarget.Hero, new() { HitPoints = 2, Fatigue = 3 });
        var hurt = Damage(started);
        Assert.AreNotEqual((0, 0), hurt);
        Assert.AreEqual(GameSessionDisposition.Changed, started.OpenHeroEditor().Disposition);
        started.CloseHeroEditor();
        Assert.AreEqual(hurt, Damage(started));
    }

    /// <summary>Opt-in (DAT_ROOT = the game folder): every race, gender and background the window offers starts whole; the backgrounds whose effect alone would wound or tire are printed by name. Those also start whole on
    /// the opening shop's session, with their kit and its best items worn.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_character_the_installed_window_offers_starts_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT = the installed game folder"); return; }
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var generic = AreaStartingHero.Load(module, AreaStartingHero.NewCharacter);
        Assert.AreEqual(AreaHeroStatus.Ready, generic.Status, generic.Detail);
        var table = generic.Backgrounds!;
        var effects = generic.Effects!;
        var shopMap = AreaShopMap.Load(TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"])).Map!;
        var data = AreaBarterData.Load(module).Data!;
        var (starts, wounded) = (0, 0);
        var touched = new SortedDictionary<int, (string Name, int HitPoints, int Fatigue)>();
        var faults = new List<string>();
        foreach (var race in Enum.GetValues<CharacterRace>())
            foreach (var gender in new[] { CharacterGender.Male, CharacterGender.Female })
            {
                if (!CharacterCreationRules.Allows(race, gender)) continue;
                var creation = new AreaNewCharacter(generic);
                while (creation.Race != race) creation.Press(AreaNewCharacterButton.RaceNext, CharacterCreationRuleProfile.Steamwoven);
                if (creation.Gender != gender) creation.Press(AreaNewCharacterButton.GenderNext, CharacterCreationRuleProfile.Steamwoven);
                Assert.AreEqual((race, gender), (creation.Race, creation.Gender));
                var seen = new HashSet<int>();
                while (true)
                {
                    Assert.IsNull(creation.Press(AreaNewCharacterButton.BackgroundNext, CharacterCreationRuleProfile.Steamwoven));
                    if (!seen.Add(creation.Background)) break;
                    starts++;
                    var hero = creation.Hero(out var why) ?? throw new AssertFailedException(why ?? "hero");
                    var who = $"{race} {gender} {creation.Background}";
                    using (var owner = AreaNewCharacterTests.Session(hero))
                    {
                        Assert.IsNull(creation.Apply(owner, effects), who);
                        if (Damage(owner) != (0, 0)) faults.Add($"{who}: {Damage(owner)}");
                    }
                    var alone = DamageOfTheEffect(hero, creation.Chosen!, effects);
                    if (alone == (0, 0)) continue;
                    wounded++;
                    if (touched.ContainsKey(creation.Background)) continue;
                    touched[creation.Background] = (Encoding.Latin1.GetString(table.Text(creation.Chosen!.Description).Name.Span), alone.HitPoints, alone.Fatigue);
                    if (OnTheShop(creation, hero, effects, shopMap, data) is { } shop) faults.Add($"{who} from the shop: {shop}");
                }
                var number = gender == CharacterGender.Female ? BackgroundTable.FemaleGender : BackgroundTable.MaleGender;
                Assert.AreEqual(Enumerable.Range(0, table.Count).Count(block => table.Allows(block, (int)race, number)), seen.Count, $"{race} {gender}: every allowed background was met");
            }
        Console.WriteLine($"starts {starts}, wounded or tired by the effect alone {wounded}\n"
            + string.Join('\n', touched.Select(t => $"{t.Key} {t.Value.Name}: {t.Value.HitPoints}/{t.Value.Fatigue}")));
        Assert.AreEqual("", string.Join('\n', faults));
        Assert.AreEqual((504, 139, 20), (starts, wounded, touched.Count), "the installed races, genders and backgrounds changed");
    }

    // The way through the editor and the shop: the draft, the kit made from it, its session on the shop map and the start from there.
    private static string? OnTheShop(AreaNewCharacter creation, AreaHeroLoad hero, Func<int, EffectRule?> effects, AreaShopMap map, AreaBarterData data)
    {
        var draft = AreaNewCharacterTests.Session(hero);
        Assert.IsNull(creation.ApplyChoices(draft, effects));
        using var editor = new AreaCreationEditor(creation, draft);
        if (Damage(draft) != (0, 0)) return $"draft {Damage(draft)}";
        var kit = AreaOpeningKit.Make(editor, out var detail) ?? throw new AssertFailedException(detail ?? "kit");
        var owner = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), new AreaStepCell(map.Start.X, map.Start.Y),
            map.RuntimeMap, kit.Hero).Owner!;
        Assert.IsNull(creation.Apply(owner, effects));
        using var shop = AreaShopSession.Open(owner, map, data, (entity, _) => entity, "merchant", out var refused, effects: effects) ?? throw new AssertFailedException(refused ?? "refused");
        if (Damage(owner) != (0, 0)) return $"open {Damage(owner)}";
        Assert.IsNull(shop.Start(kit.Hero.KitWear ?? [], new(1), new(10, 10)));
        return Damage(owner) == (0, 0) ? null : $"started {Damage(owner)}";
    }
}
