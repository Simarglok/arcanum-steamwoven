using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder; ledger R5766): Virgil at the Crash Site is ordered to attack a scenery and an item on the ground, and a town guard a chest, a door and a window: he locks on it, walks up, wears it down with his own
/// weapon and is back at peace once it is broken.
/// </summary>
[TestClass]
public sealed class QuestScenarioFollowerObjectAttackRealDataTests
{
    private const int Virgil = 1324, PortalType = 1, ContainerType = 2, SceneryType = 3;
    private static readonly CellCoord CrashSite = new(92958, 82592), Town = new(90226, 84176);

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private static bool Frames(QuestWorld world, int limit, Func<bool> done)
    {
        for (var frame = 0; frame < limit && !done(); frame++) world.Frames(1);
        return done();
    }

    private static bool PlaceBeside(QuestWorld world, CellCoord at) => new (int X, int Y)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }
        .Any(d => world.Chart.Contains(world.Chart.ToChart(new(at.X + d.X, at.Y + d.Y))) && world.Actions.Place(new(at.X + d.X, at.Y + d.Y)));

    [TestMethod, TestCategory("RealData")]
    [DataRow("container", RuleMode.Steamwoven)]
    [DataRow("container", RuleMode.Original)]
    [DataRow("scenery", RuleMode.Original)]
    [DataRow("item", RuleMode.Steamwoven)]
    [DataRow("door", RuleMode.Steamwoven)]
    [DataRow("door", RuleMode.Original)]
    [DataRow("window", RuleMode.Steamwoven)]
    public void A_follower_ordered_to_attack_an_object_breaks_it_and_is_at_peace_again(string kind, RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var (portal, town) = (kind is "door" or "window", kind is not ("scenery" or "item"));
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, town ? Town : CrashSite);
        world.UseRules(mode);
        world.UseSpells();
        // A door or a chest takes five points off each blow, more than bare hands do: in the town a guard with a good blade follows.
        var speaker = !town ? Virgil : AreaConversationHost.FindSpeakers(world.Area.Snapshot).First(s => world.Combat.Worn(world.Session, AreaConversationState.EntityId(s.Row))?.Any(w => w is { Slot: EquipmentSlot.Weapon, Entity: not null, Fields.Weapon: { Skill: CombatWeaponSkill.Melee, Range: <= 1 } weapon }
            && weapon.Damage[0].Maximum >= 7) == true).ScriptId;
        var follower = world.JoinSpeaker(speaker);
        world.SpendOpeningHeartbeat(follower);
        world.StartAi();
        world.Frames(3);
        var (host, session, targets) = (world.Ai, world.Session, world.ObjectTargetsNow()!);
        var tried = new List<string>();
        // The town's guards see the attack on a door and turn on him (ledger GW2): he is kept alive, and the order is over when he no longer fights the object.
        void Heal() => session.Heal(session.Version, world.Combat.Build(session, world.MapNumber, follower).Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000 });
        var objects = world.Area.Snapshot.Objects.Where(row => row.WorldX is not null && row.WorldY is not null
                && (kind switch { "container" => row.Type == ContainerType, "scenery" => row.Type == SceneryType, "item" => row.Type is >= 5 and <= 14, _ => row.Type == PortalType }))
            .Select(row => (Row: row, Cell: new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value)), Target: targets.Target(session, row.Key)))
            // One a blow can hurt: the original's follower strikes any other for ever.
            .Where(o => o.Target is { Refusal: null } t && !targets.IsBusted(session, o.Row.Key) && (t.Object is { Baseline: { Points: > 0 and <= 400, Invulnerable: false, JunkPile: false } b } ? !portal || b.Window == (kind == "window") : t.Item is { Invulnerable: false }))
            .OrderBy(o => o.Target!.Object?.Baseline.Material is ObjectMaterial.Stone or ObjectMaterial.Brick or ObjectMaterial.Metal or ObjectMaterial.Force).ThenBy(o => Distance(o.Cell, world.HeroCell)).ThenBy(o => o.Target!.Entity, StringComparer.Ordinal)
            .Take(4).ToArray();
        Assert.IsTrue(objects.Length > 0, "the map has such an object");
        foreach (var (row, cell, target) in objects)
        {
            if (!PlaceBeside(world, cell) || !Frames(world, 600, () => Distance(host.Tile(follower)!.Value, world.HeroCell) <= 4)) { tried.Add($"{target!.Entity}: not reached"); continue; }
            if (session.QueryDanger(follower).State != DangerState.None) world.Order(new(CompanionOrderType.BackOff, CompanionOrderAddressing.All, []));
            var ordered = world.Order(new(CompanionOrderType.Attack, CompanionOrderAddressing.All, []) { Target = world.OrderTarget(row.Key) }).Outcomes.Single(o => o.Entity == follower);
            tried.Add($"{target!.Entity} {target.Object?.Baseline.Material}: {AreaCompanionOrders.Describe(ordered)} stop={ordered.AttackStop} from {host.Tile(follower)} to {cell}");
            Assert.IsTrue(ordered.Locked, tried[^1]);
            var before = world.NpcObjectStrikes.Count;
            var fought = session.QueryDanger(follower).Focus;
            var over = Frames(world, 3000, () => { Heal(); return session.QueryDanger(follower).Focus != fought || session.QueryDanger(follower).State != DangerState.CombatFocus; });
            var strikes = world.NpcObjectStrikes.Skip(before).Where(s => s.Shooter == follower && s.Struck == target.Entity).ToArray();
            tried[^1] += $" strikes={strikes.Length} weapon={world.Combat.Worn(session, follower)?.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity is not null)} over={over} hit={host.TraceOf(follower)?.Hit} step={host.TraceOf(follower)?.Step}";
            var broken = targets.Target(session, row.Key) is null || targets.IsBusted(session, row.Key) || target.Item is { } item && session.QueryItemCondition(item.Entity, item.Baseline) is { Broken: true };
            if (strikes.Length == 0 || !over || !broken) continue;
            Assert.IsTrue(target.Item is not null || strikes.Any(s => s.Damage > 0), tried[^1]);
            Assert.IsTrue(town || Frames(world, 1000, () => session.QueryDanger(follower).State == DangerState.None && !host.Holds(follower)), "it follows its leader again: " + tried[^1]);
            return;
        }
        Assert.Fail(string.Join("\n", tried));
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow("unbreakable", RuleMode.Steamwoven)]
    [DataRow("unbreakable", RuleMode.Original)]
    public void An_ordered_attack_that_cannot_hurt_a_chest_is_given_up_in_Steamwoven_and_goes_on_in_Original(string kind, RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseRules(mode);
        world.UseSpells();
        var follower = world.JoinSpeaker(Virgil);
        world.SpendOpeningHeartbeat(follower);
        world.StartAi();
        world.Frames(3);
        var (host, session, targets) = (world.Ai, world.Session, world.ObjectTargetsNow()!);
        // A wooden chest takes five points off each blow, which is more than Virgil's bare hands do.
        var (row, cell, target) = world.Area.Snapshot.Objects.Where(o => o is { Type: ContainerType, WorldX: not null, WorldY: not null })
            .Select(o => (Row: o, Cell: new CellCoord(checked((int)o.WorldX!.Value), checked((int)o.WorldY!.Value)), Target: targets.Target(session, o.Key)))
            .Where(o => o.Target is { Refusal: null, Object.Baseline: { Material: ObjectMaterial.Wood, Invulnerable: false } }).OrderBy(o => Distance(o.Cell, world.HeroCell)).First();
        Assert.IsTrue(PlaceBeside(world, cell) && Frames(world, 600, () => Distance(host.Tile(follower)!.Value, world.HeroCell) <= 4), kind);
        CompanionOrderOutcome Order() => world.Order(new(CompanionOrderType.Attack, CompanionOrderAddressing.All, []) { Target = world.OrderTarget(row.Key) }).Outcomes.Single(o => o.Entity == follower);
        int Strikes() => world.NpcObjectStrikes.Count(s => s.Shooter == follower && s.Struck == target!.Entity);
        bool Over() => session.QueryDanger(follower).State == DangerState.None;

        Assert.IsTrue(Order().Locked);
        Frames(world, 3000, () => Over() || Strikes() >= 2 * FollowerRules.FutileBlows);
        Assert.AreEqual(0, session.QueryObject(target!.Object!).Damage);
        if (mode == RuleMode.Original)
        {
            Assert.IsTrue(!Over() && Strikes() >= 2 * FollowerRules.FutileBlows, $"it strikes on: {Strikes()} {host.TraceOf(follower)?.Hit}");
            return;
        }
        Assert.IsTrue(Over(), $"it gave up: {Strikes()} {host.TraceOf(follower)?.Hit}");
        Assert.AreEqual(FollowerRules.FutileBlows, Strikes());
        Assert.IsTrue(Order().Locked, "a new order begins afresh");
        Assert.IsTrue(Frames(world, 1000, () => Strikes() > FollowerRules.FutileBlows), "and it strikes again");
    }

    // Ledger R5766-9: the hero's own Alt attack on an object is his follower's too, by a blow and by a shot, which tells him where it strikes.
    [TestMethod, TestCategory("RealData")]
    [DataRow(false, RuleMode.Steamwoven)]
    [DataRow(false, RuleMode.Original)]
    [DataRow(true, RuleMode.Steamwoven)]
    public void A_follower_joins_the_heros_attack_on_an_object_without_the_lock(bool shot, RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite, premade: "dwarf-male");
        world.UseRules(mode);
        world.UseSpells();
        var follower = world.JoinSpeaker(Virgil);
        world.SpendOpeningHeartbeat(follower);
        world.StartAi();
        world.Frames(3);
        if (shot)
        {
            QuestScenarioHeroShotRealDataTests.LendBow(world);
            world.LentMissileArt = QuestScenarioHeroShotRealDataTests.MissileArt;
        }
        var (host, session, targets) = (world.Ai, world.Session, world.ObjectTargetsNow()!);
        var tried = new List<string>();
        foreach (var (row, cell, target) in world.Area.Snapshot.Objects.Where(o => o is { Type: SceneryType, WorldX: not null, WorldY: not null })
            .Select(o => (Row: o, Cell: new CellCoord(checked((int)o.WorldX!.Value), checked((int)o.WorldY!.Value)), Target: targets.Target(session, o.Key)))
            .Where(o => o.Target is { Refusal: null, Object.Baseline: { Points: > 0 and <= 400, Invulnerable: false } } && !targets.IsBusted(session, o.Row.Key))
            .OrderBy(o => Distance(o.Cell, world.HeroCell)).ThenBy(o => o.Target!.Entity, StringComparer.Ordinal).Take(6).ToArray())
        {
            if (!PlaceBeside(world, cell) || !world.HeroReaches(row, world.HeroCell) || !Frames(world, 600, () => Distance(host.Tile(follower)!.Value, world.HeroCell) <= 4)) { tried.Add($"{target!.Entity}: not reached"); continue; }
            var id = world.OrderTarget(row.Key)!.Entity;
            // A beast that attacked on the way is not what this is about: it dies and he is at peace first.
            for (var beast = 0; beast < 5 && session.QueryDanger(follower).Focus?.Entity is { } foe; beast++)
            {
                session.Kill(session.Version, world.Combat.Build(session, world.MapNumber, foe).Combat!.Target);
                Frames(world, 600, () => session.QueryDanger(follower).Focus?.Entity != foe);
            }
            if (session.QueryDanger(follower).State != DangerState.None || !world.HeroReaches(row, world.HeroCell)) { tried.Add($"{id}: he fights {session.QueryDanger(follower).Focus?.Entity}"); continue; }
            Assert.AreEqual(AreaHeroObjectClickKind.Attack, world.AttackClick(row.Key).Kind);
            var joined = Frames(world, 400, () => session.QueryDanger(follower).Focus?.Entity == id);
            var launched = world.Flights.HeroShotLaunches.Count;
            var danger = session.QueryDanger(follower);
            tried.Add($"{id}: joined={joined} launched={launched} attacks={world.HeroAttack?.Attacks} event={host.TraceOf(follower)?.Event}");
            Assert.IsTrue(joined, tried[^1]);
            Assert.AreEqual((DangerState.CombatFocus, false), (danger.State, (danger.Flags & DangerFlags.TargetLocked) != 0), tried[^1]);
            Assert.AreEqual(shot, launched > 0, tried[^1]);
            // The hero's own next blows would break it alone: the follower's blow is what is looked for.
            world.CancelAttack();
            Assert.IsTrue(Frames(world, 1500, () => world.NpcObjectStrikes.Any(s => s.Shooter == follower && s.Struck == target!.Entity)), $"{tried[^1]} step={host.TraceOf(follower)?.Step} hit={host.TraceOf(follower)?.Hit}");
            return;
        }
        Assert.Fail(string.Join("\n", tried));
    }
}
