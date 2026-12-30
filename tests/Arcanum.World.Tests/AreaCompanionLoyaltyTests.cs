using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-045 in the AREA viewer: the loyalty step on a companion's AI tick with the follow-goal gate, the wait timer through
/// the event pump with the area's reaction facts, and AL arming the followers. Over the strict owner fixture, whose scenery
/// body at (5,1) stands in for the companion (see <see cref="AreaCompanionTests"/>); the PC stands on the spawn (6,1).
/// </summary>
[TestClass]
public sealed class AreaCompanionLoyaltyTests
{
    private const CompanionLoyalty ReactionMarks = CompanionLoyalty.CheckLeader | CompanionLoyalty.TestReaction;

    private sealed record Fixture(AreaStepSnapshot Steps, AreaCompanionTemplate Template, AreaSnapshot Area);

    private static Fixture Load()
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var area = source.Owner.LoadStrict();
        var steps = AreaOwnerFixture.Steps(area, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        var scenery = area.Objects.Single(o => o.WorldX == AreaGridSession.ChartOriginX + 5 && o.WorldY == AreaGridSession.ChartOriginY + 1);
        // Its dialog attachment, so the shown host can list it as a carried companion (as AreaVisitorTalkTests does).
        var scripts = new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null,
            [new AreaSparseElement(ScrPoint.Dialog, [0, 0, AreaCompanionRoster.Virgil.ScriptId])], null);
        var row = scenery with { PrototypeNumber = AreaCompanionRoster.Virgil.Prototype, EffectiveFields = [.. scenery.EffectiveFields.Where(f => f.Slot != 31), scripts] };
        var speaker = new AreaSpeaker(0, row, AreaCompanionRoster.Virgil.ScriptId, scenery.WorldX!.Value, scenery.WorldY!.Value);
        return new(steps, AreaCompanionTemplate.From([speaker], AreaScenePlan.Create(area), area.Visuals, AreaChart.Exterior, new(1)).Single(), area);
    }

    private static PartyConsentFacts? Facts(AreaCompanion companion) => AreaCompanionRoster.Facts(companion.Facts, 0, 50);

    [TestMethod]
    public void A_written_level_or_alignment_changes_the_loyalty_facts_of_a_companion_already_in_the_group()
    {
        // ARC-MAGIC-1642 (AC1, AC2): the template's facts were built once; a later stat write (a TraitIdx or adjust stat 137) is read at each use.
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        var state = new AreaConversationState(session, new(1), [companion.Entity], 50);
        var before = AreaCompanionLoyalty.Facts(session, companion, state)!;
        Assert.AreEqual((companion.Facts.Alignment, companion.Facts.Level), (before.NpcAlignment, before.NpcLevel));

        var map = new SessionMapId(1);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, map, companion.Entity, AreaCompanionData.AlignmentStat, -321).Disposition);
        var after = AreaCompanionLoyalty.Facts(session, companion, state)!;
        Assert.AreEqual((-321, before.NpcLevel), (after.NpcAlignment, after.NpcLevel));

        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, map, companion.Entity, AreaCompanionData.LevelStat, 17).Disposition);
        var both = AreaCompanionLoyalty.Facts(session, companion, state)!;
        Assert.AreEqual((-321, 17), (both.NpcAlignment, both.NpcLevel));
        Assert.AreEqual(before.NpcAlignment, companion.Facts.Alignment, "the template itself is unchanged");
    }

    // ARC-AI-5567 (0x4AD950 → 0x4C0CC0): the loyalty step, a talk with the carried companion and the wait timer's event read the companion's own base and race.
    [TestMethod]
    public void The_loyalty_step_the_talk_and_the_wait_timer_read_the_companions_own_reaction_facts()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var speaker = f.Template.Speaker;
        var npc = AreaAiFollowerTests.Npc(0, new(5, 1), reactionBase: 60, race: Arcanum.Simulation.Character.CharacterRace.Orc);
        var scripts = speaker.Row.EffectiveFields.Single(field => field.Slot == 31);
        var template = f.Template with { Speaker = speaker with { Row = speaker.Row with { Type = 16, EffectiveFields = [.. npc.EffectiveFields.Where(field => field.Slot != 31), scripts] } } };
        var companion = AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0)).Companions.Single();
        var host = AreaVisitorTalkTests.Shown(f.Area, session);
        var talking = host.AdmitVisitor(template, out var refusal) ?? throw new AssertFailedException(refusal ?? "refused");
        var expected = 60 + Arcanum.Simulation.Reaction.ReactionRules.RaceReaction(Arcanum.Simulation.Character.CharacterRace.Orc, Arcanum.Simulation.Character.CharacterRace.Human);
        Assert.AreEqual((expected, expected), (host.State.Reaction(talking.Index), AreaCompanionLoyalty.Facts(session, companion, host.State)!.Reaction));
        Assert.AreEqual(host.State.NpcFactsFor(talking.Index), new AreaEventWorld(() => null, () => host).ReactionNpcFacts(new(1), companion.Entity));
    }

    // ARC-WORLD-5119: the loyalty step's consent facts of a companion already in the group (its template's facts were built before) carry the effects the session added to it.
    [TestMethod]
    public void An_effect_added_in_the_session_changes_the_loyalty_facts_of_a_companion_already_in_the_group()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var template = f.Template with { Facts = f.Template.Facts with { Level = 5, StoredLevel = 5, Alignment = 100, StoredAlignment = 100 } };
        var companion = AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0)).Companions.Single();
        var state = new AreaConversationState(session, new(1), [companion.Entity], 50);
        var target = SessionLifeTarget.Critter(companion.Entity, new LifeFacts(), default);
        var effect = new SessionEffectDefinition(216, [new(Arcanum.Data.Characters.EffectAttributeKind.Stat, AreaCompanionData.AlignmentStat, Arcanum.Data.Characters.EffectChangeOperator.Add, -50),
            new(Arcanum.Data.Characters.EffectAttributeKind.Stat, AreaCompanionData.LevelStat, Arcanum.Data.Characters.EffectChangeOperator.Add, 2)]);
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, target, effect, Arcanum.Simulation.Character.EffectCause.Item, 4).Failure);
        var consent = AreaCompanionLoyalty.Facts(session, companion, state)!;
        Assert.AreEqual((-100, 13), (consent.NpcAlignment, consent.NpcLevel), "four entries over the stored values");
        Assert.AreEqual(GameSessionFailure.None, session.RemoveNpcEffect(session.Version, target, 216, 4).Failure);
        consent = AreaCompanionLoyalty.Facts(session, companion, state)!;
        Assert.AreEqual((100, 5), (consent.NpcAlignment, consent.NpcLevel), "the effects gone");
    }

    [TestMethod]
    public void Written_stats_go_under_the_effect_modifiers_and_the_clamp_of_the_facts()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var row = f.Template.Speaker.Row;
        var entity = AreaConversationState.EntityId(row);
        var facts = f.Template.Facts with
        {
            Level = 5, Alignment = 100,
            LevelModifiers = [new(Arcanum.Simulation.Character.StatModifierOperator.Add, 2)],
            AlignmentModifiers = [new(Arcanum.Simulation.Character.StatModifierOperator.Add, 50)],
        };
        Assert.AreSame(facts, AreaWrittenCritterFields.Refresh(session, row, facts), "nothing written: the facts themselves");
        Assert.AreSame(facts, AreaWrittenCritterFields.Refresh(null, row, facts), "no session: the facts themselves");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, new SessionMapId(1), entity, AreaCompanionData.AlignmentStat, 980).Disposition);
        var read = AreaWrittenCritterFields.Refresh(session, row, facts);
        Assert.AreEqual((5, AreaCompanionData.MaxAlignment), (read.Level, read.Alignment), "level not written: kept; alignment 980 + 50 clamped");
    }

    [TestMethod]
    public void The_ai_tick_delay_grows_with_the_distance_to_the_pc()
    {
        Assert.AreEqual(250, AreaCompanionLoyalty.AiTickDelayMs(0));
        Assert.AreEqual(250 + 4750 * 4 / 30, AreaCompanionLoyalty.AiTickDelayMs(4));
        Assert.AreEqual(5000, AreaCompanionLoyalty.AiTickDelayMs(30));
        Assert.AreEqual(5000, AreaCompanionLoyalty.AiTickDelayMs(31));
        Assert.AreEqual(5000, AreaCompanionLoyalty.AiTickDelayMs(-1));
        Assert.AreEqual(AreaCompanionLoyalty.MaxAiTickDelayMs, AreaCompanionLoyalty.AiTickDelayMs(long.MaxValue));
    }

    [TestMethod]
    public void A_following_companions_ai_tick_runs_the_loyalty_step_unless_a_run_of_its_walk_lives()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), StepDuration.Of(1)) { Occupancy = group.OccupancyForPc };
        var state = new AreaConversationState(session, new(1), [companion.Entity], 50);

        // A free companion has no tick.
        Assert.AreEqual(0, group.Loyalty(session, pc.State, SimulationTime.At(0), Facts).Count);
        Assert.IsNull(companion.NextAiTick);

        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity, Facts(companion)!, false).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AdjustReaction(session.Version, companion.Entity, state.NpcFactsFor(0), state.PcFacts, -5).Disposition);
        Assert.AreEqual(ReactionMarks, session.QueryCompanion(companion.Entity).Loyalty);
        var first = group.Loyalty(session, pc.State, SimulationTime.At(0), Facts).Single();
        Assert.AreEqual((GameSessionDisposition.Changed, LoyaltyStepKind.Stayed, CompanionLoyalty.None),
            (first.Result.Disposition, first.Result.Step!.Value.Kind, session.QueryCompanion(companion.Entity).Loyalty));
        // One cell from the PC: the next tick is 250 + 4750 / 30 = 408 ms later.
        Assert.AreEqual(SimulationTime.At(408, 1000), companion.NextAiTick);
        Assert.AreEqual(0, group.Loyalty(session, pc.State, SimulationTime.At(407, 1000), Facts).Count, "not due yet");
        Assert.AreEqual(1, group.Loyalty(session, pc.State, SimulationTime.At(408, 1000), Facts).Count);
        // A host clock that went back further than any delay (a fresh actor session) makes the tick due at once.
        Assert.AreEqual(1, group.Loyalty(session, pc.State, SimulationTime.At(100), Facts).Count);
        Assert.AreEqual(0, group.Loyalty(session, pc.State, SimulationTime.At(99_600, 1000), Facts).Count, "0.8 s back: still waits");
        Assert.AreEqual(1, group.Loyalty(session, pc.State, SimulationTime.At(0), Facts).Count);

        // While a run of its walk lives (here an ordered one) the step does not run (decision D5), and the marks stay.
        Assert.IsTrue(companion.Follow.WalkTo(new(8, 1), companion.Grid.State.Time));
        Assert.IsTrue(companion.FollowGoal);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AdjustReaction(session.Version, companion.Entity, state.NpcFactsFor(0), state.PcFacts, -5).Disposition);
        var gated = group.Loyalty(session, pc.State, SimulationTime.At(110), Facts).Single();
        Assert.AreEqual((GameSessionDisposition.NoChange, LoyaltyStepKind.GoalRunning), (gated.Result.Disposition, gated.Result.Step!.Value.Kind));
        Assert.AreEqual(ReactionMarks, session.QueryCompanion(companion.Entity).Loyalty);
        // A conversation with it interrupts the goal; the next tick runs the step.
        group.InterruptGoals(companion.Key);
        Assert.IsFalse(companion.FollowGoal);
        Assert.AreEqual(LoyaltyStepKind.Stayed, group.Loyalty(session, pc.State, SimulationTime.At(120), Facts).Single().Result.Step!.Value.Kind);
        Assert.AreEqual(CompanionLoyalty.None, session.QueryCompanion(companion.Entity).Loyalty);
        // No facts: no step.
        Assert.AreEqual(0, group.Loyalty(session, pc.State, SimulationTime.At(130), _ => null).Count);

        // A refused check makes it leave: free, jilted, its refusal lines named.
        var left = group.Loyalty(session, pc.State, SimulationTime.At(140), c => AreaCompanionRoster.Facts(c.Facts, 0, -1000)).Single();
        Assert.AreEqual(LoyaltyStepKind.Left, left.Result.Step!.Value.Kind);
        Assert.AreEqual("left, refusal lines 1800-1899 (Dislike)", AreaCompanionLoyalty.Shown(left.Result.Step.Value));
        StringAssert.Contains(AreaCompanionLoyalty.Log(companion, left.Result), "ARC-WORLD-045 loyalty script=1324 disposition=Changed");
        Assert.AreEqual((CompanionStanding.Free, true), (companion.Standing, session.QueryCompanion(companion.Entity).Jilted));
        Assert.AreEqual(0, group.Loyalty(session, pc.State, SimulationTime.At(150), Facts).Count);
    }

    // The original asks 0x423300 before the step (ledger OL18): the first run whose bottom goal has no no-interrupt flag. The spread out order leaves goal 69 on the follower for as long as the hero stands near.
    [TestMethod]
    [DataRow(GoalType.SpreadOut, true)]
    [DataRow(GoalType.EyeCandy, true)]
    [DataRow(GoalType.RunNear, false)]
    public void The_loyalty_step_runs_beside_a_spread_out_run_and_not_beside_a_main_run(GoalType goal, bool runs)
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), StepDuration.Of(1)) { Occupancy = group.OccupancyForPc };
        var state = new AreaConversationState(session, new(1), [companion.Entity], 50);
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity, Facts(companion)!, false).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AdjustReaction(session.Version, companion.Entity, state.NpcFactsFor(0), state.PcFacts, -5).Disposition);
        var combat = new AreaCombatHost(new AreaInventoryHost([]), session: () => session);
        var scene = AreaAiEmptyScene.On(1, AreaChart.Exterior, f.Steps, [], combat, () => null) with { Shared = AreaAiEmptyScene.Shared with { Followers = new AreaAiFollowers(group, () => group, AreaChart.Exterior) } };
        var host = new AreaAiHost(session, scene, new AreaEventWorld(() => combat, () => null), new AreaCombatWorld(1, () => [], _ => null));
        Assert.IsTrue(session.StartGoal(new(companion.Entity, GoalStarters.NoInterrupt, new GoalFrame(goal, AiSchedulerRules.Pc)), new OpenPorts()).Started);

        var steps = AreaCompanionFrame.Loyalty(group, session, pc.State, SimulationTime.At(0), state, host);

        Assert.AreEqual(runs ? 1 : 0, steps.Count);
        Assert.AreEqual(runs ? CompanionLoyalty.None : ReactionMarks, session.QueryCompanion(companion.Entity).Loyalty, "the step settles the marks");
        Assert.AreEqual(1, session.QueryGoals().RunsOf(companion.Entity).Length, "the run goes on");
    }

    private sealed class OpenPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // ARC-MAGIC-1189 (ledger TT10, SP2): a companion's own follow walk asks the group's trap check before each step, with its entity and the world cell of the tile.
    [TestMethod]
    public void A_companions_own_walk_refuses_a_step_onto_a_tile_where_it_spots_a_trap()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        var step = default(AdmissionKey) with { From = new(5, 1), To = new(6, 1) };
        Assert.IsNull(companion.Grid.StepCharge!(step, Arcanum.World.MovementGait.Walk), "no check without the hook: the step is charged nothing");
        var asked = new List<(string Entity, CellCoord Cell)>();
        var spots = false;
        group.StepTrap = (entity, cell) => { asked.Add((entity, cell)); return spots; };
        Assert.IsNull(companion.Grid.StepCharge(step, Arcanum.World.MovementGait.Walk), "a trap not spotted: the step goes");
        spots = true;
        Assert.AreEqual(AreaCompanionGroup.TrapSpottedReason, companion.Grid.StepCharge(step, Arcanum.World.MovementGait.Walk), "a spotted trap refuses the step");
        var world = AreaChart.Exterior.ToWorld(new CellCoord(6, 1));
        Assert.AreEqual(2, asked.Count);
        Assert.IsTrue(asked.All(a => a.Entity == companion.Entity && a.Cell == new CellCoord((int)world.X, (int)world.Y)), "the companion's entity and the tile's world cell");
        // A companion the AI host holds takes the host's steps, whose walk check rolled already: its own gate asks nothing.
        group.HeldByAi = _ => true;
        asked.Clear();
        Assert.IsNull(companion.Grid.StepCharge(step, Arcanum.World.MovementGait.Walk));
        Assert.AreEqual(0, asked.Count);
        group.HeldByAi = null;
        // A grid built again (a turn in place, a jump) keeps the check.
        var before = companion.Grid;
        var at = companion.Grid.State.CommittedCell;
        group.FaceTo(companion.Entity, new CellCoord(at.X, at.Y + 1));
        Assert.AreNotSame(before, companion.Grid, "the turn built the grid again");
        Assert.AreEqual(AreaCompanionGroup.TrapSpottedReason, companion.Grid.StepCharge!(step, Arcanum.World.MovementGait.Walk), "the rebuilt grid keeps the trap gate");
    }

    [TestMethod]
    public void The_loyalty_step_waits_for_the_run_after_the_hero_and_runs_again_once_the_companion_has_come_up_to_him()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity, Facts(companion)!, false).Disposition);
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), StepDuration.Of(1)) { Occupancy = group.OccupancyForPc };
        var state = new AreaConversationState(session, new(1), [companion.Entity], 50);
        var time = 0;
        var kinds = new List<(bool Alive, LoyaltyStepKind Kind)>();
        void Frames(int count, NeighborDirection? walk = null)
        {
            for (var i = 0; i < count; i++)
            {
                var frontier = SimulationTime.At(++time, 4);
                var input = walk is { } d && i == 0 ? new[] { new InputBatch(SimulationTime.At(time, 4), [MovementInput.Set(time, ActorIntent.Toward(d))]) } : [];
                pc.Advance(frontier, input);
                group.Drive(session, pc.State, frontier);
                var alive = companion.Follow.Route.Status == RouteFollowStatus.Following || companion.Grid.State.Phase != MovementPhase.Settled;
                foreach (var (_, result) in group.Loyalty(session, pc.State, frontier, Facts)) kinds.Add((alive, result.Step!.Value.Kind));
            }
        }
        void Arm() => Assert.AreEqual(GameSessionDisposition.Changed, session.AdjustReaction(session.Version, companion.Entity, state.NpcFactsFor(0), state.PcFacts, -5).Disposition);
        Frames(4);
        Assert.IsFalse(companion.FollowGoal, "next to the PC it holds");
        Arm();
        Frames(4 * 9 - 1, NeighborDirection.XPlus);
        Frames(1); pc.Advance(SimulationTime.At(++time, 4), [new(SimulationTime.At(time, 4), [MovementInput.Set(time, ActorIntent.Neutral)])]);
        Frames(4 * 14);
        Assert.AreEqual(RouteFollowStatus.Arrived, companion.Follow.Route.Status);
        Assert.IsFalse(companion.FollowGoal, "the arrival ended the whole run");
        Assert.IsTrue(kinds.Any(k => k.Alive), "setup: a pass came during the run");
        Assert.IsTrue(kinds.All(k => k.Kind == (k.Alive ? LoyaltyStepKind.GoalRunning : LoyaltyStepKind.Stayed)), string.Join(' ', kinds));
        Assert.AreEqual(CompanionLoyalty.None, session.QueryCompanion(companion.Entity).Loyalty);
        // Armed again after the walk: the next pass settles it.
        Arm();
        Frames(4);
        Assert.AreEqual(CompanionLoyalty.None, session.QueryCompanion(companion.Entity).Loyalty, "the step runs at the pass after the arrival");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, companion.Entity).Disposition);
        Frames(1);
        Assert.IsFalse(companion.FollowGoal, "waiting ends it");
    }

    // 0x4AC380 asks the follow starter before it tests for a run: beyond the start distance a run was just started, also one that finds no way; a follower that cannot act starts none (0x4348E0).
    [TestMethod]
    [DataRow(FollowHold.Entangled, 11, LoyaltyStepKind.GoalRunning), DataRow(FollowHold.Held, 11, LoyaltyStepKind.Left), DataRow(FollowHold.Entangled, 9, LoyaltyStepKind.Left)]
    public void Beyond_the_start_distance_a_follower_without_a_way_does_not_judge_the_hero_but_one_that_cannot_act_does(FollowHold hold, int hero, LoyaltyStepKind expected)
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        group.HoldOf = _ => hold;
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity, Facts(companion)!, false).Disposition);
        // The companion stands on (5,1): the hero is 6 tiles away, or 4.
        var pc = MovementState.CreateSettled(new ActorBinding("CHART", "HERO", "TEST", "CAP", "CAP_FP", "PROFILE", "INPUT_FP", 1), new CellCoord(hero, 1), SimulationTime.At(1), NeighborDirection.XPlus);
        group.Drive(session, pc, SimulationTime.At(1));
        Assert.IsFalse(companion.FollowGoal, "no run lives");
        var step = group.Loyalty(session, pc, SimulationTime.At(1), c => AreaCompanionRoster.Facts(c.Facts, 0, -1000)).Single().Result.Step!.Value;
        Assert.AreEqual(expected, step.Kind);
    }

    private sealed class Objects(string entity) : IAreaEventObjects
    {
        public LifeFacts? Facts(string id) => null;
        public bool HasObject(string id) => id == entity;
    }

    [TestMethod]
    public void A_wait_timer_jilts_through_the_pump_with_the_areas_reaction_facts()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var entity = f.Template.Entity;
        var host = AreaVisitorTalkTests.Shown(f.Area, session);
        host.AdmitVisitor(f.Template, out _);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        // Virgil's own wait index 6 has no timer; an index of 1 waits 15 minutes.
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, entity, AreaCompanionRoster.WaitFacts(AreaCompanionRoster.Virgil)).Disposition);
        Assert.IsNull(session.QueryWaitTimer(entity));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, entity,
            AreaCompanionRoster.WaitFacts(AreaCompanionRoster.Virgil with { WaitIndex = 1 })).Disposition);
        var deadline = session.QueryWaitTimer(entity)!.Value;

        var world = new AreaEventWorld(() => new Objects(entity), () => host);
        Assert.AreEqual(host.State.NpcFactsFor(0), world.ReactionNpcFacts(new(1), entity));
        Assert.AreEqual(AreaConversationState.DiagnosticPc, world.ReactionPcFacts());
        Assert.IsNull(new AreaEventWorld(() => null, () => null).ReactionPcFacts(), "no conversation host, no facts");
        var pump = new FrameStep(session, world);
        // Host time up to the last whole millisecond before the deadline, then past it (game time runs 8 times host time).
        Assert.AreEqual(0, pump.AdvanceHost((deadline - session.QueryClockSnapshot().GameTimestampMs - 1) / 8).Waits.Count);
        var report = pump.AdvanceHost(10);
        var firing = report.Waits.Single();
        Assert.AreEqual((entity, 8, -24), (firing.Entity, firing.LeaderCharisma, firing.Reaction!.Value.Delta), "2 × (8 − 20) for the diagnostic PC");
        Assert.AreEqual(new SessionCompanion(entity, CompanionStanding.Free, false, false, true, ReactionMarks), session.QueryCompanion(entity));
        Assert.AreEqual(26, host.State.Reaction(0));
        StringAssert.Contains(AreaCompanionLoyalty.Log(firing), $"ARC-WORLD-045 wait expired entity={entity} map=1 charisma=8 reaction=None:-24 failure=None");
    }

    [TestMethod]
    public void An_alignment_change_in_dialog_arms_the_followers()
    {
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, "oid:a").Disposition);
        var state = new AreaConversationState(session, new(1), ["oid:a"], 50);
        Assert.AreEqual(DialogCommandResult.Applied, state.Execute(new AlignmentCommand(AreaConversationState.PcParticipant, DialogReactionMode.Adjust, 7)));
        Assert.AreEqual((7, CompanionLoyalty.CheckLeader | CompanionLoyalty.TestTooGood), (state.Alignment, session.QueryCompanion("oid:a").Loyalty));
        Assert.AreEqual(DialogCommandResult.Applied, state.Execute(new AlignmentCommand(AreaConversationState.PcParticipant, DialogReactionMode.Target, -3)));
        Assert.AreEqual(CompanionLoyalty.CheckLeader | CompanionLoyalty.TestTooGood | CompanionLoyalty.TestTooBad, session.QueryCompanion("oid:a").Loyalty);
        Assert.AreEqual(-3, state.Alignment);
    }
}
