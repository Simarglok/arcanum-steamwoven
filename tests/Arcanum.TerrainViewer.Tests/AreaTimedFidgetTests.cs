using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-COMBAT-3979 (ledger ATB20–ATB29, TL30): the live timed random fidget: the 4 s chain on the real list and its life per setting, the pick and goal 2 on the picked critter, the frames of its
/// play, the stunned art of a Wine drinker and its attack-back. Invented sectors and NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaTimedFidgetTests
{
    private static readonly AreaFidgetCells Everywhere = new(0, 0, 400, 400);
    private const int Frames = 4;

    private sealed record Open(AreaAiHostRebindTests.Fixture F, AreaAiHost Host, SessionSpellCaster Caster, Arcanum.World.FrameStep Step) : IDisposable
    {
        public void Dispose() => F.Dispose();
    }

    private static Open Setup(bool autoAttack = false, RuleMode mode = RuleMode.Original)
    {
        var f = AreaAiHostRebindTests.Open();
        f.Session.SelectRules(mode);
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        AreaAiHost? host = null;
        var spellMap = new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => AreaAiHostRebindTests.HeroCell, () => null);
        var record = AreaHealerCastTests.Record();
        record = record with { Data = record.Data with { Number = TimedFidgetRules.WineSpell } };
        var caster = new SessionSpellCaster(f.Session, n => n == TimedFidgetRules.WineSpell ? record : null, spellMap, new AreaEventWorld(() => f.Combat, () => null, ai: () => host));
        host = f.Build(f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(f)]) with
        {
            HeroAutoAttack = () => autoAttack, Spells = () => caster,
            AnimationClip = (_, animation) => animation is 0 or AiExecutorRules.StunAnimation ? new(Frames, 10) : null,
        });
        host.DrainNotices();
        return new(f, host, caster, host.Frames());
    }

    private static void Drink(Open o)
    {
        var record = AreaHealerCastTests.Record();
        record = record with { Data = record.Data with { Number = TimedFidgetRules.WineSpell } };
        var hero = o.Caster.Facts(SessionSpellCaster.Hero)!;
        var started = o.F.Session.StartSpellRun(o.F.Session.Version, new(new(TimedFidgetRules.WineSpell, hero, hero, hero, hero.Location, ParentIsLocalPlayer: true)), record.Run, o.Caster.InvocationWorld(), o.F.Session.SpellRolls);
        Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Status}");
        var run = o.F.Session.QuerySpellRuns().Runs.Single(r => r.Spell == TimedFidgetRules.WineSpell);
        if ((run.Flags & SpellRunFlags.Active) == 0) o.Caster.ProcessEvents();
        Assert.IsTrue(SpellRunRules.UnderInfluence(o.F.Session.QuerySpellRuns(), AiSchedulerRules.Pc, TimedFidgetRules.WineSpell), "setup: the hero is under the Wine run");
    }

    private static GoalRun? Fidget(Open o, string who) => o.F.Session.QueryGoals().RunsOf(who).FirstOrDefault(r => r.Bottom.Goal == GoalType.Fidget);

    // Picks <paramref name="who"/> of the two candidates (the hero and A) by naming the other as the last pick, which needs no draw.
    private static AreaTimedFidgetResult Pick(Open o, string who)
    {
        var chain = new AreaTimedFidget { LastPick = who == AiSchedulerRules.Pc ? o.F.A : AiSchedulerRules.Pc };
        var result = o.Host.TimedFidget(Everywhere, chain);
        CollectionAssert.AreEquivalent(new[] { AiSchedulerRules.Pc, o.F.A }, result.Candidates.ToArray());
        Assert.AreEqual(who, result.Picked);
        Assert.AreEqual(who, chain.LastPick);
        return result;
    }

    private static List<(int Animation, int Frame)> Drive(Open o, string who, int frames = 200)
    {
        var shown = new List<(int, int)>();
        for (var i = 0; i < frames && Fidget(o, who) is not null; i++)
        {
            o.Step.AdvanceHost(20);
            var art = o.Host.ArtOf(who) ?? (0, 0);
            if (shown.Count == 0 || shown[^1] != art) shown.Add(art);
        }
        return shown;
    }

    [TestMethod]
    [DataRow(AiSchedulerRules.Pc, DisplayName = "the hero")]
    [DataRow(null, DisplayName = "an NPC")]
    public void The_picked_critter_plays_its_stand_art_once_and_stands_again(string? picked)
    {
        using var o = Setup();
        var who = picked ?? o.F.A;

        var result = Pick(o, who);

        Assert.IsTrue(result is { Started: true, UnderWine: false });
        Assert.IsNotNull(Fidget(o, who), "goal 2 is on the table");
        CollectionAssert.DoesNotContain(o.Host.TimedFidget(Everywhere, new()).Candidates.ToArray(), who, "its run makes it no candidate");
    }

    [TestMethod]
    public void A_concealed_hero_is_no_candidate()
    {
        using var o = Setup();
        Assert.AreEqual(GameSessionDisposition.Changed, o.F.Session.ToggleHeroConcealment(o.F.Session.Version).Disposition, "setup: the hero sneaks");

        var result = o.Host.TimedFidget(Everywhere, new());

        CollectionAssert.AreEqual(new[] { o.F.A }, result.Candidates.ToArray());
        Assert.IsNull(Fidget(o, AiSchedulerRules.Pc));
    }

    [TestMethod]
    public void An_npcs_play_shows_every_frame_asks_its_sound_once_and_ends_standing()
    {
        using var o = Setup();
        Pick(o, o.F.A);
        o.Host.DrainNotices();

        var shown = Drive(o, o.F.A);

        Assert.IsNull(Fidget(o, o.F.A), "one play outside combat mode");
        CollectionAssert.AreEqual(new[] { (0, 0), (0, 1), (0, 2), (0, 3), (0, 0) }, shown, string.Join(" ", shown));
        Assert.IsNull(o.Host.ArtOf(o.F.A));
        Assert.AreEqual(1, o.Host.DrainNotices().Count(n => n.Kind == AreaAiNoticeKind.FidgetSound && n.Npc == o.F.A));
    }

    [TestMethod]
    [DataRow(RuleMode.Original, false, DisplayName = "Original refuses")]
    [DataRow(RuleMode.Steamwoven, true, DisplayName = "Steamwoven attacks back")]
    public void A_wine_drinker_attacked_during_the_play_attacks_back_only_in_steamwoven(RuleMode mode, bool attacks)
    {
        using var o = Setup(autoAttack: true, mode);
        Drink(o);
        var result = Pick(o, AiSchedulerRules.Pc);
        Assert.IsTrue(result is { Started: true, UnderWine: true });
        Assert.AreEqual((AiExecutorRules.StunAnimation, 0), o.Host.ArtOf(AiSchedulerRules.Pc));
        o.Host.DrainNotices();

        o.Host.SpellAttacked(o.F.A, AiSchedulerRules.Pc);

        Assert.IsTrue(o.F.Session.QueryCombatMode(SessionCombatant.Hero));
        Assert.AreEqual(attacks, o.Host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.HeroAttacksBack));
    }

    [TestMethod]
    [DataRow(RuleMode.Original, false, DisplayName = "Original loops the stunned art")]
    [DataRow(RuleMode.Steamwoven, true, DisplayName = "Steamwoven goes on with the stand art")]
    public void In_combat_mode_the_wine_drinkers_fidget_goes_on(RuleMode mode, bool stands)
    {
        using var o = Setup(mode: mode);
        Drink(o);
        Pick(o, AiSchedulerRules.Pc);
        o.Host.SpellAttacked(o.F.A, AiSchedulerRules.Pc);

        var shown = Drive(o, AiSchedulerRules.Pc, 100);

        Assert.IsNotNull(Fidget(o, AiSchedulerRules.Pc), "a combat-mode holder's fidget does not end by itself");
        var stunned = shown.Where(art => art.Animation == AiExecutorRules.StunAnimation).Select(art => art.Frame).ToList();
        CollectionAssert.IsSubsetOf(new[] { 1, 2, 3 }, stunned, "the stunned art plays through");
        var afterFirstPlay = shown.SkipWhile(art => art != (AiExecutorRules.StunAnimation, Frames - 1)).Skip(1).ToList();
        Assert.IsTrue(afterFirstPlay.Count > 4, string.Join(" ", shown));
        Assert.AreEqual(stands, afterFirstPlay.All(art => art.Animation == 0), string.Join(" ", shown));
        Assert.AreEqual(!stands, afterFirstPlay.All(art => art.Animation == AiExecutorRules.StunAnimation), string.Join(" ", shown));
    }

    [TestMethod]
    public void An_interrupted_fidget_writes_the_stand_art_again()
    {
        using var o = Setup();
        Pick(o, o.F.A);
        for (var i = 0; i < 50 && o.Host.ArtOf(o.F.A) is null; i++) o.Step.AdvanceHost(20);
        Assert.IsNotNull(o.Host.ArtOf(o.F.A), "setup: a later frame of the play shows");

        Assert.IsTrue(o.Host.InterruptForTalk(o.F.A), "a talk's level 2 interrupt ends the priority 1 fidget");

        Assert.IsNull(Fidget(o, o.F.A));
        Assert.IsNull(o.Host.ArtOf(o.F.A));
    }

    [TestMethod]
    public void The_heros_interrupted_fidget_is_the_hero_hosts_to_end()
    {
        using var o = Setup();
        Pick(o, AiSchedulerRules.Pc);
        var ended = new List<GoalRunEnd>();
        o.Host.HeroEnds = ended.Add;

        Assert.IsTrue(o.Host.InterruptForTalk(AiSchedulerRules.Pc));

        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(ended.Single().Run) && AreaHeroRunsHost.IsHeroFidget(ended.Single().Run));
    }

    [TestMethod]
    [DataRow(RuleMode.Original, DisplayName = "Original")]
    [DataRow(RuleMode.Steamwoven, DisplayName = "Steamwoven")]
    public void The_chain_falls_due_every_4000_real_ms_and_dies_behind_a_pause_only_in_the_original(RuleMode mode)
    {
        using var o = Setup(mode: mode);
        var chain = new AreaTimedFidget();
        var paused = false;
        var fired = 0;
        o.Step.RealSteps = new AreaRealStepHost(() => null, () => null, () => chain.Run(o.F.Session, paused, () => fired++));
        void Frame(int ms) { for (var left = ms; left > 0; left -= 100) { chain.Sync(o.F.Session); o.Step.AdvanceHost(Math.Min(left, 100)); } }

        Frame(3900);
        Assert.AreEqual(0, fired);
        Frame(300);
        Assert.AreEqual(1, fired);
        Frame(4100);
        Assert.AreEqual(2, fired);
        paused = true;
        Frame(4100);
        paused = false;
        Frame(8300);

        var original = mode == RuleMode.Original;
        Assert.AreEqual(original, chain.Ended);
        Assert.AreEqual(original ? 2 : 4, fired);
        Assert.AreEqual(original, o.F.Session.QueryRealStep(SessionRealStep.Fidget) is null);
    }

    [TestMethod]
    public void The_chain_ends_in_a_round_in_the_original_and_goes_on_in_steamwoven()
    {
        using var o = Setup();
        var chain = new AreaTimedFidget();
        chain.Sync(o.F.Session);
        Assert.AreEqual(TimedFidgetRules.PeriodMs, chain.Run(o.F.Session, false, () => { }));
        Assert.IsNull(chain.Run(o.F.Session, true, () => Assert.Fail("a paused event lists nothing")));
        Assert.IsTrue(chain.Ended);
        o.F.Session.SelectRules(RuleMode.Steamwoven);
        chain.Sync(o.F.Session);
        Assert.IsFalse(chain.Ended);
        Assert.AreEqual(TimedFidgetRules.PeriodMs, chain.Run(o.F.Session, true, () => Assert.Fail("a paused event lists nothing")));
    }

    [TestMethod]
    [DataRow(RuleMode.Original, true, DisplayName = "Original: a second game never has it")]
    [DataRow(RuleMode.Steamwoven, false, DisplayName = "Steamwoven: every game has it")]
    public void A_game_started_or_loaded_after_the_first_has_the_chain_only_in_steamwoven(RuleMode mode, bool ended)
    {
        using var first = Setup(mode: mode);
        using var second = Setup(mode: mode);
        var chain = new AreaTimedFidget();

        chain.Sync(first.F.Session);
        Assert.IsNotNull(first.F.Session.QueryRealStep(SessionRealStep.Fidget));
        chain.Sync(second.F.Session);

        Assert.AreEqual(ended, chain.Ended);
        Assert.AreEqual(ended, second.F.Session.QueryRealStep(SessionRealStep.Fidget) is null);
    }

    [TestMethod]
    public void The_cells_are_the_one_rectangle_around_the_four_corners_cut_at_the_first_tile()
    {
        var centre = AreaCellPicking.Center(new(100, 100));
        var cells = AreaFidgetCells.Of(new Vec2(centre.X - 400, centre.Y - 200), 0, 0, 4096, 4096)!.Value;

        // 800 pixels are 10 tiles of x - y to each side, 400 pixels are 10 tiles of x + y to each side: one axis-aligned rectangle of 20 by 20 around the middle.
        Assert.AreEqual(new AreaFidgetCells(90, 90, 110, 110), cells);
        var edge = AreaCellPicking.Center(new(0, 0));
        Assert.AreEqual(new AreaFidgetCells(0, 0, 10, 10), AreaFidgetCells.Of(new Vec2(edge.X - 400, edge.Y - 200), 0, 0, 4096, 4096));
        Assert.IsNull(AreaFidgetCells.Of(new Vec2(edge.X - 400, edge.Y - 2000), 0, 0, 4096, 4096), "wholly off the map");
        Assert.AreEqual(new AreaFidgetCells(1090, 2090, 1110, 2110), AreaFidgetCells.Of(new Vec2(centre.X - 400, centre.Y - 200), 1000, 2000, 4096, 4096), "a chart window's cells are world cells");
    }
}
