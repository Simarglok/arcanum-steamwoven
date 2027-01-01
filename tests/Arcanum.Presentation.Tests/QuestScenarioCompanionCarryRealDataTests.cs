using Arcanum.Presentation.Scenario;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4527 scenarios (<c>DAT_ROOT</c>, the game folder): the game-state halves of the smoke stages <c>transfer</c>, <c>follower-far</c> and <c>teleport-follow</c>, headless. The joins, the carry, the visitor on
/// the other map, the quick load, the landing and the teleport pick are the viewer's decisions (<see cref="AreaCompanionBodies"/>, <see cref="AreaMapChange"/>, <see cref="AreaSpellTeleport"/>, <see cref="AreaLedMapNpcBodies"/>).
/// Drawn bodies, portraits and bars, the load screen, the fade, the Travel button and the hero's clicks stay in the windowed stages. Ids only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioCompanionCarryRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private const int Virgil = 1324;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    [TestMethod, TestCategory("RealData")]
    public void Transfer_carries_the_follower_who_talks_gives_fights_and_keeps_its_body_on_the_other_map()
    {
        if (Root() is not { } root) return;
        var saves = Directory.CreateTempSubdirectory("arc-dev-4527-").FullName;
        try
        {
            var world = QuestWorld.Open(root, Main, CrashSite);
            var session = world.Session; var home = world.MapNumber;
            var entity = world.JoinSpeaker(Virgil);
            var led = world.JoinLedNpc(entity) ?? throw new AssertFailedException("the Crash Site has an NPC without a dialog to lead");
            Follows(world, entity, "after the join");
            Follows(world, led, "after the join (the NPC without a dialog)");
            Assert.AreEqual(0, Body(world, led).Speaker.ScriptId, "a led map NPC has a body without a dialog");

            // F7, a step away, F8 on the same map: the saved cell under a new session, the followers back with it.
            var saved = world.QuickSave(saves);
            var at = world.HeroCell;
            Assert.IsTrue(new CellCoord[] { new(at.X - 1, at.Y - 1), new(at.X + 1, at.Y + 1), new(at.X - 1, at.Y), new(at.X + 1, at.Y), new(at.X, at.Y - 1), new(at.X, at.Y + 1) }.Any(world.Actions.Place), "the hero steps away from the saved cell");
            Assert.AreNotEqual(at, world.HeroCell);
            var same = world.LoadInto(Main, at, saved);
            Assert.AreNotSame(session, same.Session, "the load published a new session");
            Assert.AreEqual(at, same.HeroCell, "the hero stands on the saved cell");
            same.BindFollowers();
            Assert.IsTrue(same.Group()!.Companions.Any(c => c.Entity == entity), "the companion came back with the save");

            // The click on the exit (the use request): the session is carried to the other map with the followers.
            session = same.Session;
            var there = QuestScenarioMapChangeRealDataTests.UseExit(same, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the Crash Site window has an exit");
            Assert.AreSame(session, there.Session, "the session is carried");
            var companion = Body(there, entity);
            Assert.AreEqual(home, companion.Template.Home.RuntimeMap, "it is a visitor of the other map");
            Assert.AreEqual(CompanionStanding.Following, companion.Standing);
            Within(there, companion, "on arrival");
            Assert.IsTrue(session.QueryTeleportedMarks(new SessionMapId(there.MapNumber)).All(m => m.Entity != led), "the open of the destination took the led NPC's mark off");
            Assert.IsTrue(there.TeleportedNotices.Any(n => n.Entity == led), "the open notified the led NPC");

            Assert.IsNotNull(AreaCompanionPlacement.HomeCell(session, companion.Template.Home, entity), "the transfer recorded the stored cell of its object on its home map");
            Talks(there, entity);
            Gives(there, entity);
            PicksPocket(there, entity);
            Fights(there, entity);

            // A quick load or a fresh run on this map keeps no body: it is read from the home map again, and a fresh record resolver finds its base record there.
            var reread = Directory.CreateTempSubdirectory("arc-dev-4527-there-").FullName;
            try
            {
                var here = there.HeroCell;
                var arrow = Shoots(there, entity);
                var again = there.LoadInto(there.Launch.AreaMapName!, here, there.QuickSave(reread));
                again.BindFollowers();
                var back = Body(again, entity);
                // Its arrow is still in the air, and the loaded map knows whose it is.
                var flying = again.ProjectileHostNow().Projectiles.SingleOrDefault(p => p.Shot == arrow);
                Assert.IsNotNull(flying, "the visitor's arrow came back with the save");
                Assert.AreEqual(back.Template.Key, flying.Shooter!.Key);
                again.ProjectileHostNow().LoseAll("the arrow was judged");
                Assert.AreEqual(CompanionStanding.Following, back.Standing, "it still follows");
                Assert.AreEqual(companion.Template.Key, back.Template.Key);
                var drawnFrames = back.Template.Commands.Select(c => c.Frame).Distinct().ToArray();
                var read = again.Homes.Reads.Where(r => r.Map == home && r.Template(entity) is not null).ToArray();
                Assert.IsTrue(drawnFrames.Length > 0 && drawnFrames.All(frame => read.Any(r => r.Frames.ContainsKey(frame))), "its body and the frames it draws were read from its home map");
                var window = AreaVisitors.HomeWindow(again.Session, back.Template.Home.RuntimeMap);
                var resolver = new RecordResolver(again.Inventory.Maps.Where(m => m.RuntimeMap == again.MapNumber), new AreaMapRecords(again.Launch, again.Homes, _ => window));
                var found = resolver.Resolve(entity, back.Template.Home.RuntimeMap);
                Assert.AreEqual(RecordStatus.Found, found.Status, "a fresh resolver finds its record: " + found.Detail);

                // The led NPC came too: a following companion with a led body (script 0) read from its home map; released, the destination's forced pass sends it home.
                var carried = Body(again, led);
                Assert.AreEqual(0, carried.Speaker.ScriptId);
                Assert.AreEqual(CompanionStanding.Following, carried.Standing);
                Assert.IsTrue(again.Session.QueryCompanion(led).LedByPc);
                Follows(again, led, "after the load (the NPC without a dialog)");
                Assert.IsTrue(again.Homes.Reads.Any(read => read.Map == home && read.Led.Contains(led) && read.Template(led) is not null), "its body came from its home map's read as a led NPC's");
                GoesHome(again, led, home);

                // F8 of the save made on the main map opens it again with the hero on the saved cell and the companion back.
                var backHome = again.LoadInto(Main, at, saved);
                backHome.BindFollowers();
                Assert.AreEqual(home, backHome.MapNumber);
                Assert.AreEqual(at, backHome.HeroCell, "the hero stands on the saved cell");
                Assert.IsTrue(backHome.Group()!.Companions.Any(c => c.Entity == entity), "the companion came back with the save");
                HasLife(backHome, entity, "after the load from the other map");
            }
            finally { Delete(reread); }
        }
        finally { Delete(saves); }
    }

    // The visitor shoots at the hero with a bow of invented values: the arrow leaves it, though the shown map has no row for it, and is still in the air.
    private static SessionShot Shoots(QuestWorld world, string entity)
    {
        var session = world.Session;
        Assert.IsFalse(world.Inventory.Map(world.MapNumber)!.TryGetRow(entity, out _), "the shown map has no row for the visitor");
        var none = new CombatDamageRange(0, 0);
        var bow = new CombatFields(CombatFieldOrigin.AreaObject, new CombatObjectFields(5, 5000, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 1, 1, 0, 0, 0, (int)EquipmentSlot.Weapon, [10000, 10000, 10000, 10000, 10000], 0, 0, CombatItemArt.ItemArtType << 28, 0),
            new CombatWeaponFields(0, CombatWeaponSkill.Bow, 0, 0, [new(1, 2), none, none, none, none], [0, 0, 0, 0, 0], 10, 0, 12, 0, 0, 0, 10000, 0, 0, 0, 0, 0, 0, 0) { MissileArt = 0x40000000 },
            null, null, null, null, null);
        var archer = SessionCritterCombat.From(entity, world.Combat.Fields(entity)!, [bow]).Combat!;
        var held = session.NextObjectEntity(SessionObjectOrigin.Made)!;
        Assert.IsNotNull(session.CreateMadeItem(new(held, new(SessionItemType.Weapon, 1000, 2, 30002), SessionCreatePlace.NpcList, new SessionItemWeight(1, 0, 0), Holder: entity)), "it holds the bow");
        var decided = session.AttackByNpc(session.Version, new SessionNpcAttack(archer)
        {
            Distance = 1, LineOfFire = new(0, false), Flight = true,
            AttackerWorn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(held, new(1000, 0, 0, false)) { MissileArt = 0x40000000 } },
        });
        Assert.IsNotNull(decided.Shot, $"the session decided a shot that flies: {decided.Failure} {decided.Resolution?.Refusal} {decided.Resolution?.Outcome}");
        foreach (var extra in decided.Shots.Skip(1)) session.EndShot(extra);
        var (x, y) = world.Group()!.WorldCell(Body(world, entity).Speaker);
        Assert.IsTrue(world.Flights.AiLaunchShot(entity, AiSchedulerRules.Pc, decided.Shot!.Value, new(checked((int)x), checked((int)y)), world.HeroCell), "the visitor's arrow flies");
        return decided.Shot!.Value;
    }

    [TestMethod, TestCategory("RealData")]
    public void Follower_far_is_carried_by_the_debug_teleport_and_back_by_the_quick_load()
    {
        if (Root() is not { } root) return;
        var saves = Directory.CreateTempSubdirectory("arc-dev-4527-").FullName;
        try
        {
            var (world, entity, led) = Joined(root);
            var session = world.Session;
            var data = world.WorldData;
            var map = world.OpenWorldMap();
            var here = WorldTravelGeometry.Location(map.Position, data.Width);
            var target = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default)
                .OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).Last();
            Assert.AreEqual(AreaWorldMapRefusal.None, map.Teleport(target, out var landing), "Teleport on the area");
            world.CloseWorldMap();

            var far = world.Land(landing, debugTeleport: true);
            Assert.AreSame(session, far.Session, "the far area loaded with the session carried");
            Assert.AreEqual(data.StartRuntime, far.Session.QueryActor().Map.RuntimeMap, "the hero is on the main map");
            Carried(far, entity, "after the window moved");
            Carried(far, led, "after the window moved (the NPC without a dialog)");

            // F7, a step away, F8 there: the same hero and the same followers.
            var at = far.HeroCell;
            var saved = far.QuickSave(saves);
            var back = far.LoadInto(Main, at, saved);
            back.BindFollowers();
            Assert.AreNotSame(session, back.Session, "the load published a new session");
            Assert.AreEqual(at, back.HeroCell, "the hero stands on the saved cell");
            Assert.AreEqual(data.StartRuntime, back.Session.QueryActor().Map.RuntimeMap, "on the main map");
            Carried(back, entity, "after the quick load");
            Carried(back, led, "after the quick load (the NPC without a dialog)");
        }
        finally { Delete(saves); }
    }

    [TestMethod, TestCategory("RealData")]
    public void Teleport_follow_lands_the_hero_and_the_follower_on_the_picked_areas_own_tile_and_takes_the_fatigue()
    {
        if (Root() is not { } root) return;
        var (world, entity, led) = Joined(root);
        var session = world.Session;
        var data = world.WorldData;
        var cell = world.HeroCell;
        var here = new TravelLocation(checked((uint)cell.X), checked((uint)cell.Y));
        var host = world.SpellTeleportHost();
        var target = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default
                && host.Allowed(SessionSpellCaster.Hero, new(unchecked((uint)data.TravelAreas[a].Location.X), unchecked((uint)data.TravelAreas[a].Location.Y)))
                && OffTheMiddle(data.TravelAreas[a].Location) >= 8)
            .OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).Last();
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.DiscoverArea(session.Version, target).Disposition, "the target area was made known");

        var (log, pick, before, after) = world.CastTeleport(data.TravelAreas[target].Location);
        Assert.AreEqual($"{SpellCastEventKind.TeleportMap}:4", log, "the cast asks the world map's teleport mode");
        Assert.AreEqual(AreaTeleportPickOutcome.Landing, pick.Outcome);
        Assert.AreEqual(target, pick.Area, "the pick landed on the target area");
        Assert.AreEqual(data.TravelAreas[target].Location, pick.Landing);
        Assert.IsTrue(after <= before, "the spell's fatigue is taken at the pick, never given back");

        var there = world.Land(pick.Landing);
        Assert.AreSame(session, there.Session, "the far area loaded with the session carried");
        Assert.AreEqual(data.StartRuntime, there.Session.QueryActor().Map.RuntimeMap, "the hero is on the main map");
        var place = new CellCoord(checked((int)pick.Landing.X), checked((int)pick.Landing.Y));
        Assert.AreEqual(place, there.HeroCell, "the hero stands on the area's own tile, not by the middle of its sector");
        Assert.AreEqual(place, there.Session.QueryActor().Cell, "the session, and so a save, has him there");
        Carried(there, entity, "after the landing");
        Carried(there, led, "after the landing (the NPC without a dialog)");
    }

    private static long OffTheMiddle(TravelLocation at) => Math.Max(Math.Abs((long)(at.X & 63) - 32), Math.Abs((long)(at.Y & 63) - 32));

    private static (QuestWorld World, string Entity, string Led) Joined(string root)
    {
        var world = QuestWorld.Open(root, Main, CrashSite);
        var entity = world.JoinSpeaker(Virgil);
        var led = world.JoinLedNpc(entity) ?? throw new AssertFailedException("the Crash Site has an NPC without a dialog to lead");
        Follows(world, entity, "after the join");
        Follows(world, led, "after the join (the NPC without a dialog)");
        return (world, entity, led);
    }

    private static AreaCompanion Body(QuestWorld world, string entity) =>
        world.Group()?.Companions.SingleOrDefault(c => c.Entity == entity) ?? throw new AssertFailedException("the shown map's group holds no body of " + entity);

    private static void Within(QuestWorld world, AreaCompanion companion, string when)
    {
        var distance = FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, world.Chart.ToChart(new(world.HeroCell.X, world.HeroCell.Y)));
        Assert.IsTrue(distance <= FollowDistanceRules.Range, $"{when} it stands within {FollowDistanceRules.Range} of the hero: {distance}");
    }

    private static void Follows(QuestWorld world, string entity, string when)
    {
        Assert.AreEqual(CompanionStanding.Following, Body(world, entity).Standing, $"{when} it follows");
        world.WaitUntil(() => Body(world, entity) is { Grid.State.Phase: MovementPhase.Settled } c
            && FollowDistanceRules.Distance(c.Grid.State.CommittedCell, world.Chart.ToChart(new(world.HeroCell.X, world.HeroCell.Y))) <= FollowDistanceRules.Range, 600);
        Within(world, Body(world, entity), when);
    }

    private static void Carried(QuestWorld world, string entity, string when)
    {
        Assert.IsTrue(world.Session.QueryCompanion(entity).LedByPc, $"{when} it is in the party");
        Follows(world, entity, when);
        HasLife(world, entity, when);
    }

    private static void HasLife(QuestWorld world, string entity, string when)
    {
        var life = AreaLife.Of(world.Session, world.Combat, entity);
        Assert.IsTrue(life is { Health: > 0, MaxHealth: > 0, MaxFatigue: > 0 }, $"{when} the host has life values for it: {life}");
    }

    // The visitor talks through the one host over its home map's dialog state, and afterwards stands where it stood and follows.
    private static void Talks(QuestWorld world, string entity)
    {
        var companion = Body(world, entity);
        var cell = companion.Grid.State.CommittedCell;
        world.Talk.AdmitVisitor(companion.Template, out _);
        var speaker = world.Talk.Speakers.Single(s => AreaConversationState.EntityId(s.Row) == entity);
        world.Dialog.Request(speaker);
        Assert.IsNotNull(world.Dialog.Open, "the talk opened");
        Assert.AreEqual(companion.Template.Home, world.Talk.StateMap(speaker), "over its home map's state");
        world.Dialog.Flow.EndConversation(world.Dialog.Open, resume: true);
        Assert.IsNull(world.Dialog.Open, "the conversation closed");
        var after = Body(world, entity);
        Assert.AreEqual(cell, after.Grid.State.CommittedCell, "after the talk it stands where it stood");
        Assert.AreEqual(CompanionStanding.Following, after.Standing);
    }

    // The dialog's negative IN takes an item from the carried companion's list on its home map's seed, the item enters the hero's list with that map as origin, and the hero gives it back.
    private static void Gives(QuestWorld world, string entity)
    {
        var companion = Body(world, entity);
        var home = companion.Template.Home;
        var session = world.Session;
        var seed = world.Inventory.Resolver.Held(home.RuntimeMap)?.Seed;
        var holder = seed?.Holders.FirstOrDefault(h => h.Entity == entity) ?? throw new AssertFailedException("the home map's seed lists the companion");
        var (pc, npc) = (AreaConversationState.PcParticipant, new DialogParticipantId(2));
        var port = world.Inventory.DialogPort(session, id => id == npc ? entity : null);
        foreach (var name in holder.Items.Select(item => seed!.Items.First(i => i.Entity == item).Facts.Kind.Name))
        {
            var before = session.QueryPcInventory().Count;
            var applied = port.Execute(new GiveItemCommand(npc, pc, name));
            if (port.LastResult is not { Disposition: GameSessionDisposition.Changed, Item: { } item, Verdict: SessionInsertVerdict.Accepted }) continue;
            Assert.AreEqual(DialogCommandResult.Applied, applied);
            Assert.AreEqual(before + 1, session.QueryPcInventory().Count, "the item entered the hero's list");
            Assert.AreEqual(home, session.QueryPcInventory().Single(e => e.Entity == item).Origin, "it keeps its home map as origin");
            Assert.IsTrue(session.QueryMapInventory(home)!.Holders.Single(h => h.Entity == entity).Items.All(e => e.Entity != item), "the companion's list no longer holds it");
            Assert.AreEqual(GameSessionDisposition.Changed, session.GiveItemToNpc(session.Version, entity, item, world.Inventory.InsertCheck).Disposition, "the hero gives it back");
            return;
        }
        Assert.Fail("none of the companion's items moves");
    }

    // ARC-WORLD-5730: the armed skill finds the carried companion by its key, the window lists what it holds with names and its look, and a fated theft and plant move one of its items on this map.
    private static void PicksPocket(QuestWorld world, string entity)
    {
        var (session, companion) = (world.Session, Body(world, entity));
        var map = world.Inventory.Map(world.MapNumber)!;
        Assert.IsFalse(map.TryGetRow(entity, out _), "the shown map has no row of it");
        Assert.AreEqual(entity, world.Known.CritterOf(companion.Key), "the press finds the companion");
        var listed = session.QueryNpcHolder(entity)!.Value;
        Assert.AreEqual(companion.Template.Home, listed.Map);
        var view = world.Inventory.View(session, null, world.MapNumber, entity);
        CollectionAssert.AreEquivalent(listed.Holder.Items.Select(i => i.Entity).ToArray(), view.Loot.Select(line => line.Entity).ToArray(), "the steal window lists its items");
        Assert.IsFalse(view.Loot.Any(line => line.Text.Contains("[unknown object]", StringComparison.Ordinal)) || view.HolderTitle == "[unknown object]", "every line and the holder read their rows");
        Assert.IsNotNull(view.HolderImage, "the holder's look reads from its row");
        var item = listed.Holder.Items.First(i => i.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo or SessionItemType.Key or SessionItemType.KeyRing) && i.Facts.ScriptPoints.Count == 0 && !i.Facts.NoDrop).Entity;
        foreach (var direction in new[] { PickPocketDirection.Steal, PickPocketDirection.Plant })
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.GrantHeroFatePoint(session.Version).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ArmHeroFate(session.Version, FateKind.PickPocket).Disposition);
            var tried = session.PickPocket(session.Version, new(entity), direction, item, default, world.Inventory.InsertCheck, scripts: world.Inventory.ItemScripts(session));
            Assert.AreEqual((GameSessionDisposition.Changed, 1), (tried.Disposition, tried.Moved), $"{direction}: {tried.Failure} {tried.Move?.Failure}");
            Assert.AreEqual(direction == PickPocketDirection.Plant, session.QueryNpcHolder(entity)!.Value.Holder.Items.Any(i => i.Entity == item), $"after the {direction}");
            Assert.AreEqual(direction == PickPocketDirection.Steal, session.QueryPcInventory().Any(i => i.Entity == item && i.Origin == listed.Map), $"after the {direction}");
        }
        Assert.IsTrue(session.QueryCompanion(entity).LedByPc, "it still follows");
    }

    // With the AI on, the hero strikes the weakest monstrous NPC of the destination: the visitor is told of the attack, stands in its square and strikes it; the NPC's bite on the hero resolves.
    private static void Fights(QuestWorld world, string entity)
    {
        world.StartAi();
        var session = world.Session;
        var commands = world.Area.Plan.Commands.Where(c => c.Identity is not null).Select(c => c.Identity!.Value).ToHashSet();
        var target = session.QueryMapInventory(new(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Row: world.Map.TryGetRow(h.Entity, out var row) ? row : null, Build: world.Combat.Build(session, world.MapNumber, h.Entity)))
            .Where(c => c.Row is { Scope: AreaScope.Core } && c.Build.Combat is { Monstrous: true } && commands.Contains(c.Row.Key))
            .OrderBy(c => Arcanum.Simulation.Combat.LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Entity, StringComparer.Ordinal)
            .FirstOrDefault();
        Assert.IsNotNull(target.Entity, "the destination has a living monstrous NPC");
        var at = new CellCoord(checked((int)target.Row!.WorldX!.Value), checked((int)target.Row.WorldY!.Value));
        var home = world.HeroCell;
        Assert.IsTrue(Enumerable.Range(-2, 5).SelectMany(dx => Enumerable.Range(-2, 5).Select(dy => new CellCoord(at.X + dx, at.Y + dy)))
            .Where(c => Math.Max(Math.Abs(c.X - at.X), Math.Abs(c.Y - at.Y)) == 2).Any(world.Actions.Place), "the hero stands near the NPC");
        session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        var host = world.Ai;
        Assert.IsTrue(host.RunCompanions.Contains(entity), "the AI host runs the visitor's walk");
        Assert.IsNotNull(host.Find(entity), "the visitor's base record resolves");
        world.WaitUntil(() => host.TraceOf(target.Entity)?.Route is not null, 20);
        if (host.RunOf(target.Entity) is { Bottom.Goal: Arcanum.Simulation.Goals.GoalType.Wander or Arcanum.Simulation.Goals.GoalType.WanderSeekDarkness }) host.InterruptAnimations(target.Entity);
        // The NPC fights the hero already and may have struck by now: beside him it no longer stands idle at a blocked line (ARC-AI-6288). The bite below is a new one.
        if (host.TraceOf(target.Entity) is { } trace) trace.Hit = null;
        host.HeroAttacked(target.Entity);
        world.WaitUntil(() => host.TraceOf(target.Entity)?.Hit is not null, 4000);
        Assert.IsTrue(host.TraceOf(target.Entity)?.Hit is { } bite && !bite.StartsWith(nameof(GameSessionDisposition.Rejected), StringComparison.Ordinal), "the NPC's bite resolved: " + host.TraceOf(target.Entity)?.Hit);
        Assert.IsTrue(host.TraceOf(entity)?.Event is { } told && told.StartsWith("told ", StringComparison.Ordinal), "the visitor was told of an attack: " + host.TraceOf(entity)?.Event);
        Assert.IsTrue(host.Square(target.Entity, 20).Contains(entity), "the visitor stands in the NPC's square");
        world.WaitUntil(() => host.TraceOf(entity)?.Hit is not null, 4000);
        Assert.IsTrue(host.TraceOf(entity)?.Hit is { } strike && !strike.StartsWith(nameof(GameSessionDisposition.Rejected), StringComparison.Ordinal), "the visitor's strike resolved: " + host.TraceOf(entity)?.Hit);
        session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        world.Actions.Place(home);
    }

    // The released follower goes home by the destination's forced pass and the frame's ping.
    private static void GoesHome(QuestWorld world, string entity, int home)
    {
        var session = world.Session;
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition, "the hero released it");
        world.StartAi();
        world.Frames(1);
        var host = world.Ai;
        Assert.AreEqual(home, session.QueryTeleportMap(entity), "the carry gave it the map it left as its teleport map");
        Assert.IsTrue(host.RunCompanions.Contains(entity), "the AI host runs the free companion");
        var shown = world.MapNumber;
        if (!host.RunWaypoints(entity)) host.RunStandpoints(entity);
        var route = host.TraceOf(entity)?.Route;
        Assert.IsTrue(route is not null && route.Contains("RequestTeleport", StringComparison.Ordinal) && route.Contains($"to map {home}", StringComparison.Ordinal), "the forced pass asked for the change of place: " + route);
        Assert.AreEqual(AreaMapChange.NpcChangeKind.Homecoming, world.PingNpcChange().Kind);
        var where = AreaCompanionPlacement.Where(session, new(home), entity);
        Assert.IsTrue(where.Error is null && where.Map == new SessionMapId(home), "its place is its home map again: " + where.Error);
        Assert.IsFalse(world.Group()?.Companions.Any(c => c.Entity == entity) == true, "the destination's group no longer holds it");
        Assert.AreEqual(shown, session.QueryActor().Map.RuntimeMap, "the hero stays on the destination");
        Assert.IsTrue(session.QueryChangeOfPlace() is null && !session.ChangeOfPlaceInProgress, "the slot is empty again");
        Assert.AreEqual(home, session.QueryTeleportMap(entity), "the tie to its map stays");
        var mark = session.QueryTeleportedMarks(new SessionMapId(home)).SingleOrDefault(m => m.Entity == entity);
        Assert.IsTrue(mark.Entity == entity && (where.Placement is not { } placement || placement.World == mark.Cell), "the homecoming left its teleported mark on the home map");
    }

    private static void Delete(string directory)
    {
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }
}
