using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.Presentation.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4516 scenarios (<c>DAT_ROOT</c>, the game folder): the game-state half of the windowed smoke stage <c>knockdown</c> (ARC-COMBAT-021, ARC-COMBAT-1741, ARC-COMBAT-1793, ARC-COMBAT-1865),
/// headless. The hero of a world in the town falls, lies, takes no walk and gets up when the fatigue recovery comes (<see cref="AreaHeroKnockdownHost"/>, the drive the viewer calls, over the installed
/// ARTs of the hero's body), is stunned (the walk is interrupted; a played stun lasts its animation), is knocked down while conscious, and dies by each kind of blow with the dying animation its goal
/// names, as a human and in a monster body; an NPC's stun lasts its animation too. Drawing the pose, the status line and the viewer's press and stick gates stay in the windowed stub.
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroKnockdownRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord Start = new(92958, 82592);

    private static string? Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : null;

    private sealed record Scene(QuestWorld World, AreaHeroKnockdownHost Hero, CellCoord Home, CellCoord Far) : IDisposable
    {
        public void Dispose() => World.Dispose();
        public GameSessionOwner Session => World.Session;
        public LifeStatus Life => Session.QueryHeroLife()!.Status;
        public AreaHeroRunsHost Runs => World.Actions.Runs;

        public void Until(Func<bool> done, int limit, string what, Action? each = null)
        {
            for (var i = 0; !done(); i++)
            {
                Assert.IsTrue(i < limit, $"{what} within {limit} frames (stage {Hero.Stage}, run {Runs.DownRun?.Bottom.Goal}, status {Life})");
                World.Frames(1);
                each?.Invoke();
            }
        }

        public HeroRequestOutcome Walk(CellCoord cell) => World.Actions.Requests.Apply(new WalkRequest(World.Chart.ToChart(new(cell.X, cell.Y)), false)).Outcome;

        /// <summary>A walk under way, to the far cell or back.</summary>
        public void Walking()
        {
            var to = World.HeroCell == Far ? Home : Far;
            Assert.AreEqual(HeroRequestOutcome.Done, Walk(to), "a standing hero takes a press");
            World.Frames(1);
            Assert.IsNotNull(Runs.WalkRun, "the hero is walking");
        }

        public void Stand()
        {
            Assert.AreNotEqual(GameSessionDisposition.Rejected, Session.Heal(Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
            World.Frames(1);
            Assert.AreEqual((AreaKnockdownStage.Standing, null), (Hero.Stage, Hero.Pose), "the raised hero stands at the next step with no get-up (0x4B58C0, ledger R6321-1)");
            Until(() => Hero.Stage == AreaKnockdownStage.Standing && Runs.DownRun is null, 600, "the raised hero stands");
            Assert.IsTrue(!Hero.LyingDown && Life is { IsDead: false, IsActive: true }, $"the hero was raised: {Life}");
        }
    }

    private static Scene? Open()
    {
        if (Root() is not { } root) return null;
        var world = QuestWorld.Open(root, Map, Start);
        var hero = world.StartKnockdown();
        world.StartAi();
        world.Frames(5);
        var home = world.HeroCell;
        foreach (var (dx, dy) in new[] { (8, 0), (-8, 0), (0, 8), (0, -8), (8, 8), (-8, -8), (8, -8), (-8, 8) })
            if (world.WalkTo(new(home.X + dx, home.Y + dy), 600))
            {
                var far = world.HeroCell;
                Assert.IsTrue(world.WalkTo(home, 600), "the hero walks back");
                return new(world, hero, home, far);
            }
        Assert.Fail("a cell the hero can walk to at least 8 cells from its start");
        return null;
    }

    /// <summary>The fewest host frames an uninterrupted stun can take, from the original's schedule: the first event waits 5 animation units (0x44D730); each play of the countdown (0x426F60) costs a start of
    /// 8 units and frames − 1 delays of 1000 / fps ms (0x42DF40, 100 with no rate) at 8 units each (0x423C80); the plays are (20 − constitution) / 2, at least one (0x4357B0). One host frame of 50 ms is
    /// 400 units (8 units a millisecond).</summary>
    private static long StunFrames(int constitution, int frames, int framesPerSecond) =>
        (5 + Math.Max((20 - constitution) / 2, 1) * (8 + 8L * (framesPerSecond > 0 ? 1000 / framesPerSecond : 100) * Math.Max(frames - 1, 0)) + 399) / 400;

    [TestMethod, TestCategory("RealData")]
    public void A_knocked_out_hero_falls_takes_no_walk_and_gets_up_when_the_recovery_comes()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, hero) = (scene.World, scene.Hero);
        var profile = world.HeroProfile;
        Assert.IsTrue(profile.FallDown is not null && profile.GetUp is not null, "the hero's body has its fall-down and get-up ARTs");

        var fatigue = scene.Life.Fatigue;
        Assert.IsTrue(fatigue > 0 && !hero.LyingDown, $"the hero starts conscious and standing (fatigue {fatigue})");
        scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = fatigue + 3 });
        Assert.IsTrue(scene.Life is { IsUnconscious: true, IsDead: false }, $"the packet left the hero unconscious: {scene.Life}");
        var fell = 0;
        scene.Until(() => hero.Stage == AreaKnockdownStage.Down, 100, "the hero fell", () => { if (hero.Pose is { Action: ActorDiagnosticAction.FallDown }) fell++; });
        Assert.IsTrue(fell > 1, $"the hero fell over {fell} frames");
        world.Frames(1);
        Assert.AreEqual((ActorDiagnosticAction.FallDown, profile.FallDown!.FramesPerGroup - 1), (hero.Pose!.Value.Action, hero.Pose.Value.Frame), "the fall's last frame is held");
        StringAssert.Contains(hero.Status(), "hero: unconscious");
        Assert.AreEqual(1, world.HeroStops, "going down ended what the hero was doing once");

        var cell = world.HeroCell;
        Assert.AreNotEqual(HeroRequestOutcome.Done, scene.Walk(scene.Far), "a ground press while down starts no walk");
        world.Frames(25);
        Assert.AreEqual(cell, world.HeroCell, "the lying hero does not move");
        Assert.IsNull(scene.Runs.WalkRun);

        Assert.IsTrue(scene.Session.QueryEvents().Any(e => e.Kind == SessionEventKinds.HeroFatigue), "the fatigue recovery is on the queue");
        var jumps = 0;
        for (; jumps < 1000 && scene.Life.IsUnconscious; jumps++) world.Driver.Frame.Jump(10_000);
        Assert.IsTrue(!scene.Life.IsUnconscious && scene.Life.Fatigue > 0, $"the recovery brought the hero round after {jumps * 10} game s: {scene.Life}");
        var rose = 0;
        scene.Until(() => !hero.Lying, 200, "the hero got up", () => { if (hero.Pose is { Action: ActorDiagnosticAction.GetUp }) rose++; });
        world.Frames(1);
        Assert.IsTrue(rose > 1 && hero.Stage == AreaKnockdownStage.Standing && hero.Pose is null, $"the hero got up over {rose} frames and stands: {hero.Stage} {hero.Pose}");
        scene.Walking();
    }

    /// <summary>Ledger R6875-1 (0x5597C0, 0x426F10): in Original a fall the hero's sheet cut stays on its frame; the next walk order gets him up first and is then carried out.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_walk_order_gets_the_hero_up_from_the_fall_its_sheet_cut_and_goes_on()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, hero) = (scene.World, scene.Hero);
        scene.Session.SelectRules(RuleMode.Original);
        scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Knockdown, HitPoints = 1 });
        scene.Until(() => hero is { Stage: AreaKnockdownStage.Falling, Pose.Frame: > 1 }, 100, "the fall is under way");
        var pose = hero.Pose;
        Assert.IsTrue(hero.InterruptForSheet());
        scene.Runs.Interrupt(AreaAiHost.SheetInterruptLevel, "sheet");
        Assert.IsNull(scene.Runs.DownRun, "level 4 ends goal 62");
        world.Frames(60);
        Assert.AreEqual((pose, false), (hero.Pose, hero.LyingDown), "he stays on the frame and takes orders");
        var picked = world.Ai.TimedFidget(new(world.HeroCell.X - 5, world.HeroCell.Y - 5, world.HeroCell.X + 5, world.HeroCell.Y + 5), new AreaTimedFidget());
        Assert.IsFalse(picked.Candidates.Contains(AiSchedulerRules.Pc), "0x4303D0 asks for the standing art");
        Assert.AreEqual(HeroRequestOutcome.Done, scene.Walk(scene.Far));
        var rose = 0;
        scene.Until(() => !hero.Lying, 200, "the order got the hero up", () =>
        {
            if (hero.Pose is { Action: ActorDiagnosticAction.GetUp }) rose++;
            if (hero.Lying) Assert.AreEqual(scene.Home, world.HeroCell, "no step before he stands");
        });
        Assert.IsTrue(rose > 1, $"the get-up played over {rose} frames");
        scene.Until(() => world.HeroCell == scene.Far, 600, "and the walk went on to its goal");
    }

    /// <summary>A round of the hero in combat mode with hostile creatures two tiles away.</summary>
    private static (QuestWorld World, AreaHeroCombatHost Combat, AreaHeroKnockdownHost Hero, CellCoord At) OpenRound(string root, RuleMode mode, int foes = 1)
    {
        var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: new Arcanum.Data.Area.AreaSectorCoordinate(1384, 239));
        var combat = world.StartRound();
        var hero = world.StartKnockdown();
        world.StartAi();
        world.Frames(2);
        var (session, at) = (world.Session, world.HeroCell);
        session.SelectRules(mode);
        var cells = new[] { new CellCoord(at.X + 2, at.Y), new(at.X - 2, at.Y), new(at.X, at.Y + 2), new(at.X, at.Y - 2) }
            .Where(c => world.Steps.Terrain(new(c.X, c.Y))?.Disposition == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open).Take(foes).ToArray();
        var made = 0;
        foreach (var prototype in world.WorldData.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Select(group => group.Prototype).Distinct())
        {
            while (made < cells.Length && session.CreateObject(session.Version, SessionCreatedKind.Critter, prototype, new(world.MapNumber), cells[made]).Object is { } critter)
            {
                world.SyncCreatedCritters();
                if (!world.Ai.HostileToHero(critter.Entity)) { session.DestroyCreatedObject(session.Version, critter.Entity); break; }
                made++;
            }
            if (made == cells.Length) break;
        }
        Assert.IsTrue(made > 0 && made == cells.Length, "the hostile creatures");
        combat.ToggleTurnBased();
        combat.ToggleCombatMode();
        return (world, combat, hero, at);
    }

    /// <summary>Ledger R6878-1 to R6878-3 (0x42E590): a conscious hero felled on a creature's subturn that is still on 200 ms after his fall stands at once and unpaid in Original; in Steamwoven he lies until his own subturn, pays 5 action points and gets up.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_hero_felled_on_anothers_subturn_stands_at_once_in_Original_and_gets_up_on_his_own_in_Steamwoven(RuleMode mode)
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat, hero, _) = OpenRound(root, mode, foes: 4);
        using var opened = world;
        var session = world.Session;
        var (tried, full) = (0, 0);
        for (var i = 0; i < 6000 && tried < 20; i++)
        {
            world.Frames(1);
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { HitPoints = 1000, Fatigue = 1000 });
            if (session.QueryCombatRound() is not { } round) continue;
            if (round.Actor.IsHero) { full = Math.Max(full, round.ActionPoints); if (combat.HeroIdle && !hero.Lying) combat.EndSubturn(); continue; }
            // The points of a whole subturn of his are known first.
            if (hero.Lying || full == 0) continue;
            tried++;
            session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Knockdown });
            for (var j = 0; j < 200 && hero.Stage != AreaKnockdownStage.Down; j++) world.Frames(1);
            Assert.AreEqual(AreaKnockdownStage.Down, hero.Stage);
            var (points, own) = (0, false);
            for (var j = 0; j < 2000 && hero.Stage == AreaKnockdownStage.Down; j++)
            {
                (points, own) = (session.QueryCombatRound()?.ActionPoints ?? 0, session.QueryCombatRound() is { Actor.IsHero: true });
                world.Frames(1);
            }
            var after = session.QueryCombatRound();
            Assert.IsNotNull(after, "the round is still on");
            if (hero.Stage == AreaKnockdownStage.Standing)
            {
                Assert.AreEqual((RuleMode.Original, false, false), (mode, own, after.Actor.IsHero), "he stands at once on another's subturn, in Original only");
                return;
            }
            Assert.IsTrue(after.Actor.IsHero, "a get-up that plays is his own subturn's");
            // A get-up that starts in the frame of the subturn's start is paid from the whole of its points.
            Assert.AreEqual((own ? points : full) - 5, after.ActionPoints, "and is paid");
            if (mode == RuleMode.Steamwoven) return;
        }
        Assert.Fail($"no creature's subturn outlasted the hero's fall in {tried} tries");
    }

    /// <summary>Ledger R6878-1 to R6878-3 (0x42E460, 0x42E590, 0x42B090) in real time: the get-up of a conscious hero comes 200 ms after his fall in Original, and paralysed by then he stands at once with no get-up; in Steamwoven he gets up
    /// at once, and paralysed he lies until he can act.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void In_real_time_a_felled_hero_waits_and_a_paralysed_one_stands_at_once_in_Original_only(RuleMode mode, bool paralysed)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, hero, session) = (scene.World, scene.Hero, scene.Session);
        void Paralyse(bool on) => session.WriteObjectFlag(session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, on);
        session.SelectRules(mode);
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Knockdown });
        scene.Until(() => hero.Stage == AreaKnockdownStage.Falling, 20, "the fall");
        if (paralysed) { Paralyse(true); Assert.IsTrue(scene.Life is { IsActive: false, IsUnconscious: false }, "the hero is paralysed in his fall"); }
        scene.Until(() => hero.Stage == AreaKnockdownStage.Down, 200, "the fall's end");
        var frames = 0;
        for (; frames < 60 && hero.Stage == AreaKnockdownStage.Down; frames++) world.Frames(1);
        Assert.AreEqual((mode, paralysed) switch
        {
            // A frame is 50 ms.
            (RuleMode.Original, true) => (AreaKnockdownStage.Standing, 4),
            (RuleMode.Original, false) => (AreaKnockdownStage.GettingUp, 4),
            (_, true) => (AreaKnockdownStage.Down, 60),
            _ => (AreaKnockdownStage.GettingUp, 1),
        }, (hero.Stage, frames));
        if (paralysed) Paralyse(false);
        scene.Until(() => !hero.Lying && scene.Runs.DownRun is null, 200, "the hero stands");
    }

    /// <summary>Ledger R6881-1, R6881-2 (GT36, GT37 e): a stun that finds the hero in the fall of a conscious knock-down is lost at once in Original, and he stands with no get-up; in the 200 ms after the fall he stands at once and the stun plays. In Steamwoven it lasts its plays while he lies, and he gets up after it.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void A_stun_on_a_hero_in_his_fall_is_lost_at_once_in_Original_only(RuleMode mode, bool falling)
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, hero, session) = (scene.World, scene.Hero, scene.Session);
        session.SelectRules(mode);
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Knockdown });
        if (falling) scene.Until(() => hero is { Stage: AreaKnockdownStage.Falling, Pose.Frame: > 1 }, 100, "the middle of the fall");
        else
        {
            scene.Until(() => hero.Stage == AreaKnockdownStage.Down, 200, "the fall's end");
            // The last frame of the 200 ms: the stun interrupts the get-up's goal.
            if (mode == RuleMode.Original) world.Frames(3);
        }
        Assert.AreEqual(falling ? AreaKnockdownStage.Falling : AreaKnockdownStage.Down, hero.Stage);
        var hit = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.IsTrue(hit.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true && scene.Runs.StunRun is not null, $"the stun landed: {hit.Disposition} {hit.Failure}");
        var plays = scene.Runs.StunRun!.Bottom.Count;
        var (frames, rose, lay) = (0, false, 0);
        scene.Until(() => scene.Runs.StunRun is null, 2000, "the stun's end", () => { frames++; if (hero.Lying) lay++; rose |= scene.Runs.StunRun is not null && hero.Stage == AreaKnockdownStage.GettingUp; });
        world.Frames(1);
        Assert.IsTrue(!rose && scene.Life.IsActive, $"no get-up while he is stunned, and he can act after it: {scene.Life}");
        if (mode == RuleMode.Original)
        {
            Assert.IsTrue(lay <= 2, $"he stands at once: {lay} frames");
            if (falling) Assert.IsTrue(frames <= 2, $"the stun is lost at once: {frames} frames of {plays} plays");
            else StunLasts();
            Assert.AreEqual((AreaKnockdownStage.Standing, false), (hero.Stage, hero.LyingDown), "he stands, with no animation");
            Assert.IsNull(hero.Pose);
            return;
        }
        StunLasts();
        scene.Until(() => hero.Stage == AreaKnockdownStage.GettingUp, 3, "the get-up after the stun");
        scene.Until(() => !hero.Lying, 200, "the hero stands");

        void StunLasts()
        {
            var art = scene.World.HeroProfile.StunArt.Resource;
            var constitution = session.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Constitution);
            Assert.IsTrue(frames >= StunFrames(constitution, art.FramesPerGroup, art.RawFramesPerSecond), $"the stun lasts its {plays} plays: {frames} frames");
        }
    }

    /// <summary>Ledger R6875-3 (0x42E590, 0x423560): in a round the get-up of an order is paid; with too few points and no fatigue to pay with the order ends, the hero stands, and the round goes on.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(1, false)]
    [DataRow(50, true)]
    public void An_order_that_cannot_pay_the_get_up_ends_and_the_round_goes_on(int fatigue, bool rises)
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, combat, hero, at) = OpenRound(root, RuleMode.Original);
        using var opened = world;
        var session = world.Session;
        for (var i = 0; i < 2000 && session.QueryCombatRound() is not { Actor.IsHero: true }; i++) world.Frames(1);
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Knockdown });
        for (var i = 0; i < 100 && hero is not { Stage: AreaKnockdownStage.Falling, Pose.Frame: > 1 }; i++) world.Frames(1);
        Assert.IsTrue(hero.InterruptForSheet() && hero.FallCut && session.QueryCombatRound() is { Actor.IsHero: true }, "the sheet cut the fall on his own subturn");
        world.Actions.Runs.Interrupt(AreaAiHost.SheetInterruptLevel, "sheet");
        session.ConsumeActionPoints(session.Version, SessionCombatant.Hero, session.QueryCombatRound()!.ActionPoints - 3, world.RoundWorldOrNull()!);
        Assert.AreEqual(3, session.QueryCombatRound()!.ActionPoints);
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = Math.Max(0, session.QueryHeroLife()!.Status.Fatigue - fatigue) });
        Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(at.X - 6, at.Y)), false)).Outcome);
        var turn = session.QueryCombatRound()!.Turn;
        var (rose, i2) = (false, 0);
        for (; i2 < 1500 && session.QueryCombatRound() is { } round && round.Turn < turn + 3; i2++)
        {
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { HitPoints = 1000 });
            world.Frames(1);
            rose |= hero.Stage == AreaKnockdownStage.GettingUp;
            if (session.QueryCombatRound() is { Actor.IsHero: true } && combat.HeroIdle) combat.EndSubturn();
        }
        Assert.IsTrue(i2 < 1500 && !hero.FallCut, $"the round goes on: {session.QueryCombatRound()?.Turn} after {turn}, {hero.Stage}");
        Assert.AreEqual(rises, rose, "only a paid get-up plays");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_stun_interrupts_the_walk_a_played_stun_lasts_its_animation_and_a_knock_down_drops_a_conscious_hero()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (world, hero) = (scene.World, scene.Hero);

        scene.Walking();
        var stunned = scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.IsTrue(stunned.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true, $"the stun landed: {stunned.Disposition} {stunned.Failure}");
        world.Frames(1);
        Assert.IsTrue(scene.Runs.StunRun is not null && scene.Runs.WalkRun is null, "the stun goal interrupted the walk");
        Assert.IsFalse(scene.Life.IsActive, "the stunned hero cannot act while the goal runs");
        scene.Runs.LoseAll("cut");
        Assert.IsTrue(scene.Runs.StunRun is null && scene.Life.IsActive, "the cut stun goal's end node cleared the bit");

        world.Frames(4);
        StunPlays(scene);

        var npcs = scene.Session.QueryMapInventory(new SessionMapId(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && scene.Session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Combat: world.Combat.Build(scene.Session, world.MapNumber, h.Entity).Combat))
            .Where(c => c.Combat is not null && scene.Session.QueryLife(c.Combat.Target).View?.Status is { IsDead: false, IsUnconscious: false, IsActive: true })
            // Near the hero (at most 25 tiles): a far NPC's AI tick interrupts its animations (0x4AD200), a stun among them, as in the original.
            .Select(c => (c.Entity, c.Combat, Distance: world.Ai.DistanceToPc(c.Entity)))
            .Where(c => c.Distance is >= 0 and <= 25).OrderBy(c => c.Distance).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        Assert.IsTrue(npcs.Length > 0, "a living NPC with combat values within 25 tiles of the hero");
        NpcStunLasts(scene, npcs[0].Entity, npcs[0].Combat!);

        scene.Walking();
        var crit = scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Knockdown, HitPoints = 1 });
        Assert.IsTrue(crit.Outcome?.Events.HasFlag(LifeEvents.KnockedDown) == true, $"the knock-down landed: {crit.Disposition} {crit.Failure}");
        Assert.AreEqual(GoalType.KnockDown, scene.Runs.DownRun?.Bottom.Goal);
        Assert.IsNull(scene.Runs.WalkRun, "goal 62 interrupted the walk");
        var crumpled = false; var stood = false;
        scene.Until(() => stood && scene.Runs.DownRun is null, 600, "the conscious hero fell and got up", () =>
        {
            crumpled |= hero.Stage is AreaKnockdownStage.Falling or AreaKnockdownStage.Down;
            if (hero.Stage == AreaKnockdownStage.Falling) Assert.AreEqual(GoalType.KnockDown, scene.Runs.DownRun?.Bottom.Goal, "goal 62 lives while the fall plays");
            stood |= crumpled && hero.Stage == AreaKnockdownStage.Standing;
        });
        Assert.IsTrue(!hero.Lying && scene.Life.IsActive);
    }

    [TestMethod, TestCategory("RealData")]
    public void A_killed_hero_plays_the_dying_animation_its_blow_names_and_a_lying_one_keeps_its_fall()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        Deaths(scene);
    }

    [TestMethod, TestCategory("RealData")]
    public void A_hero_in_a_monster_body_plays_its_stun_and_deaths_with_that_bodys_arts()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var found = 0;
        // Species of the first of a few candidates whose installed ARTs include the stunned one.
        foreach (var species in new[] { 4, 1, 3, 20, 25, 26 })
        {
            try { scene.World.StartKnockdown(HeroBody.Monster(species, 0)); }
            catch (TerrainViewerException) { continue; }
            var profile = scene.World.HeroProfile;
            if (profile.Stunned is null || profile.FallDown is null) continue;
            found = species;
            break;
        }
        Assert.AreNotEqual(0, found, "a monster body with the stunned ART was found among the candidates");
        scene.World.Frames(10);
        StunPlays(scene);
        Deaths(scene);
    }

    /// <summary>ARC-COMBAT-5562 (AC2): the hero in Body of Air (species 28, palette 1) in and out of combat mode is stunned with that body's own stunned ART, which is over 1 MiB.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_hero_in_Body_of_Air_plays_its_stun_with_that_bodys_own_art()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        foreach (var weapon in new[] { 0, 1 })
        {
            scene.World.StartKnockdown(HeroBody.Monster(28, 1, weapon));
            Assert.IsNotNull(scene.World.HeroProfile.Stunned, $"weapon {weapon}: the air elemental's stunned ART is read");
            scene.World.Frames(10);
            StunPlays(scene);
        }
    }

    /// <summary>ARC-COMBAT-5605 (AC2): a lizard man (species 12) has no stunned ART: its stun plays its own stand, frame by frame, and lasts its countdown.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_lizard_man_with_no_stunned_art_plays_its_stand_for_the_whole_stun()
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, new(75645, 101209));
        using var scene = new Scene(world, world.StartKnockdown(), world.HeroCell, world.HeroCell);
        world.StartAi();
        world.Frames(1);
        var lizards = scene.Session.QueryMapInventory(new SessionMapId(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && world.Map.TryGetRow(h.Entity, out var row) && row.PrototypeNumber == 28475)
            .Select(h => (h.Entity, Distance: world.Ai.DistanceToPc(h.Entity))).Where(c => c.Distance is >= 0 and <= 25).OrderBy(c => c.Distance).ToArray();
        Assert.IsTrue(lizards.Length > 0, "a living lizard man within 25 tiles of the hero");
        var npc = lizards[0].Entity;
        Assert.AreEqual(world.FidgetStandClip(npc), world.Ai.Clip(npc, AreaFallenPoses.Stunned), "the stun's clip is the stand's");
        Assert.AreEqual(15, world.Ai.Clip(npc, AreaFallenPoses.Stunned)?.Frames, "the lizard man's stand");
        NpcStunLasts(scene, npc, world.Combat.Build(scene.Session, world.MapNumber, npc).Combat!);
    }

    /// <summary>ARC-COMBAT-5605 (AC2): the same for the hero in that body.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_hero_in_a_body_with_no_stunned_art_plays_its_stand_for_the_whole_stun()
    {
        using var scene = Open();
        if (scene is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        scene.World.StartKnockdown(HeroBody.Monster(12, 0));
        var profile = scene.World.HeroProfile;
        Assert.IsNull(profile.Stunned);
        Assert.AreEqual((ActorDiagnosticAction.Idle, profile.Idle), profile.StunArt);
        scene.World.Frames(10);
        StunPlays(scene);
    }

    /// <summary>
    /// ARC-COMBAT-5673 (AC1, AC2): a companion carried to a map that is not its home is stunned for its countdown, falls, gets up and dies with its body's own ARTs, read through its home map's body (the shown map has no
    /// row for it), as on its home map.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void A_companion_away_from_its_home_map_plays_its_stun_fall_get_up_and_death_with_its_own_arts()
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var start = QuestWorld.Open(root, Map, Start);
        start.StartKnockdown();
        // A follower without a dialog: a speaker's own heartbeat conversation interrupts its stun, as a talk does.
        var entity = start.JoinLedNpc("") ?? throw new AssertFailedException("the Crash Site has an NPC without a dialog to lead");
        start.StartAi();
        start.Frames(1);
        int[] animations = [AreaFallenPoses.Stunned, AreaFallenPoses.FallDown, AreaFallenPoses.GetUp, AreaFallenPoses.Decapitation, AreaFallenPoses.BlownOutChunk, AreaFallenPoses.SeveredLeg];
        var atHome = animations.Select(a => start.Ai.Clip(entity, a)).ToArray();
        Assert.IsTrue(atHome.All(c => c is { Frames: > 1, FramesPerSecond: > 0 }), "its ARTs read at home: " + string.Join(", ", atHome));
        var homeMap = start.MapNumber;

        var world = QuestScenarioMapChangeRealDataTests.UseExit(start, site => site.DestinationRuntime != homeMap) ?? throw new AssertFailedException("the Crash Site window has an exit");
        using var scene = new Scene(world, world.StartKnockdown(), world.HeroCell, world.HeroCell);
        world.StartAi();
        world.Frames(1);
        Assert.IsFalse(world.Map.TryGetRow(entity, out _), "the shown map has no row for the companion");
        var combat = world.Combat.Build(scene.Session, entity).Combat!;
        CollectionAssert.AreEqual(atHome, animations.Select(a => world.Ai.Clip(entity, a)).ToArray(), "the ARTs of its body time it here as at home");
        NpcStunLasts(scene, entity, combat);

        // Knocked out: the fall and, once the fatigue is back, the get-up; then the death. Each shows more than its first and last frame and lasts its ART.
        GoalRun? Lying() => scene.Session.QueryGoals().RunsOf(entity).FirstOrDefault();
        void Plays(int animation, AiAnimationClip clip, string what)
        {
            var drawn = new HashSet<int>(); var frames = 0;
            scene.Until(() => drawn.Contains(clip.Frames - 1), 600, $"{what} plays to its last frame (run {Lying()?.Bottom.Goal}, art {world.Ai.ArtOf(entity)}, drawn {string.Join(' ', drawn)})", () =>
            {
                if (world.Ai.ArtOf(entity) is not { } art || art.Animation != animation) return;
                frames++; drawn.Add(art.Frame);
            });
            var least = (clip.Frames - 1) * (1000 / clip.FramesPerSecond) / 50;
            Assert.IsTrue(drawn.Count > 2 && frames >= least - 2 && frames <= least + clip.Frames + 2, $"{what} at its ART's rate: {frames} frames for {clip.Frames}f@{clip.FramesPerSecond}, about {least}");
        }
        var down = scene.Session.ApplyDamage(scene.Session.Version, combat.Target, new LifeDamage { Fatigue = 1000 });
        Assert.AreEqual(GameSessionDisposition.Changed, down.Disposition, $"the knock-out landed: {down.Failure}");
        Plays(AreaFallenPoses.FallDown, atHome[1]!.Value, "the fall");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, scene.Session.Heal(scene.Session.Version, combat.Target, new LifeHeal { Fatigue = 1000 }).Disposition);
        Plays(AreaFallenPoses.GetUp, atHome[2]!.Value, "the get-up");
        scene.Until(() => world.Ai.ArtOf(entity) is null, 200, "the companion stands");
        var killed = scene.Session.ApplyDamage(scene.Session.Version, combat.Target, new LifeDamage { HitPoints = 1000 });
        Assert.IsTrue(killed.Outcome?.Events.HasFlag(LifeEvents.Died) == true, $"the kill landed: {killed.Disposition} {killed.Failure}");
        world.Frames(1);
        var dying = world.Ai.ArtOf(entity)?.Animation ?? AreaFallenPoses.FallDown;
        Plays(dying, atHome[Array.IndexOf(animations, dying)]!.Value, "the dying animation");
    }

    /// <summary>ARC-COMBAT-5673 (AC1): a follower whose body has no stunned ART, in a far window of the main map that has no row for it, plays its stand for the countdown.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_companion_with_no_stunned_art_away_from_its_window_plays_its_stand_for_the_whole_stun()
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var start = QuestWorld.Open(root, Map, new(75645, 101209));
        var lizard = start.Session.QueryMapInventory(new SessionMapId(start.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead).Select(h => start.Map.TryGetRow(h.Entity, out var row) ? row : null)
            .Where(row => row is { PrototypeNumber: 28475, WorldX: not null, WorldY: not null })
            .OrderBy(row => Math.Max(Math.Abs(row!.WorldX!.Value - start.HeroCell.X), Math.Abs(row.WorldY!.Value - start.HeroCell.Y))).First()!;
        var at = new CellCoord(checked((int)lizard.WorldX!.Value), checked((int)lizard.WorldY!.Value));
        Assert.IsTrue(new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1) }.Any(d => start.Actions.Place(new(at.X + d.Item1, at.Y + d.Item2))), "the hero stands beside the lizard man");
        // It is switched off in the map data, so the follow smoke's join passes it by: it joins by itself.
        var entity = AreaConversationState.EntityId(lizard);
        Assert.AreEqual(GameSessionDisposition.Changed, start.Session.ForceJoinParty(start.Session.Version, entity).Disposition, "the lizard man joined");
        start.BindFollowers();
        var data = start.WorldData;
        var map = start.OpenWorldMap();
        var here = WorldTravelGeometry.Location(map.Position, data.Width);
        var target = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default)
            .OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).Last();
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Teleport(target, out var landing), "Teleport on the area");
        start.CloseWorldMap();
        var world = start.Land(landing, debugTeleport: true);
        using var scene = new Scene(world, world.StartKnockdown(), world.HeroCell, world.HeroCell);
        world.StartAi();
        world.Frames(1);
        Assert.IsFalse(world.Map.TryGetRow(entity, out _), "the shown window has no row for the companion");
        var clip = world.Ai.Clip(entity, AreaFallenPoses.Stunned);
        Assert.IsTrue(clip is { Frames: 15 } && clip == world.FidgetStandClip(entity), $"the stun's clip is the lizard man's stand: {clip}");
        NpcStunLasts(scene, entity, world.Combat.Build(scene.Session, entity).Combat!);
    }

    private static void StunPlays(Scene scene)
    {
        var (world, hero, profile) = (scene.World, scene.Hero, scene.World.HeroProfile);
        var lands = scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.IsTrue(lands.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true && scene.Runs.StunRun is not null, $"the stun started its goal: {lands.Disposition} {lands.Failure}");
        var plays = scene.Runs.StunRun!.Bottom.Count;
        var constitution = scene.Session.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Constitution);
        var drawn = new HashSet<int>(); var frames = 0;
        var (action, art) = profile.StunArt;
        var limit = 100 + Math.Max(plays, 1) * (art.FramesPerGroup + 1) * (8000 / (Math.Max(art.RawFramesPerSecond, 1) * 50) + 1);
        scene.Until(() => scene.Runs.StunRun is null, limit, "the played stun ends", () =>
        {
            frames++;
            if (hero.Pose is { } pose && pose.Action == action) drawn.Add(pose.Frame);
            if (scene.Runs.StunRun is not null) Assert.IsFalse(scene.Life.IsActive, "the stunned hero cannot act while its goal plays");
        });
        var minimum = StunFrames(constitution, art.FramesPerGroup, art.RawFramesPerSecond);
        Assert.IsTrue(drawn.Count > 1 && frames >= minimum, $"the stun lasted its plays: {frames} frames, at least {minimum} (constitution {constitution}, {plays} plays, {art.FramesPerGroup}f@{art.RawFramesPerSecond}, drawn {drawn.Count})");
        world.Frames(1);
        Assert.IsTrue(scene.Runs.StunRun is null && scene.Life.IsActive && hero.Pose is null, $"the stun ended: the bit is clear and the hero stands (pose {hero.Pose})");
    }

    private static void NpcStunLasts(Scene scene, string npc, SessionCritterCombat combat)
    {
        var world = scene.World;
        var lands = scene.Session.ApplyDamage(scene.Session.Version, combat.Target, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.IsTrue(lands.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true, $"the NPC's stun landed: {lands.Disposition} {lands.Failure}");
        GoalRun? Stun() => scene.Session.QueryGoals().RunsOf(npc).FirstOrDefault(r => r.Bottom.Goal == GoalType.AnimateStunned);
        var clip = world.Ai.Clip(npc, AreaFallenPoses.Stunned);
        Assert.IsNotNull(Stun(), "the NPC's stun started its goal");
        var constitution = combat.Target.Facts!.Constitution;
        var drawn = new HashSet<int>(); var frames = 0;
        var limit = 100 + 10 * ((clip?.Frames ?? 0) + 1) * (8000 / (Math.Max(clip?.FramesPerSecond ?? 0, 1) * 50) + 1);
        scene.Until(() => Stun() is null, limit, "the NPC's stun ends", () =>
        {
            frames++;
            if (world.Ai.ArtOf(npc) is { Animation: AreaFallenPoses.Stunned } art) drawn.Add(art.Frame);
        });
        if (clip is { } stun)
        {
            var minimum = StunFrames(constitution, stun.Frames, stun.FramesPerSecond);
            Assert.IsTrue(drawn.Count > 1 && frames >= minimum, $"the NPC's stun lasted its plays: {frames} frames, at least {minimum} (constitution {constitution}, {stun.Frames}f@{stun.FramesPerSecond}, drawn {drawn.Count})");
        }
        else Assert.Fail("an NPC's stun has a clip: its stunned ART or its stand");
        world.Frames(1);
        Assert.IsTrue(scene.Session.QueryLife(combat.Target).View?.Status.IsActive != false && world.Ai.ArtOf(npc) is null, "the NPC's stun ended: its bit is clear and it shows its standing art");
    }

    private static void Deaths(Scene scene)
    {
        var (world, hero, profile) = (scene.World, scene.Hero, scene.World.HeroProfile);
        Assert.IsNotNull(profile.FallDown);
        foreach (var (blow, location, expected) in new (string, HitLocation?, DeathAnimation)[] {
            ("head", HitLocation.Head, DeathAnimation.Head), ("torso", HitLocation.Torso, DeathAnimation.Body), ("leg", HitLocation.Leg, DeathAnimation.Leg), ("kill", null, DeathAnimation.Plain) })
        {
            Assert.IsTrue(!hero.Lying && scene.Life.IsActive && scene.Runs.DownRun is null, $"the hero stands before the {blow}");
            var slain = location is { } where ? scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 1000, Location = where })
                : scene.Session.Kill(scene.Session.Version, SessionLifeTarget.Hero);
            Assert.IsTrue(slain.Outcome is { } outcome && outcome.Events.HasFlag(LifeEvents.Died) && outcome.Death == expected, $"the {blow} killed the hero with {expected}: {slain.Disposition} {slain.Failure}");
            var named = Arcanum.Simulation.Ai.AiExecutorRules.DyingAnimationOf(expected);
            Assert.IsTrue(scene.Runs.DownRun?.Bottom is { Goal: GoalType.Dying } dying && dying.Animation == named, $"goal 31 names animation {named} after the {blow}: {scene.Runs.DownRun?.Bottom}");
            var wanted = profile.DyingArt(DyingAnimationRules.Chosen(named, false))!.Value;
            var drawn = new HashSet<int>(); var wrong = ""; var frames = 0;
            void Look()
            {
                frames++;
                if (hero.Pose is not { Action: var action, Frame: var frame } || action is not (ActorDiagnosticAction.FallDown or ActorDiagnosticAction.Decapitation or ActorDiagnosticAction.BlownOutChunk or ActorDiagnosticAction.SeveredLeg)) return;
                if (action == wanted.Action) drawn.Add(frame); else wrong = action.ToString();
            }
            for (var i = 0; i < 3; i++) { world.Frames(1); Look(); }
            scene.Until(() => scene.Runs.DownRun is null, 900, $"goal 31 of the {blow} ends", Look);
            Assert.IsTrue(drawn.Count > 1 && wrong.Length == 0, $"the {blow} drew {wanted.Action} over {frames} frames, {drawn.Count} distinct (another action drawn: '{wrong}')");
            world.Frames(1);
            Assert.AreEqual((wanted.Action, wanted.Resource.FramesPerGroup - 1), (hero.Pose!.Value.Action, hero.Pose.Value.Frame), $"the hero lies on the last frame of {wanted.Action}");
            scene.Stand();
        }
        // A hero raised in the middle of its death stands, and its dying goal, which waited for the fall, ends (ledger R6321-1).
        scene.Session.Kill(scene.Session.Version, SessionLifeTarget.Hero);
        scene.Until(() => hero is { Stage: AreaKnockdownStage.Falling, Pose.Frame: > 0 }, 100, "the hero is in the middle of its death");
        Assert.AreEqual(GoalType.Dying, scene.Runs.DownRun?.Bottom.Goal);
        scene.Stand();
        // A hero killed at a middle frame of its fall lies on the fall's last frame at once and the dying goal ends there (0x42FFE0, ledger R5781-1), whatever the blow names; unconscious or only knocked down.
        var last = profile.FallDown.FramesPerGroup - 1;
        foreach (var knock in new[] { new LifeDamage { Fatigue = 1000 }, new LifeDamage { Effects = CriticalHitEffects.Knockdown, HitPoints = 1 } })
        {
            scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, knock);
            scene.Until(() => hero is { Stage: AreaKnockdownStage.Falling, Pose.Frame: > 0 }, 100, "the hero is in the middle of its fall");
            Assert.IsTrue(hero.Pose!.Value.Frame < last - 1, $"a middle frame: {hero.Pose.Value.Frame} of {last}");
            var headless = scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 1000, Location = HitLocation.Head });
            Assert.IsTrue(headless.Outcome is { Death: DeathAnimation.Head } && scene.Runs.DownRun?.Bottom is { Goal: GoalType.Dying, Count: 1 }, $"the head blow killed the falling hero: {scene.Runs.DownRun?.Bottom}");
            world.Frames(1);
            Assert.AreEqual((ActorDiagnosticAction.FallDown, last, AreaKnockdownStage.Down), (hero.Pose!.Value.Action, hero.Pose.Value.Frame, hero.Stage), "the next frame shows the fall's last frame");
            world.Frames(1);
            Assert.IsNull(scene.Runs.DownRun, "and the dying goal ends there");
            world.Frames(5);
            Assert.AreEqual((ActorDiagnosticAction.FallDown, last), (hero.Pose!.Value.Action, hero.Pose.Value.Frame), "no fall plays again");
            scene.Stand();
        }
        // A hero already knocked out lies in its fall and keeps it when killed (0x45D730): no bloody animation, the goal ends at once.
        scene.Session.ApplyDamage(scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = 1000 });
        Assert.IsTrue(scene.Life.IsUnconscious, "the knock-out landed");
        scene.Until(() => hero.Stage == AreaKnockdownStage.Down, 400, "the knocked-out hero lies");
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.Kill(scene.Session.Version, SessionLifeTarget.Hero).Disposition, "kill the lying hero");
        world.Frames(3);
        scene.Until(() => scene.Runs.DownRun is null, 60, "no dying goal stays");
        Assert.AreEqual((ActorDiagnosticAction.FallDown, AreaKnockdownStage.Down), (hero.Pose!.Value.Action, hero.Stage), "the lying hero keeps its fall when killed");
        scene.Stand();
    }
}
