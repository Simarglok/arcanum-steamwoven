"""ARC-WORLD-5877: no new reader looks a critter or a held item up on the shown map only."""
import contextlib
import io
import tempfile
import unittest
from pathlib import Path

from tools.local_dev import entity_lookup_census as census

HOME_ONLY = """public sealed class NewReader
{
    /// <summary>The name of a critter.</summary>
    public string Name(string npc)
    {
        var map = inventory.Map(shownMap);
        return map.TryGetRow(npc, out var row) ? row.Name : npc;
    }
%s}
"""


class EntityLookupCensusTests(unittest.TestCase):
    def test_the_census_names_every_reader_of_the_source(self):
        wrong = census.differences(census.scan(), census.load())
        self.assertEqual([], wrong, "\n" + "\n".join(wrong) + "\n\n" + census.GUIDE)

    def test_the_owners_of_the_lookup_exist(self):
        for name in census.OWNERS:
            self.assertTrue((census.ROOT / name).is_file(), name)

    def test_a_new_reader_of_one_map_is_told_which_query_to_use(self):
        with tempfile.TemporaryDirectory(prefix="arc-world-5877-") as folder:
            root = Path(folder)
            (root / "src/New").mkdir(parents=True)
            (root / "src/New/Reader.cs").write_text(HOME_ONLY % "", encoding="utf-8")
            found = census.scan(root)
        self.assertEqual({("src/New/Reader.cs", "Name", "row"): 1}, found)
        known, saved = census.load(), census.scan
        census.scan = lambda: {**{key: row[0] for key, row in known.items()}, **found}
        errors = io.StringIO()
        try:
            with contextlib.redirect_stderr(errors), contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(1, census.main([]))
        finally:
            census.scan = saved
        self.assertIn("new lookup: src/New/Reader.cs Name (row)", errors.getvalue())
        for query in ("IAreaKnownObjects.Critter", "IAreaKnownObjects.CritterOf", "IAreaKnownObjects.Item", "QueryNpcHolder"):
            self.assertIn(query, errors.getvalue())

    def test_each_kind_of_the_mistake_is_found(self):
        lines = {
            "row": "        if (map.TryGetRow(npc, out var row)) return row;",
            "entity-of-key": "        return map.TryGetEntity(key, out var id) ? id : null;",
            "seed-holder": "        return map.Seed.Holders.Any(holder => holder.Entity == npc);",
            "combat-by-map": "        return _combatHost.Fields(CurrentAreaMap, npc);",
            "scene-npc": "        return host.Scene.Npcs.FirstOrDefault(one => one.Entity == npc);",
            "snapshot-by-entity": "        return _snapshot.Objects.FirstOrDefault(one => State.EntityId(one) == npc);",
            "actor-seed": "        return _inventory.Seeds.TryGetValue(_actor.Map, out var seed);",
            "record-of-map": "        return session.QueryMapChange(new(shownMap), AreaCompanionPlacement.MapKey(npc)) is not null;",
            "actor-record": "        return _maps.Get(_actor.Map, Key(npc)) == 1;",
        }
        self.assertEqual({name for name, _ in census.LOOKUPS}, set(lines))
        for kind, line in lines.items():
            text = "    private object Reader(string npc)\n    {\n" + line + "\n    }\n"
            self.assertEqual({("Reader", kind): 1}, dict(census.scan_text(text)), line)

    def test_the_forms_a_review_found_missing_are_found(self):
        for kind, line in (("seed-holder", "        return _session.QueryMapInventory(_session.QueryActor().Map)?.Holders.Any();"),
                           ("combat-by-map", "        return Combat.Fields(area.Snapshot.RuntimeMap, npc);"),
                           ("combat-by-map", "        return combat.Build(session.QueryActor().Map.RuntimeMap, npc);")):
            text = "    private object Reader(string npc)\n    {\n" + line + "\n    }\n"
            self.assertEqual({("Reader", kind): 1}, dict(census.scan_text(text)), line)

    def test_a_query_by_identity_and_a_comment_are_no_readers(self):
        text = """    private object Reader(string npc)
    {
        // map.TryGetRow(npc, out var row) was here
        return _combatHost.Fields(npc) is not null ? known.Critter(npc) : session.QueryNpcHolder(npc);
    }
"""
        self.assertEqual({}, dict(census.scan_text(text)))

    def test_a_repaired_reader_leaves_the_census(self):
        known = {("a.cs", "Old", "row"): (2, "never", "a container of the map")}
        self.assertEqual(["stale row: a.cs Old (row): 1 found, 2 in the census"], census.differences({("a.cs", "Old", "row"): 1}, known))

    def test_a_row_without_a_reason_or_an_open_one_without_an_issue_is_refused(self):
        header = "\t".join(census.COLUMNS)
        for row, said in (("a.cs\tM\trow\t1\tnever\t-", "a reason"), ("a.cs\tM\trow\t1\topen\twrong away from home", "names the issue"),
                          ("a.cs\tM\trow\t1\tfine\ta container of the map", "a verdict")):
            with tempfile.TemporaryDirectory(prefix="arc-world-5877-") as folder:
                path = Path(folder) / "census.tsv"
                path.write_text(f"{header}\n{row}\n", encoding="utf-8")
                with self.assertRaisesRegex(ValueError, said):
                    census.load(path)


if __name__ == "__main__":
    unittest.main()
