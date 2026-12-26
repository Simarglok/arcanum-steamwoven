using Arcanum.Data.Area;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The item an NPC the hero leads does not take in a dialog lies where the NPC stands now, at home and on another map, whatever cell its map's data gives. Invented values, no original data (ARC-WORLD-5887).</summary>
[TestClass]
public sealed class AreaRefusedHandOverCellTests
{
    private const int StickyPrototype = 15199, StickyName = 6000;
    private static readonly SessionMapId Home = new(1), Visited = new(2);
    private static readonly CellCoord Data = new(10, 20), Recorded = new(12, 20), Live = new(15, 26);
    private static readonly AreaObjectRecord NpcRow = AreaCarriedCompanionLightTests.NpcRow();
    private static readonly string Companion = "oid:" + NpcRow.Key.ObjectIdSha256;
    private static readonly DialogParticipantId Speaker = new(900);

    private static AreaInventoryMap HomeMap() => new(Home.RuntimeMap, new([new(Companion, SessionHolderKind.Npc, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord> { [Companion] = NpcRow });

    private sealed class HomeRecords : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => runtimeMap == Home.RuntimeMap ? new(HomeMap(), string.Empty) : new(null, "only the home map is read");
    }

    private static GameSessionOwner Session(SessionMapId map)
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 0, 0, null, null, 385,
            [new(new(SessionItemType.Generic, StickyPrototype, StickyName, StickyName))]);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), map.RuntimeMap, load).Owner!;
        Done(session.ForceJoinParty(session.Version, Companion).Disposition);
        return session;
    }

    private static void Done(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    private static void Place(GameSessionOwner session, SessionMapId map)
    {
        MapChangeEdit[] placed = [.. AreaCompanionPlacement.Edits(Companion, Home, Data, map, Recorded, NeighborDirection.XPlus)];
        Done(session.ApplyChanges(session.Version, null, map == Home ? placed : [.. placed, new(Home, AreaCompanionPlacement.MapKey(Companion), map.RuntimeMap)]).Disposition);
    }

    // The hero hands over an item that may not leave it (the no-drop flag): the transfer fails and the item is laid down.
    private static CellCoord LaidAt(GameSessionOwner session, SessionMapId map, CellCoord? live)
    {
        session.AttachItemNoDrop(prototype => prototype == StickyPrototype);
        var shown = map == Home ? HomeMap() : new AreaInventoryMap(map.RuntimeMap, new([], []), new Dictionary<string, AreaObjectRecord>());
        var host = new AreaInventoryHost([shown], records: new HomeRecords()) { NpcLiveCell = npc => npc == Companion ? live : null };
        Assert.AreEqual(GameSessionFailure.None, host.Attach(session));
        host.AttachCompanionHome(session, Companion, Home.RuntimeMap);
        var port = host.TakeItemDialogPort(session, participant => participant == Speaker ? Companion : null);
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(new TakeItemCommand(Speaker, AreaConversationState.PcParticipant, StickyName)), port.LastResult?.Failure.ToString());
        var item = session.QueryPlacedItems().Single();
        Assert.AreEqual(map, item.Map);
        return item.Cell;
    }

    [TestMethod]
    public void An_npc_that_never_moved_has_it_on_its_data_cell()
    {
        using var session = Session(Home);
        Assert.AreEqual(Data, LaidAt(session, Home, null));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void A_companion_has_it_where_the_ai_host_has_it_now(int map)
    {
        using var session = Session(new(map));
        Place(session, new(map));
        Assert.AreEqual(Live, LaidAt(session, new(map), Live));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Without_an_ai_host_it_lies_on_the_cell_the_session_recorded(int map)
    {
        using var session = Session(new(map));
        Place(session, new(map));
        Assert.AreEqual(Recorded, LaidAt(session, new(map), null));
    }

    [TestMethod]
    public void An_npc_the_ai_walked_before_it_joined_has_it_on_the_place_recorded_for_it()
    {
        using var session = Session(Home);
        Done(session.RecordNpcPlace(session.Version, Home, Companion, Recorded, NeighborDirection.XPlus).Disposition);
        Assert.AreEqual(Recorded, LaidAt(session, Home, null));
    }

    [TestMethod]
    public void A_place_walked_to_on_this_map_is_not_the_cell_of_a_companion_recorded_on_another()
    {
        using var session = Session(Home);
        Done(session.RecordNpcPlace(session.Version, Home, Companion, Recorded, NeighborDirection.XPlus).Disposition);
        Place(session, Visited);
        var host = new AreaInventoryHost([HomeMap()]);
        Assert.AreNotEqual(Recorded, host.HolderCell(session, Companion));
    }
}
