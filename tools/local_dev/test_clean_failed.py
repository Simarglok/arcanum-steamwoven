"""ARC-DEV-3647: candidates left behind by failed exports (docs/workflow/build-retention.md)."""
from __future__ import annotations

import json
import os
from pathlib import Path
import unittest
from unittest import mock

from tools.local_dev import clean, config, retention, test_local_dev

TASK = "ARC-GPAD-003"
APP = "GamepadLab.app"


class FailedExportCleanTests(unittest.TestCase):
    setUp = test_local_dev.LocalDevTests.setUp
    tearDown = test_local_dev.LocalDevTests.tearDown
    conf = test_local_dev.LocalDevTests.conf

    def failed(self, letter: str, *, validated: bool = False, app: bool = True) -> tuple[str, Path]:
        """What the export endpoint leaves when validate or finalize fails: lease, evidence and maybe a package."""
        commit = letter * 40
        candidate_id = f"test:{TASK}:{commit}"
        candidate = self.root / "artifacts" / TASK / commit
        (candidate / "evidence").mkdir(parents=True)
        (candidate / ".export-lease.lock").touch(mode=0o600)
        for name, extra in (("preflight", {}), ("observation", {"successfulValidation": validated})):
            (candidate / f"evidence/export-{name}.json").write_text(json.dumps({
                "schema": f"arcanum-export-{name}-v1", "candidateId": candidate_id, "candidateCommit": commit,
                "tool": "gamepad", **extra}), encoding="utf-8")
        if app:
            (candidate / APP / "Contents/MacOS").mkdir(parents=True)
            (candidate / APP / "Contents/MacOS/GamepadLab").write_bytes(b"x" * 100)
        config.save_config(self.conf()); config.save_registry(config.load_registry())
        return candidate_id, candidate

    def found(self, candidate_id: str, processes: tuple[str, ...] = ()) -> dict:
        with mock.patch.object(clean, "_processes", return_value=list(processes)):
            items = clean.builds(config.load_config(), config.load_registry())
        return next(item for item in items if item["candidateId"] == candidate_id)

    def apply(self, processes: tuple[str, ...] = ()) -> dict:
        with mock.patch.object(clean, "_processes", return_value=list(processes)):
            return clean.apply(self.root)

    def assert_kept(self, candidate_id: str, candidate: Path, why: str, processes: tuple[str, ...] = ()) -> None:
        item = self.found(candidate_id, processes)
        self.assertEqual((item["class"], item["action"]), ("keep", None), item["reason"])
        self.assertIn(why, item["reason"])
        self.assertEqual(self.apply(processes)["removed"], [])
        self.assertTrue((candidate / APP).exists())

    def test_failed_candidates_have_their_own_class_with_the_failed_phase(self) -> None:
        first, _ = self.failed("a")
        second, _ = self.failed("b", validated=True)
        bare, _ = self.failed("c", app=False)
        self.assertEqual([(item["class"], item["action"]) for item in map(self.found, (first, second, bare))],
                         [("failed", "prune-failed"), ("failed", "prune-failed"), ("failed", None)])
        self.assertIn("validate", self.found(first)["reason"]); self.assertIn("finalize", self.found(second)["reason"])
        self.assertEqual(self.found(first)["payloadBytes"], 100)
        with mock.patch.object(clean, "_processes", return_value=[]):
            text = clean.render(clean.report(config.load_config(), config.load_registry(), self.root))
        self.assertIn("FAILED", text); self.assertIn("200 B of FAILED export packages", text)

    def test_apply_removes_the_package_and_keeps_the_evidence(self) -> None:
        candidate_id, candidate = self.failed("a")
        bare, bare_path = self.failed("c", app=False)
        evidence = {path.name: path.read_bytes() for path in (candidate / "evidence").iterdir()}
        registry = config.registry_path().read_bytes()
        result = self.apply()
        self.assertEqual((result["status"], result["removed"], result["freedBytes"]), ("applied", [candidate_id], 100))
        self.assertFalse((candidate / APP).exists())
        self.assertEqual({path.name: path.read_bytes() for path in (candidate / "evidence").iterdir()}, evidence)
        self.assertEqual(json.loads((candidate / "payload-pruned-v1.json").read_text())["relativePayload"], APP)
        self.assertEqual(config.registry_path().read_bytes(), registry)
        self.assertEqual(self.found(candidate_id)["class"], "pruned")
        self.assertEqual(self.found(bare)["class"], "failed"); self.assertTrue((bare_path / "evidence").is_dir())
        self.assertEqual(self.apply()["status"], "nothing-to-remove")

    def test_a_manifest_of_any_kind_keeps_the_candidate(self) -> None:
        candidate_id, candidate = self.failed("a")
        (candidate / "manifest.json").write_text("{", encoding="utf-8")
        self.assertEqual(self.found(candidate_id)["class"], "keep")
        self.assertEqual(self.apply()["removed"], [])
        self.assertTrue((candidate / APP).exists())

    def test_missing_or_foreign_export_records_keep_the_candidate(self) -> None:
        candidate_id, candidate = self.failed("a")
        observation = candidate / "evidence/export-observation.json"
        good = observation.read_text()
        for change, why in (({"candidateId": f"test:{TASK}:{'b' * 40}"}, "not bound"), ({"tool": "terrain"}, "not bound"),
                            ({"successfulValidation": None}, "how validation ended")):
            observation.write_text(json.dumps({**json.loads(good), **change}))
            self.assert_kept(candidate_id, candidate, why)
        observation.write_text("[")
        self.assert_kept(candidate_id, candidate, "not a proved failed export")
        observation.unlink()
        self.assert_kept(candidate_id, candidate, "no export observation record")

    def test_unknown_entries_links_and_a_missing_lease_keep_the_candidate(self) -> None:
        candidate_id, candidate = self.failed("a")
        (candidate / "notes.txt").write_text("mine")
        self.assert_kept(candidate_id, candidate, "unknown entries: notes.txt")
        (candidate / "notes.txt").unlink()
        (candidate / "Second.app").mkdir()
        self.assert_kept(candidate_id, candidate, "more than one package")
        (candidate / "Second.app").rmdir()
        outside = self.root / "outside"; outside.write_text("keep")
        (candidate / APP / "link").symlink_to(outside)
        self.assert_kept(candidate_id, candidate, "unsafe or unreadable")
        (candidate / APP / "link").unlink()
        os.mkfifo(candidate / APP / "pipe")
        self.assert_kept(candidate_id, candidate, "link or a special file")
        (candidate / APP / "pipe").unlink()
        (candidate / ".export-lease.lock").unlink()
        self.assert_kept(candidate_id, candidate, "no export lease file")
        self.assertEqual(outside.read_text(), "keep")

    def test_a_live_lease_or_process_keeps_the_candidate(self) -> None:
        candidate_id, candidate = self.failed("a")
        lease = retention._try_exclusive(candidate / ".export-lease.lock")
        try:
            self.assert_kept(candidate_id, candidate, "holds its lease")
        finally:
            retention._release(lease)
        self.assert_kept(candidate_id, candidate, "running process", (f"{candidate}/{APP}/Contents/MacOS/GamepadLab",))
        self.assertEqual(self.found(candidate_id)["class"], "failed")

    def test_a_process_that_starts_after_the_report_stops_only_its_candidate(self) -> None:
        candidate_id, candidate = self.failed("a")
        other_id, other = self.failed("b")
        busy = [f"python3 writer {candidate}"]
        with mock.patch.object(clean, "_processes", side_effect=[[], busy, busy]):
            result = clean.apply(self.root)
        self.assertTrue(result["status"].startswith(f"stopped: {candidate_id}"), result)
        self.assertEqual(result["removed"], [other_id])
        self.assertTrue((candidate / APP).exists()); self.assertFalse((other / APP).exists())

    def test_registered_selected_or_ambiguous_candidates_are_not_failed_exports(self) -> None:
        candidate_id, candidate = self.failed("a")
        registry = config.load_registry(); registry["builds"][candidate_id] = {"lifecycle": "exported"}
        config.save_registry(registry)
        self.assertEqual(self.found(candidate_id)["class"], "keep")
        del registry["builds"][candidate_id]; config.save_registry(registry)
        conf = config.load_config(); conf["launchSelection"] = {"gamepad": candidate_id}; config.save_config(conf)
        self.assertEqual(self.found(candidate_id)["class"], "protected")
        conf["launchSelection"] = {}; config.save_config(conf)
        (candidate.parent / "current.json").write_text("{")
        self.assertEqual(self.found(candidate_id)["class"], "keep")
        self.assertEqual(self.apply()["removed"], []); self.assertTrue((candidate / APP).exists())


if __name__ == "__main__":
    unittest.main()
