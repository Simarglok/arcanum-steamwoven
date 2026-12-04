using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

// ARC-SCRIPT-4036 (ledger IV107–IV109) opt-in (DAT_ROOT): the installed starting hero wearing an installed item with wield scripts is rewielded by a sheet click that writes magick or tech points and by each point write of an
// installed auto-level scheme.
[TestClass]
public sealed class AreaHeroPointRewieldOriginalTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    [DataRow(6084)]
    [DataRow(8068)]
    public void The_installed_hero_wearing_a_scripted_item_is_rewielded_by_its_point_writes(int number)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in hero rewield check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = AreaMadeItemMovesOriginalTests.LoadAt(root, 90336, 84124);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var item = prototypes.Item(number)!;
        var points = item.Scripts.Where(s => s.Script > 0).Select(s => s.Point).ToArray();
        CollectionAssert.IsSubsetOf(new[] { SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff }, points);
        var start = AreaStartingHero.Load(Path.Combine(root, "modules", "Arcanum.dat"), AreaStartingHero.Find("half-elf-male")!);
        Assert.IsNotNull(start.AutoLevel, start.Detail);

        (GameSessionOwner Session, AreaInventoryHost Inventory, List<GameSessionFailure> Refused) Wearing()
        {
            var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), snapshot.RuntimeMap, start).Owner!;
            var inventory = new AreaInventoryHost([build.Map!], scripts: content, prototypeFields: prototypes.Fields) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            var shown = new AreaUseScriptHost(session, build.Map!.RuntimeMap, snapshot.Objects, [build.Map], content,
                new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord(10, 20), _ => false, _ => null, () => null));
            inventory.ShownScripts = () => shown;
            var made = session.CreateItemForHero(session.Version, item.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
            session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
            var wearable = inventory.Wearable(session, made.Item!, null);
            Assert.IsNotNull(wearable, "wear facts");
            var slot = AreaInventoryHost.WearSlots(wearable).First();
            var worn = session.Equip(session.Version, made.Item!, slot, wearable!, (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual(GameSessionFailure.None, worn.Failure, "equip " + worn.Disposition);
            var refused = new List<GameSessionFailure>();
            session.StandingItemScripts = () => inventory.ItemScripts(session);
            session.HeroRewieldRefused = refused.Add;
            Assert.IsFalse(session.HeroRewieldReady(), "the worn item has a wield script");
            return (session, inventory, refused);
        }

        // The sheet: every college, discipline and tech skill click the hero can make now.
        var (clicked, _, clickRefused) = Wearing();
        using (clicked)
        {
            // The premade hero's own scheme would spend the level points.
            Console.WriteLine($"ARC-SCRIPT-4036 premade scheme={clicked.QueryHero()!.Advancement.AutoLevelScheme}");
            Assert.AreNotEqual(GameSessionDisposition.Rejected, clicked.SetAutoLevelScheme(clicked.Version, SessionSchemeTarget.Hero, 0).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, clicked.AwardHeroExperience(clicked.Version, 100000).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, clicked.OpenHeroEditor().Disposition);
            var clicks = new List<AdvancementTrack>();
            foreach (var track in new[] { AdvancementTrack.College, AdvancementTrack.TechDiscipline, AdvancementTrack.TechSkill })
            {
                // The first index of the track the hero can buy now (a college needs willpower, a degree intelligence).
                var before = clicked.Version.Revision;
                var index = 0;
                var spent = clicked.SpendHeroPoint(clicked.Version, track, index);
                while (spent.Disposition != GameSessionDisposition.Changed && ++index < CharacterPointRules.Indices(track)) spent = clicked.SpendHeroPoint(clicked.Version, track, index);
                Assert.AreEqual(GameSessionDisposition.Changed, spent.Disposition, $"{track} {spent.Failure} {spent.Change?.Status}");
                // The click, the swap to the write and back, and the runs' changes.
                Assert.IsTrue(clicked.Version.Revision >= before + 4, $"{track}: {clicked.Version.Revision - before}");
                before = clicked.Version.Revision;
                Assert.AreEqual(GameSessionDisposition.Changed, clicked.RefundHeroPoint(clicked.Version, track, index).Disposition);
                Assert.IsTrue(clicked.Version.Revision >= before + 4);
                clicks.Add(track);
                Console.WriteLine($"ARC-SCRIPT-4036 click {track} index={index}");
            }
            CollectionAssert.AreEqual(Array.Empty<GameSessionFailure>(), clickRefused, string.Join(",", clickRefused));
            Console.WriteLine($"ARC-SCRIPT-4036 item={number} clicks={string.Join(",", clicks)} refused=0");
        }

        // Every installed scheme the hero can follow: which ones write points, and none of their rewields is refused.
        var writing = new List<int>();
        for (var scheme = 1; scheme <= SessionAdvancementLimits.MaxScheme; scheme++)
        {
            if (start.AutoLevel!.Scheme(scheme) is null) continue;
            var (session, _, refused) = Wearing();
            using var _s = session;
            if (session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, scheme).Failure != GameSessionFailure.None) continue;
            var award = session.AwardHeroExperience(session.Version, 100000);
            Assert.AreEqual(GameSessionDisposition.Changed, award.Disposition);
            CollectionAssert.AreEqual(Array.Empty<GameSessionFailure>(), refused, $"scheme {scheme}: {string.Join(",", refused)}");
            if (award.Award!.Purchases?.Any(p => p.Track is AdvancementTrack.College or AdvancementTrack.TechDiscipline or AdvancementTrack.TechSkill) == true) writing.Add(scheme);
        }
        Console.WriteLine($"ARC-SCRIPT-4036 item={number} pointSchemes={writing.Count} [{string.Join(",", writing)}]");
        Assert.IsTrue(writing.Count > 0);
    }
}
