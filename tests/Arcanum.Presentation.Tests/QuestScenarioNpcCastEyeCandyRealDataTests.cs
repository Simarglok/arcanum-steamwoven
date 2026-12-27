using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-5760 scenario (<c>DAT_ROOT</c>, the game folder; ledger R5760-1): the cast eye candy of the installed table on a map NPC, a companion and a created critter of the Crash Site, over the AI host's real casting
/// goals: it starts with the play, plays on past the release to its last frame, and leaves with the goal: at its end, at a cut, at the caster's death; two casters have one each; a load shows the frame of the save.
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcCastEyeCandyRealDataTests
{
    private static readonly CellCoord CrashSite = new(92958, 82592);
    private const int Virgil = 1324;

    private static long Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    [TestMethod, TestCategory("RealData")]
    public void Every_kind_of_npc_caster_shows_its_cast_eye_candy_exactly_while_its_casting_goal_plays()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var companion = world.AddCompanion(Virgil);
        world.Frames(5);
        var npcs = world.Session.QueryMapInventory(new(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && h.Entity != companion && world.Session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free && world.Ai.Tile(h.Entity) is not null)
            .Select(h => h.Entity).OrderBy(e => Distance(world.Ai.Tile(e)!.Value, world.HeroCell)).ThenBy(e => e, StringComparer.Ordinal).ToArray();

        ShownOverlay? Shown(string caster) => world.ShownCastEyeCandies().SingleOrDefault(s => s.Owner == caster && s.Goal == GoalType.AttemptSpell);
        GoalRun? Playing(string caster) => world.Session.QueryGoals().RunsOf(caster).FirstOrDefault(r => !r.Done && r.Top is { Goal: GoalType.AttemptSpell, Node: > 1 });
        // A script's free cast at the hero (no cost, no line of fire), up to the play's start; spells whose cast entry plays long enough to be cut.
        var cast = -1; // the spell of the last play
        bool TryBegin(string caster)
        {
            foreach (var spell in Enumerable.Range(0, SpellBookRules.Spells).Where(s => world.CastEyeCandyOf(s) is { Immediate: false } play && play.PlayThrough(false) is { Releases: true, Swing.ActionFrameMs: > 200 }))
            {
                world.Ai.ScriptCast(caster, AiSchedulerRules.Pc, spell, free: true, unresistable: true);
                for (var i = 0; i < 200 && Playing(caster) is null && world.Session.QueryGoals().RunsOf(caster).Any(r => r.Top.SpellRun is not null); i++) world.Frames(1);
                if (Playing(caster) is not { } run) continue;
                Assert.AreEqual(SpellEyeCandyRules.EntryIndex(spell, SpellEyeCandyRules.Cast), Shown(caster)?.Eye.Entry, $"{caster} shows the cast entry of spell {spell} at the play's start");
                cast = spell;
                return true;
            }
            return false;
        }
        void Begin(string caster) => Assert.IsTrue(TryBegin(caster), $"{caster} casts a spell: {world.Ai.TraceOf(caster)?.Cast}");
        void PlayOut(string caster)
        {
            var (last, frames, afterRelease) = (-1, 0, 0);
            for (; frames < 2000 && Playing(caster) is { } run; frames++)
            {
                var shown = Shown(caster);
                Assert.IsNotNull(shown, $"{caster} shows it at node {run.Top.Node}");
                Assert.IsTrue(shown.Eye.Frame >= last, $"the frames go forward: {last} -> {shown.Eye.Frame}");
                if (run.Top.Node > 2 && shown.Eye.Frame > last) afterRelease++;
                last = shown.Eye.Frame;
                world.Frames(1);
            }
            Assert.IsTrue(last > 0 && afterRelease > 0, $"{caster}: it played on past the release, to frame {last}");
            Assert.IsNull(Shown(caster), $"{caster}: it left with the goal");
            Console.WriteLine($"cast eye candy {caster}: frames={frames} last={last}");
        }

        var npc = npcs.First(TryBegin);
        PlayOut(npc);
        Begin(companion);
        PlayOut(companion);
        // The first encounter creature that can cast (most are animals too dull for a spell).
        var beside = QuestScenarioNpcThrowRealDataTests.Starts(world.HeroCell).First(cell => world.Steps.Terrain(new(cell.X, cell.Y))?.Disposition == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open);
        string? created = null;
        foreach (var prototype in world.WorldData.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Select(group => group.Prototype).Distinct())
        {
            created = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, prototype, new(world.MapNumber), beside).Object!.Entity;
            world.SyncCreatedCritters();
            world.Frames(1);
            if (TryBegin(created)) break;
            world.Session.DestroyCreatedObject(world.Session.Version, created);
            world.SyncCreatedCritters();
            created = null;
        }
        Assert.IsNotNull(created, "a created creature casts");
        PlayOut(created);

        // Two casters at once: one each, and the cut of one (level 5: a knock-down, a knockback, dying) leaves the other's.
        foreach (var caster in new[] { npc, companion }) world.Ai.ScriptCast(caster, AiSchedulerRules.Pc, cast, free: true, unresistable: true);
        for (var i = 0; i < 200 && (Playing(npc) is null || Playing(companion) is null); i++) world.Frames(1);
        Assert.IsTrue(Shown(npc) is not null && Shown(companion) is not null, "both casters show one");
        world.Session.InterruptGoal(Playing(npc)!.Handle, 5);
        Assert.IsTrue(Shown(npc) is null && Shown(companion) is not null, "the cut takes the one, not the other");
        world.Frames(1);

        // A load inside the play shows the entry and the frame of the save.
        Begin(created);
        world.Frames(6);
        var saves = Directory.CreateTempSubdirectory("arc-magic-5760-").FullName;
        try
        {
            var slot = world.QuickSave(saves);
            var saved = Shown(created);
            Assert.IsNotNull(saved);
            world.Frames(3);
            world.Load(slot);
            var loaded = Shown(created);
            Assert.AreEqual((saved.Handle, saved.Eye), (loaded?.Handle, loaded?.Eye), "before the AI host is built");
            world.StartAi();
            PlayOut(created);
        }
        finally { Directory.Delete(saves, recursive: true); }

        // Kerghan's two spells have a casting animation: their cast entry plays beside it as an overlay run of its own, once a cast; the casting goal itself shows none.
        foreach (var spell in new[] { 207, 208 })
        {
            var from = world.CastNotices.Count;
            var answer = world.Ai.ScriptCast(created, AiSchedulerRules.Pc, spell, free: true, unresistable: true);
            for (var i = 0; i < 400 && world.Session.QueryGoals().RunsOf(created).Any(r => r.Top.SpellRun is not null); i++) { Assert.IsNull(Shown(created)); world.Frames(1); }
            Assert.AreEqual(1, world.CastNotices.Skip(from).Count(n => n is { Kind: AreaAiNoticeKind.CastOverlay } && n.Npc == created && n.Spell == spell), $"spell {spell}: {answer}");
        }

        // The caster's death takes it at once.
        Begin(created);
        world.ScriptWrites.Damage(created, 10_000, 0, true);
        world.Frames(1);
        Assert.IsTrue(world.Session.QueryGoals().RunsOf(created).All(r => r.Done || r.Top.Goal != GoalType.AttemptSpell), "the dead caster casts no more");
        Assert.IsNull(Shown(created));
    }

    // The records outside the spell books, whose casts the reading found to differ (a casting animation: goals 83 and 84; the release's own caster entry): what the installed data holds.
    [TestMethod, TestCategory("RealData")]
    public void The_installed_cast_entries_and_casting_animations_are_as_the_ledger_says()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        var caster = world.SpellCaster;
        SpellEyeCandyEntry Entry(int spell, int number) => world.SpellEyeCandy!.Entry(spell, number);
        var all = Enumerable.Range(0, SpellRecord.Count).ToArray();
        var animated = all.Where(s => (caster.SpellRecord(s)?.Run.CastAnimation ?? -1) != -1).ToArray();
        var secondary = all.Where(s => Entry(s, SpellEyeCandyTable.SecondaryCast).Art is not null).ToArray();
        var lit = all.Where(s => Entry(s, SpellEyeCandyTable.Cast) is { Art: not null, Light: not null }).ToArray();
        // ARC-MAGIC-5760: goals 83 and 84 (a casting animation) and the release's own caster entry are of item and script records only: no spell of the books has either.
        CollectionAssert.AreEqual(new[] { 207, 208 }, animated);
        CollectionAssert.AreEqual(new[] { 116, 117, 118, 119 }, secondary);
        Assert.IsTrue(Enumerable.Range(0, SpellBookRules.Spells).All(lit.Contains), "every spell of the books lights its caster while it is cast");
        Assert.IsTrue(secondary.All(s => Entry(s, SpellEyeCandyTable.Projectile).Art is not null), "the release's caster entry belongs to missile spells, whose launch plays it");
        Assert.IsTrue(animated.All(s => Entry(s, SpellEyeCandyTable.Cast) is { Art: not null } e && (e.Flags & SpellEyeCandyFlags.Animates) != 0 && (e.Flags & SpellEyeCandyFlags.Forever) == 0), "played once");
        Console.WriteLine($"casting animation: {string.Join(",", animated.Select(s => $"{s}{(Entry(s, SpellEyeCandyTable.Cast).Art is null ? "" : "+cast")}"))}\nsecondary cast: {string.Join(",", secondary)}\nlit cast: {string.Join(",", lit)}");
    }
}
