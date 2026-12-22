using System.Security.Cryptography;
using Arcanum.Data.Tests.Characters;
using Arcanum.Data.Objects;
using Arcanum.Data.StaticObjects;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Objects;

/// <summary>ARC-WORLD-5149: the slot-filtered read of a wire record (the aggregate scan) validates, measures and hashes the record exactly as the full
/// read does and keeps only the asked slots; the digests are lowercase hexadecimal SHA-256.</summary>
[TestClass]
public sealed class ObjectWireReaderSlotFilterTests
{
    private static readonly StaticObjectLoaderOptions Limits = new() { MaxPrototypeBytes = 65536, MaxArrayElements = 4096, MaxStringBytes = 4096 };
    private const int Weapon = 5;

    [TestMethod]
    public void A_filtered_read_keeps_the_identity_length_and_hashes_of_the_full_read_and_only_the_asked_slots()
    {
        var bytes = PremadeHeroTests.Prototype(6218, Weapon, new Dictionary<int, object> { [0] = 123, [18] = 4096, [63] = new Dictionary<int, int> { [3] = 7, [40] = 9 }, [64] = true });
        var full = ObjectWireReader.Read(bytes, Limits, prototype: true);
        var filtered = ObjectWireReader.Read(bytes, Limits, prototype: true, onlySlots: [18, 64]);

        Assert.IsGreaterThan(2, full.Fields.Count);
        CollectionAssert.AreEqual(new[] { 18, 64 }, filtered.Fields.Keys.OrderBy(k => k).ToArray());
        Assert.AreEqual(full.Length, filtered.Length);
        Assert.AreEqual(full.Sha256, filtered.Sha256);
        Assert.AreEqual(full.SemanticSha256, filtered.SemanticSha256);
        Assert.AreEqual(full.Own, filtered.Own);
        Assert.AreEqual(full.Parent, filtered.Parent);
        Assert.AreEqual(full.Type, filtered.Type);
        foreach (var slot in new[] { 18, 64 }) Assert.AreEqual(full.Fields[slot], filtered.Fields[slot]);
    }

    [TestMethod]
    public void A_filtered_read_makes_the_same_budget_charges_in_the_same_order_as_the_full_read()
    {
        var bytes = PremadeHeroTests.Prototype(6218, Weapon, new Dictionary<int, object> { [0] = 123, [18] = 4096, [63] = new Dictionary<int, int> { [3] = 7, [40] = 9 }, [64] = true });
        var fullCharges = new List<long>(); var filteredCharges = new List<long>();
        ObjectWireReader.Read(bytes, Limits, prototype: true, reserve: fullCharges.Add);
        ObjectWireReader.Read(bytes, Limits, prototype: true, reserve: filteredCharges.Add, onlySlots: [18]);
        Assert.IsGreaterThan(1, fullCharges.Count);
        CollectionAssert.AreEqual(fullCharges, filteredCharges);
    }

    [TestMethod]
    public void A_filtered_read_refuses_what_the_full_read_refuses()
    {
        var bytes = PremadeHeroTests.Prototype(6218, Weapon).Append((byte)0).ToArray();
        var truncated = PremadeHeroTests.Prototype(6218, Weapon)[..40];
        Assert.AreEqual(Throws(() => ObjectWireReader.Read(truncated, Limits, prototype: true)), Throws(() => ObjectWireReader.Read(truncated, Limits, prototype: true, onlySlots: [18])));
        Assert.IsNotNull(ObjectWireReader.Read(bytes, Limits, prototype: true, onlySlots: [18]));
    }

    [TestMethod]
    public void A_record_hash_is_lowercase_hexadecimal_sha256()
    {
        byte[] data = [1, 2, 3, 250, 255];
        Assert.AreEqual(Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), ObjectWireReader.Hash(data));
    }

    private static string Throws(Action action)
    {
        try { action(); return "none"; }
        catch (StaticObjectException error) { return error.Code.ToString(); }
    }
}
