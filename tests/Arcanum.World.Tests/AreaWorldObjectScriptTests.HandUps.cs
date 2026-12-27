using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3607 (slice of epic #3523): the NPC teleport and the use item with skill of an item run, from an NPC's ground pickup (the item's get script) through the session's hand-up to
/// <see cref="AreaUseScriptHost.ApplyItemScriptHandUps"/>, which the shown map's use host runs as the item run ends (ARC-SCRIPT-4671), also with a map transfer pending. The AI host and portal reads are stand-ins.
/// </summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private const int NpcTeleportScript = 870, NpcSkillScript = 871, NpcBothScript = 872, HeroTeleportScript = 873, KillPcScript = 874;

    // What the stand-in world was asked to start, and what it answers at the time of the ask.
    private sealed class HandUpWorld
    {
        public List<ScrTeleport> Teleports { get; } = [];
        public List<(string Npc, string? Item, string Target, int Skill, int Modifier)> Skills { get; } = [];
        public string? TeleportAnswer { get; set; }
        public bool Portal { get; set; } = true;
        public List<AreaMapUseResult> HeroRequests { get; } = [];

        // The skill's target in these scripts is the player, so that it differs from the item; the stand-in answers it as a portal.
        public AreaScriptWorld World(AreaMapTransfers? transfers = null) => AreaScriptEmptyWorld.World with {
            Openable = obj => Portal && obj.Code == AreaScriptHost.PcCode
                ? new(new(new(1), obj.Code), new(OpenableKind.Portal, 0, 0, 0), new PortalArt(true, 3, 7), 3) : null,
            NpcTeleportRefusal = _ => TeleportAnswer, RequestNpcTeleport = Teleports.Add,
            ScriptUseItemWithSkill = (npc, item, target, skill, modifier) => { Skills.Add((npc, item, target, skill, modifier)); return "started"; },
            HeroTeleportRefusal = transfers is null ? null : transfers.ScriptTeleportRefusal,
            RequestHeroTeleport = transfers is null ? null : teleport => HeroRequests.Add(transfers.QueueScriptTeleport(teleport)) };
    }

    private sealed record PickupMove(GameSessionOwner Session, AreaObjectRecord Npc, string NpcEntity, string Item, AreaInventoryMap Map);

    // An NPC of map 1 and a loose item with the script as its get script; the NPC picks it up through the item script host over the shown host, which takes the run's hand-up as the run ends.
    private static PickupMove NpcPicksUp(GameSessionOwner session, ScriptContent content, int script, HandUpWorld world, AreaMapTransfers? transfers = null)
    {
        var npc = Row(2, NpcType, ScrPoint.Use, 853);
        var row = Row(6, GenericType, SessionScriptPoint.Get, script);
        var (entity, item) = (AreaUseScriptHost.EntityId(npc), AreaUseScriptHost.EntityId(row));
        var map = new AreaInventoryMap(1, new([new(entity, SessionHolderKind.Npc, false, false, [], [])],
            [new SessionSeedItem(item, ItemFacts(SessionItemType.Food, 7006, scriptPoints: [SessionScriptPoint.Get]), new CellCoord(16, 20))]),
            new Dictionary<string, AreaObjectRecord> { [entity] = npc, [item] = row });
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), map.Seed).Failure);
        var shown = new AreaUseScriptHost(session, 1, [npc], [map], content, world.World(transfers));
        var picked = session.PickUpItemByNpc(session.Version, entity, item, _ => SessionInsertVerdict.Accepted, scripts: new AreaItemScriptHost(session, [map], content, shownScripts: () => shown));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.IsFalse(session.HasItemScriptHandUps, "ARC-SCRIPT-4671: applied as the run ended");
        return new(session, npc, entity, item, map);
    }

    // ARC-SCRIPT-3929: a kill of the PC in an item run is applied by the shown map's use host; ARC-SCRIPT-4396 (IAT22): at its line, as the pickup's get script runs (nothing waits to be handed up).
    [TestMethod]
    public void A_kill_of_the_pc_in_a_pickup_s_get_script_is_applied_at_its_line_by_the_shown_maps_use_host()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var row = Row(6, GenericType, SessionScriptPoint.Get, KillPcScript);
            var item = AreaUseScriptHost.EntityId(row);
            var map = new AreaInventoryMap(1, new([], [new SessionSeedItem(item, ItemFacts(SessionItemType.Food, 7006, scriptPoints: [SessionScriptPoint.Get]), new CellCoord(16, 20))]),
                new Dictionary<string, AreaObjectRecord> { [item] = row });
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), map.Seed).Failure);
            var left = session.QueryLife(SessionLifeTarget.Hero).View!.Status.HitPoints;
            var told = new List<SessionLifeResult>();
            var shown = new AreaUseScriptHost(session, 1, [], [map], content, new HandUpWorld().World() with { HeroKilled = told.Add });
            var picked = session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted, new AreaItemScriptHost(session, [map], content, shownScripts: () => shown));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
            Assert.IsTrue(session.QueryLife(SessionLifeTarget.Hero).View!.Status.IsDead, "applied at its line");
            Assert.AreEqual(left, told.Single().Outcome!.StepDamage, "ARC-UI-5915: the host is told the hit points the kill took, for the floaters");
            shown.ApplyItemScriptHandUps();
            Assert.IsTrue(session.QueryLife(SessionLifeTarget.Hero).View!.Status.IsDead);
        });
    }

    [TestMethod]
    public void An_npc_pickups_handed_up_teleport_and_skill_use_are_started_by_the_shown_maps_use_host()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var world = new HandUpWorld();
            var move = NpcPicksUp(session, content, NpcBothScript, world);
            var teleport = world.Teleports.Single();
            Assert.AreEqual((move.NpcEntity, 1, 5L, 6L), (teleport.Object.Code, teleport.RuntimeMap, (long)teleport.X, (long)teleport.Y));
            Assert.AreEqual((move.NpcEntity, (string?)move.Item, AreaScriptHost.PcCode, 14, 5), world.Skills.Single());
        });
    }

    // A transfer of the hero queued before the move: it holds back neither the NPC's teleport nor its skill use, and it drops a hero teleport of the run (TR4).
    [TestMethod]
    [DataRow(NpcBothScript, 1, 0)]
    [DataRow(HeroTeleportScript, 0, 1)]
    public void With_a_map_transfer_pending_the_npcs_requests_start_and_the_heros_teleport_is_dropped(int script, int started, int dropped)
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (runtime, _) = AreaMapTransfersTests.Load();
            var transfers = new AreaMapTransfers(runtime, AreaMapTransfersTests.Set(runtime), AreaMapTransfersTests.Destinations(runtime));
            var world = new HandUpWorld();
            Assert.AreEqual(AreaUseOutcome.Accepted, transfers.QueueScriptTeleport(new ScrTeleport(new ScrObjectRef(1, "pc"), 5076, 9, 9, null)).Outcome);
            var pending = transfers.Pending;
            NpcPicksUp(session, content, script, world, transfers);
            Assert.AreEqual((started, started), (world.Teleports.Count, world.Skills.Count));
            Assert.AreEqual(dropped, world.HeroRequests.Count(request => request.Outcome == AreaUseOutcome.TransitionPending), "the hero's request reached the transfers and was dropped");
            Assert.AreEqual(dropped, world.HeroRequests.Count);
            Assert.AreSame(pending, transfers.Pending, "the first transfer stays as it was");
        });
    }
}
