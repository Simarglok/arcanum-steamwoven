using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4743 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the game state of the windowed smoke stage <c>fidget</c> (ARC-COMBAT-3979), headless. The hero walking in
/// combat mode keeps the mode on a right release and holds a fidget facing the pointer, and the next release leaves combat mode; the chain's event falls due within 4 s and lists; an NPC's picked
/// play runs to its last frame and ends; an NPC entering combat mode holds a fidget until it leaves; a Wine drinker hero plays the stunned art, survives a save and a load mid-play and asks its
/// fidget sound; an auto-animating critter's held run loops. The drawn stand frames and stunned pose stay in the windowed stage.
/// </summary>
[TestClass]
public sealed class QuestScenarioFidgetRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const string Pc = AiSchedulerRules.Pc;
    private const int WineBottle = 10113; // a food item whose one spell is the Wine record
    private static readonly CellCoord CrashSite = new(92958, 82592);
    private static readonly AreaSectorCoordinate AutoAnimatorSector = new(1695, 1317);

    private static bool Frames(QuestWorld world, int limit, Func<bool> done)
    {
        for (var frame = 0; frame < limit && !done(); frame++) world.Frames(1);
        return done();
    }

    private static bool UnderWine(QuestWorld world) => SpellRunRules.UnderInfluence(world.Session.QuerySpellRuns(), Pc, TimedFidgetRules.WineSpell);

    private static bool Running(QuestWorld world, string who) => world.Session.QueryGoals().RunsOf(who).Any(r => r.Bottom.Goal == GoalType.Fidget);

    private static bool Holders(QuestWorld world) => world.Ai.Scene.Npcs.Select(n => n.Entity).Append(Pc).Any(id => Running(world, id));

    private static bool PlaceBeside(QuestWorld world, CellCoord at) => new (int X, int Y)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }
        .Any(d => world.Chart.Contains(world.Chart.ToChart(new(at.X + d.X, at.Y + d.Y))) && world.Actions.Place(new(at.X + d.X, at.Y + d.Y)));

    // The hero 15..25 tiles from the cell.
    private static bool PlaceAway(QuestWorld world, CellCoord at) => new[] { 20, 25, 15 }.SelectMany(d => new (int X, int Y)[] { (d, 0), (-d, 0), (0, d), (0, -d), (d, d), (-d, -d) })
        .Any(d => world.Chart.Contains(world.Chart.ToChart(new(at.X + d.X, at.Y + d.Y))) && world.Actions.Place(new(at.X + d.X, at.Y + d.Y)));

    // The chain's own event path, asked until it picks a wanted critter (the runs it gives the others are ended again).
    private static AreaTimedFidgetResult? PickUntil(QuestWorld world, Func<string, bool> wanted, AreaFidgetCells? around = null)
    {
        var chain = new AreaTimedFidget();
        for (var i = 0; i < 80 && (around ?? world.TimedFidgetCells()) is { } cells; i++)
        {
            var result = world.Ai.TimedFidget(cells, chain);
            if (result.Picked is null) return null;
            if (result.Started && wanted(result.Picked)) return result;
            if (result.Started) world.Ai.InterruptForTalk(result.Picked);
        }
        return null;
    }

    private static string? Open(out QuestWorld? world)
    {
        world = null;
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) return null;
        world = QuestWorld.Open(root, Map, CrashSite);
        return root;
    }

    [TestMethod, TestCategory("RealData")]
    public void The_right_release_of_a_walking_hero_holds_a_fidget_and_the_next_leaves_combat_mode()
    {
        if (Open(out var opened) is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = opened!;
        world.StartFidget();
        world.StartAi();
        world.Frames(10);
        var session = world.Session;
        bool Holds() => session.QueryGoals().MainRunOf(Pc) is { Bottom.Goal: GoalType.Fidget };
        string State() => $"combat={session.QueryCombatMode(SessionCombatant.Hero)} runs={string.Join(",", session.QueryGoals().RunsOf(Pc).Select(r => r.Bottom.Goal))} art={world.Ai.ArtOf(Pc)}";
        CellCoord Cell() => ((AreaGridSession)world.Hero.Session!).State.CommittedCell;
        bool Settled() => ((AreaGridSession)world.Hero.Session!).State.Phase == MovementPhase.Settled;

        world.ToggleCombatMode();
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Hero), "the hero entered combat mode");
        world.Frames(2);
        Assert.IsTrue(Holds(), "the entry gave the hero a held fidget: " + State());

        var from = Cell();
        var walking = false;
        foreach (var (dx, dy) in new[] { (6, 0), (-6, 0), (0, 6), (0, -6) })
        {
            if (world.Actions.Requests.Apply(new WalkRequest(new(from.X + dx, from.Y + dy), false)).Outcome != HeroRequestOutcome.Done) continue;
            Frames(world, 20, () => !Settled() && !Holds());
            if (walking = !Settled()) break;
        }
        Assert.IsTrue(walking && !Holds(), "the hero walks in combat mode and holds no fidget: " + State());
        var at = Cell();
        var pointer = new CellCoord(at.X + 2, at.Y - 9);
        var rotation = LineOfFireRules.Rotation(at, pointer);
        var target = world.Chart.ToWorld(pointer);
        var tile = new CellCoord(checked((int)target.X), checked((int)target.Y));
        world.RightRelease(tile);
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Hero), "a walking hero keeps its combat mode");
        Assert.IsTrue(Holds(), "the release left the hero holding a fidget run: " + State());
        Assert.IsTrue(world.Actions.Runs.TurnRun is null && !world.Actions.Adapter.Turning, "no goal 53 over the fidget");
        Frames(world, 100, Settled);
        world.Frames(2);
        Assert.IsTrue(Settled() && Holds() && world.Hero.StandingFacing == rotation, $"the standing hero holds the fidget and faces the pointer (facing {world.Hero.StandingFacing}, wanted {rotation})");
        var seen = new SortedSet<int>();
        for (var i = 0; i < 60 && seen.Count < 4; i++)
        {
            seen.Add(world.Ai.ArtOf(Pc)?.Frame ?? 0);
            Assert.AreEqual(rotation, world.Hero.StandingFacing, "the playing fidget keeps the facing");
            world.Frames(1);
        }
        Assert.IsTrue(seen.Count > 1, "the held fidget played after the release: " + string.Join(",", seen));

        world.RightRelease(tile);
        Assert.IsTrue(!session.QueryCombatMode(SessionCombatant.Hero) && !Holds(), "the release over the held fidget left combat mode and holds none: " + State());
        var events = world.TimedFidgets.Count;
        world.Frames(2);
        Assert.IsTrue(!session.QueryCombatMode(SessionCombatant.Hero) && (!Holds() || world.TimedFidgets.Skip(events).Any(r => r.Picked == Pc)), "no held fidget came back after the release: " + State());
    }

    [TestMethod, TestCategory("RealData")]
    public void The_chain_falls_due_an_npc_plays_and_holds_in_combat_and_a_wine_drinker_hero_is_saved_mid_play()
    {
        if (Open(out var opened) is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = opened!;
        world.UseSpells();
        var chain = world.StartFidget();
        world.StartAi();
        world.Frames(10);

        // 1. The chain's own event: armed by the frames, due 4 s of real time (80 frames) later.
        Assert.IsTrue(Frames(world, 100, () => chain.Events > 0), "the chain's event fell due");
        Assert.IsTrue(chain.Listed > 0 && world.TimedFidgets.Count > 0, $"and listed (events {chain.Events}, ended {chain.Ended})");
        Frames(world, 200, () => !Holders(world));

        // 2. An NPC's play: a living critter whose stand art animates, listed by a view over it. The hero stands some way off: nearer, the monsters attack before the play is over; 30 tiles off,
        // the play never begins (ATB14).
        var host = world.Ai;
        var animated = host.Scene.Npcs.Where(n => !world.Session.QueryNpcDead(n.Entity) && n.Row.WorldX is not null && world.FidgetStandClip(n.Entity) is { Frames: > 2 })
            .OrderBy(n => n.Entity, StringComparer.Ordinal).ToArray();
        string? player = null;
        foreach (var near in animated)
        {
            var npc = near.Entity;
            if (world.Ai.Tile(npc) is not { } stands || !PlaceAway(world, stands) || PickUntil(world, id => id == npc, world.TimedFidgetCells(stands)) is null) continue;
            var clip = world.FidgetStandClip(npc)!.Value;
            var shown = new SortedSet<int> { 0 };
            for (var i = 0; i < 300 && Running(world, npc); i++)
            {
                world.Frames(1);
                if (world.Ai.ArtOf(npc) is { Animation: TimedFidgetRules.StandAnimation } art) shown.Add(art.Frame);
            }
            Assert.IsTrue(!Running(world, npc) && world.Ai.ArtOf(npc) is null, "the play ended and the NPC stands again");
            if (shown.Max != clip.Frames - 1) continue;
            player = npc;
            break;
        }
        Assert.IsNotNull(player, $"a living critter with an animated stand art played it to the end ({animated.Length} on the window)");

        // ARC-COMBAT-4061: the same critter entering combat mode holds a fidget run at once, and leaving combat mode ends it.
        Frames(world, 200, () => world.Session.QueryGoals().RunsOf(player!).Length == 0);
        world.Ai.InterruptLowerAnimations(player!);
        Assert.AreEqual(true, world.Ai.EnterCombatMode(player!)?.InCombatMode, "the critter entered combat mode");
        Assert.IsTrue(Running(world, player!), "the entry gave it a held fidget run");
        world.Ai.LeaveCombatMode(player!);
        Assert.IsFalse(Running(world, player!), "leaving combat mode ended the held run");
        world.Frames(2);

        // 3. A hero who drank the Wine: the stunned art, saved and loaded mid-play (ARC-COMBAT-4099), and its sound (ARC-COMBAT-4060).
        Frames(world, 300, () => !Running(world, Pc));
        // ARC-DEV-4787: every component of the Wine record needs an item trigger, so a script's cast (no trigger) applies nothing and its run ends in the first frame.
        world.SpellCaster.CastByScript(null, TimedFidgetRules.WineSpell, SessionSpellCaster.Hero, free: true, unresistable: true);
        world.Frames(1);
        Assert.IsFalse(UnderWine(world), "a script's cast of the Wine spell leaves no run");
        // A drunk bottle casts it with the item-used trigger, and that run lasts.
        var bottle = world.Give(WineBottle);
        world.ItemAim.AskUse(bottle, Pc);
        world.Frames(100);
        Assert.IsTrue(UnderWine(world), $"the hero is still under the Wine run after 100 frames: {world.AimLive.LastUse}");
        Frames(world, 300, () => !Running(world, Pc));
        world.AiActs.Clear();
        var picked = PickUntil(world, id => id == Pc);
        Assert.IsTrue(picked is { UnderWine: true }, $"the hero was picked under the Wine run: {picked}");
        var knockdown = world.StartKnockdown();
        var stunned = new SortedSet<int>();
        var reloaded = false;
        for (var i = 0; i < 300 && Running(world, Pc); i++)
        {
            world.Frames(1);
            if (world.Ai.ArtOf(Pc) is { Animation: AiExecutorRules.StunAnimation } art && stunned.Add(art.Frame))
                Assert.AreEqual(ActorDiagnosticAction.Stunned, knockdown.Pose?.Action, "the hero's pose is the stunned one");
            if (reloaded || world.Ai.ArtOf(Pc) is not { Animation: AiExecutorRules.StunAnimation, Frame: >= 2 }) continue;
            var directory = Directory.CreateTempSubdirectory("quest-fidget-").FullName;
            try
            {
                var slot = world.QuickSave(directory);
                var saved = world.Session.QueryGoals().RunsOf(Pc).Single(r => r.Bottom.Goal == GoalType.Fidget);
                var before = world.Session;
                world.Load(slot);
                Assert.AreNotSame(before, world.Session, "the load opened a new session");
                var loaded = world.Session.QueryGoals().RunsOf(Pc).Single(r => r.Bottom.Goal == GoalType.Fidget);
                Assert.IsTrue(loaded.Handle == saved.Handle && loaded.Bottom.FrameIndex == saved.Bottom.FrameIndex, "the load restored the saved fidget run");
                world.StartAi();
                knockdown = world.StartKnockdown();
                world.Frames(1);
                Assert.IsTrue(world.Ai.ArtOf(Pc) is { Animation: AiExecutorRules.StunAnimation } shownArt && shownArt.Frame >= saved.Bottom.FrameIndex,
                    $"the loaded host shows the saved fidget's art ({world.Ai.ArtOf(Pc)}, saved frame {saved.Bottom.FrameIndex})");
                reloaded = true;
            }
            finally { Directory.Delete(directory, true); }
        }
        Assert.IsTrue(reloaded, "the hero's play was saved and loaded in its middle");
        Assert.IsTrue(!Running(world, Pc) && world.Ai.ArtOf(Pc) is null, "the hero's play ended and it stands again");
        Assert.IsTrue(stunned.Count > 2, "the hero's stunned frames showed: " + string.Join(",", stunned));
        Assert.IsTrue(world.AiActs.Any(a => a.Kind == AreaAiNoticeKind.FidgetSound && a.Npc == Pc), "the step leaving frame 1 asked for the hero's fidget sound");
        var hero = world.Session.QueryHero()!;
        var sounds = SessionSoundCues.Hero(hero, null);
        Assert.AreEqual(SoundCueRules.PcSoundBase(hero.Race, hero.Gender) + (int)CritterSoundAction.Fidget,
            SoundCueRules.Critter(CritterSoundAction.Fidget, SessionSoundCues.Critter(sounds), SessionSoundCues.LocalPc(sounds))?.Id, "its race and gender's cue");
        var ended = world.TimedFidgets.Count;
        world.Frames(4);
        Assert.IsTrue(world.StartKnockdown().Pose is null || world.TimedFidgets.Skip(ended).Any(r => r.Picked == Pc), "the hero stands again");
    }

    [TestMethod, TestCategory("RealData")]
    public void An_auto_animating_critter_holds_a_fidget_that_loops()
    {
        if (Open(out var opened) is null) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = opened!.MoveWindowToSector(Map, AutoAnimatorSector);
        world.StartFidget();
        world.StartAi();
        world.Frames(4);
        var found = world.Ai.Scene.Npcs.Where(n => world.Ai.AutoAnimates(n.Entity) && !world.Session.QueryNpcDead(n.Entity) && n.Row.WorldX is not null && world.FidgetStandClip(n.Entity) is { Frames: > 2 })
            .OrderBy(n => n.Entity, StringComparer.Ordinal).FirstOrDefault();
        Assert.IsNotNull(found, "the sector has an auto-animating critter with an animated stand art");
        Assert.IsTrue(PlaceBeside(world, new(checked((int)found!.Row.WorldX!.Value), checked((int)found.Row.WorldY!.Value))), "the hero stands beside it");
        world.Frames(4);
        var npc = found.Entity;
        GoalHandle? handle = null; int wraps = 0, last = 0;
        for (var i = 0; i < 400 && wraps < 2; i++)
        {
            var held = world.Session.QueryGoals().RunsOf(npc).FirstOrDefault(r => r.Bottom.Goal == GoalType.Fidget)?.Handle;
            if (held != handle) { handle = held; wraps = 0; last = 0; }
            world.Frames(1);
            var frame = world.Ai.ArtOf(npc)?.Frame ?? 0;
            if (frame < last) wraps++;
            last = frame;
        }
        Assert.IsTrue(handle is not null && wraps >= 2, $"the held run played its stand art over twice (wraps {wraps}, {world.Ai.TraceOf(npc)?.Step})");
    }
}
