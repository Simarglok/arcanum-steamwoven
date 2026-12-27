using System.Text;
using Arcanum.Data.Fixes;
using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The spell data the game holds follows the data rules of the session's rule mode (data fix DF4, record 221): a synthetic game folder with invented texts, and the installed one opt-in.</summary>
[TestClass]
public sealed class AreaSpellDataReaderTests
{
    private const int Record = 221, Scaled = 0x800000;

    private static GameSessionOwner Session()
    {
        int[] stats = [8, 8, 8, 8, 8, 8, 8, 8, 0, 0];
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, stats, 1, 0, 0, null, null, 385, []);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner!;
    }

    private static int Flags(SessionSpellRecord record) =>
        record.Components.Single(c => c.Type == SpellComponentType.Damage).Damage!.Flags;

    private static string GameFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "arc-spell-reader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "modules", "Mod"));
        byte[] Lines(IEnumerable<string> lines) => Encoding.ASCII.GetBytes(string.Concat(lines));
        var names = Enumerable.Range(10, 25).Select(n => $"{{{n}}}{{{(n - 10 == (int)SpellComponentType.Damage ? "Damage" : "type " + n)}}}\n");
        var list = Enumerable.Range(0, SpellRecord.Count).Select(n => (First: SpellRecordTable.FirstMessage(n), Number: n))
            .Select(r => $"{{{r.First}}}{{AoE: Tgt_Self}}{{{r.First + 1}}}{{}}"
                + (r.Number == Record ? $"{{{r.First + 5}}}{{[Begin], Type: Damage, Dmg_Flags: Full | Death, Dmg_Flags: Scaled}}\n" : "\n"));
        File.WriteAllBytes(Path.Combine(root, "tig.dat"), AreaOwnerFixture.Dat());
        File.WriteAllBytes(Path.Combine(root, "arcanum1.dat"), AreaOwnerFixture.Dat(("mes/spell.mes", Lines(["{0}{name}"])),
            ("rules/magictech.mes", Lines(names)), ("rules/spelllist.mes", Lines(list))));
        File.WriteAllBytes(Path.Combine(root, "modules", "Mod.dat"), AreaOwnerFixture.Dat());
        return root;
    }

    private static void Follows(string module)
    {
        using var session = Session();
        var reader = new AreaSpellDataReader();
        int Now()
        {
            var load = reader.Now(module, session.Rules.Data)!;
            Assert.AreEqual(AreaSpellDataStatus.Ready, load.Status, load.Detail);
            return Flags(reader.Record(Record)!);
        }
        Assert.AreEqual(RuleMode.Steamwoven, session.Rules.Mode);
        Assert.AreEqual(0x5 | Scaled, Now(), "Steamwoven reads the repeated value");
        session.SelectRules(RuleMode.Original);
        Assert.AreEqual(0x5, Now(), "the original loses it");
        session.SelectRules(RuleMode.Steamwoven);
        Assert.AreEqual(0x5 | Scaled, Now(), "and back");
    }

    [TestMethod]
    public void Record_221_has_the_repeated_flag_under_the_sessions_Steamwoven_rules_only()
    {
        var root = GameFolder();
        try { Follows(Path.Combine(root, "modules", "Mod.dat")); }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_record_221_follows_the_sessions_rules()
    {
        var root = Environment.GetEnvironmentVariable("ARC_AREA_CONVERSATION_GAME_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("ARC_AREA_CONVERSATION_GAME_ROOT is required.");
        Follows(Path.Combine(root, "modules", "Arcanum.dat"));
    }

    [TestMethod]
    public void A_rule_change_reads_again_once_and_the_held_data_serves_until_the_read_is_done()
    {
        var reads = new List<(string Module, DataFixProfile Fixes, TaskCompletionSource<AreaSpellDataLoad> Done)>();
        var started = new SemaphoreSlim(0);
        var reader = new AreaSpellDataReader((module, fixes) =>
        {
            var done = new TaskCompletionSource<AreaSpellDataLoad>();
            lock (reads) reads.Add((module, fixes, done));
            started.Release();
            return done.Task.GetAwaiter().GetResult();
        });
        void Started(int count)
        {
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(30)), "a read started");
            lock (reads) Assert.AreEqual(count, reads.Count);
        }
        AreaSpellDataLoad Finish(int read, AreaSpellDataLoad load, DataFixProfile fixes)
        {
            reads[read].Done.SetResult(load);
            AreaSpellDataLoad? taken = null;
            Assert.IsTrue(SpinWait.SpinUntil(() => (taken = reader.Take(fixes)) is not null, TimeSpan.FromSeconds(30)), "the read is taken");
            return taken!;
        }
        static AreaSpellDataLoad Load(string detail) => new(AreaSpellDataStatus.DataFailed, null, detail);

        Assert.IsNull(reader.Take(DataFixProfile.Steamwoven), "nothing is read before a module is bound");
        reader.Bind("a", DataFixProfile.Steamwoven);
        Started(1);
        reader.Bind("a", DataFixProfile.Steamwoven);
        Assert.IsNull(reader.Take(DataFixProfile.Steamwoven));
        Assert.IsNotNull(reader.FirstReading);
        var root = GameFolder();
        AreaSpellDataLoad first;
        try { first = AreaSpellsPage.LoadData(Path.Combine(root, "modules", "Mod.dat"), DataFixProfile.Steamwoven); }
        finally { Directory.Delete(root, true); }
        Assert.AreSame(first, Finish(0, first, DataFixProfile.Steamwoven));
        Assert.AreSame(first, reader.Current);
        Assert.IsNull(reader.FirstReading);
        var held = reader.Record(Record);
        Assert.IsNotNull(held);

        Assert.IsNull(reader.Take(DataFixProfile.Original));
        Started(2);
        Assert.IsNull(reader.Take(DataFixProfile.Original), "the same rules start no second read");
        Assert.AreEqual(("a", DataFixProfile.Original), (reads[1].Module, reads[1].Fixes));
        Assert.AreSame(first, reader.Current, "the data held serves until the read is done");
        Assert.AreSame(held, reader.Record(Record), "and its records with it, so a cast goes on");
        Assert.IsNull(reader.FirstReading, "so nothing waits for it");
        // A read that fails after a rule change is reported, and what was held stays.
        var failed = Load("failed");
        Assert.AreSame(failed, Finish(1, failed, DataFixProfile.Original));
        Assert.AreSame(first, reader.Current);
        Assert.AreSame(held, reader.Record(Record));

        // A read under rules that changed again before it was done is never taken.
        Assert.IsNull(reader.Take(DataFixProfile.Steamwoven));
        Started(3);
        Assert.IsNull(reader.Take(DataFixProfile.Original));
        Started(4);
        reads[2].Done.SetResult(Load("late"));
        Assert.AreEqual("last", Finish(3, Load("last"), DataFixProfile.Original).Detail);

        // Another module drops what was held at once.
        reader.Bind("b", DataFixProfile.Original);
        Started(5);
        Assert.IsNull(reader.Current);
        Assert.IsNotNull(reader.FirstReading);
        reads[4].Done.SetResult(Load("b"));
        Assert.IsNull(reader.Record(0));
    }
}
