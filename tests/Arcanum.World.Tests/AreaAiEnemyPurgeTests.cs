using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-1317 (ledger VAG6): the danger update's enemy-list pick purges entries of objects that no longer exist first, and the host writes the same purge to the saved list. Invented
/// sectors and NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaAiEnemyPurgeTests
{
    private const int Map = AreaAiHostRebindTests.Map;
    private const string Destroyed = SessionCreatedObject.CritterPrefix + "7";

    [TestMethod]
    public void The_host_knows_the_hero_its_npcs_and_unknown_objects_and_not_a_created_critter_the_session_lost()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        Assert.IsTrue(host.Exists(AiSchedulerRules.Pc), "the hero");
        Assert.IsTrue(host.Exists(f.A), "an NPC of the host");
        Assert.IsTrue(host.Exists(f.B), "an NPC row of the shown map no window holds still exists");
        Assert.IsFalse(host.Exists(Destroyed), "a created critter the session no longer holds is gone");
    }

    [TestMethod]
    public void The_danger_update_drops_the_destroyed_entry_from_the_saved_enemy_list_as_the_pick_does()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        var session = f.Session;
        var gone = SessionCombatant.Critter(Destroyed);
        var focus = session.SetDangerState(session.Version, new SessionDangerRequest { Entity = f.A, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(f.B) });
        Assert.AreEqual(GameSessionDisposition.Changed, focus.Disposition, focus.Failure.ToString());
        foreach (var entry in new[] { gone, SessionCombatant.Critter(f.B), SessionCombatant.Hero })
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyAttackEvent(session.Version, new() { Attacker = entry, Victim = f.A, Plan = new() { AddsAttackerTeam = true } }).Disposition);
        CollectionAssert.AreEqual(new[] { gone, SessionCombatant.Critter(f.B), SessionCombatant.Hero }, session.QueryDanger(f.A).Enemies.ToArray());

        host.UpdateDanger(f.A);

        // The pick ran (the focus is an object the host does not hold, so no focus path): the purge fills the hole with the last entry.
        CollectionAssert.AreEqual(new[] { SessionCombatant.Hero, SessionCombatant.Critter(f.B) }, session.QueryDanger(f.A).Enemies.ToArray(), host.TraceOf(f.A)?.Danger);
    }

    /// <summary>ARC-AI-1369 case 1: a destroyed NPC no window holds any more (the host forgot it) is told by its row's key.</summary>
    [TestMethod]
    public void A_destroyed_npc_the_host_forgot_does_not_exist()
    {
        using var f = AreaAiHostRebindTests.Open();
        var removed = new HashSet<AreaObjectKey>();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { Shared = AreaAiEmptyScene.Shared with { Removed = () => removed, IsRemoved = removed.Contains } });
        Assert.IsTrue(host.Exists(f.B), "a row of the shown map the host never held");
        removed.Add(f.RowB.Key);
        Assert.IsFalse(host.Exists(f.B), "destroyed, though no window holds it");
        Assert.IsTrue(host.Exists(f.A));
        removed.Add(f.RowA.Key);
        Assert.IsFalse(host.Exists(f.A), "a held NPC the session destroyed");
    }

    /// <summary>ARC-AI-1369 case 2 (ledger NLD9): a mobile object of another map has no object in the original's pool.</summary>
    [TestMethod]
    public void A_mobile_object_of_another_map_does_not_exist_and_a_static_one_is_kept()
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        Assert.IsFalse(host.Exists("oid:" + new string('e', 64)), "an NPC of a map that is not shown");
        Assert.IsTrue(host.Exists("sector:1:1:1"), "a static object: its pool slot is not read");
        var other = f.Session.CreateObject(f.Session.Version, SessionCreatedKind.Critter, 28359, new(Map + 1), new(66, 12)).Object!;
        Assert.IsFalse(host.Exists(other.Entity), "a created critter of another map");
        var here = f.Session.CreateObject(f.Session.Version, SessionCreatedKind.Critter, 28359, new(Map), new(66, 12)).Object!;
        Assert.IsTrue(host.Exists(here.Entity), "a created critter of the shown map");
    }

    /// <summary>ARC-AI-1369 case 3: a created critter the viewer's removed set marks while the session still holds it.</summary>
    [TestMethod]
    public void A_created_critter_the_removed_set_marks_does_not_exist_though_the_session_holds_it()
    {
        using var f = AreaAiHostRebindTests.Open();
        var critter = f.Session.CreateObject(f.Session.Version, SessionCreatedKind.Critter, 28359, new(Map), new(66, 12)).Object!;
        var created = new AreaCreatedCritters(f.Session, row => new(CreatedRowFailure.None,
            AreaAiHostRebindTests.NpcWith(new("created", row.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(row.Entity), 0), row.Cell, (1, 1))));
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        var removed = new HashSet<AreaObjectKey>();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { Shared = AreaAiEmptyScene.Shared with { Removed = () => removed, IsRemoved = removed.Contains } });
        Assert.IsTrue(host.Exists(critter.Entity));
        removed.Add(f.Combat.RowKey(Map, critter.Entity)!.Value);
        Assert.IsFalse(host.Exists(critter.Entity));
    }
}
