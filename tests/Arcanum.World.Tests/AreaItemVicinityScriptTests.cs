using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-2323 (ledger KV1-KV6): the every item in the vicinity loop of a use run of the use-script host, a synthetic script of the shape of the installed 29019 (assign the user to the attachee, then cast a
/// spell at every item around and destroy it). The installed script runs in the opt-in real-data test.
/// </summary>
[TestClass]
public sealed class AreaItemVicinityScriptTests
{
    private const int UseScript = 831, OwnDestroy = 832, GenericType = 14, Spell = 176;
    private const byte Attachee = (byte)ScrFocusKind.Attachee, Triggerer = (byte)ScrFocusKind.Triggerer, Looped = (byte)ScrFocusKind.CurrentLoopedObject, Items = (byte)ScrFocusKind.EveryItemInVicinity;
    private const int Device = 5, Lying = 6, Held = 7;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;

    private static AreaObjectRecord Row(int index, int point, int? script)
    {
        var fields = new List<AreaFieldValue> { new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null), new(21, AreaPresence.Value, AreaValueOrigin.Instance, 5000 + index, [], null) };
        if (script is { } own) fields.Add(new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(point, [0, 0, own])], null));
        return new(Key(index), 0, GenericType, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private static AreaInventoryMap Map(bool lyingHasDestroyScript)
    {
        SessionSeedItem Seed(int index) => new(Entity(index), new(new(SessionItemType.Generic, 15000 + index, 5000 + index, 15067), 10, 0, 0, null, []), new CellCoord(10 + index, 20));
        return new(1, new([], [Seed(Device), Seed(Lying), Seed(Held)]), new Dictionary<string, AreaObjectRecord>
        {
            [Entity(Device)] = Row(Device, ScrPoint.Use, UseScript),
            [Entity(Lying)] = Row(Lying, ScrPoint.Destroy, lyingHasDestroyScript ? OwnDestroy : null),
            [Entity(Held)] = Row(Held, ScrPoint.Use, null),
        });
    }

    private static byte[] Program(params (int Action, (byte Kind, int Value)[] Operands)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
        {
            var slot = bytes.AsSpan(64 + line * 132 + 44, 44);
            BinaryPrimitives.WriteInt32LittleEndian(slot, lines[line].Action);
            for (var i = 0; i < lines[line].Operands.Length; i++) { slot[4 + i] = lines[line].Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], lines[line].Operands[i].Value); }
        }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-2323-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            Write("scr/00831device.scr", Program(
                (ScrCatalogue.Action.AssignObject, [(Attachee, 0), (Triggerer, 0)]),
                (ScrCatalogue.Action.LoopFor, [(Items, 0)]),
                (ScrCatalogue.Action.CastSpellOn, [((byte)ScrValueKind.Number, Spell), (Looped, 0)]),
                (ScrCatalogue.Action.Destroy, [(Looped, 0)]),
                (ScrCatalogue.Action.LoopEnd, []),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write("scr/00832own.scr", Program((ScrCatalogue.Action.ReturnRunDefault, [])));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    // The hero takes all three items and lays one down on their tile; the other two stay in their list. They stand <paramref name="walked"/> tiles from it.
    private static (AreaUseScriptHost Host, List<(string Target, int Spell)> Casts) Setup(GameSessionOwner session, ScriptContent content, int walked, bool lyingHasDestroyScript = false)
    {
        var map = Map(lyingHasDestroyScript);
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        foreach (var index in new[] { Device, Lying, Held }) Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(index)).Disposition);
        var dropped = session.DropHeroItem(session.Version, Entity(Lying), new(new(SessionItemType.Generic, 15000 + Lying, 5000 + Lying, 15067), false, []));
        Assert.AreEqual(GameSessionDisposition.Changed, dropped.Disposition, dropped.Failure.ToString());
        var cell = session.QueryActor().Cell;
        var casts = new List<(string, int)>();
        var world = new AreaScriptWorld(() => new CellCoord(cell.X + walked, cell.Y), _ => false, _ => null, () => null,
            ScriptCast: (caster, target, spell, _, _) => { Assert.IsNull(caster); casts.Add((target, spell)); return "cast"; });
        return (new AreaUseScriptHost(session, 1, [], [map], content, world), casts);
    }

    [TestMethod]
    public void Each_item_lying_around_the_user_gets_the_cast_and_is_destroyed_and_the_held_ones_are_not_listed()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (host, casts) = Setup(session, content, 0);
            var ran = host.RunItemUse(1, Entity(Device), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { (Entity(Lying), Spell) }, casts);
            Assert.IsTrue(session.IsItemDestroyed(Entity(Lying)));
            Assert.IsFalse(session.IsItemDestroyed(Entity(Device)) || session.IsItemDestroyed(Entity(Held)));
            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            Assert.IsTrue(loaded.IsItemDestroyed(Entity(Lying)), "saved");
        });
    }

    [TestMethod]
    public void An_item_beyond_the_vicinity_of_the_user_is_left()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (host, casts) = Setup(session, content, ScrWorld.VicinityReach + 1);
            var ran = host.RunItemUse(1, Entity(Device), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(0, casts.Count);
            Assert.IsFalse(session.IsItemDestroyed(Entity(Lying)));
        });
    }

    [TestMethod]
    public void A_lying_item_with_a_destroy_script_leaves_the_run_refused_at_the_destroy()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (host, casts) = Setup(session, content, 0, lyingHasDestroyScript: true);
            var ran = host.RunItemUse(1, Entity(Device), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.AreEqual(1, casts.Count, "ARC-SCRIPT-4675: the cast of the earlier line ran at its line");
            Assert.IsFalse(session.IsItemDestroyed(Entity(Lying)));
        });
    }
}
