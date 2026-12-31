using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>ARC-MAGIC-5785 (ledger SPN4, SPN7, schema 114): the spell pane's chosen college in the save. The session only keeps what the host
/// records; a save of an older schema loads with college 0.</summary>
[TestClass]
public sealed class SpellCollegeStateTests
{
    private static string Field(string value) => ",\"spellCollege\":" + value;

    private static string Text(GameSessionOwner owner) => GameSessionSnapshotCodec.Encode(owner.Capture());

    [TestMethod]
    public void A_new_session_has_no_college_and_a_record_is_kept_without_moving_the_revision()
    {
        using var owner = Create();
        Assert.IsNull(owner.QuerySpellCollege());
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordSpellCollege(15).Disposition);
        Assert.AreEqual(15, owner.QuerySpellCollege());
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.RecordSpellCollege(15).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordSpellCollege(0).Disposition, "college 0 is a record too");
        Assert.AreEqual(revision, owner.Version.Revision);
    }

    [TestMethod]
    public void A_number_outside_the_sixteen_colleges_is_refused()
    {
        using var owner = Create();
        foreach (var bad in new[] { -1, 16, int.MinValue, int.MaxValue })
        {
            var result = owner.RecordSpellCollege(bad);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InvalidSpellCollege), (result.Disposition, result.Failure), bad.ToString());
        }
        Assert.IsNull(owner.QuerySpellCollege());
    }

    [TestMethod]
    public void The_college_is_the_only_text_a_save_gains_and_a_load_restores_it()
    {
        using var owner = Create();
        var none = Text(owner);
        StringAssert.Contains(none, NoGamblingRoll + NoSpellCollege + NoHeroOffset + ",\"lighting\":");
        for (var college = 0; college < 16; college++)
        {
            owner.RecordSpellCollege(college);
            var text = Text(owner);
            Assert.AreEqual(none.Replace(NoSpellCollege, Field(college.ToString()), StringComparison.Ordinal), text);
            using var restored = Restore(GameSessionSnapshotCodec.TryDecode(text).Snapshot!);
            Assert.AreEqual(college, restored.QuerySpellCollege());
            Assert.AreEqual(text, Text(restored), "a load and a save again make the same text");
        }
    }

    [TestMethod]
    public void A_save_file_brings_the_college_back_over_a_running_session_with_another()
    {
        var directory = Directory.CreateTempSubdirectory("arc-spell-college-").FullName;
        try
        {
            var slot = GameSessionSaveSlot.QuickSave(directory);
            using var owner = Create();
            owner.RecordSpellCollege(4);
            File.WriteAllText(slot.Path, Text(owner), new UTF8Encoding(false));
            owner.RecordSpellCollege(9);
            using var loaded = Restore(slot.Read().Snapshot!);
            Assert.AreEqual((4, 9), (loaded.QuerySpellCollege(), owner.QuerySpellCollege()));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    public void A_save_of_every_older_readable_schema_loads_with_college_0_and_nothing_else_changed()
    {
        for (var schema = GameSessionSnapshotCodec.OldestReadableSchemaVersion; schema < 114; schema++)
        {
            // The golden session has no hero, no item and no shot, so the fields of its older texts differ by these alone.
            var old = GoldenJson.BeforeKeyRings().Replace("\"schemaVersion\":116,\"world\"", $"\"schemaVersion\":{schema},\"world\"", StringComparison.Ordinal)
                .Replace(NoSpellCollege + NoHeroOffset, "", StringComparison.Ordinal).Replace(",\"npcWornLight\":[]", "", StringComparison.Ordinal);
            if (schema < 110) old = old.Replace(",\"npcBodyArt\":[]", "", StringComparison.Ordinal);
            var decoded = GameSessionSnapshotCodec.TryDecode(old);
            Assert.AreEqual((SnapshotDecodeFailure.None, null), (decoded.Failure, decoded.Path), schema.ToString());
            using var restored = Restore(decoded.Snapshot!);
            Assert.AreEqual(0, restored.QuerySpellCollege(), schema.ToString());
            Assert.AreEqual(GoldenJson.Replace(NoSpellCollege, Field("0"), StringComparison.Ordinal), Text(restored), schema.ToString());
        }
    }

    [TestMethod]
    public void A_damaged_or_misplaced_field_is_refused_with_its_path()
    {
        (string Text, SnapshotDecodeFailure Failure)[] cases =
        [
            (GoldenJson.Replace(NoSpellCollege, Field("-1")), SnapshotDecodeFailure.OutOfRange),
            (GoldenJson.Replace(NoSpellCollege, Field("16")), SnapshotDecodeFailure.OutOfRange),
            (GoldenJson.Replace(NoSpellCollege, Field("\"4\"")), SnapshotDecodeFailure.WrongType),
            (GoldenJson.Replace(NoSpellCollege + NoHeroOffset, ""), SnapshotDecodeFailure.MissingField),
            // An older schema cannot carry it.
            (GoldenJson.BeforeKeyRings().Replace("\"schemaVersion\":116,\"world\"", "\"schemaVersion\":113,\"world\"").Replace(",\"npcWornLight\":[]", ""), SnapshotDecodeFailure.UnknownField),
        ];
        foreach (var (text, failure) in cases)
        {
            var decoded = GameSessionSnapshotCodec.TryDecode(text);
            Assert.AreEqual((failure, "$.spellCollege"), (decoded.Failure, decoded.Path));
        }
    }
}
