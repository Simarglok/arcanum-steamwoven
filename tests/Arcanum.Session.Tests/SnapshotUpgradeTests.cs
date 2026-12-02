using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>ARC-UI-037: older saves load in newer builds through one upgrade step per schema, from the floor the owner set (ARC-DEV-3409).</summary>
[TestClass]
public sealed class SnapshotUpgradeTests
{
    private const string Current = "\"schemaVersion\":107,\"world\"";

    [TestMethod]
    public void Every_older_readable_schema_has_a_step_to_the_next()
    {
        CollectionAssert.AreEqual(
            Enumerable.Range(GameSessionSnapshotCodec.OldestReadableSchemaVersion,
                GameSessionSnapshot.CurrentSchemaVersion - GameSessionSnapshotCodec.OldestReadableSchemaVersion).ToArray(),
            GameSessionSnapshotCodec.UpgradableSchemaVersions.ToArray(),
            "A schema bump adds the step from the previous schema (GameSessionSnapshotUpgrade.cs), so the saves of older builds keep loading.");
    }

    [TestMethod]
    public void A_save_below_the_floor_is_refused_with_a_typed_failure()
    {
        // The owner moved the floor to 106 (ARC-DEV-3409): the first packaged build's schema 56 and the last older one are refused.
        StringAssert.Contains(GoldenJson, Current);
        foreach (var schema in new[] { 56, 57, 90, 105 })
        {
            var result = GameSessionSnapshotCodec.TryDecode(GoldenJson.Replace(Current, $"\"schemaVersion\":{schema},\"world\""));
            Assert.IsNull(result.Snapshot);
            Assert.AreEqual((SnapshotDecodeFailure.UnsupportedSchema, "$.schemaVersion"), (result.Failure, result.Path), schema.ToString());
        }
    }

    [TestMethod]
    public void A_save_file_below_the_floor_is_refused_and_left_as_written()
    {
        var directory = Directory.CreateTempSubdirectory("arc-save-floor-").FullName;
        try
        {
            var slot = GameSessionSaveSlot.QuickSave(directory);
            var bytes = Encoding.ASCII.GetBytes(GoldenJson.Replace(Current,
                $"\"schemaVersion\":{GameSessionSnapshotCodec.OldestReadableSchemaVersion - 1},\"world\""));
            File.WriteAllBytes(slot.Path, bytes);
            var read = slot.Read();
            Assert.IsNull(read.Snapshot);
            Assert.AreEqual((SaveSlotFailure.Corrupt, SnapshotDecodeFailure.UnsupportedSchema, "$.schemaVersion"),
                (read.Failure, read.DecodeFailure, read.DecodePath));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(slot.Path), "A refused load never rewrites the file.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
