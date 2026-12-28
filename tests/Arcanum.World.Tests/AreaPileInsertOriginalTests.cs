using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// The insert-item scripts (point 21) as an item enters a junk pile the session made (ledger R5774-1, IV6, R6247-1): the pile is the triggerer and answers a script's questions as the container it is.
[TestClass]
public sealed class AreaPileInsertOriginalTests
{
    // Every script a placed item or an item prototype of the installed game holds at point 21, 2910 (what 1239 turns itself into) and 2999 (what 2084 turns itself into).
    // Without 1721: it asks for the name of the item itself, which the made item of this test has none of; the one item that holds it is a placed one, whose row answers.
    private static readonly int[] Installed =
    [
        1021, 1027, 1029, 1094, 1103, 1191, 1239, 1300, 1309, 1341, 1351, 1443, 1494, 1566, 1573, 1691, 1832, 2084, 2096, 2103, 2109, 2187, 2390, 2631, 2702, 2722, 2734, 2760,
        2892, 2910, 2947, 2992, 2993, 2994, 2999, 3028, 3030, 3051, 3056, 3059, 30017, 30283,
    ];

    private const int Scripted = 15085, Plain = 8075;

    [TestMethod]
    public void A_pile_the_session_made_answers_as_a_container_and_only_on_the_shown_map()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var host = new AreaUseScriptHost(session, 1, [], [], null, AreaScriptEmptyWorld.World);
        ScrObjectRef pile = new(1, "junk:1"), elsewhere = new(2, "junk:1");
        Assert.AreEqual((true, (int?)2, JunkPileRules.NameNumber, (int?)0, (int?)0), (host.KnowsObject(pile), host.ObjectType(pile), host.NameOf(pile), host.SocialClassOf(pile), host.OriginOf(pile)));
        Assert.AreEqual(0, host.FollowersOf(pile).Count);
        Assert.AreEqual((false, null), (host.KnowsObject(elsewhere), host.ObjectType(elsewhere)));
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_installed_insert_item_script_runs_whole_on_a_junk_pile()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in junk pile check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = AreaMadeItemMovesOriginalTests.LoadAt(root, 62125, 65705);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var effects = AreaInsertDestroyOriginalTests.InstalledEffects(root);
        var refused = new List<string>();
        void Note(ScrRefusalEntry entry) => refused.Add(entry.Format());
        ScrRefusalRecord.Shared.Added += Note;
        try
        {
            foreach (var script in Installed)
            {
                using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
                var inventory = new AreaInventoryHost([build.Map!], scripts: content) { EffectRules = effects };
                Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
                var cell = session.QueryActor().Cell;
                var shown = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [build.Map!], content, AreaScriptEmptyWorld.World with { PcCell = () => cell, ArtExists = _ => true });
                inventory.ShownScripts = () => shown;
                session.StandingItemScripts = () => inventory.ItemScripts(session);
                string Made(int prototype) => session.CreateItemForHero(session.Version, prototypes.Item(prototype)!.Kind, _ => SessionInsertVerdict.Accepted, inventory.ItemScripts(session)).Item!;
                var (plain, scripted) = (Made(Plain), Made(Scripted));
                session.AttachItemScripts(prototype => prototype == Scripted ? [new SessionPrototypeScript(SessionScriptPoint.InsertItem, script, 0, 0)] : null);
                session.PlaceHeroItem(plain, cell);
                var ran = 0;
                using (new Counter(session, () => ran++)) session.PlaceHeroItem(scripted, cell);
                Assert.IsTrue(ran > 0, $"script {script} asked the host");
                CollectionAssert.AreEqual(new[] { plain, scripted }, session.QueryJunkPiles().Single().Items.Select(item => item.Entity).ToArray(), $"script {script} leaves the item in the pile");
            }
        }
        finally { ScrRefusalRecord.Shared.Added -= Note; }
        Assert.AreEqual(string.Empty, string.Join('\n', refused));
    }

    // Counts how often the session asks for its standing script host.
    private sealed class Counter : IDisposable
    {
        private readonly GameSessionOwner _session;
        private readonly Func<ISessionItemScriptHost?>? _before;
        public Counter(GameSessionOwner session, Action asked)
        {
            (_session, _before) = (session, session.StandingItemScripts);
            session.StandingItemScripts = () => { asked(); return _before?.Invoke(); };
        }
        public void Dispose() => _session.StandingItemScripts = _before;
    }
}
