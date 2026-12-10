using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-3607 (slice of epic #3523): the NPC teleport and the use item with skill of an item run, from an NPC's ground pickup (the item's get script) through the session's hand-up to
/// <see cref="AreaUseScriptHost.ApplyItemScriptHandUps"/>, with the check at apply time after a map change or a changed answer, and with a map transfer pending. The AI host and portal reads are stand-ins.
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
        public AreaScriptWorld World(AreaMapTransfers? transfers = null) => new(() => null, _ => false, _ => null, () => null,
            Openable: obj => Portal && obj.Code == AreaScriptHost.PcCode
                ? new(new(new(1), obj.Code), new(OpenableKind.Portal, 0, 0, 0), new PortalArt(true, 3, 7), 3) : null,
            NpcTeleportRefusal: _ => TeleportAnswer, RequestNpcTeleport: Teleports.Add,
            ScriptUseItemWithSkill: (npc, item, target, skill, modifier) => { Skills.Add((npc, item, target, skill, modifier)); return "started"; },
            HeroTeleportRefusal: transfers is null ? null : transfers.ScriptTeleportRefusal,
            RequestHeroTeleport: transfers is null ? null : teleport => HeroRequests.Add(transfers.QueueScriptTeleport(teleport)));
    }

    private sealed record PickupMove(GameSessionOwner Session, AreaObjectRecord Npc, string NpcEntity, string Item, AreaInventoryMap Map);

    // An NPC of map 1 and a loose item with the script as its get script; the NPC picks it up through the item script host over the shown host, and the hand-up waits.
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
        Assert.IsTrue(session.HasItemScriptHandUps);
        Assert.AreEqual((0, 0), (world.Teleports.Count, world.Skills.Count), "nothing starts before the host applies the hand-up");
        return new(session, npc, entity, item, map);
    }

    // The run-time record is process-wide and counts repeats, so a test compares the count before and after.
    private static int Recorded(string reason) => ScrRefusalRecord.Shared.Entries()
        .Where(entry => entry.Kind == ScrRecordKind.EffectsRejected && entry.Host == "session-item" && entry.Reason.Contains("handed-up effects", StringComparison.Ordinal) &&
            entry.Reason.Contains(reason, StringComparison.Ordinal))
        .Sum(entry => entry.Count);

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
            var shown = new AreaUseScriptHost(session, 1, [], [map], content, new HandUpWorld().World());
            var picked = session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted, new AreaItemScriptHost(session, [map], content, shownScripts: () => shown));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
            Assert.IsTrue(session.QueryLife(SessionLifeTarget.Hero).View!.Status.IsDead, "applied at its line");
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
            new AreaUseScriptHost(session, 1, [move.Npc], [move.Map], content, world.World()).ApplyItemScriptHandUps();
            var teleport = world.Teleports.Single();
            Assert.AreEqual((move.NpcEntity, 1, 5L, 6L), (teleport.Object.Code, teleport.RuntimeMap, (long)teleport.X, (long)teleport.Y));
            Assert.AreEqual((move.NpcEntity, (string?)move.Item, AreaScriptHost.PcCode, 14, 5), world.Skills.Single());
            Assert.IsFalse(session.HasItemScriptHandUps);
        });
    }

    [TestMethod]
    [DataRow(NpcTeleportScript, "a teleport of")]
    [DataRow(NpcSkillScript, "use item with skill by")]
    public void A_handed_up_npc_teleport_or_skill_use_is_left_out_after_a_map_change(int script, string reason)
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var world = new HandUpWorld();
            var move = NpcPicksUp(session, content, script, world);
            var (before, others) = (Recorded(reason), Recorded("which is no NPC of the shown map"));
            // The shown map is another one by the time the host takes the hand-up.
            new AreaUseScriptHost(session, 2, [], [], content, world.World()).ApplyItemScriptHandUps();
            Assert.AreEqual((0, 0, false), (world.Teleports.Count, world.Skills.Count, session.HasItemScriptHandUps), "dropped, not kept for a later map");
            Assert.AreEqual(before + 1, Recorded(reason), "the run-time record names why");
            Assert.AreEqual(1, Recorded("which is no NPC of the shown map") - others, "refused by the shown-map check");
        });
    }

    [TestMethod]
    [DataRow(NpcTeleportScript, "left the cell")]
    [DataRow(NpcSkillScript, "which is no portal of the shown map")]
    public void A_handed_up_npc_teleport_or_skill_use_the_world_refuses_by_apply_time_is_left_out(int script, string reason)
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var world = new HandUpWorld();
            var move = NpcPicksUp(session, content, script, world);
            var before = Recorded(reason);
            (world.TeleportAnswer, world.Portal) = ("left the cell", false);
            new AreaUseScriptHost(session, 1, [move.Npc], [move.Map], content, world.World()).ApplyItemScriptHandUps();
            Assert.AreEqual((0, 0, false), (world.Teleports.Count, world.Skills.Count, session.HasItemScriptHandUps));
            Assert.AreEqual(before + 1, Recorded(reason), "the run-time record names why");
        });
    }

    // A transfer of the hero queued between the move and the take: it holds back neither the NPC's teleport nor its skill use, and it drops a hero teleport of the hand-up (TR4).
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
            var move = NpcPicksUp(session, content, script, world, transfers);
            Assert.IsNull(transfers.Pending);
            Assert.AreEqual(AreaUseOutcome.Accepted, transfers.QueueScriptTeleport(new ScrTeleport(new ScrObjectRef(1, "pc"), 5076, 9, 9, null)).Outcome);
            var pending = transfers.Pending;
            new AreaUseScriptHost(session, 1, [move.Npc], [move.Map], content, world.World(transfers)).ApplyItemScriptHandUps();
            Assert.AreEqual((started, started), (world.Teleports.Count, world.Skills.Count));
            Assert.AreEqual(dropped, world.HeroRequests.Count(request => request.Outcome == AreaUseOutcome.TransitionPending), "the hero's request reached the transfers and was dropped");
            Assert.AreEqual(dropped, world.HeroRequests.Count);
            Assert.AreSame(pending, transfers.Pending, "the first transfer stays as it was");
            Assert.IsFalse(session.HasItemScriptHandUps);
        });
    }
}
