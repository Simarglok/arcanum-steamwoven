using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Lighting;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The lights of the window's own creatures that are not here (<see cref="AreaDarkCreatures"/>, ledger R6816-1 and R6816-2). Invented rows, and one opt-in census of the installed data.</summary>
[TestClass]
public sealed class AreaDarkCreaturesTests
{
    private const int Map = 1, Off = 0x2, ObjectFlags = 18;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaObjectRecord Row(int index, long objectFlags) => new(Key(index), 0, ObjectLightReader.CritterType, 27337, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [Field(12, 0), Field(13, 0x90080000), Field(14, 0xA7583A), Field(ObjectFlags, objectFlags)], true, true, true);

    private static void Write(GameSessionOwner session, AreaObjectRecord row, string property, long? value) => Assert.AreEqual(GameSessionDisposition.Changed,
        session.ApplyChanges(session.Version, null, [new(new SessionMapId(Map), MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(row), property), value)]).Disposition);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void One_switched_off_or_destroyed_in_play_is_dark_and_one_switched_on_again_is_not(bool savedOffShines)
    {
        using var session = ConversationSessionFixture.Create();
        var (a, b) = (Row(0, 0), Row(1, 0));
        var targets = new AreaObjectTargets(Map, [a, b], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        IReadOnlyList<ObjectLight> lights = [ObjectLightReader.CritterPrimary(a)!, ObjectLightReader.CritterPrimary(b)!];
        var dark = new AreaDarkCreatures();
        IReadOnlySet<AreaObjectKey> Now() => dark.Of(session, targets, lights, savedOffShines);
        Assert.AreEqual(0, Now().Count);
        Write(session, a, AreaUseScriptHost.OffProperty, 1);
        var off = Now();
        CollectionAssert.AreEqual(new[] { a.Key }, off.ToArray());
        Write(session, b, "test.revision", 1);
        Assert.AreSame(off, Now(), "a change that takes nobody away keeps the set");
        Write(session, a, AreaUseScriptHost.OffProperty, null);
        Assert.AreEqual(0, Now().Count, "switched on again");
        Write(session, b, AreaUseScriptHost.DestroyedProperty, 1);
        CollectionAssert.AreEqual(new[] { b.Key }, Now().ToArray());
        Assert.AreEqual(0, dark.Of(null, targets, lights, savedOffShines).Count);
        Assert.IsNull(targets.CreatureLightOut(session, Key(9), savedOffShines), "no creature of the map");
    }

    [TestMethod]
    public void One_saved_switched_off_shines_in_the_original_until_the_session_takes_it_away()
    {
        using var session = ConversationSessionFixture.Create();
        var row = Row(0, Off);
        var targets = new AreaObjectTargets(Map, [row], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        IReadOnlyList<ObjectLight> lights = [ObjectLightReader.CritterPrimary(row)!];
        var dark = new AreaDarkCreatures();
        Assert.AreEqual(1, dark.Of(session, targets, lights, savedOffShines: false).Count, "Steamwoven");
        Assert.AreEqual(0, dark.Of(session, targets, lights, savedOffShines: true).Count, "Original");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, AreaUseScriptHost.EntityId(row), SessionObjectFlagField.Object, Off, false, dataHas: true).Disposition);
        Assert.AreEqual((0, 0), (dark.Of(session, targets, lights, false).Count, dark.Of(session, targets, lights, true).Count), "switched on");
        Write(session, row, AreaUseScriptHost.DestroyedProperty, 1);
        Assert.AreEqual((1, 1), (dark.Of(session, targets, lights, false).Count, dark.Of(session, targets, lights, true).Count), "destroyed");
    }

    [TestMethod, TestCategory("RealData")]
    public void Creatures_saved_switched_off_with_a_light_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        // The object flags, the primary light and the overlay lights' ART words, the instance's or the prototype's.
        const int FlagsSlot = 12, ArtSlot = 13, OverlayArtSlot = 16;
        static bool Lights(long? art) => art is { } value && unchecked((uint)value) != uint.MaxValue;
        var found = new List<string>(); var lit = 0;
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
            {
                if (placed.Type != ObjectLightReader.CritterType) continue;
                var prototype = placed.PrototypeNumber is { } number ? catalog.ReadPrototype(number).Prototype : null;
                var overlays = (placed.Fields.TryGetValue(OverlayArtSlot, out var array) ? array : prototype?.Fields.GetValueOrDefault(OverlayArtSlot))?.Elements.Count(e => e.Words.Count > 0 && Lights(e.Words[0])) ?? 0;
                long? Number(int slot) => (placed.Fields.TryGetValue(slot, out var own) ? own : prototype?.Fields.GetValueOrDefault(slot))?.Number;
                if (!Lights(Number(ArtSlot)) && overlays == 0) continue;
                lit++;
                if (((Number(ObjectFlags) ?? 0) & Off) != 0) found.Add($"{map.Name}:p{placed.PrototypeNumber}:light{Number(FlagsSlot) ?? 0:X}:overlays{overlays}");
            }
        Console.WriteLine($"ARC-RENDER-6816 lit={lit} off={string.Join(",", found.Order(StringComparer.Ordinal))}");
        Assert.AreEqual("arcanum1-024-fixed:p27333:light0:overlays0", string.Join(",", found));
    }
}
