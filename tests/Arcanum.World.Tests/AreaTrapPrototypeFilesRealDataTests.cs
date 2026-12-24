using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in ARC-TECHNOLOGY-5494 (<c>DAT_ROOT</c>, the game folder; ledger TP2, TT6, LT5): the installed prototype files the two trap paths name. The original's code holds basic numbers and its maker (0x4685A0 → 0x468860) adds 20:
/// the timed bombs' marker rules hold the file, the disarm rule holds the basic number and the world's item lookup adds the 20.
/// </summary>
[TestClass]
public sealed class AreaTrapPrototypeFilesRealDataTests
{
    private const int Scenery = 3, NativeTrap = 30001, PlacedByPc = 0x1000000, TopByte = 0x01000000;

    private static ContentStack? Open()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return null; }
        return ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack;
    }

    [TestMethod, TestCategory("RealData")]
    public void A_timed_bombs_marker_file_is_a_scenery_with_its_own_art()
    {
        if (Open() is not { } stack) return;
        using (stack)
        {
            var read = ContentPrototypes.Open(stack).Read;
            foreach (var (spell, basic) in new[] { (176, 4047), (220, 4049) })
            {
                var file = TrapDeviceRules.Plan(spell, onTile: true).MarkerPrototype;
                Assert.AreEqual(basic + AreaPrototypeItems.PrototypeOffset, file);
                var marker = ObjectSoundReader.ReadPrototype(read, file).Fields;
                var before = ObjectSoundReader.ReadPrototype(read, basic).Fields;
                Console.WriteLine($"record {spell}: file {file} type {marker?.Type} art 0x{marker?.CurrentArt:X8} flags 0x{marker?.Flags:X}; file {basic} type {before?.Type} art 0x{before?.CurrentArt:X8} flags 0x{before?.Flags:X}");
                Assert.IsNotNull(marker, $"file {file} reads");
                Assert.AreEqual(Scenery, marker.Type);
                Assert.IsFalse(AreaDataOwner.NamesNoArt(marker.CurrentArt), $"file {file} names art");
                Assert.AreEqual(0x404C30u, marker.Flags, "the flags the line of fire charges 20 for (CreatedPieceCover5490Tests)");
                Assert.AreNotEqual(before!.CurrentArt, marker.CurrentArt, "the basic number as a file is another scenery");
            }
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void A_critical_disarm_gives_the_item_of_the_file_20_above_the_originals_number()
    {
        if (Open() is not { } stack) return;
        using var items = new AreaPrototypeItems(stack);
        // The world's item lookup as the client wires it (TerrainViewerAreaMapTransfer).
        var world = new AreaScriptWorld(() => null, _ => false, items.ScriptItem, () => null);
        var devices = Enumerable.Range(TrapRules.FirstNativeScript, 8).Select(script => (Trap: script.ToString(), Basic: TrapRules.DevicePrototype(script, 0, 0)))
            .Append((Trap: "placed", Basic: TrapRules.DevicePrototype(NativeTrap, PlacedByPc, 0))).Append((Trap: "placed, top byte", Basic: TrapRules.DevicePrototype(NativeTrap, PlacedByPc, TopByte)))
            .Where(device => device.Basic != 0).ToArray();
        CollectionAssert.AreEqual(new[] { 6047, 7038, 7039, 7041, 7040, 10065, 6047, 15101 }, devices.Select(device => device.Basic).ToArray());
        foreach (var (trap, basic) in devices)
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var given = new AreaUseScriptHost(session, 1, [], [], null, world).GiveHeroPrototypeItem(basic, _ => SessionInsertVerdict.Accepted);
            var kind = items.Item(basic + AreaPrototypeItems.PrototypeOffset)?.Kind;
            Console.WriteLine($"trap {trap}: basic {basic} gives {kind}; {given?.Disposition} {given?.Failure}; file {basic} is {items.Item(basic)?.Kind}");
            Assert.IsNotNull(kind, $"file {basic + 20} is an item");
            Assert.AreEqual(GameSessionDisposition.Changed, given?.Disposition, $"{basic}: {given?.Failure}");
            var made = session.QueryMadeItems().Single(item => item.Entity == given!.Value.Item);
            Assert.AreEqual(kind, made.Kind);
            var units = session.QueryAmmo(made.Entity)?.Units;
            Assert.AreEqual(items.Fields(basic + AreaPrototypeItems.PrototypeOffset)!.Ammo?.Quantity, units, "ammunition comes with its prototype's units");
            Console.WriteLine($"trap {trap} units {units}");
        }
    }
}
