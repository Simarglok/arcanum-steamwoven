using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>ARC-WORLD-5697 (ledger WO10, schema 115): the hero's pixel offset inside its tile in the save. The session only keeps what the host records; a save of an older schema loads on the centre.</summary>
[TestClass]
public sealed class HeroOffsetStateTests
{
    private static string Field(string value) => ",\"heroOffset\":" + value;
    private static string Text(GameSessionOwner owner) => GameSessionSnapshotCodec.Encode(owner.Capture());

    [TestMethod]
    public void A_record_is_kept_without_moving_the_revision_and_the_centre_is_no_offset()
    {
        using var owner = Create();
        Assert.IsNull(owner.QueryHeroOffset());
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.RecordHeroOffset((0, 0)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordHeroOffset((20, -10)).Disposition);
        Assert.AreEqual((20, -10), owner.QueryHeroOffset());
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.RecordHeroOffset((20, -10)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordHeroOffset((0, 0)).Disposition);
        Assert.IsNull(owner.QueryHeroOffset());
        Assert.AreEqual(revision, owner.Version.Revision);
    }

    [TestMethod]
    public void An_offset_outside_the_tile_is_refused_and_brought_inside_on_request()
    {
        using var owner = Create();
        foreach (var bad in new[] { (41, 0), (-41, 0), (0, 21), (0, -21), (int.MinValue, int.MaxValue) })
        {
            var result = owner.RecordHeroOffset(bad);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InvalidHeroOffset), (result.Disposition, result.Failure), bad.ToString());
        }
        Assert.IsNull(owner.QueryHeroOffset());
        Assert.AreEqual((40, -20), SessionHeroOffset.Inside((60, -30)));
        Assert.AreEqual((-40, 7), SessionHeroOffset.Inside((-40, 7)));
    }

    [TestMethod]
    public void The_offset_is_the_only_text_a_save_gains_and_a_load_restores_it()
    {
        using var owner = Create();
        var none = Text(owner);
        StringAssert.Contains(none, NoSpellCollege + NoHeroOffset + ",\"lighting\":");
        foreach (var offset in new[] { (20, -10), (-40, 20), (40, -20), (0, 1), (-1, 0) })
        {
            owner.RecordHeroOffset(offset);
            var text = Text(owner);
            Assert.AreEqual(none.Replace(NoHeroOffset, Field($"{{\"x\":{offset.Item1},\"y\":{offset.Item2}}}"), StringComparison.Ordinal), text);
            using var restored = Restore(GameSessionSnapshotCodec.TryDecode(text).Snapshot!);
            Assert.AreEqual(offset, restored.QueryHeroOffset());
            Assert.AreEqual(text, Text(restored), "a load and a save again make the same text");
        }
        owner.RecordHeroOffset((0, 0));
        Assert.AreEqual(none, Text(owner), "a hero back on the centre leaves nothing of the earlier offset");
    }

    [TestMethod]
    public void A_save_file_brings_the_offset_back_over_a_running_session_with_another()
    {
        var directory = Directory.CreateTempSubdirectory("arc-hero-offset-").FullName;
        try
        {
            var slot = GameSessionSaveSlot.QuickSave(directory);
            using var owner = Create();
            owner.RecordHeroOffset((20, -10));
            File.WriteAllText(slot.Path, Text(owner), new UTF8Encoding(false));
            owner.RecordHeroOffset((-6, 3));
            using var loaded = Restore(slot.Read().Snapshot!);
            Assert.AreEqual(((20, -10), (-6, 3)), (loaded.QueryHeroOffset()!.Value, owner.QueryHeroOffset()!.Value));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    public void A_save_of_every_older_readable_schema_loads_on_the_centre_with_nothing_else_changed()
    {
        for (var schema = GameSessionSnapshotCodec.OldestReadableSchemaVersion; schema < GameSessionSnapshot.CurrentSchemaVersion; schema++)
        {
            // The golden session has no hero, no item and no shot, so the fields of its older texts differ by these alone.
            var old = GoldenJson.BeforeKeyRings().Replace("\"schemaVersion\":116,\"world\"", $"\"schemaVersion\":{schema},\"world\"", StringComparison.Ordinal);
            if (schema < 116) old = old.Replace(",\"npcWornLight\":[]", "", StringComparison.Ordinal);
            if (schema < 115) old = old.Replace(NoHeroOffset, "", StringComparison.Ordinal);
            if (schema < 114) old = old.Replace(NoSpellCollege, "", StringComparison.Ordinal);
            if (schema < 110) old = old.Replace(",\"npcBodyArt\":[]", "", StringComparison.Ordinal);
            var decoded = GameSessionSnapshotCodec.TryDecode(old);
            Assert.AreEqual((SnapshotDecodeFailure.None, null), (decoded.Failure, decoded.Path), schema.ToString());
            using var restored = Restore(decoded.Snapshot!);
            Assert.IsNull(restored.QueryHeroOffset(), schema.ToString());
            var expected = schema < 114 ? GoldenJson.Replace(NoSpellCollege, ",\"spellCollege\":0", StringComparison.Ordinal) : GoldenJson;
            Assert.AreEqual(expected, Text(restored), schema.ToString());
        }
    }

    [TestMethod]
    public void A_damaged_or_misplaced_field_is_refused_with_its_path()
    {
        (string Text, SnapshotDecodeFailure Failure, string Path)[] cases =
        [
            (Field("{\"x\":41,\"y\":0}"), SnapshotDecodeFailure.OutOfRange, "$.heroOffset.x"),
            (Field("{\"x\":-41,\"y\":0}"), SnapshotDecodeFailure.OutOfRange, "$.heroOffset.x"),
            (Field("{\"x\":0,\"y\":21}"), SnapshotDecodeFailure.OutOfRange, "$.heroOffset.y"),
            (Field("{\"x\":0,\"y\":-2000000000}"), SnapshotDecodeFailure.OutOfRange, "$.heroOffset.y"),
            (Field("{\"x\":0,\"y\":0}"), SnapshotDecodeFailure.NotCanonical, "$.heroOffset"),
            (Field("{\"x\":3}"), SnapshotDecodeFailure.MissingField, "$.heroOffset.y"),
            (Field("{\"x\":3,\"y\":\"1\"}"), SnapshotDecodeFailure.WrongType, "$.heroOffset.y"),
            (Field("7"), SnapshotDecodeFailure.WrongType, "$.heroOffset"),
            ("", SnapshotDecodeFailure.MissingField, "$.heroOffset"),
        ];
        foreach (var (field, failure, path) in cases)
        {
            var decoded = GameSessionSnapshotCodec.TryDecode(GoldenJson.Replace(NoHeroOffset, field, StringComparison.Ordinal));
            Assert.AreEqual((failure, path), (decoded.Failure, decoded.Path), field);
        }
        // An older schema cannot carry it.
        var older = GameSessionSnapshotCodec.TryDecode(GoldenJson.BeforeKeyRings().Replace("\"schemaVersion\":116,\"world\"", "\"schemaVersion\":114,\"world\"", StringComparison.Ordinal).Replace(",\"npcWornLight\":[]", "", StringComparison.Ordinal));
        Assert.AreEqual((SnapshotDecodeFailure.UnknownField, "$.heroOffset"), (older.Failure, older.Path));
    }
}
