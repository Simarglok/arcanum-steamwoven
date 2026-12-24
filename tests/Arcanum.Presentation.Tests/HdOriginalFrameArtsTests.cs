using System.Reflection;
using System.Text;
using Arcanum.Data.Content;
using Arcanum.Data.Hd;
using Arcanum.Data.Technology;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-5252 (SWI-RUN-3): arts 129 and 130 fall back to their original frames past the HD pack. Invented arts and an invented pack; the opt-in check reads the
/// player's own installation (DAT_ROOT).</summary>
[TestClass]
public sealed class HdOriginalFrameArtsTests
{
    // The arts dropped from the kit as unused (#3286).
    private static readonly int[] Unused = [129, 130, 275, 276, 277, 281];
    private const int Scale = 4;

    [TestMethod]
    public void The_two_emblems_skip_a_pack_that_holds_them_and_the_other_dropped_arts_keep_it()
    {
        var root = Directory.CreateTempSubdirectory("arc-ui-5252-");
        try
        {
            // The interface index is read at game start, before the module: it stands in the game's own archive.
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat(
                ("art\\interface\\comm_sk_small.art", AreaOwnerFixture.Art(8, 6, 0, 0, false)),
                ("art\\interface\\interface.mes", Encoding.ASCII.GetBytes("{129}{Tech_SK_small.ART}\n{130}{comm_sk_small.art}\n{275}{SKL_PickLock.art}\n")),
                ("art\\interface\\skl_picklock.art", AreaOwnerFixture.Art(10, 6, 0, 0, false)),
                ("art\\interface\\tech_sk_small.art", AreaOwnerFixture.Art(6, 6, 0, 0, false))));
            var opened = ContentStack.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!);
            Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
            using var stack = opened.Stack!;
            var loads = AreaInterfaceArt.Load(stack, [129, 130, 275]);
            foreach (var load in loads.Values) Assert.AreEqual(AreaInterfaceArtStatus.Ready, load.Status, load.Detail);

            // The pack holds a valid redraw of all three.
            var frames = loads.Values.Select(load =>
            {
                var frame = load.Frames[0];
                var art = new HdInterfaceArt(load.Name!, load.Identity!, [new HdLegacyRaster(frame.Width, frame.Height, frame.Rgba)]);
                var redraw = Enumerable.Range(0, frame.Width * Scale * frame.Height * Scale).SelectMany(_ => new byte[] { 90, 160, 40, 255 }).ToArray();
                return new HdBuiltInterfaceFrame(art, 0, frame.Width, frame.Height, redraw, new(1, 1, 0, 0, 1));
            }).ToArray();
            var directory = Path.Combine(root.FullName, "pack");
            var written = HdInterfacePackWriter.Write(directory, "synthetic", Scale, frames, DateTimeOffset.UnixEpoch);
            Assert.AreEqual(HdInterfaceWriteStatus.Written, written.Status, written.Detail);
            var pack = HdPack.Open(directory).Pack!;
            foreach (var load in loads.Values)
            {
                var frame = load.Frames[0];
                var known = HdInterfaceKey.Query(load.Identity!, 0, frame.Width, frame.Height, frame.Rgba);
                Assert.AreEqual(HdFrameStatus.Hd, pack.ResolveSprite(known, frame.Rgba).Status, $"the pack has a redraw of {load.Number}");
            }

            // A frame with no question is drawn from its original pixels whatever the pack holds (InterfaceHd.Texture).
            Assert.IsNull(loads[129].Frames[0].Hd, "129, the name in mixed case");
            Assert.IsNull(loads[130].Frames[0].Hd, "130");
            Assert.IsNull(AreaInterfaceArt.LoadNamed(stack, "tech_sk_small.art").Frames[0].Hd, "read by its file name");
            var kept = loads[275].Frames[0];
            Assert.AreEqual(HdFrameStatus.Hd, pack.ResolveSprite(kept.Hd!, kept.Rgba).Status, "275 shows the original's symbol in the pack");
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void No_art_list_of_the_client_names_a_dropped_art()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        static bool Named(string name) => name.EndsWith("Numbers", StringComparison.Ordinal) || name.EndsWith("Arts", StringComparison.Ordinal);
        var lists = 0;
        foreach (var type in typeof(AreaInterfaceArt).Assembly.GetTypes().Where(type => !type.ContainsGenericParameters))
        {
            var values = type.GetProperties(flags).Where(p => Named(p.Name) && p.GetIndexParameters().Length == 0 && typeof(IEnumerable<int>).IsAssignableFrom(p.PropertyType))
                .Select(p => (p.Name, Value: p.GetValue(null)))
                .Concat(type.GetFields(flags).Where(f => Named(f.Name) && typeof(IEnumerable<int>).IsAssignableFrom(f.FieldType)).Select(f => (f.Name, Value: f.GetValue(null))));
            foreach (var (name, value) in values)
            {
                lists++;
                var found = ((IEnumerable<int>)value!).Intersect(Unused).ToArray();
                Assert.IsEmpty(found, $"{type.Name}.{name} reads art {string.Join(", ", found)}: a dropped art has a reader now, give it a census row and a kit part (#3286)");
            }
        }
        Assert.IsGreaterThan(40, lists, "the lists were found");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_index_names_the_two_emblems_and_no_schematic_draws_a_dropped_art()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var loads = AreaInterfaceArt.Load(stack, Unused);
        foreach (var number in Unused)
        {
            Assert.AreEqual(AreaInterfaceArtStatus.Ready, loads[number].Status, loads[number].Detail);
            var original = HdOriginalFrameArts.Arts.TryGetValue(number, out var name);
            if (original) Assert.AreEqual(name, loads[number].Name, ignoreCase: true);
            Assert.IsTrue(loads[number].Frames.All(frame => frame.Hd is null == original), number.ToString());
        }
        var records = SchematicCatalog.Open(stack).Catalog!.Records;
        Assert.IsNotEmpty(records);
        Assert.IsFalse(records.Any(record => Unused.Contains(record.Art)));
    }
}
