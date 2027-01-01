using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4149 scenario (<c>DAT_ROOT</c>, the game folder): the Shrouded Hills quest chain of the owner's play check of epic #3523, driven headless through the viewer's hosts over game time on the
/// installed data, compared with the key events the original produces, by ids (dialog script, line, reply and response numbers, cells), never by text. Each step is a defect the play check found: #4142
/// (Virgil's first town-entry line), #4143 (a talk whose script skips default opens no window), #4144 (Doc Roberts walks to the bank after the first talk although the party stands on the only way out).
/// ARC-SCRIPT-4293 (first slice) goes on to the start of the bank robbery: Doc's own house-exit tile scripts (script 1654, run for an NPC that steps on them) send him to the bank front, where the hero's
/// talk starts the robbery (script 1280 lines 16-21: quest 1060 accepted, Doc follows the hero).
/// </summary>
[TestClass]
public sealed class QuestScenarioShroudedHillsRealDataTests
{
    private const int Virgil = 1324, Doc = 1280;
    private static readonly CellCoord TownArea = new(90226, 84176), House = new(90208, 84148), BankFront = new(90240, 84183), OnlyWayOut = new(90214, 84152);
    // "At once": the walk out of the house took about 30 frames (1.5 s) and the whole way to the bank front about 600 frames (30 s) when written; the limits leave room for a slower route, not for a second talk.
    private static readonly CellCoord InTheBank = new(90247, 84175);
    private static readonly CellCoord[] Robbers = [new(90248, 84172), new(90250, 84174), new(90244, 84174)];
    private static readonly int[] HeartbeatReplies = [2, 14, 18, 39];
    private static readonly int[] PaymentReplies = [187, 192];
    private static readonly CellCoord Clinic = new(90218, 84155);
    private static readonly CellCoord FarFromClinic = new(90250, 84179), OneTileCloser = new(90249, 84179), DocSector = new(90250, 84179);
    private const int ToTheClinic = 1200;
    private const int AtOnce = 300, ToTheBank = 900, UntilHeIsUp = 900;
    // The robbery talk: the reply that agrees to throw in (the first of the list the turn offers), then the reply that sets off with no action of its own.
    private static readonly int[] RobberyReplies = [153, 154, 155, 266, 268];
    // The replies of Doc's first talk up to the agreement, by response id (the first of the list the turn offers is chosen).
    private static readonly int[] DocReplies = [2, 53, 55, 58, 64, 385, 361, 79, 91, 98, 100, 113, 115, 118, 120];

    // The chain up to the fight and the heartbeat talk it ends with (both rule modes: the Steamwoven-only rules ahead of it need none of the tails below).
    internal static QuestStep[] Steps(RuleMode mode = RuleMode.Steamwoven, uint? seed = null) => [.. Prefix(seed), .. Payment(mode, FarFromClinic), .. Tail(mode)];

    internal static QuestStep[] Prefix(uint? seed = null) =>
    [
        new("#4142 entering the town: Virgil's new-sector script runs and he says his first-visit line", world =>
        {
            world.AddCompanion(Virgil);
            world.UseResidency(); // ARC-SCRIPT-4310: the sector cache the viewer's AI host build opens, so a sector can be dropped and loaded again
            if (seed is { } rolls) world.Session.RestoreRandom(new(rolls, 0));
            world.StartAi();
            world.Arrive();
            world.WaitUntil(() => world.Log.Of("said").Any(e => e.Subject == "1324"), 600);
        }, [new("new-sector", "1324", "script 1568 NoTeleport"), new("said", "1324", "1324:380")]),
        new("ARC-SCRIPT-4299 a heartbeat talk on the way to Doc: script 1329 (an NPC's own heartbeat calls its dialog at line 4 once the hero is near, ledger TG6)", world =>
        {
            // The click starts the hero's walk to Doc; the NPC's talk opens on the way (the walk goes on, as the viewer's does until the dialog start stops it).
            world.TalkTo(Doc);
            world.Converse(HeartbeatReplies);
        }, [new("heartbeat-talk", "1329", "1329:4"), new("dialog-open", "1329"), new("reply", "1329", "2"), new("reply", "1329", "14"), new("reply", "1329", "18"), new("reply", "1329", "39"), new("dialog-end", "1329")]),
        new("the hero walks to Doc Roberts and talks: the dialog opens", world => world.TalkTo(Doc), [new("dialog-open", "1280")]),
        new("#4144 the first talk to the agreement; the hero stands on the only way out of the house", world =>
            world.Converse(DocReplies, beforeReply: pick => { if (pick == 113) world.Place(OnlyWayOut); }),
            [new("reply", "1280", "2"), new("reply", "1280", "53"), new("reply", "1280", "58"), new("reply", "1280", "64"), new("reply", "1280", "79"), new("reply", "1280", "91"),
             new("reply", "1280", "98"), new("dialog-end", "1280"), new("resumed", "1280", "line 32 Started"), new("dialog-open", "1280"), new("reply", "1280", "113"),
             new("dialog-end", "1280"), new("resumed", "1280", "line 30 ScriptEnded")]),
        new("#4144 Doc leaves the house at once although the party stands on the only way out", world =>
        {
            world.WaitUntil(() => world.CellOf(world.EntityOf(Doc)) is { } at && Math.Max(Math.Abs(at.X - House.X), Math.Abs(at.Y - House.Y)) > 4, AtOnce);
            world.ProbeBeyond(Doc, House, 4);
        }, [new("at", "1280", "beyond 4 of 90208,84148")]),
        new("#4143 a second talk while he walks: the script skips default, no window opens", world => world.TalkTo(Doc), [new("said", "1280", "1280:193"), new("dialog-none", "1280", "ScriptEnded"), new("!dialog-open", "")]),
        new("Doc reaches the bank front (his house-exit tile script 1654 sends him there)", world =>
        {
            // The script's walk goes within one tile of the front.
            world.WaitUntil(() => world.CellOf(world.EntityOf(Doc)) is { } at && Math.Max(Math.Abs(at.X - BankFront.X), Math.Abs(at.Y - BankFront.Y)) <= 1, ToTheBank);
            world.ProbeNear(Doc, BankFront, 1);
            // The two tiles of his house exit he steps on: the first runs script 1654 (its flag stops it a second time), the second only passes.
        }, [new("tile-script", "1280", "90217,84154 NoTeleport"), new("tile-script", "1280", "90218,84155 NoTeleport"), new("at", "1280", "within 1 of 90240,84183")]),
        new("the hero talks to Doc at the bank front: the robbery talk opens", world => world.TalkTo(Doc), [new("dialog-open", "1280"), new("!said", "1280")]),
        new("the robbery talk (script 1280 lines 16-21): the quest is accepted and Doc follows the hero", world =>
        {
            world.Converse(RobberyReplies);
            world.ProbeQuest(1060);
            world.ProbeLeader(Doc);
        }, [new("reply", "1280", "153"), new("dialog-end", "1280"), new("resumed", "1280", "line 16 Started"), new("dialog-open", "1280"), new("reply", "1280", "266"), new("dialog-end", "1280"),
            new("resumed", "1280", "line 21 ScriptEnded"), new("quest", "1060", "Accepted"), new("leader", "1280", "pc")]),
        new("the robbery fight: the hero passes the bank doors, the robbers come, Virgil fights and their deaths set flag 2108", world =>
        {
            var fight = world.Log.Events.Count;
            // Doc's heartbeat (script 1759) disbands him once the flag is set and asks for the payment talk; it opens as soon as he has let go of the last robber and stands in no door (ARC-SCRIPT-6729).
            Fight(world, () => world.Flag(2108) && world.Dialog.Open is not null);
            Assert.IsTrue(world.Log.Events.Skip(fight).Any(e => e.Event is { Kind: "first-hit", Subject: "1324", Detail: "robber" }), "Virgil fought the robbers");
            world.ProbeFlag(2108);
        }, [new("tile-script", "pc", "90248,84177 ScriptEnded"), new("danger-hook", "1324", "13 RunDefault"), new("dying", "robber", "1323 RunDefault"),
            new("dying", "robber", "1323 RunDefault"), new("dying", "robber", "1323 RunDefault"), new("heartbeat-talk", "1280", "1280:2"), new("dialog-open", "1280"), new("flag", "2108", "set")]),
    ];

    // The hero walks into the bank and is kept whole until the fight is over.
    internal static void Fight(QuestWorld world, Func<bool> over)
    {
        foreach (var cell in Robbers) if (world.EntityAt(cell) is { } robber) world.Name(robber, "robber");
        // Inside the bank the hero steps on the tile of script 1303, which sets flag 2124 (the robbery has begun) before script 1301's timer ends the quest.
        // The robbers put the hero into combat mode on the way, where its walk goes round living critters, as the client's: in the crowd at the door its last step is refused, and the
        // fight has begun by then. So the blows are counted from the walk's start, and the wait for the walk ends with the walk.
        Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(InTheBank.X, InTheBank.Y)), false)).Outcome);
        world.WaitUntil(() => world.Actions.Runs.WalkRun is null, 600);
        // ARC-WORLD-5416: the kit's hero does not fight back, so whether the robbers kill it, and whether Virgil or another lands the first blow, is the luck of the rolls (any change of the roll stream turned this
        // step red). The step is about the scripts, so the hero is kept whole, and Virgil's blow is asked without its place among the deaths.
        world.WaitUntil(() =>
        {
            if (world.Session.QueryHeroLife()!.Status is { IsDead: false } life && life.HitPoints * 2 < life.MaxHitPoints)
                world.Session.Heal(world.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            return over();
        }, 4000);
    }

    // The payment talk, in the rule mode of the run: the original's rules are taken from here on (set-up), after the Steamwoven-only steps (the walk out of the house) that lead to the fight.
    private static QuestStep[] Payment(RuleMode mode, CellCoord start) =>
    [
        // Where the talk opens is the luck of the fight, this very cell included: the step asks where he stands, not whether he had to be moved.
        new("set-up: place Doc while the payment dialog is open", world => { world.PlaceNpc(Doc, start); world.ProbeNear(Doc, start, 0); },
            [new("at", "1280", $"within 0 of {start.X},{start.Y}")]),
        .. mode == RuleMode.Original ? [new QuestStep("set-up: the original's rules from the payment talk on (ledger DOC4-DOC6)", world => world.UseRules(RuleMode.Original), [])] : Array.Empty<QuestStep>(),
        new("ARC-SCRIPT-4299 the payment talk (script 1280 line 2, node 186): the heartbeat disbanded Doc, the talk's end resumes line 22 and sends him to his clinic tile", world =>
        {
            Assert.AreEqual(start, world.CellOf(world.EntityOf(Doc)));
            // The robbers lie dead in the doorway and hold no step (ARC-WORLD-4594, ledger LR12), so the Doc the set-up moved walks back to the cell he stood on while the talk is open. Before
            // the last reply he is moved aside and back, which drops that walk and its step under way: line 22 then sends an idle Doc from `start`.
            world.Converse(PaymentReplies, reply =>
            {
                if (reply != PaymentReplies[^1]) return;
                world.PlaceNpc(Doc, new(start.X, start.Y - 1));
                world.PlaceNpc(Doc, start);
            });
            world.ProbeLeader(Doc);
        }, [new("reply", "1280", "187"), new("npc-placed", "1280", $"{start.X},{start.Y - 1} placed"), new("npc-placed", "1280", $"{start.X},{start.Y} placed"), new("reply", "1280", "192"), new("dialog-end", "1280"), new("script-walk", "1280", "90218,84155 started"), new("resumed", "1280", "line 22 ScriptEnded"), new("leader", "1280", "none")]),
    ];

    private static QuestStep[] Tail(RuleMode mode) =>
    [
        .. mode == RuleMode.Original ? OriginalWalk() : SteamwovenWalk(),
        .. OneTileCloser_(mode),
        new("the fight is over: Virgil follows the hero and can be talked to", world =>
        {
            // A robber may have knocked him out (seed 0): only then the step waits, until he has come to, got up and follows again.
            var virgil = world.EntityOf(Virgil);
            if (!world.Ai.Active(virgil))
                Assert.IsTrue(world.WaitUntil(() => world.Ai.Active(virgil) && !world.Ai.Holds(virgil), UntilHeIsUp), "Virgil came to and follows again");
            world.TalkTo(Virgil);
        }, [new("dialog-open", "1324")]),
    ];

    // The far-walk rule's edge (ledger DOC4): the search refuses an axis offset of 32 (the step before this one: Original stays, Steamwoven walks); one tile nearer the path plans in both modes. Steamwoven walks the whole way (the corridor);
    // Original's walk is one planned run that ends part way (DOC4: "the run ends after about a second and each later standpoint step starts it again"), so the check is that Doc left the cell he was put on.
    private static QuestStep[] OneTileCloser_(RuleMode mode) =>
    [
        new("ARC-SCRIPT-4310 the edge of the far-walk rule: Doc stands one tile nearer (31 in x) and a script's walk to the clinic tile plans in both rule modes (DOC4)", world =>
        {
            world.PlaceNpc(Doc, OneTileCloser);
            world.WalkNpc(Doc, Clinic);
            var range = mode == RuleMode.Original ? 30 : 1;
            world.WaitUntil(() => world.CellOf(world.EntityOf(Doc)) is { } at && Math.Max(Math.Abs(at.X - Clinic.X), Math.Abs(at.Y - Clinic.Y)) <= range, ToTheClinic);
            world.ProbeNear(Doc, Clinic, range);
        }, [new("npc-placed", "1280", "90249,84179 placed"), new("at", "1280", mode == RuleMode.Original ? "within 30 of 90218,84155" : "within 1 of 90218,84155")]),
    ];

    // The cells the hero's view visits to leave Doc's sector: ten of them load at least 20 sectors, more than the cache's 16 slots (a view square here spans two sectors), each four sectors from the last.
    private static IEnumerable<CellCoord> AwayViews() => Enumerable.Range(1, 10).Select(i => new CellCoord(DocSector.X - 256 * i, DocSector.Y));

    private static QuestStep[] OriginalWalk() =>
    [
        new("ARC-SCRIPT-4299 #4165 Original (ledger DOC4): the far walk does not start at 32 tiles in x, Doc stays where the talk ended", world =>
        {
            world.Wait(ToTheClinic);
            world.ProbeBeyond(Doc, Clinic, 31);
            world.ProbeSector(DocSector);
        }, [new("at", "1280", "beyond 31 of 90218,84155"), new("sector", "1410,1315", "loaded")]),
        new("ARC-SCRIPT-4310 Original (ledger DOC5): the hero's view leaves, Doc's sector is dropped from the cache", world =>
        {
            foreach (var view in AwayViews()) { world.PanView(view); world.Wait(3); }
            world.ProbeSector(DocSector);
            world.Wait(80); // the sector stays away longer than 3,000 ms of game time: the fold of its return is marked (RL8)
        }, [new("sector", "1410,1315", "dropped")]),
        new("ARC-SCRIPT-4310 Original (ledger DOC5): the view comes back, the sector loads and folds, Doc's first tick runs the forced standpoint step and relocates him to the clinic tile", world =>
        {
            world.PanView(null);
            world.WaitUntil(() => world.CellOf(world.EntityOf(Doc)) is { } at && Math.Max(Math.Abs(at.X - Clinic.X), Math.Abs(at.Y - Clinic.Y)) <= 1, 200);
            world.ProbeNear(Doc, Clinic, 1);
            world.ProbeSector(DocSector);
        }, [new("fold", "1410,1315", "marked=True"), new("at", "1280", "within 1 of 90218,84155"), new("sector", "1410,1315", "loaded")]),
    ];

    private static QuestStep[] SteamwovenWalk() =>
    [
        new("ARC-AI-4580: the free body settles at the payment walk's day post and the next route pass accepts it", world =>
        {
            var id = world.EntityOf(Doc);
            var map = world.Area.Snapshot.RuntimeMap;
            AreaCompanion Body() => world.Group()!.Companions.Single(c => c.Entity == id);
            Assert.AreEqual(CompanionStanding.Free, Body().Standing);
            Assert.AreEqual(House, Body().Template.HomeWorld);
            Assert.AreEqual(new AreaRouteLocation(90218, 84155), AreaUseScriptHost.Standpoint(world.Session, map, id, day: true));
            Assert.AreEqual(new AreaRouteLocation(90240, 84183), AreaUseScriptHost.Standpoint(world.Session, map, id, day: false));

            // CellOf reads the group's live committed cell first. Entry can precede the end of the step.
            Assert.IsTrue(world.WaitUntil(() => world.CellOf(id) == Clinic && Body().Grid.State.Phase == MovementPhase.Settled, ToTheClinic),
                $"Doc stopped at {world.CellOf(id)} with {world.Ai.TraceOf(id)?.Route}");
            // The trace retains the last verdict, possibly from the approach. Clear only its diagnostic field.
            if (world.Ai.TraceOf(id) is { } previous) previous.Route = null;
            Assert.IsTrue(world.WaitUntil(() => world.Ai.TraceOf(id)?.Route != null, 400), "No fresh route decision after arrival");
            Assert.IsTrue(NpcRouteRules.IsDay(world.Session.QueryClockSnapshot().Hour));
            Assert.AreEqual("standpoint AtStandpoint", world.Ai.TraceOf(id)?.Route);
            Assert.AreEqual(CompanionStanding.Free, Body().Standing);
            Assert.AreEqual(MovementPhase.Settled, Body().Grid.State.Phase);
            Assert.AreEqual(Clinic, world.Ai.Tile(id));
            world.ProbeNear(Doc, Clinic, 0);
        }, [new("at", "1280", "within 0 of 90218,84155")]),
    ];

    // Seeds whose rolls bring a set-up about: Doc keeps the dead robber as his focus long enough for the click to find the talk still waiting (he always does for a frame), and the beast hears him in both rule modes; both are rare.
    // A change of the frames before, as of the hero's walk or of a creature's place, moves them.
    private const uint TalkWaits = 26, BeastHears = 86;

    /// <summary>
    /// The payment talk is asked for while Doc still has the last robber as his focus. Under the Original rules it is refused and never asked again (ledger R6729-2, R6729-4). In both rule modes a click on him opens the same
    /// talk: also after a load dropped the waiting one, and a click while it waits opens it once.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, false, DisplayName = "Original: lost, then a click")]
    [DataRow(RuleMode.Steamwoven, true, DisplayName = "Steamwoven: dropped by a load, then a click")]
    [DataRow(RuleMode.Steamwoven, false, DisplayName = "Steamwoven: a click while it waits")]
    public void A_click_on_Doc_opens_the_payment_talk(RuleMode mode, bool dropped)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        foreach (var step in Prefix(TalkWaits)[..^1]) step.Act(world);
        world.UseRules(mode);
        var from = world.Log.Events.Count;
        QuestEvent[] Talk() => [.. world.Log.Events.Skip(from).Select(e => e.Event).Where(e => e.Subject == "1280" && e.Kind is ("heartbeat-talk" or "dialog-none" or "dialog-waits" or "dialog-open"))];
        Fight(world, () => Talk().Length > 0);
        if (dropped) world.Dialog.Flow.ForgetAsked();
        if (dropped || mode == RuleMode.Original) world.Wait(100);
        if (mode == RuleMode.Original) CollectionAssert.AreEqual(new QuestEvent[] { new("heartbeat-talk", "1280", "1280:2"), new("dialog-none", "1280", "DialogStartRefused") }, Talk());
        else CollectionAssert.AreEqual(new QuestEvent[] { new("heartbeat-talk", "1280", "1280:2"), new("dialog-waits", "1280") }, Talk());
        world.TalkTo(Doc);
        Assert.IsTrue(world.WaitUntil(() => world.Dialog.Open is not null, 100));
        Assert.IsTrue(world.Dialog.Open?.Options.Any(o => o.ResponseId.Value == PaymentReplies[0]), "the payment talk's first reply");
        world.Wait(20);
        Assert.AreEqual(1, Talk().Count(e => e.Kind == "dialog-open"));
        Assert.AreEqual(0, world.Dialog.Flow.Waiting.Count);
    }

    /// <summary>
    /// Ledger R6739-1 to R6739-4: a wild beast wanders outside the west wall of Doc's house and with this seed hears him before the hero comes. It takes him as its target, as in the original; he cannot get at it through
    /// the wall and stays calm in both rule modes, so the first talk of the quest opens.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_first_talk_opens_while_a_beast_behind_the_wall_is_after_Doc(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        world.AddCompanion(Virgil);
        world.UseResidency();
        world.UseRules(mode);
        world.Session.RestoreRandom(new(BeastHears, 0));
        world.StartAi();
        world.Arrive();
        world.WaitUntil(() => world.Log.Of("said").Any(e => e.Subject == "1324"), 600);
        var doc = world.EntityOf(Doc);
        bool Hunted() => world.Ai.Scene.Npcs.Any(n => world.Ai.Danger(n.Entity) is { State: DangerState.CombatFocus, Focus: { } focus } && focus == doc);
        world.TalkTo(Doc);
        world.Converse(HeartbeatReplies);
        Assert.IsTrue(world.WaitUntil(Hunted, 300), "set-up: with this seed the beast is after Doc");
        Assert.AreEqual(DangerState.None, world.Ai.ReadDanger(doc), "he stays calm");
        world.TalkTo(Doc);
        Assert.IsTrue(world.Log.Of("dialog-open").Any(e => e.Subject == "1280"), "the first talk opens");
    }

    [TestMethod, TestCategory("RealData")]
    public void Doc_settles_at_the_day_post_from_the_reported_payment_cell()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var results = QuestRunner.Run(world, [.. Prefix(), .. Payment(RuleMode.Steamwoven, new(90248, 84179)), .. SteamwovenWalk()]);
        Assert.IsFalse(results.Any(r => r.Failed), QuestRunner.Report(results));
    }

    [TestMethod, TestCategory("RealData")]
    public void The_Shrouded_Hills_chain_with_the_original_rules_from_the_payment_talk_on()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var results = QuestRunner.Run(world, Steps(RuleMode.Original));
        Console.WriteLine("ARC-SCRIPT-4299 original scenario\n" + QuestRunner.Report(results) + "\nlog:\n" + world.Log);
        var failed = results.Where(r => r.Failed).ToArray();
        Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
    }

    /// <summary>The whole chain with other rolls: no step may depend on the luck of the default ones.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(0u, DisplayName = "Shrouded Hills seed 00")]
    [DataRow(1u, DisplayName = "Shrouded Hills seed 01")]
    [DataRow(2u, DisplayName = "Shrouded Hills seed 02")]
    [DataRow(3u, DisplayName = "Shrouded Hills seed 03")]
    [DataRow(4u, DisplayName = "Shrouded Hills seed 04")]
    [DataRow(5u, DisplayName = "Shrouded Hills seed 05")]
    [DataRow(6u, DisplayName = "Shrouded Hills seed 06")]
    [DataRow(7u, DisplayName = "Shrouded Hills seed 07")]
    [DataRow(8u, DisplayName = "Shrouded Hills seed 08")]
    [DataRow(9u, DisplayName = "Shrouded Hills seed 09")]
    [DataRow(10u, DisplayName = "Shrouded Hills seed 10")]
    [DataRow(11u, DisplayName = "Shrouded Hills seed 11")]
    [DataRow(12u, DisplayName = "Shrouded Hills seed 12")]
    [DataRow(13u, DisplayName = "Shrouded Hills seed 13")]
    [DataRow(14u, DisplayName = "Shrouded Hills seed 14")]
    [DataRow(15u, DisplayName = "Shrouded Hills seed 15")]
    [DataRow(TalkWaits, DisplayName = "Shrouded Hills, the payment talk waits for Doc")]
    [DataRow(303u, DisplayName = "Shrouded Hills seed 303")]
    public void The_Shrouded_Hills_chain_runs_with_any_rolls(uint seed)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        List<QuestStepResult> results = [];
        // A step's own assertion throws out of the runner: the log names the step before it.
        try { foreach (var step in Steps(seed: seed)) results.AddRange(QuestRunner.Run(world, [step])); }
        finally { Console.WriteLine($"seed {seed}\n" + QuestRunner.Report(results) + "\nlog:\n" + world.Log); }
        var failed = results.Where(r => r.Failed).ToArray();
        Assert.AreEqual(0, failed.Length, $"seed {seed}, scenario steps failed:\n" + QuestRunner.Report(failed));
    }

    /// <summary>
    /// Issue #6772: a townsman who saw Virgil strike a robber flees from him (set up here: few rolls bring it about), so after the fight a guard of the townsman's origin takes Virgil for his foe. Under the Original rules, taken here
    /// once the robbers are dead, that is right; under the Steamwoven rules no guard does.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void With_a_frightened_townsman_the_guards_of_the_original_turn_on_Virgil(RuleMode mode, bool turn)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        foreach (var step in Prefix(TalkWaits)[..^1]) step.Act(world);
        // The fight itself runs with the Steamwoven rules in both rows, so that the same scene stands after it.
        Fight(world, () => world.Flag(2108));
        Assert.IsTrue(world.Flag(2108), "the robbers are dead");
        var virgil = world.EntityOf(Virgil);
        var at = world.CellOf(virgil)!.Value;
        var townsman = world.Ai.Scene.Npcs.Where(n => world.ScriptOf(n.Entity) == "1823" && !world.Session.QueryNpcDeadByLife(n.Entity) && world.Ai.Tile(n.Entity) is not null)
            .OrderBy(n => world.Ai.Tile(n.Entity) is { } tile ? Math.Max(Math.Abs(tile.X - at.X), Math.Abs(tile.Y - at.Y)) : int.MaxValue).First().Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SetDangerState(world.Session.Version, new() { Entity = townsman, State = DangerState.Flee, Target = SessionCombatant.Critter(virgil) }).Disposition);
        Assert.IsTrue(world.Ai.Danger(townsman) is { State: DangerState.Flee, Source: { } source } && source == virgil, "set-up: the townsman runs from Virgil");
        world.UseRules(mode);
        // The guard's fight with him, not a blow that lands: that is the luck of the rolls.
        bool Fought() => world.Ai.Scene.Npcs.Any(n => world.ScriptOf(n.Entity) == "1934" && world.Ai.Danger(n.Entity) is { State: DangerState.CombatFocus, Focus: { } focus } && focus == virgil);
        Assert.IsFalse(Fought(), "set-up: no guard fights him yet");
        // Asked while Virgil fights nobody (he answers in the frame a guard goes for him): a guard that only struck back would prove nothing.
        var chosen = false;
        world.WaitUntil(() =>
        {
            chosen |= world.Ai.Danger(virgil).State == DangerState.None && world.Ai.Scene.Npcs.Any(n => world.ScriptOf(n.Entity) == "1934"
                && HostilityRules.FindTarget(world.Ai, n.Entity, world.Session.Rules.Combat) is { Step: ScanStep.AllyHelp } scan && scan.Target == virgil);
            return Fought();
        }, 400);
        Assert.AreEqual((turn, turn), (chosen, Fought()), "a guard takes Virgil for his foe on the townsman's behalf, and fights him");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_Shrouded_Hills_chain_runs_as_the_original_does()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var results = QuestRunner.Run(world, Steps());
        Console.WriteLine("ARC-SCRIPT-4149 scenario\n" + QuestRunner.Report(results) + "\nlog:\n" + world.Log);
        var failed = results.Where(r => r.Failed).ToArray();
        Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
    }
}
