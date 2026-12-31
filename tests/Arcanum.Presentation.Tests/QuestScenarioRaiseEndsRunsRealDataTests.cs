using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-6856 scenario (<c>DAT_ROOT</c>, the game folder): the hero keeps Conjure Spirit on a dead NPC of the Crash Site and raises the same body, once with Resurrect and once with Create Undead.
/// The raise ends the kept spell (0x4B58C0 → 0x459740): its flag, its run and its place on the maintain bar go; Create Undead itself lasts on.
/// </summary>
[TestClass]
public sealed class QuestScenarioRaiseEndsRunsRealDataTests
{
    private const int ConjureSpirit = 56, CreateUndead = 58, Resurrect = 64, SpokenWithDead = 0x2000000;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    [DataRow(Resurrect, false)]
    [DataRow(CreateUndead, true)]
    public void A_raise_ends_the_spell_the_hero_keeps_on_the_body(int raise, bool lasts)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite, premade: "human-male");
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        BuyStat(session, CharacterStat.Willpower, 18);
        BuyStat(session, CharacterStat.Intelligence, 12);
        var tried = new List<string>();
        // Neither spell takes every body (an animal has no spirit to conjure): the first the kept spell lies on is the one.
        foreach (var (npc, row) in session.QueryMapInventory(new(world.MapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!)).Where(c => c.Held && c.Row.Scope == AreaScope.Core && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => (c.Entity, c.Row)).OrderBy(c => c.Entity, StringComparer.Ordinal).ToArray())
        {
            var at = new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
            if (!world.Actions.Place(new(at.X + 2, at.Y))) continue;
            world.Frames(1);
            if (world.Combat.Build(session, world.MapNumber, npc).Combat is not { Target: var life } combat || (combat.Facts.Traits & (LifeTraits.Unrevivifiable | LifeTraits.Unresurrectable)) != 0) continue;
            if (session.QueryLife(life).View is not { Status.IsDead: true } && session.Kill(session.Version, life).Disposition != GameSessionDisposition.Changed) continue;
            world.Frames(5);
            var logged = world.SpellCaster.Log.Count;
            var kept = Cast(world, ConjureSpirit, npc);
            if (kept is null || session.QuerySpellRuns()[kept.Value] is null)
            {
                tried.Add($"{at}: {string.Join(" | ", world.SpellCaster.Log.Skip(logged).Select(e => $"{e.Kind}:{e.Value}"))}");
                continue;
            }
            Check(world, npc, life, kept.Value, raise, lasts);
            return;
        }
        Assert.Fail("no body of the window takes Conjure Spirit: " + string.Join("; ", tried));
    }

    // Resurrect asks for a willpower of 18, and the kept spells for places on the bar (one for four points of intelligence): bought with points as the sheet does.
    private static void BuyStat(GameSessionOwner session, CharacterStat stat, int value)
    {
        session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, 0);
        session.OpenHeroEditor();
        while (session.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(stat) < value)
        {
            for (var i = 0; i < 50 && session.QueryHeroExperience()!.UnspentPoints < 5; i++) session.AwardHeroExperience(session.Version, 2000 + (session.QueryHeroExperience()!.ToNextLevel ?? 0) * 4 / 3);
            var bought = session.SpendHeroPoint(session.Version, AdvancementTrack.Stat, (int)stat);
            Assert.AreEqual(GameSessionDisposition.Changed, bought.Disposition, $"{stat}: {bought.Failure} {bought.Change?.Status} points={session.QueryHeroExperience()!.UnspentPoints}");
        }
        session.CloseHeroEditor();
    }

    private static int? Cast(QuestWorld world, int spell, string npc)
    {
        world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
        var cast = world.HeroCast(spell, npc, SpellLocation.None);
        for (var frame = 0; cast.Started && frame < 1200 && world.HeroCasting; frame++) world.Frames(1);
        Assert.IsFalse(world.HeroCasting);
        return cast.Started ? cast.Run : null;
    }

    private static void Check(QuestWorld world, string npc, SessionLifeTarget life, int kept, int raise, bool lasts)
    {
        var session = world.Session;
        bool Marked() => (session.QueryObjectFlags(npc).Spell(0) & SpokenWithDead) != 0;
        int Kept() => session.QueryMaintainBar().Slots.Count(slot => slot.Run >= 0);
        bool Dead() => session.QueryLife(life).View!.Status.IsDead;
        Assert.IsTrue(Dead() && Marked(), "the spell lies on the body");
        // The first maintenance payment takes a place on the bar.
        for (var frame = 0; frame < 600 && Kept() == 0; frame++) world.Frames(1);
        Assert.AreEqual(1, Kept(), "the bar holds the spell");
        var logged = world.SpellCaster.Log.Count;
        var raised = Cast(world, raise, npc);
        Assert.IsNotNull(raised);
        for (var frame = 0; frame < 200 && Dead(); frame++) world.Frames(1);
        world.Frames(5);
        Assert.IsFalse(Dead(), "the body stands up: " + string.Join(" | ", world.SpellCaster.Log.Skip(logged).Select(e => $"{e.Kind}:{e.Run}:{e.Value}")));
        Assert.IsFalse(Marked());
        Assert.IsFalse(session.QuerySpellRuns().Runs.Any(run => run.Spell == ConjureSpirit), "the hero keeps it no more");
        Assert.AreEqual(lasts, session.QuerySpellRuns()[raised.Value] is { } run && run.Spell == raise, "Create Undead lasts on, Resurrect is over");
        // Longer than a maintenance period of either: nothing pays for the ended spell, and its place on the bar is free.
        world.Frames(400);
        Assert.AreEqual(lasts ? 1 : 0, Kept(), string.Join(",", session.QueryMaintainBar().Slots));
        Assert.IsFalse(Dead());
    }
}
