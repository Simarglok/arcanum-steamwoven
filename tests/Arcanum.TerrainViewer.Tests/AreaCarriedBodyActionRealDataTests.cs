using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>Opt-in ARC-SCRIPT-4250 check (<c>DAT_ROOT</c>, the game folder; ledger FM1): Virgil (dialog 1324), read from his main-map window and held on another map as the hero's companion, is named by his home map; installed
/// script 1204 gives him its animation and installed script 1074 its heal of hit points, each by a deferred call that names him. Only numbers and outcomes are asserted and printed.</summary>
[TestClass]
public sealed class AreaCarriedBodyActionRealDataTests
{
    private const int ScriptsField = 31, DialogNumber = 1324, Animates = 1204, Heals = 1074, LocationField = 1;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_animation_and_heal_reach_the_carried_companion_named_by_its_home_map()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        static bool Talks(WorldObject placed) => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == DialogNumber);
        var found = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects).First(Talks);
        var location = found.Fields[LocationField].Number!.Value;
        var at = new CellCoord((int)(location & 0xFFFFFFFF), (int)(location >> 32));

        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var load = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None);
        Assert.IsNotNull(load.Map, load.Detail);
        var entity = load.Map.Seed.Holders.Single(holder => load.Map.Row(holder.Entity) is { Type: 16 } row && row.WorldX == at.X && row.WorldY == at.Y).Entity;
        var record = load.Map.Row(entity)!;

        // A deferred call names its roles by the home map. Line 3 of script 1204 is its animation of the attachee, line 50 of script 1074 its heal of the triggerer.
        foreach (var (script, line, expected) in new[] { (Animates, 3, "animate True"), (Heals, 50, "heal True 50") })
        {
            const int visited = 2;
            using var session = ConversationSessionFixture.CreateWithHero(visited);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), load.Map.Seed).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
            var calls = new List<string>();
            var uses = new AreaUseScriptHost(session, visited, [], [], content, new AreaScriptWorld(() => at, _ => false, _ => null, () => null,
                CritterCell: obj => obj.Map == 1 && obj.Code == entity ? at : null, Companions: () => [new(entity, record, 1)],
                ScriptAnimate: (npc, animation) => { calls.Add($"animate {npc == entity} {animation}"); return "started"; },
                ScriptHeal: (victim, amount) => { calls.Add($"heal {victim == entity} {amount}"); return "healed"; }));
            var talk = new AreaConversationHost(AreaVisitorTalkTests.Load().Area, new(visited), [], content, session, party: true, null);
            talk.Scripts.QueryHost = () => uses;
            var companion = new SessionScriptRole(new(1), entity);
            var ran = talk.RunCall(new(script, line, companion, companion), out var detail);
            Console.WriteLine($"ARC-SCRIPT-4250 dialog={DialogNumber} script={script} line={line} ran={ran} calls={string.Join(" | ", calls)} detail={detail}");
            Assert.IsTrue(ran, detail);
            Assert.IsTrue(calls.Any(call => call.StartsWith(expected, StringComparison.Ordinal)), string.Join(" | ", calls));
        }
    }
}
