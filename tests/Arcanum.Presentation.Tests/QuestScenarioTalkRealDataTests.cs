using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-DEV-4422 (viewer rules S6): the game state of the former viewer smoke stages <c>healer-talk</c> (ledger HLR1-HLR11, DEV-2074), <c>spirit-talk</c> (GT216-GT218) and, ARC-DEV-4758, <c>kerghan-talk</c> (TI5b)
/// on the installed data through the shared hosts, without a window. Opt-in: <c>DAT_ROOT</c>; without it inconclusive.
/// </summary>
[TestClass]
public sealed class QuestScenarioTalkRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    // The Crash Site with the spells and the AI host. Virgil has had his opening talk already (his heartbeat calls it once the hero is near): the run marks it, as the companion set-up does (ARC-SCRIPT-4299).
    private static QuestWorld OpenCrashSite(string root)
    {
        var world = QuestWorld.Open(root, Main, CrashSite);
        world.Use.RunHeartbeat(world.Speaker(1324).Row, ScrPoint.Heartbeat, world.Session.Rules.Scripts);
        world.UseSpells();
        world.StartAi();
        world.Frames(40);
        return world;
    }

    private static CellCoord At(AreaSpeaker speaker) => new(checked((int)speaker.Row.WorldX!.Value), checked((int)speaker.Row.WorldY!.Value));

    private static int Reach(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    // The hero on the first of the offsets from at that he can stand on, within [min, max] cells of it.
    private static CellCoord PlaceNear(QuestWorld world, CellCoord at, int min, int max)
    {
        foreach (var (dx, dy) in new[] { (3, 0), (-3, 0), (0, 3), (0, -3), (2, 2), (-2, -2), (2, -2), (-2, 2), (4, 0), (-4, 0), (0, 4), (0, -4), (1, 0), (-1, 0), (0, 1), (0, -1), (8, 0), (-8, 0), (0, 8), (0, -8), (6, 6), (-6, -6), (6, -6), (-6, 6), (7, 0), (-7, 0), (0, 7), (0, -7) })
        {
            var cell = new CellCoord(at.X + dx, at.Y + dy);
            if (Reach(cell, at) >= min && Reach(cell, at) <= max && world.Actions.Place(cell)) { world.Frames(10); return world.HeroCell; }
        }
        throw new AssertFailedException($"no standable cell {min}..{max} cells from {at.X},{at.Y}");
    }

    private static void Hurt(QuestWorld world, int hitPoints) =>
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ApplyDamage(world.Session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = hitPoints }).Disposition);

    private static void HealHero(QuestWorld world) =>
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);

    private static bool HeroInCombatMode(QuestWorld world) => world.Session.QueryCombatMode(SessionCombatant.Hero);

    private static void CombatMode(QuestWorld world, bool on) =>
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.SetCombatMode(world.Session.Version, SessionCombatant.Hero, on, SessionCombatModeContext.RealTime).Disposition);

    /// <summary>The healer's talk (Virgil, DLG 1324 at its hub node 385): the refusals of a dialog start, the leaderless pass with the price screen and the led pass served at once.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_healer_talk_refuses_charges_and_casts_and_the_led_healer_is_free()
    {
        if (Root() is not { } root) return;
        using var world = OpenCrashSite(root);
        var session = world.Session;
        var speaker = world.Speaker(1324);
        var entity = world.EntityOf(1324);
        var map = world.Area.Snapshot.RuntimeMap;
        var facts = world.Ai.HealerFacts(entity) ?? throw new AssertFailedException("the AI host answers the healer's facts");
        Assert.IsTrue(facts is { Rank: > 0, NoPcLeader: true }, $"a leaderless healer: {facts}");
        var at = At(speaker);
        var place = PlaceNear(world, at, 2, 4);

        CellCoord? walkCell = null;
        foreach (var (dx, dy) in new[] { (6, 0), (-6, 0), (0, 6), (0, -6), (5, 5), (-5, -5), (5, -5), (-5, 5), (8, 0), (-8, 0), (0, 8), (0, -8) })
        {
            world.Ai.OrderWalk(entity, new(at.X + dx, at.Y + dy));
            if (world.Ai.RunOf(entity) is null) continue;
            walkCell = new(at.X + dx, at.Y + dy);
            break;
        }
        Assert.IsNotNull(walkCell, "a cell the healer can be ordered to walk to");
        var dialogStart = new ScrDialogStart(new ScrObjectRef(map, AreaScriptHost.PcCode), new ScrObjectRef(map, entity), speaker.ScriptId, 0, 385);
        void StartBothWays(Action<string> check)
        {
            foreach (var (way, start) in new (string, Action)[] { ("click", () => world.Dialog.Request(speaker)), ("script", () => world.Dialog.RequestScripted(speaker, dialogStart)) })
            {
                start();
                Assert.IsNull(world.Dialog.Open, $"[{way}] no dialog opened");
                check(way);
            }
        }

        // The hero down: refused first and silently, so the NPC's walk is not interrupted (ARC-DEV-2074).
        Assert.IsNotNull(world.Ai.RunOf(entity), "the walk order gave the NPC a run");
        Hurt(world, 1_000_000);
        StartBothWays(way =>
        {
            StringAssert.Contains(world.Dialog.LastNotice, "hero is dead or unconscious", way);
            Assert.IsNotNull(world.Ai.RunOf(entity), $"[{way}] the can-speak test's interrupt did not run");
        });
        HealHero(world);
        world.Ai.InterruptForTalk(entity);
        Assert.IsNull(world.Ai.RunOf(entity), "the NPC's walk is ended");

        // The NPC fights the hero in combat mode: can-speak answers 2 before the combat-mode leave is asked.
        CombatMode(world, true);
        world.Ai.HeroAttacked(entity);
        Assert.AreEqual(DangerState.CombatFocus, session.QueryDanger(entity).State);
        StartBothWays(way =>
        {
            StringAssert.Contains(world.Dialog.LastNotice, "cannot speak (answer 2)", way);
            Assert.IsTrue(HeroInCombatMode(world), $"[{way}] the hero stays in combat mode");
            Assert.IsFalse(world.Log.Events.Any(e => e.Event.Kind == "combat-leave"), $"[{way}] the combat-mode leave was not asked");
        });
        session.SetDangerState(session.Version, new SessionDangerRequest { Entity = entity, State = DangerState.None });
        Assert.AreEqual(DangerState.None, session.QueryDanger(entity).State);
        CombatMode(world, false);
        world.Ai.InterruptForTalk(entity);
        Assert.IsNull(world.Ai.RunOf(entity), "the fight left the NPC no run");

        var max = session.QueryHeroLife()!.Status.MaxHitPoints;
        Hurt(world, max / 2);
        if (session.QueryGold() < 300) session.GiveGoldToHero(session.Version, 300 - session.QueryGold());

        // One talk at the hub node: the h: reply, the healer menu, the first submenu's spell (60) and, for a leaderless NPC, the price screen.
        bool Talk(bool led, bool skillAllowed)
        {
            var pass = led ? "led" : "leaderless";
            world.Dialog.RequestScripted(speaker, dialogStart);
            Assert.IsNotNull(world.Dialog.Open, $"[{pass}] the healer's conversation opened ({world.Dialog.LastNotice})");
            var ai = world.Ai;
            if (!led)
                foreach (var (way, start) in new (string, Action)[] { ("click", () => world.Dialog.Request(speaker)), ("script", () => world.Dialog.RequestScripted(speaker, dialogStart)) })
                {
                    var opened = world.Dialog.Open;
                    ai.OrderWalk(entity, walkCell!.Value);
                    Assert.IsNotNull(ai.RunOf(entity), $"[{way}] the walk order gave the NPC a run");
                    start();
                    Assert.AreSame(opened, world.Dialog.Open, $"[{way}] the second dialog opened nothing");
                    Assert.IsNull(ai.RunOf(entity), $"[{way}] the can-speak test's interrupt stayed after the second-dialog refusal");
                }
            DialogConversation Now() => world.Dialog.Open is { Phase: DialogConversationPhase.AwaitingSelection } open ? open : throw new AssertFailedException($"[{pass}] the talk awaits a reply ({world.Dialog.Open?.Phase})");
            void Select(DialogOption option) { Now().Select(option.Token); world.Frames(1); }
            Assert.AreEqual(Arcanum.Simulation.Ai.AiConversation.Pc, ai.Conversation(entity), $"[{pass}] the AI gate holds the speaker as the hero's partner");
            var healer = Now().Options.FirstOrDefault(o => o.Transition == DialogOptionTransition.Healer && o.Block is null);
            Assert.IsNotNull(healer, $"[{pass}] the hub offers the h: reply");
            Select(healer);
            var menu = Now().Options.Where(o => o.Transition == DialogOptionTransition.HealerStep).ToArray();
            Assert.IsTrue(menu.Length >= 1 && Now().NpcLine?.Text.Length > 0, $"[{pass}] the menu offers the healer steps");
            Select(menu[skillAllowed ? 1 : 0]);
            var spell = Now().Options.First(o => o.Transition == DialogOptionTransition.HealerStep);
            var goldBefore = session.QueryGold();
            var npcGoldBefore = session.QueryNpcGold(entity) ?? 0;
            var hpBefore = session.QueryHeroLife()!.Status.HitPoints;
            // The pick that starts the cast is followed by no frame, so the goal is read as started (a frame moves it on to its Attempt alias).
            if (led) Now().Select(spell.Token); else Select(spell);
            if (!led)
            {
                Assert.IsTrue(Now().Options.Count == 2 && Now().NpcLine!.Text.Any(char.IsAsciiDigit), $"[{pass}] the price screen quotes a price with a yes and a no");
                goldBefore = session.QueryGold();
                Now().Select(Now().Options[0].Token);
                var paid = goldBefore - session.QueryGold();
                Assert.IsTrue(paid is > 0 and <= 300, $"[{pass}] the hero paid the quote ({paid})");
                Assert.AreEqual(npcGoldBefore + paid, session.QueryNpcGold(entity) ?? 0, $"[{pass}] the coins went to the NPC");
            }
            else
            {
                Assert.AreEqual(goldBefore, session.QueryGold(), $"[{pass}] no coin moved");
                Assert.AreEqual(npcGoldBefore, session.QueryNpcGold(entity) ?? 0, $"[{pass}] no coin moved");
                Assert.AreEqual(1, Now().Options.Count, $"[{pass}] no price screen follows the pick");
            }
            var goldAfter = session.QueryGold();
            var run = ai.RunOf(entity) ?? throw new AssertFailedException($"[{pass}] no run after the pick: {ai.TraceOf(entity)?.Cast}");
            Assert.IsTrue(run.Bottom.Goal is GoalType.CastSpell or GoalType.CastSpellWithAnimation && run.Bottom.Target == AiSchedulerRules.Pc, $"[{pass}] the run is the casting goal on the hero: {run.Bottom.Goal} {run.Bottom.Target}");
            var spellRun = run.Bottom.SpellRun is { } id ? session.QuerySpellRuns()[id] : null;
            Assert.AreEqual(60, spellRun?.Spell, $"[{pass}] the run's spell");
            if (!led) Assert.IsTrue(world.CanSpeak.DialogStart(speaker) == CanSpeakRules.Busy && ReferenceEquals(ai.RunOf(entity), run), $"[{pass}] the priority-3 cast run answers can-speak 3 and stays");
            Assert.AreEqual(Arcanum.Simulation.Ai.AiConversation.Pc, ai.Conversation(entity), $"[{pass}] the conversation is still the healer's while the cast plays");
            var free = spellRun!.Free;
            Assert.AreEqual(!led, free, $"[{pass}] the free flag is set exactly when no PC leads the NPC (HLR11)");
            Assert.IsNotNull(world.Dialog.Open, $"[{pass}] the conversation is open while the cast plays");
            Assert.IsTrue(world.WaitUntil(() => ai.RunOf(entity) is null, 400), $"[{pass}] the casting goal ended");
            Assert.IsTrue(session.QueryHeroLife()!.Status.HitPoints > hpBefore, $"[{pass}] the hero's hit points rose with the conversation open ({hpBefore})");
            Assert.AreEqual(goldAfter, session.QueryGold(), $"[{pass}] no other gold moved");
            Assert.AreEqual(1, Now().Options.Count, $"[{pass}] the talk goes on with its one way out");
            for (var close = 0; close < 4 && world.Dialog.Open is { } open; close++) world.Dialog.Flow.EndConversation(open, resume: false);
            Assert.IsNull(world.Dialog.Open, $"[{pass}] the conversation closed");
            return free;
        }

        Talk(led: false, facts.SkillAllowed);
        // ARC-SCRIPT-1996: the healer follows the hero; the reply is served at once by the AI host's follower.
        HealHero(world);
        Hurt(world, max / 2);
        Assert.IsTrue(world.Join(entity), "the healer joined the party");
        Assert.IsTrue(world.Actions.Place(place));
        Assert.IsTrue(world.WaitUntil(() => world.Ai.RunCompanions.Contains(entity) && world.CellOf(entity) is { } now && FollowDistanceRules.Distance(now, place) <= 4, 600),
            "the AI host runs the healer as a companion near the hero");
        var companion = world.Ai.HealerFacts(entity);
        Assert.IsTrue(companion is { LedByPc: true, NoPcLeader: false }, $"the host answers for the companion: {companion}");
        Talk(led: true, companion!.Value.SkillAllowed);
    }

    /// <summary>The spell "spirit of the dead" (56) makes a dead dialog NPC talk: the approach whose target dies, the corpse's click to loot, the talk while the spell lasts, the loot again.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_spirit_of_the_dead_makes_the_corpse_talk_until_the_spell_ends()
    {
        if (Root() is not { } root) return;
        using var world = OpenCrashSite(root);
        var session = world.Session;
        var map = world.Area.Snapshot.RuntimeMap;
        var host = world.Talk;
        var candidates = host.Speakers
            .Where(s => s.Row.WorldX is not null && s.Row.WorldY is not null)
            .Select(s => (Speaker: s, Entity: AreaConversationState.EntityId(s.Row)))
            .Where(c => world.Combat.Build(session, map, c.Entity).Combat is not null && session.QueryCompanion(c.Entity).Standing == CompanionStanding.Free && !session.QueryNpcDead(c.Entity))
            .OrderByDescending(c => host.DeathSpeech(c.Speaker) == true)
            .ToArray();
        Assert.IsTrue(candidates.Length > 0, "a dialog NPC with combat values");

        (AreaSpeaker Speaker, string Entity)? used = null;
        CellCoord near = default, far = default;
        foreach (var candidate in candidates)
        {
            var cell = At(candidate.Speaker);
            try
            {
                near = PlaceNear(world, cell, 2, 4);
                far = PlaceNear(world, cell, 6, 9);
                used = candidate;
                break;
            }
            catch (AssertFailedException) { }
        }
        Assert.IsNotNull(used, "a dialog NPC with a cell two to four cells from it and one six or more");
        var (speaker, entity) = used.Value;
        var corpse = At(speaker);
        var life = world.Combat.Build(session, map, entity).Combat!.Target;
        var flow = world.Dialog.Flow;

        // ARC-AI-2247 (GT122): the target dies on the way: the talk goal reaches the body, asks its dialog point once and opens no window.
        Assert.IsTrue(world.Actions.Place(far));
        world.Frames(10);
        var startReach = Reach(world.HeroCell, corpse);
        Assert.IsTrue(startReach >= 6, $"the hero starts six or more cells away: {startReach}");
        Assert.IsTrue(world.Actions.Runs.Talk(entity, run: true), "the talk goal started on the living NPC");
        world.WaitUntil(() => Reach(world.HeroCell, corpse) <= startReach - 2, 100);
        var reachAtKill = Reach(world.HeroCell, corpse);
        Assert.IsTrue(reachAtKill < startReach && reachAtKill > 2, $"the hero is walking and not yet there: {startReach} -> {reachAtKill}");
        Assert.IsTrue(world.Actions.Runs.TalkRun is not null && flow.DeadTalkStarts == 0 && world.Dialog.Open is null, "the talk run is on the table");
        var kill = session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = 1_000_000 });
        Assert.IsTrue(kill.Outcome is { } killed && killed.Events.HasFlag(LifeEvents.Died), $"the NPC died: {kill.Disposition} {kill.Failure}");
        void DeadTalk(int count)
        {
            Assert.IsTrue(world.WaitUntil(() => flow.DeadTalkStarts >= count, 600), "the talk goal reached the body");
            world.Frames(5);
            Assert.AreEqual(count, flow.DeadTalkStarts, "the dialog point ran once");
            Assert.IsNull(world.Dialog.Open, "no dialog window opens for the body");
            Assert.IsTrue(flow.DeadTalkStatus is AreaConversationStartStatus.GenericGreeting or AreaConversationStartStatus.DialogRefused, $"the body's dialog point ran with no conversation: {flow.DeadTalkStatus}");
            Assert.IsNull(world.Actions.Runs.TalkRun, "the talk run ended at the body");
        }
        DeadTalk(1);
        Assert.IsTrue(Reach(world.HeroCell, corpse) <= 1, "the hero ended next to the body");

        // The corpse without the flag: the click loots it (GT115), and the talk goal itself does not refuse the body (GT122).
        Assert.IsTrue(world.Actions.Place(near));
        world.Frames(10);
        Assert.IsTrue(world.CanSpeak.SilentDead(speaker), "the dead NPC is not a present speaker");
        HeroRequestResult Click() => world.Actions.Requests.Apply(new ObjectClickRequest(entity));
        Assert.AreNotEqual(HeroClickGoal.Talk, Click().Click, "the talk click on the corpse without the flag does not talk");
        var loot = world.ClickBody(speaker);
        Assert.AreEqual(HeroClickGoal.UseContainer, loot.Click, $"the click on the corpse loots it: {loot.Outcome}");
        world.Actions.Runs.Interrupt(GoalInterruptRules.OrdinaryActions, "scenario");
        world.Frames(5);
        Assert.IsTrue(world.Actions.Runs.Talk(entity, run: true), "the talk goal started on the corpse");
        DeadTalk(2);

        // Spell 56 by a script with no caster: the flag is on the corpse while the maintained run lives.
        var caster = world.SpellCaster;
        var attempt = caster.CastByScript(null, 56, entity, free: true, unresistable: true);
        Assert.AreEqual(SpellCastAttemptOutcome.Started, attempt.Outcome, $"{attempt.Run?.Creation?.Check}");
        var run = attempt.RunId!.Value;
        Assert.IsTrue(world.WaitUntil(() => caster.SpokenWithDead(entity), 120), "the flag is on the corpse");
        Assert.AreEqual(56, session.QuerySpellRuns()[run]?.Spell, "the maintained run lives");
        Assert.IsFalse(world.CanSpeak.SilentDead(speaker), "the corpse with the flag is a present speaker");

        // The click talks; the dialog runs as for a living NPC when its script file has the death-speech flag (SU15, GT218), else it runs default.
        flow.VoiceStart = null;
        var talk = Click();
        Assert.IsTrue(talk is { Click: HeroClickGoal.Talk, Outcome: HeroRequestOutcome.Done }, $"the click on the flagged corpse talks: {talk.Click} {talk.Outcome}");
        Assert.IsTrue(world.WaitUntil(() => world.Dialog.Open is not null || flow.VoiceStart is not null, 600), "the talk with the corpse started");
        var deathSpeech = host.DeathSpeech(speaker);
        Assert.IsNotNull(deathSpeech, "the NPC's dialog script reads");
        var expected = deathSpeech == true ? AreaConversationStartStatus.Started : AreaConversationStartStatus.GenericGreeting;
        Assert.AreEqual(expected, flow.VoiceStart?.Status, flow.VoiceStart?.Detail);
        if (deathSpeech == true)
        {
            Assert.IsNotNull(world.Dialog.Open, "the conversation with the corpse opened");
            Assert.AreSame(speaker, flow.Speaker, "it is the corpse's");
            Assert.AreNotEqual(ScrStop.DeadWithoutSpeech, host.LastRun?.Stop);
            flow.EndConversation(world.Dialog.Open, resume: false);
        }
        else
        {
            Assert.IsNull(world.Dialog.Open, "the generic greeting opens no window");
            Assert.IsTrue(host.LastRun is { Outcome: ScrOutcome.RunDefault, Stop: ScrStop.DeadWithoutSpeech }, $"{host.LastRun?.Outcome} {host.LastRun?.Stop}");
            Assert.IsFalse(string.IsNullOrEmpty(flow.VoiceStart!.GreetingLine), "the greeting has a line (its bubble is TextBubblesTests')");
        }
        world.Frames(5);
        Assert.IsNull(world.Dialog.Open);

        // The END takes the flag off: a corpse again, the click loots.
        caster.Act(new(SessionSpellRunActionKind.ForceEnd, run));
        Assert.IsFalse(caster.SpokenWithDead(entity), "the END took the flag off");
        Assert.IsTrue(world.CanSpeak.SilentDead(speaker), "no present speaker again");
        world.Actions.Runs.Interrupt(GoalInterruptRules.OrdinaryActions, "scenario");
        world.Frames(5);
        Assert.AreNotEqual(HeroClickGoal.Talk, Click().Click, "the talk click does not talk again");
        Assert.AreEqual(HeroClickGoal.UseContainer, world.ClickBody(speaker).Click, "the click on the corpse loots it again");
    }

    /// <summary>Kerghan's installed dialog script 1105 (ledger TI5b, the former smoke stage <c>kerghan-talk</c>, ARC-SCRIPT-2504): the story talk moves the clock and asks for movie 6; the talk after the
    /// task changes Kerghan into a created critter whose deferred call of line 86 asks for movie 3 and the end of the game.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Kerghans_talk_moves_the_clock_changes_his_shape_and_ends_the_game()
    {
        if (Root() is not { } root) return;
        const int script = 1105, truthFlag = 2674, prototype = 27368;
        // His cell on Kerghan's castle map (sector 1,10).
        using var world = QuestWorld.Open(root, "void-kerghans castle", new CellCoord(93, 667));
        world.UseSpells();
        world.StartAi();
        world.Frames(10);
        var session = world.Session;
        var map = world.Area.Snapshot.RuntimeMap;
        var speaker = world.Speaker(script);
        var entity = world.EntityOf(script);
        var at = At(speaker);
        PlaceNear(world, at, 1, 3);

        // The replies by response id (the file's numbers); the dialog that ends on a script line goes on by the script's resume.
        DialogConversation Say(string talk, params int[][] replies)
        {
            var last = world.Dialog.Open;
            foreach (var ids in replies)
            {
                last = world.Dialog.Open;
                Assert.AreEqual(DialogConversationPhase.AwaitingSelection, last?.Phase, $"[{talk}] the dialog awaits reply {ids[0]} ({world.Dialog.LastNotice})");
                Assert.IsTrue(ids.Any(world.Dialog.Choose), $"[{talk}] reply {ids[0]} is offered ({string.Join(",", last!.Options.Select(o => o.ResponseId.Value))})");
                world.Frames(1);
            }
            return last!;
        }
        static void EndsOn(DialogConversation talk, int line) => Assert.IsTrue(
            talk.Phase == DialogConversationPhase.Ended && talk.End is { Kind: DialogEndKind.ReturnToScript, ScriptLine.Value: var on } && on == line,
            $"the dialog ends on script line {line}: {talk.Phase} {talk.End?.Kind} {talk.End?.ScriptLine}");

        var clockBefore = session.QueryClockSnapshot().GameTimestampMs;
        world.Dialog.Request(speaker);
        Assert.IsFalse(string.IsNullOrEmpty(world.Dialog.Open?.NpcLine?.Text), $"the story dialog opened with his greeting ({world.Dialog.LastNotice})");
        EndsOn(Say("story", [12], [31], [80], [85], [89], [93], [98]), 100);
        var jumped = session.QueryClockSnapshot().GameTimestampMs - clockBefore;
        Assert.IsTrue(jumped is >= 10_800_000 and < 10_860_000, $"line 100 moves the game clock by three hours: {jumped} ms");
        // Movies and the end of the game through the viewer's own call (ARC-DEV-4769).
        var shown = new Queue<AreaScriptFade>();
        bool TakeShows() => AreaScriptFades.Take(world.Talk.Scripts, world.Use, shown);
        int[] TakenMovies() { var taken = shown.Select(f => f.Movie).Where(m => m > 0).ToArray(); shown.Clear(); return taken; }
        Assert.IsFalse(TakeShows(), "no end of the game in the story talk");
        CollectionAssert.AreEqual(new[] { 6 }, TakenMovies(), "movie 6 is asked for");
        Assert.AreEqual(DialogConversationPhase.AwaitingSelection, world.Dialog.Open?.Phase, "the dialog goes on with the node after line 100");
        world.Dialog.Flow.EndConversation(world.Dialog.Open!, resume: false);
        Assert.IsNull(world.Dialog.Open);

        var madeBefore = session.QueryCreatedObjects(new SessionMapId(map)).Select(o => o.Entity).ToHashSet(StringComparer.Ordinal);
        Assert.IsFalse(AreaUseScriptHost.Destroyed(session, map, entity), "Kerghan stands before the change of shape");
        session.Flags.Write(new(new(Guid.NewGuid()), session.Flags.Version, new(truthFlag), true));
        world.Dialog.RequestScripted(speaker, new ScrDialogStart(new ScrObjectRef(map, AreaScriptHost.PcCode), new ScrObjectRef(map, entity), script, 0, 618));
        EndsOn(Say("return", [619], [625], [631], [637]), 80);
        Assert.IsNull(world.Dialog.Open, "the change of shape's dialog closed");
        world.Frames(5);
        var made = session.QueryCreatedObjects(new SessionMapId(map)).Where(o => o.Kind == SessionCreatedKind.Critter && !madeBefore.Contains(o.Entity)).ToArray();
        Assert.AreEqual(1, made.Length, "one critter is made");
        Assert.AreEqual(prototype, made[0].Prototype - AreaPrototypeItems.PrototypeOffset);
        Assert.AreEqual(at, new CellCoord(made[0].Cell.X, made[0].Cell.Y), $"it is made on his tile (now {world.CellOf(made[0].Entity)})");
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, map, entity), "the old Kerghan is destroyed");
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == made[0].Entity), "the AI host holds the made critter");
        Assert.AreEqual(RecordStatus.Found, world.Inventory.Resolver.Resolve(made[0].Entity, map).Status, "the made critter has its row");
        var call = session.QueryScriptCalls().Single(c => c.Call.Script == script);
        Assert.AreEqual(86, call.Call.Line);
        Assert.AreEqual(made[0].Entity, call.Call.Attachee?.Entity, "the deferred call names the made critter");
        Assert.IsFalse(TakeShows(), "no end of the game before the call");

        var now = session.QueryClockSnapshot();
        var refusals = world.Events.CallRefusals;
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, session.JumpClocks(now.Token, Math.Max(1000, call.DeadlineMs - now.GameTimestampMs + 1000)).Disposition);
        Assert.IsTrue(world.WaitUntil(() => session.QueryScriptCalls().All(c => c.Call.Script != script), 200), "the deferred call ran at its due time");
        Assert.AreEqual(refusals, world.Events.CallRefusals, world.Events.LastCallRefusal?.ToString());
        Assert.IsTrue(TakeShows(), "the call asks for the end of the game");
        CollectionAssert.AreEqual(new[] { 3 }, TakenMovies(), "the call asks for movie 3");
    }
}
