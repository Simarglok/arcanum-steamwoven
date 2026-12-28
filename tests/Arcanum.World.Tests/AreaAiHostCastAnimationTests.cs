using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// A cast with a casting animation (goals 82 and 83, ledger R6284): the clip of the caster's own ART on its body and the release on its action frame, whatever ends or cuts it. Invented sectors, NPCs, spell and ART numbers, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostCastAnimationTests
{
    private const int Spell = 20, Animation = 14;

    // An invented harmful spell with a casting animation: a point of damage to its target, no save, any target.
    private static SessionSpellRecord Record() => SessionSpellRecords.Translate(new SpellRecord
    {
        Number = Spell, MinimumWillpower = 0, Cost = 1, MaintainCost = 0, MaintainPeriod = 0, DurationSeconds = 0, DurationStat = -1, DurationStatLevel = 0, DurationStatModifier = 1, DurationTriggerCount = 0,
        ResistStat = -1, ResistModifier = 0, Range = 99, IsTechnology = false, ChargesFromCells = false, SkipsBeginCost = false, Info = SpellInfo.Aggressive, Enabled = true, NoResist = true, NoReflect = true,
        CastingAnimation = Animation, Missile = -1, CasterEyeCandy = [-1, -1, -1, -1, -1], TargetEyeCandy = [-1, -1, -1, -1, -1], NoStack = 0, CancelsSpellFlags = 0, CancelsEnvironmentSpellFlags = 0,
        DisallowedCasterSpellFlags = 0, DisallowedTargetSpellFlags = 0, DisallowedTargetCritterFlags = 0, ItemTriggers = 0, AiPriorities = [-1, -1, -1, 5, -1, -1, -1, -1, -1, -1], AiDefensiveSecond = 0,
        LinesPresent = [true, true, false, false, false], KeysRead = [],
        Areas = [new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1), new(0, 0, 0, 0, -1)],
        Components = [new(SpellAction.Begin, SpellComponentType.Damage, new(0, 0, 0, 0, -1), 0, 0, new DamageData(0, 1, 1, 0))],
        HasDamage = true, SpellFlagsSet = 0, AreaLine = null, ComponentLines = [],
    });

    private sealed record Opened(AreaAiHostRebindTests.Fixture F, AreaAiHost Host) : IDisposable
    {
        public string Caster => F.A;
        public void Dispose() => F.Dispose();
        public GoalRun? Playing => Host.RunOf(Caster) is { Top.Goal: GoalType.AttemptSpellWithAnimation } run ? run : null;
    }

    // A (62,10) casts at B (63,10); the ART is of 6 frames, 10 a second.
    private static Opened Open(RuleMode mode = RuleMode.Steamwoven, bool missing = false, bool missile = false, int actionFrame = 4)
    {
        var f = AreaAiHostRebindTests.Open(changeB: row => row with { WorldX = 63, WorldY = 10 });
        f.Session.SelectRules(mode);
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        AreaAiHost? host = null;
        var map = new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => AreaAiHostRebindTests.HeroCell, () => null,
            placed: () => host?.Movers.All.ToDictionary(m => m.Key, m => ((long X, long Y)?)(m.Cell.X, m.Cell.Y)) ?? []);
        var caster = new SessionSpellCaster(f.Session, n => n == Spell ? Record() : null, map, new AreaEventWorld(() => f.Combat, () => null, ai: () => host));
        host = f.Build(f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(63, 10))]) with
        {
            Spells = () => caster, MissileArt = _ => missile,
            AttackArt = (_, wanted) => missing ? AreaAiAttackArt.NoFile(wanted) : new(wanted.Animation, 0, 0, 6, actionFrame, 10),
        });
        return new(f, host);
    }

    private static void Cast(Opened o)
    {
        var answer = o.Host.ScriptCast(o.Caster, o.F.B, Spell, free: true, unresistable: true);
        StringAssert.EndsWith(answer, "goal 82", answer);
    }

    private sealed record Watched(List<int> Frames, long? BeganMs, long? ReleasedMs, long? StoodMs, List<AreaAiNotice> Notices)
    {
        public int Count(AreaAiNoticeKind kind) => Notices.Count(n => n.Kind == kind);
    }

    // Steps the host by 10 ms until the cast's run is over: the frames shown, and when the clip began, the spell left and the body stood again.
    private static Watched Watch(Opened o, Action<long>? each = null)
    {
        var frames = new List<int>(); var notices = new List<AreaAiNotice>();
        long? began = null, released = null, stood = null;
        for (var step = 0; step < 400 && (step == 0 || o.Host.RunOf(o.Caster)?.Top.SpellRun is not null); step++)
        {
            o.Host.Frames().AdvanceHost(10);
            each?.Invoke(o.Host.NowMs);
            var drained = o.Host.DrainNotices().Where(n => n.Npc == o.Caster).ToArray();
            notices.AddRange(drained);
            if (drained.Any(n => n.Kind is AreaAiNoticeKind.Release or AreaAiNoticeKind.Missile)) released ??= o.Host.NowMs;
            if (o.Host.ActionPose(o.Caster, o.Host.NowMs) is { } pose)
            {
                Assert.AreEqual(Animation, pose.Play.Art.Animation);
                began ??= pose.Play.StartMs;
                if (frames.Count == 0 || frames[^1] != pose.Frame) frames.Add(pose.Frame);
            }
            else if (began is not null) stood ??= o.Host.NowMs;
        }
        Assert.IsNull(o.Host.RunOf(o.Caster)?.Top.SpellRun, "the cast's run is over");
        Assert.IsNull(o.Host.ActionPose(o.Caster, o.Host.NowMs), "and left no clip");
        return new(frames, began, released, stood, notices);
    }

    private static bool NoSpellRuns(Opened o) => Enumerable.Range(0, 16).All(slot => o.F.Session.QuerySpellRuns()[slot] is null);

    [TestMethod]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void The_spell_is_released_on_the_action_frame_of_the_casters_own_clip(RuleMode mode)
    {
        using var o = Open(mode);
        Cast(o);
        var seen = Watch(o);
        // The action frame goes on to the next one at once, so between two host frames the fifth stands in its place.
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 5 }, seen.Frames.Where(f => f != 4).ToArray(), string.Join(",", seen.Frames));
        Assert.AreEqual(300, seen.ReleasedMs!.Value - seen.BeganMs!.Value, 20);
        Assert.AreEqual(500, seen.StoodMs!.Value - seen.BeganMs.Value, 20, "a pause less than a throw's clip: the release takes none");
        Assert.AreEqual((1, 1, 1), (seen.Count(AreaAiNoticeKind.Cast), seen.Count(AreaAiNoticeKind.Release), seen.Count(AreaAiNoticeKind.CastEnd)));
        Assert.IsTrue(seen.Notices.Single(n => n.Kind == AreaAiNoticeKind.Release).Released);
        Assert.IsTrue(NoSpellRuns(o), "nothing keeps a slot");
    }

    [TestMethod]
    public void The_caster_keeps_its_turn_to_the_target_in_Steamwoven_and_loses_it_in_Original()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var o = Open(mode);
            var before = o.Host.FacingOf(o.Caster);
            Assert.AreNotEqual(NeighborDirection.XPlus, before, "setup: it looks elsewhere");
            Cast(o);
            var shown = new HashSet<NeighborDirection?>();
            Watch(o, _ => { if (o.Playing is { Top.Node: > 1 }) shown.Add(o.Host.FacingOf(o.Caster)); });
            var expected = mode == RuleMode.Original ? before : NeighborDirection.XPlus;
            CollectionAssert.AreEqual(new[] { expected }, shown.ToArray(), $"{mode}: during the clip");
            Assert.AreEqual(expected, o.Host.FacingOf(o.Caster), $"{mode}: and in the stand");
        }
    }

    [TestMethod]
    public void A_missile_leaves_on_the_action_frame_and_takes_a_pause()
    {
        using var o = Open(missile: true);
        Cast(o);
        var seen = Watch(o);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, seen.Frames);
        Assert.AreEqual((1, 0), (seen.Count(AreaAiNoticeKind.Missile), seen.Count(AreaAiNoticeKind.Release)));
        Assert.AreEqual(300, seen.ReleasedMs!.Value - seen.BeganMs!.Value, 20);
        Assert.AreEqual(600, seen.StoodMs!.Value - seen.BeganMs.Value, 20);
    }

    [TestMethod]
    public void A_body_without_the_art_releases_at_once_and_shows_nothing()
    {
        using var o = Open(missing: true);
        Cast(o);
        var from = o.Host.NowMs;
        var seen = Watch(o);
        Assert.AreEqual(0, seen.Frames.Count);
        Assert.IsTrue(seen.ReleasedMs - from <= 30, $"{seen.ReleasedMs - from}");
        Assert.IsTrue(seen.Notices.Single(n => n.Kind == AreaAiNoticeKind.Release).Released);
        Assert.IsTrue(NoSpellRuns(o));
    }

    [TestMethod]
    [DataRow(0), DataRow(6)]
    public void A_clip_that_never_comes_to_its_action_frame_plays_out_and_frees_the_spell(int actionFrame)
    {
        using var o = Open(actionFrame: actionFrame);
        Cast(o);
        var seen = Watch(o);
        Assert.AreEqual(0, seen.Count(AreaAiNoticeKind.Release));
        Assert.AreEqual(600, seen.StoodMs!.Value - seen.BeganMs!.Value, 20);
        Assert.IsTrue(NoSpellRuns(o));
    }

    // What a knock-down, a knockback and dying do: an interrupt at level 5 with the end nodes of the runs it ends.
    private static void Cut(Opened o)
    {
        foreach (var step in o.F.Session.InterruptGoals(o.Caster, 5).Steps)
            if (step.Ended is { } end) o.Host.RunEndNodes(end);
    }

    private static void PlayTo(Opened o, int frame)
    {
        for (var step = 0; step < 100 && (o.Host.ActionPose(o.Caster, o.Host.NowMs)?.Frame ?? 0) < frame; step++) o.Host.Frames().AdvanceHost(10);
        Assert.AreEqual(frame, o.Host.ActionPose(o.Caster, o.Host.NowMs)?.Frame, "setup: the clip plays");
    }

    [TestMethod]
    public void A_cut_before_the_action_frame_ends_the_clip_and_frees_the_spell_and_a_weaker_one_does_nothing()
    {
        using var o = Open();
        Cast(o);
        PlayTo(o, 2);
        Assert.IsFalse(o.Host.InterruptForTalk(o.Caster), "a talk does not begin over the clip");
        o.Host.InterruptAnimations(o.Caster); // a hit reaction, a stun
        Assert.IsNotNull(o.Playing, "goal 83 has priority 4");
        Cut(o); // a knock-down, a knockback, dying
        Assert.IsNull(o.Playing);
        Assert.IsNull(o.Host.ActionPose(o.Caster, o.Host.NowMs));
        Assert.IsFalse(o.Host.ActingNpcs(o.Host.NowMs).Any());
        Assert.AreEqual(0, Watch(o).Count(AreaAiNoticeKind.Release), "no release comes after it");
        Assert.IsTrue(NoSpellRuns(o), "its end node freed the spell");
        Cast(o);
        Assert.AreEqual(1, Watch(o).Count(AreaAiNoticeKind.Release), "and the next cast goes through");
    }

    [TestMethod]
    public void A_cut_after_the_release_ends_only_the_picture()
    {
        using var o = Open();
        Cast(o);
        PlayTo(o, 2);
        var released = 0;
        for (var step = 0; step < 100 && released == 0; step++) { o.Host.Frames().AdvanceHost(10); released = o.Host.DrainNotices().Count(n => n.Kind == AreaAiNoticeKind.Release); }
        Assert.AreEqual(1, released);
        Assert.IsNotNull(o.Host.ActionPose(o.Caster, o.Host.NowMs), "setup: the clip goes on");
        Cut(o);
        Assert.IsNull(o.Host.ActionPose(o.Caster, o.Host.NowMs));
        Assert.IsTrue(NoSpellRuns(o));
    }

    [TestMethod]
    public void A_host_retired_mid_clip_frees_the_spell()
    {
        using var o = Open();
        Cast(o);
        PlayTo(o, 2);
        o.Host.Retire();
        Assert.IsNull(o.Playing);
        Assert.IsTrue(NoSpellRuns(o));
    }

    // A lasting eye candy, as a maintained spell's, and the hover, both begun.
    private static GoalHandle[] Overlays(GameSessionOwner session, string owner)
    {
        GoalHandle Start(GoalFrame frame) => session.StartGoal(new GoalStartRequest(owner, GoalStarters.NoInterrupt, frame), new NoGate()).Handle ?? throw new AssertFailedException("setup: the overlay runs");
        return [Start(new(GoalType.EyeCandy) { Flags = GoalFrameFlags.Begun | GoalFrameFlags.NotCounted, EyeCandy = new(1u, 11, 7, null, 3, 0) }), Start(AiExecutorRules.HoverFrame() with { Flags = GoalFrameFlags.Raised, Count = 3 })];
    }

    private sealed class NoGate : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // Ledger ES11: a landing on the same map retires the host; a move of the map's window releases a cast that does not play yet. The caster's own effects outlive both.
    [TestMethod]
    [DataRow(true), DataRow(false)]
    public void The_effects_on_a_caster_go_on_when_the_host_ends_its_cast_on_the_same_map(bool retired)
    {
        using var o = Open();
        var overlays = Overlays(o.F.Session, o.Caster);
        Cast(o);
        var before = o.F.Session.QueryGoals().RunsOf(o.Caster).Where(r => overlays.Contains(r.Handle)).Select(r => (r.Handle, r.Top.Flags, r.Top.Count, r.Top.EyeCandy)).ToArray();
        Assert.AreEqual(3, o.F.Session.QueryGoals().RunsOf(o.Caster).Count(), "setup: the cast and two overlays");
        if (retired) o.Host.Retire(); else o.Host.ReleaseCasts();
        CollectionAssert.AreEqual(before, o.F.Session.QueryGoals().RunsOf(o.Caster).Select(r => (r.Handle, r.Top.Flags, r.Top.Count, r.Top.EyeCandy)).ToArray(), "the overlays as they were, and nothing else");
        Assert.AreEqual(2, o.F.Session.QueryEvents().Count(e => e.Kind == SessionEventKinds.GoalStep && overlays.Any(h => SessionEventKinds.NamesRun(e, h))), "each still has its next step");
        Assert.IsTrue(NoSpellRuns(o), "the cast freed its spell");
    }

    // Ledger ES10: the session closes the map before the host retires; it ends the effects of who stays behind and begins a traveller's again.
    [TestMethod]
    [DataRow(true), DataRow(false)]
    public void Another_map_ends_the_effects_of_a_caster_left_behind_and_begins_a_travellers_again(bool travels)
    {
        using var o = Open();
        var session = o.F.Session;
        if (travels) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, o.Caster).Disposition);
        var overlays = Overlays(session, o.Caster);
        Cast(o);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new(new(2), new(5, 5), NeighborDirection.XPlus), [], session.QueryTransferMoveList(new())).Disposition);
        o.Host.Retire();
        CollectionAssert.AreEqual(travels ? overlays : [], session.QueryGoals().RunsOf(o.Caster).Select(r => r.Handle).ToArray());
        if (travels) Assert.AreEqual((0, GoalFrameFlags.NotCounted), (session.QueryGoals()[overlays[0].Slot]!.Top.EyeCandy!.Frame, session.QueryGoals()[overlays[0].Slot]!.Top.Flags), "from its first frame");
        Assert.IsTrue(NoSpellRuns(o));
    }

    [TestMethod]
    public void A_caster_held_before_its_action_frame_releases_nothing()
    {
        using var o = Open();
        Cast(o);
        PlayTo(o, 2);
        o.F.Session.WriteObjectFlag(o.F.Session.Version, o.Caster, SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag, true);
        Assert.IsTrue(o.Host.Paralysed(o.Caster));
        var seen = Watch(o);
        Assert.AreEqual(0, seen.Count(AreaAiNoticeKind.Release));
        Assert.IsTrue(seen.StoodMs - seen.BeganMs <= 320, "the rest of the clip is cut");
        Assert.IsTrue(NoSpellRuns(o));
    }

    [TestMethod]
    public void A_host_built_over_a_playing_cast_shows_the_rest_of_the_clip_and_releases_once()
    {
        using var o = Open();
        Cast(o);
        PlayTo(o, 3);
        var began = o.Host.ActionPose(o.Caster, o.Host.NowMs)!.Value.Play.StartMs;
        var other = o with { Host = o.F.Build(o.Host.Scene) };
        other.Host.Frames().AdvanceHost(1);
        var pose = other.Host.ActionPose(o.Caster, other.Host.NowMs);
        Assert.IsNotNull(pose, "the new host shows the clip");
        Assert.AreEqual(3, pose.Value.Frame);
        Assert.AreEqual(began, pose.Value.Play.StartMs, 20, "as it began");
        var seen = Watch(other);
        Assert.AreEqual(1, seen.Count(AreaAiNoticeKind.Release));
        Assert.AreEqual(500, seen.StoodMs!.Value - began, 30);
    }

    [TestMethod]
    public void In_a_turn_based_round_the_points_go_at_the_start_and_the_clip_keeps_its_pace()
    {
        using var o = Open();
        var critter = SessionCombatant.Critter(o.Caster);
        var world = new AreaCombatWorld(1, () =>
            [new(SessionCombatant.Hero, new CellCoord(58, 12), 0, null), new(critter, new CellCoord(62, 10), 0, null), new(SessionCombatant.Critter(o.F.B), new CellCoord(63, 10), 0, null)],
            _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });
        Assert.AreEqual(GameSessionFailure.None, o.F.Session.StartCombatRound(o.F.Session.Version, world).Failure);
        Assert.AreEqual(critter, o.F.Session.QueryCombatRound()!.Actor);
        var full = o.F.Session.QueryCombatRound()!.ActionPoints;
        o.Host.ObserveRound();
        Cast(o);
        var points = new List<int>();
        var seen = Watch(o, _ => { if (o.F.Session.QueryCombatRound() is { } round && round.Actor == critter) points.Add(round.ActionPoints); });
        Assert.AreEqual(300, seen.ReleasedMs!.Value - seen.BeganMs!.Value, 20);
        CollectionAssert.AreEqual(new[] { full - TurnBasedRules.CastSpellCost }, points.Distinct().Where(p => p != full).ToArray(), "4 points, and none for the clip's end");
    }
}
