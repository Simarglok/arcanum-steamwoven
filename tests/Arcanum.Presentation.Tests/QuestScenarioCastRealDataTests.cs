using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4773 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S5): the game state of the windowed smoke stage <c>cast</c> (ARC-MAGIC-015, the first cast), headless over the kit's world on the Crash
/// Site, through the casting goal the viewer shares (<see cref="AreaHeroCastGoals"/>). The pane, cursor, click, drawn eye candy and missile, keys, inventory-item cast, maintain bar and hotkey bar stay in the stage.
/// </summary>
[TestClass]
public sealed class QuestScenarioCastRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private sealed record Stage(QuestWorld World, string Npc, SessionLifeTarget Life, CellCoord NpcCell, int NpcStart)
    {
        public GameSessionOwner Session => World.Session;

        // The NPC is raised and healed and the hero rested before a cast, so every cast finds them as the first did.
        public void Restore()
        {
            if (Session.QueryLife(Life).View?.Status is { } was && (was.HitPoints != NpcStart || was.IsDead))
                Session.Heal(Session.Version, Life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            Session.Heal(Session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
        }

        public void Raise() => Session.Heal(Session.Version, Life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
    }

    private static string? Root()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (root is { Length: > 0 }) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    // The weakest living NPC of the window the hero can stand three cells from and see, the hero standing there (the stage's search).
    private static Stage Open(string root)
    {
        var world = QuestWorld.Open(root, Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        var candidates = session.QueryMapInventory(new(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            .Where(c => c.Held && c.Row.Scope == AreaScope.Core && c.Row.WorldX is not null && c.Row.WorldY is not null)
            .Select(c => (c.Entity, c.Row, Build: world.Combat.Build(session, world.MapNumber, c.Entity)))
            .Where(c => c.Build.Combat is not null)
            .OrderBy(c => LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Entity, StringComparer.Ordinal).Take(24).ToArray();
        foreach (var (entity, row, build) in candidates)
        {
            var at = new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
            {
                var start = new CellCoord(at.X + dx * 3, at.Y + dy * 3);
                if (!world.Chart.Contains(world.Chart.ToChart(new(start.X, start.Y))) || !world.Actions.Place(start)) continue;
                world.Frames(1);
                if (world.LineOfFireNow() is not { } lines) continue;
                var trace = LineOfFireRules.Trace(world.HeroCell, 0, 0, at, lines, session.Rules.Combat);
                if (trace.LineFailed || trace.Cost >= LineOfFireRules.ClearShotCover || trace.Blocker is { } blocker && blocker.Key != row.Key) continue;
                var npc = build.Combat!.Target;
                return new(world, entity, npc, at, session.QueryLife(npc).View!.Status.HitPoints);
            }
        }
        Assert.Fail("no NPC of the Crash Site window the hero can stand three cells from and see");
        return null!;
    }

    // A college spell that damages a critter at BEGIN, needs a target and costs fatigue (no spell is named).
    private static bool Damaging(SessionSpellRecord r) => r.Data.Number < SpellRecord.CollegeSpells && r.Data.Cost > 0 && r.Data.Enabled
        && r.Areas.Length > 0 && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets)
        && r.Of(SpellRunAction.Begin).Any(c => c.Type == SpellComponentType.Damage && c.Damage!.Maximum > 0);

    // The first rank-1 college spell the wish picks, in number order. The kit's hero learns none: the cast host takes a cast of any spell, as the pane offers only the known ones (the pane stays in the stage).
    private static SessionSpellRecord Pick(Stage stage, Func<SessionSpellRecord, bool> wanted) =>
        stage.World.SpellRecords.Where(r => r is not null && wanted(r) && r.Data.Number % SpellRecord.Ranks == 0).OrderBy(r => r.Data.Number).First();

    private static SessionSpellRecord MissileSpell(Stage stage) => Pick(stage, r => r.Data.Number < SpellRecord.CollegeSpells && r.Data.Cost > 0 && r.Data.Enabled && r.Areas.Length > 0
        && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && stage.World.MissileArt(r.Data.Number) is not null);

    private static QuestCast Cast(Stage stage, SessionSpellRecord spell)
    {
        var cast = stage.World.HeroCast(spell.Data.Number, stage.Npc, SpellLocation.None);
        Assert.IsTrue(cast.Started, $"the cast of spell {spell.Data.Number} started: {cast.Why}");
        return cast;
    }

    // The goals and then the missile play out; a queued cast whose target the first killed is left waiting on a raised NPC (ARC-MAGIC-1399, QC7).
    private static (int Frames, bool Revived, CellCoord? NpcAtLanding) PlayOut(Stage stage, int? queued = null)
    {
        var world = stage.World;
        var revived = false;
        var frames = 0;
        var ends = world.MissileEnds.Count;
        CellCoord? atLanding = null;
        void Frame()
        {
            world.Frames(1);
            if (atLanding is null && world.MissileEnds.Count > ends) atLanding = world.Ai.Tile(stage.Npc);
        }
        for (; frames < 1200 && world.HeroCasting; frames++)
        {
            if (queued is { } waiting && world.HeroCastState.Queue.Any(q => q.Run == waiting) && stage.Session.QueryLife(stage.Life).View?.Status is { IsActive: false })
            {
                stage.Raise();
                revived = true;
            }
            Frame();
        }
        for (var flying = 0; flying < 400 && world.MissilesInFlight > 0; flying++) Frame();
        Assert.IsFalse(world.HeroCasting, $"the casting goals ended after {frames} frames");
        Assert.AreEqual(0, world.MissilesInFlight, "the missile ended");
        return (frames, revived, atLanding);
    }

    private sealed class RecordingItemTriggers(ISessionItemTriggers inner, SessionSpellCaster caster) : ISessionItemTriggers
    {
        public List<(string Item, string Holder, string? Known)> Calls { get; } = [];
        public bool Supports(string item) => inner.Supports(item);
        public bool Supports(string item, string holder) => inner.Supports(item, holder);
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null)
        {
            Calls.Add((item, holder, caster.Item(item)?.Holder));
            return inner.Fire(eventMask, item, holder, other, tile, runOther);
        }
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => inner.Withdraw(eventMask, item, holder);
        public SessionItemTriggerResult Remove(string item, string holder) => inner.Remove(item, holder);
        public SessionItemTriggerResult EndRuns(string item, string holder) => inner.EndRuns(item, holder);
        public SessionItemTriggerResult Drop(string item, string holder) => inner.Drop(item, holder);
    }

    // ARC-UI-031: every item an NPC of the map holds that reads as an item is the cast host's as its NPC's, at the NPC's location with the inventory flag.
    private static void AssertNpcItemLookup(Stage stage)
    {
        var caster = stage.World.SpellCaster;
        var map = stage.World.MapNumber;
        var placed = 0;
        foreach (var holder in stage.Session.QueryMapInventory(new(map))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc))
        {
            var at = caster.Facts(holder.Entity)?.Location;
            foreach (var item in holder.Items.Where(i => stage.World.Combat.Fields(map, i.Entity)?.Item is not null && !stage.Session.IsItemDestroyed(i.Entity)))
            {
                Assert.AreEqual(holder.Entity, caster.Item(item.Entity)?.Holder, $"the item {item.Entity} is known as its holder's");
                if (at is not { } location) continue;
                var facts = caster.Facts(item.Entity);
                Assert.AreEqual(location, facts?.Location, $"the item {item.Entity} stands at its holder");
                Assert.AreNotEqual(default, facts!.ObjectFlags & SpellTargetObject.Inventory, $"the item {item.Entity} has the inventory flag");
                placed++;
            }
        }
        Assert.IsTrue(placed > 0, "an NPC of the window holds a placed item");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_heros_casts_turn_it_release_at_the_eye_candys_action_frame_and_pay_once_each()
    {
        if (Root() is not { } root) return;
        var stage = Open(root);
        using var world = stage.World;
        var session = stage.Session;
        var spell = Pick(stage, Damaging);
        var caster = world.SpellCaster;
        Assert.IsNotNull(caster.ItemTriggers, "the cast host is built with its item triggers");
        AssertNpcItemLookup(stage);
        var missile = world.MissileArt(spell.Data.Number) is null ? MissileSpell(stage) : null;
        Assert.IsNotNull(missile, "the damaging spell has no missile, so the queued cast and the missile cast are both checked");

        // The first cast's damage step walks worn items through the item triggers: the NPC's are its own and known as its.
        var recorder = new RecordingItemTriggers(caster.ItemTriggers!, caster);
        caster.ItemTriggers = recorder;
        var heroWorn = session.QueryEquipment().Worn.Count;
        var npcWorn = world.SpellCastMap.WornItems(stage.Npc).Count;

        foreach (var cast in new[] { spell, missile })
        {
            var queue = world.MissileArt(cast.Data.Number) is null;
            stage.Restore();
            world.Frames(1);
            var fatigue = session.QueryHeroLife()!.Status.Fatigue;
            var hitPoints = session.QueryLife(stage.Life).View!.Status.HitPoints;
            var logStart = caster.Log.Count;
            var ends = world.HeroCastGoalEnds.Count;
            var missileEnds = world.MissileEnds.Count;
            var queuedStarts = world.HeroCastState.QueuedStarts;
            var untimed = world.HeroCastState.TargetFailedAtStart;
            var heroCell = world.HeroCell;
            world.ForgetHeroTurn();

            var first = Cast(stage, cast);
            var second = queue ? Cast(stage, cast).Run : null;
            Assert.AreEqual(queue ? 1 : 0, world.HeroCastState.Queue.Count, "a second cast is queued while the first goal plays (SU13)");
            world.Frames(1);
            // ARC-MAGIC-018: the goal's start turns the hero toward the NPC (0x42C850).
            var rotation = LineOfFireRules.Rotation(heroCell, stage.NpcCell);
            Assert.AreEqual(DiagnosticGridActor.Octant((NeighborDirection)rotation), world.HeroTurnedOctant, $"the hero turned toward the NPC (rotation {rotation})");
            var (_, revived, npcAtLanding) = PlayOut(stage, second);

            // ARC-MAGIC-1399 (QC7): a first cast that kills its target ends the queued run by event, so its goal does not start; a surviving target lets it play.
            var queuedPlayed = world.HeroCastState.QueuedStarts == queuedStarts + 1;
            if (second is { } queued)
            {
                Assert.AreNotEqual(revived, queuedPlayed, revived ? "the killed target ended the queued cast" : "the queued cast's goal started after the first");
                Assert.IsNull(session.QuerySpellRuns()[queued], "the queued instant run is freed");
            }
            Assert.IsNull(session.QuerySpellRuns()[first.Run!.Value], "the instant run is freed");

            // ARC-MAGIC-017: the cast eye candy times the goal; the release comes at its action frame, within one frame of the clock.
            var goals = queuedPlayed ? 2 : 1;
            Assert.AreEqual(untimed, world.HeroCastState.TargetFailedAtStart, "no goal ended before its eye candy");
            Assert.AreEqual(ends + goals, world.HeroCastGoalEnds.Count, "each goal played its cast eye candy to the end");
            var timing = world.HeroCastGoalEnds[^1];
            var expected = world.CastEyeCandyOf(cast.Data.Number)!;
            Assert.IsFalse(expected.Immediate, "the spell's cast eye candy plays");
            long? release = null;
            expected.Advance(long.MaxValue / 4, () => { release = expected.DueMs; expected.PaceAfterRelease = !queue; return true; });
            Assert.IsNotNull(release, "the eye candy has an action frame");
            var end = expected.DueMs;
            Assert.IsTrue(timing.PlannedReleaseMs >= release && timing.PlannedReleaseMs < release + 50, $"the release is timed at {timing.PlannedReleaseMs} ms, the action frame at {release} ms");
            Assert.IsTrue(timing.PlannedEndMs >= end && timing.PlannedEndMs < end + 50, $"the end is timed at {timing.PlannedEndMs} ms, the eye candy ends at {end} ms");
            // The table plays those waits on the frames' clock: within two frames of 50 ms.
            Assert.IsTrue(Math.Abs(timing.ReleasedAfterMs!.Value - timing.PlannedReleaseMs) <= 100 && Math.Abs(timing.EndedAfterMs!.Value - timing.PlannedEndMs) <= 100,
                $"released after {timing.ReleasedAfterMs} ms and ended after {timing.EndedAfterMs} ms, timed {timing.PlannedReleaseMs} and {timing.PlannedEndMs}");

            var log = caster.Log.Skip(logStart).ToArray();
            Assert.IsTrue(log.Where(e => e.Kind == SpellCastEventKind.FatiguePaid).Sum(e => e.Value) > 0 && session.QueryHeroLife()!.Status.Fatigue < fatigue, "the cast cost fatigue");
            // Each cast pays once: at its own BEGIN, or, for a queued cast whose target died first, when the kill ends its run (QC7).
            Assert.AreEqual(queue ? 2 : 1, log.Count(e => e.Kind == SpellCastEventKind.FatiguePaid), "each cast paid once (SU13, QC7)");
            if (Damaging(cast))
            {
                var damaged = log.Where(e => e.Kind == SpellCastEventKind.Damaged && e.Object == stage.Npc).Sum(e => e.Value);
                var resisted = log.Any(e => e.Kind == SpellCastEventKind.Resisted && e.Object == stage.Npc);
                var after = session.QueryLife(stage.Life).View!.Status.HitPoints;
                Assert.IsTrue(resisted || damaged > 0 && (revived || after == hitPoints - damaged) || after <= 0, $"the NPC resists or takes the damage: {damaged}, resisted {resisted}, hp {hitPoints} -> {after}");
                if (damaged > 0 && heroWorn + npcWorn > 0) Assert.IsTrue(recorder.Calls.Count > 0, "the damage walked the worn items through the item triggers");
            }
            var npcCalls = recorder.Calls.Where(c => c.Holder != SessionSpellCaster.Hero).ToArray();
            Assert.IsTrue(npcCalls.All(c => c.Holder == stage.Npc && c.Known == c.Holder), "every NPC item the damage step walked is the target's and known as its");

            // ARC-MAGIC-018: a missile flies one leg of the line's steps to the NPC and arrives.
            if (queue) Assert.AreEqual(missileEnds, world.MissileEnds.Count, "a spell without a missile art launches none");
            else
            {
                Assert.AreEqual(missileEnds + 1, world.MissileEnds.Count, "the spell launched a missile");
                var landed = world.MissileEnds[^1];
                Assert.AreEqual(first.Run, landed.Missile.Run);
                Assert.AreEqual(MissileOutcome.Arrived, landed.Outcome, landed.Why);
                Assert.AreEqual(1, landed.Missile.Legs);
                // The NPC walks up to the hero while the cast plays, so the line is the one to the tile it stands on at the landing.
                Assert.AreEqual(npcAtLanding, landed.Missile.Flight.Tile, "the missile landed on the NPC");
                Assert.AreEqual((long)(SpellMissileRules.Leg(heroCell, landed.Missile.Flight.Tile).Flight?.Samples.Count ?? 0), landed.Missile.Steps, $"one leg of the line's steps to {landed.Missile.Flight.Tile}");
            }
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void A_scripts_cast_by_the_PC_is_free_and_plays_the_same_casting_goal()
    {
        if (Root() is not { } root) return;
        var stage = Open(root);
        using var world = stage.World;
        var spell = Pick(stage, Damaging);
        stage.Restore();
        var caster = world.SpellCaster;
        var logStart = caster.Log.Count;
        var cast = world.HeroCast(spell.Data.Number, stage.Npc, default, byScript: true, free: true);
        Assert.IsTrue(cast.Started, "the script's cast by the PC started: " + cast.Why);
        Assert.IsTrue(world.HeroCasting, "it started a casting goal");
        Assert.AreNotEqual(default, stage.Session.QuerySpellRuns()[cast.Run!.Value]!.Flags & SpellRunFlags.Free, "the script's run is free");
        PlayOut(stage);
        Assert.IsFalse(caster.Log.Skip(logStart).Any(e => e.Kind == SpellCastEventKind.FatiguePaid), "a free cast pays no fatigue at its BEGIN");
        Assert.IsNull(stage.Session.QuerySpellRuns()[cast.Run!.Value], "the script's instant run is freed");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_cast_the_full_queue_refuses_is_answered_as_not_taken()
    {
        if (Root() is not { } root) return;
        var stage = Open(root);
        using var world = stage.World;
        var spell = Pick(stage, Damaging);
        stage.Restore();
        // One plays, the queue takes what it holds, the next one is freed.
        for (var i = 0; i <= SpellUiRules.QueueRefusedFromDepth; i++)
            Assert.IsTrue(world.HeroCast(spell.Data.Number, stage.Npc, default, byScript: true).Started, $"cast {i}");
        var refused = world.HeroCast(spell.Data.Number, stage.Npc, default, byScript: true);
        Assert.IsFalse(refused.Started, "the queue is full");
        Assert.AreEqual(SpellUiRules.QueueRefusedFromDepth, world.HeroCastState.Queue.Count);
        Assert.IsNull(stage.Session.QuerySpellRuns()[refused.Run!.Value], "its run is freed");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_weapons_spell_pays_a_charge_and_no_fatigue()
    {
        if (Root() is not { } root) return;
        var stage = Open(root);
        using var world = stage.World;
        var records = world.SpellRecords;
        bool Castable(int value) => value >= 0 && value < records.Length && records[value] is { } r && !r.Data.IsTechnology && r.Data.ItemTriggers == 0
            && r.Data.Enabled && r.Areas.Length > 0 && (r.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(r.Areas[0].Targets)
            && !SpellUiRules.TargetsInventory(r.Areas[0].Targets) && (r.Areas[0].Targets & SpellUiRules.DamagedBit) == 0;
        var (prototype, lent) = world.WeaponSpells(Castable);
        var weapon = world.Give(prototype, new SessionItemKind(SessionItemType.Weapon, prototype, 1, 1));
        world.LentItemSpells[weapon] = lent with { Entity = weapon };
        stage.Restore();
        var caster = world.SpellCaster;
        var fatigue = stage.Session.QueryHeroLife()!.Status.Fatigue;
        var charges = caster.Item(weapon)!.Charges;
        var spell = lent.Spells.First(Castable);
        var logStart = caster.Log.Count;
        var cast = world.HeroCast(spell, stage.Npc, SpellLocation.None, weapon);
        Assert.IsTrue(cast.Started, $"the weapon's cast of spell {spell} started: {cast.Why}");
        PlayOut(stage);
        var log = caster.Log.Skip(logStart).ToArray();
        var left = caster.Item(weapon)!.Charges;
        Assert.AreEqual(charges < 0 ? charges : charges - 1, left, "the weapon paid a charge");
        Assert.IsTrue(charges < 0 || log.Any(e => e.Kind == SpellCastEventKind.ChargeSpent && e.Object == weapon), "the log shows the weapon's charge");
        Assert.IsTrue(log.All(e => e.Kind != SpellCastEventKind.FatiguePaid), "the hero paid no fatigue for the weapon's spell");
        Assert.AreEqual(fatigue, stage.Session.QueryHeroLife()!.Status.Fatigue);
    }

    // ARC-DEV-289: a missile saved in flight flies on after the load and ends as the live one did.
    [TestMethod, TestCategory("RealData")]
    public void A_missile_saved_in_flight_ends_after_the_load_as_the_live_one()
    {
        if (Root() is not { } root) return;
        var stage = Open(root);
        using var world = stage.World;
        var spell = MissileSpell(stage);
        stage.Restore();
        var cast = Cast(stage, spell);
        for (var frame = 0; frame < 600 && (world.MissilesInFlight == 0 || world.HeroCasting); frame++) world.Frames(1);
        Assert.IsFalse(world.HeroCasting, "the casting goal ended");
        Assert.AreEqual(1, world.MissilesInFlight, "the missile to save flies");
        var run = cast.Run!.Value;
        var captured = stage.Session.Capture();
        var entity = captured.Flights.Missiles.Single().Entity;
        var atSave = stage.Session.QueryMissile(entity);
        Assert.AreEqual(run, atSave?.Flight?.Run, "the missile's flight names the spell run it releases");
        Assert.IsTrue(captured.Spells.Runs.Any(r => r.Id == run), "the snapshot holds the spell run");

        var directory = Directory.CreateTempSubdirectory("arc-dev-4773-").FullName;
        try
        {
            var slot = world.QuickSave(directory);
            (MissileOutcome, string, int, long, int, SessionSpellRunResult?, SpellRunAction?) Land()
            {
                var ends = world.MissileEnds.Count;
                for (var frame = 0; frame < 400 && world.MissileEnds.Count == ends; frame++) world.Frames(1);
                Assert.AreEqual(ends + 1, world.MissileEnds.Count, "the missile ended");
                var end = world.MissileEnds[^1];
                return (end.Outcome, end.Why, end.Missile.Legs, end.Missile.Steps, stage.Session.QueryLife(stage.Life).View!.Status.HitPoints, null, stage.Session.QuerySpellRuns()[run]?.Action);
            }
            var live = Land();
            var running = world.Session;
            world.Load(slot);
            world.StartAi();
            Assert.AreNotSame(running, world.Session, "the load gave a new session");
            Assert.AreEqual(atSave, stage.Session.QueryMissile(entity), "the restored missile is the saved one, its flight field for field");
            Assert.AreEqual(1, stage.Session.QueryGoals().RunsOf(entity).Length, "with its run");
            Assert.AreEqual(SpellRunAction.Begin, stage.Session.QuerySpellRuns()[run]?.Action, "and the waiting spell run");
            var restored = Land();
            Assert.AreEqual(live, restored, "the restored missile ends as the live one");
            Assert.AreEqual(0, stage.Session.QueryMissiles().Count, "nothing is left in flight");
        }
        finally { Directory.Delete(directory, true); }
    }

    // ARC-DEV-318: the hero's cast saved while its goal 27 is at node 2 (waiting for its action frame) or 3 (released, in its rest), with a queued cast beneath it, plays the same after the load.
    [TestMethod, TestCategory("RealData")]
    [DataRow(2)]
    [DataRow(3)]
    public void A_cast_saved_at_a_goal_node_plays_after_the_load_as_the_live_one(int node)
    {
        if (Root() is not { } root) return;
        var stage = Open(root);
        using var world = stage.World;
        var spell = Pick(stage, Damaging);
        var queue = world.MissileArt(spell.Data.Number) is null;
        stage.Restore();
        var run = Cast(stage, spell).Run!.Value;
        var queued = queue ? Cast(stage, spell).Run : null;
        bool AtNode() => world.Actions.Runs.CastRun?.Top is { Goal: GoalType.AttemptSpell } top && top.Node == node && top.SpellRun == run;
        for (var frames = 0; frames < 200 && !AtNode(); frames++) world.Frames(1);
        // A frame into the play, so that one from the first frame would be seen after the load (node 3, the rest after the release, is far enough).
        if (node < 3) world.Frames(1);
        Assert.IsTrue(AtNode(), $"the goal is at node {node}");
        ShownOverlay? Shown() => world.ShownCastEyeCandies().SingleOrDefault(s => s.Owner == SessionSpellCaster.Hero);
        var saved = Shown();
        Assert.AreEqual(SpellEyeCandyRules.EntryIndex(spell.Data.Number, SpellEyeCandyRules.Cast), saved?.Eye.Entry);
        Assert.IsTrue(saved!.Eye.Frame > 1, $"the play is under way: frame {saved.Eye.Frame}");
        Assert.AreEqual(node >= 3, world.HeroCastState.Playing!.Released);

        var captured = stage.Session.Capture();
        Assert.AreEqual(1, captured.Goals.Runs.Count(r => r.Owner == SessionSpellCaster.Hero && r.Frames.Length == (queue ? 2 : 1)), "the snapshot holds the hero's casting run and its queue");
        // After the release the run began and an instant one is freed already: only a run still there is saved.
        foreach (var id in new int?[] { run, queued }.OfType<int>())
        {
            Assert.AreEqual(stage.Session.QuerySpellRuns()[id] is not null, captured.Spells.Runs.Any(r => r.Id == id), $"the spell run {id} is saved while it lives");
            if (node < 3) Assert.IsNotNull(stage.Session.QuerySpellRuns()[id]);
        }

        (int Starts, int HitPoints, int Fatigue, long Draws, bool Ended) Finish()
        {
            var starts = world.HeroCastState.QueuedStarts;
            var killed = false;
            var ended = false;
            var frames = 0;
            for (; frames < 1200 && world.HeroCasting; frames++)
            {
                // Ledger R5760-1: the playing cast shows its entry on the hero with its light, before and after the load, and nothing is left of it between two casts.
                var plays = world.Actions.Runs.CastRun?.Top is { Goal: GoalType.AttemptSpell, Node: > 1 };
                Assert.AreEqual((plays, plays), (Shown() is not null, world.ShownCastLights().Any(l => l.Owner == SessionSpellCaster.Hero)), $"shown and lit while it plays, frame {frames}");
                if (stage.Session.QueryLife(stage.Life).View?.Status is { IsActive: false }) { killed = true; stage.Raise(); }
                // ARC-MAGIC-1399 (QC7): the first cast's kill ends the run queued on it before its goal starts.
                if (killed && queued is { } waiting && world.HeroCastState.QueuedStarts == starts && stage.Session.QuerySpellRuns()[waiting] is null) ended = true;
                world.Frames(1);
            }
            for (var flying = 0; flying < 400 && world.MissilesInFlight > 0; flying++) world.Frames(1);
            Assert.IsFalse(world.HeroCasting, $"the casts ended after {frames} frames");
            Assert.AreEqual(0, world.MissilesInFlight, "no missile is left");
            return (world.HeroCastState.QueuedStarts - starts, stage.Session.QueryLife(stage.Life).View!.Status.HitPoints, stage.Session.QueryHeroLife()!.Status.Fatigue, stage.Session.QueryRandom().Draws, ended);
        }

        var directory = Directory.CreateTempSubdirectory("arc-dev-4773-").FullName;
        try
        {
            var slot = world.QuickSave(directory);
            var live = Finish();
            Assert.AreEqual(queue && !live.Ended ? 1 : 0, live.Starts, "the live queued cast started once, unless the first killed the target");
            var running = world.Session;
            world.Load(slot);
            world.StartAi();
            Assert.AreNotSame(running, world.Session, "the load gave a new session");
            Assert.AreEqual((saved.Handle, saved.Eye), (Shown()?.Handle, Shown()?.Eye), "the cast eye candy goes on from the frame of the save");
            Assert.IsTrue(world.Actions.Runs.CastRun is { Top.Goal: GoalType.AttemptSpell } held && held.Top.Node == node && held.Frames.Length == (queue ? 2 : 1), "the hero's casting run is the saved one");
            world.Frames(1);
            Assert.AreEqual(run, world.HeroCastState.Playing?.Run, "the restored cast was adopted");
            Assert.AreEqual(queue ? 1 : 0, world.HeroCastState.Queue.Count, "with its queue");
            if (queued is { } q) Assert.AreEqual(q, world.HeroCastState.Queue[0].Run);
            Assert.AreEqual(live, Finish(), "the restored casts play as the live ones");
            Assert.IsNull(Shown());
        }
        finally { Directory.Delete(directory, true); }
    }
}
