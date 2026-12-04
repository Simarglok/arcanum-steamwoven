"""ARC-DEV-3647: candidates left behind by failed exports (docs/workflow/build-retention.md)."""
from __future__ import annotations

import json
import os
from pathlib import Path
import unittest
from unittest import mock

from tools.local_dev import clean, config, export_endpoint, retention, test_local_dev

TASK = "ARC-GPAD-003"
APP = "GamepadLab.app"
BOOT = "11111111-2222-3333-4444-555555555555"
LATER_BOOT = "66666666-7777-8888-9999-AAAAAAAAAAAA"


class FailedExportCleanTests(unittest.TestCase):
    setUp = test_local_dev.LocalDevTests.setUp
    tearDown = test_local_dev.LocalDevTests.tearDown
    conf = test_local_dev.LocalDevTests.conf

    def failed(self, letter: str, *, validated: bool = False, app: bool = True,
               recorded: bool = True) -> tuple[str, Path]:
        """What the export endpoint leaves when validate or finalize fails: lease, evidence and maybe a package."""
        commit = letter * 40
        candidate_id = f"test:{TASK}:{commit}"
        candidate = self.root / "artifacts" / TASK / commit
        (candidate / "evidence").mkdir(parents=True)
        (candidate / ".export-lease.lock").touch(mode=0o600)
        for name, extra in (("preflight", {}),
                            ("observation", {"successfulValidation": validated, "validateExit": 0 if validated else 9})):
            (candidate / f"evidence/export-{name}.json").write_text(json.dumps({
                "schema": f"arcanum-export-{name}-v1", "candidateId": candidate_id, "candidateCommit": commit,
                "tool": "gamepad", **extra}), encoding="utf-8")
        if validated and recorded:
            (candidate / "evidence/export-finalize-failure.json").write_text(json.dumps({
                "schema": "arcanum-export-finalize-failure-v1", "candidateId": candidate_id, "candidateCommit": commit,
                "tool": "gamepad", "exitCode": 9}), encoding="utf-8")
        if app:
            (candidate / APP / "Contents/MacOS").mkdir(parents=True)
            (candidate / APP / "Contents/MacOS/GamepadLab").write_bytes(b"x" * 100)
        config.save_config(self.conf()); config.save_registry(config.load_registry())
        return candidate_id, candidate

    def interrupted(self, letter: str, *, boot: object = BOOT, app: bool = True) -> tuple[str, Path]:
        """ARC-DEV-3796: what a killed export endpoint leaves: lease, preflight, maybe a package, no observation."""
        candidate_id, candidate = self.failed(letter, app=app)
        (candidate / "evidence/export-observation.json").unlink()
        preflight = candidate / "evidence/export-preflight.json"
        if boot is not None:
            preflight.write_text(json.dumps({**json.loads(preflight.read_text()), "bootSession": boot}))
        return candidate_id, candidate

    def rewrite(self, candidate: Path, name: str, *, drop: str | None = None, **values: object) -> None:
        path = candidate / f"evidence/export-{name}.json"
        record = {**json.loads(path.read_text()), **values}
        record.pop(drop, None)
        path.write_text(json.dumps(record))

    def booted(self, value: str | None):
        return mock.patch.object(retention, "boot_session", return_value=value)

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

    def test_a_validated_candidate_without_a_finalize_failure_record_is_kept(self) -> None:
        # ARC-DEV-3797: a finalized build whose manifest was removed by hand, or a failure from before the record.
        candidate_id, candidate = self.failed("a", validated=True, recorded=False)
        self.assert_kept(candidate_id, candidate, f"--finalize-failed {candidate_id}")
        foreign, foreign_path = self.failed("b", validated=True)
        record = foreign_path / "evidence/export-finalize-failure.json"
        record.write_text(json.dumps({**json.loads(record.read_text()), "candidateId": candidate_id}))
        self.assert_kept(foreign, foreign_path, "finalize-failure record is not bound")

    def test_the_owner_can_name_an_unrecorded_candidate_as_failed_in_finalize(self) -> None:
        candidate_id, candidate = self.failed("a", validated=True, recorded=False)
        other, other_path = self.failed("b", validated=True, recorded=False)
        with mock.patch.object(clean, "_processes", return_value=[]), mock.patch("sys.stdout") as output:
            self.assertEqual(clean.run(self.root, do_apply=False, as_json=False, owner_named=[candidate_id]), 0)
            self.assertIn("named by the owner", "".join(str(call.args[0]) for call in output.write.call_args_list))
        self.assertTrue((candidate / APP).exists())
        with mock.patch.object(clean, "_processes", return_value=[]), mock.patch("sys.stdout"):
            self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[candidate_id]), 0)
        self.assertFalse((candidate / APP).exists()); self.assertTrue((other_path / APP).exists())
        self.assertEqual(json.loads((candidate / "payload-pruned-v1.json").read_text())["reason"],
                         "failed export (finalize, owner-named)")

    def test_a_named_candidate_that_cannot_be_proved_stops_before_anything_is_removed(self) -> None:
        proved, proved_path = self.failed("a")
        held, held_path = self.failed("b", validated=True, recorded=False)
        (held_path / "manifest.json").write_text("{", encoding="utf-8")
        for named in (held, f"test:{TASK}:{'f' * 40}"):
            with mock.patch.object(clean, "_processes", return_value=[]), mock.patch("sys.stderr"):
                self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[named]), 2)
        self.assertTrue((proved_path / APP).exists()); self.assertTrue((held_path / APP).exists())
        busy, busy_path = self.failed("c", validated=True, recorded=False)
        with mock.patch.object(clean, "_processes", return_value=[f"x {busy_path}/{APP}"]), mock.patch("sys.stderr"):
            self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[busy]), 2)
        self.assertTrue((busy_path / APP).exists())

    def test_the_export_endpoint_records_a_finalize_that_did_not_succeed(self) -> None:
        # AC1: finalize succeeding leaves no record; finalize exiting non-zero, or never starting, leaves one.
        (self.root / "artifacts").mkdir()
        config.save_config(self.conf())
        outcomes = (("a", [0, 9], None, None), ("b", [0, 0], ValueError, None), ("c", [0], ValueError, "moved"))
        for letter, codes, error, moved in outcomes:
            candidate = self.root / "artifacts" / TASK / (letter * 40)
            args = type("Args", (), {"tool": "gamepad", "root_id": "test", "task": TASK, "candidate": letter * 40,
                                     "manifest": str(candidate / "manifest.json"), "temporary_root": str(self.root.resolve()),
                                     "output_bytes": 7, "temporary_bytes": None, "command": ["/usr/bin/true"]})()
            runs = mock.patch.object(export_endpoint.subprocess, "run",
                                     side_effect=[mock.Mock(returncode=code) for code in codes])
            registered = mock.patch.object(retention, "register_export", side_effect=ValueError("no manifest"))
            checked = mock.patch.object(retention, "verify_destinations",
                                        side_effect=[None, ValueError("destination moved")] if moved else None)
            with self.booted(BOOT), mock.patch.object(retention, "export_preflight", return_value={"tool": "gamepad"}), \
                    mock.patch.object(export_endpoint, "ObservationSampler") as sampler, runs, registered, checked:
                sampler.return_value.finish.return_value = {
                    "schema": "arcanum-export-observation-v1", "candidateId": f"test:{TASK}:{letter * 40}",
                    "candidateCommit": letter * 40, "tool": "gamepad", "successfulValidation": True}
                if error:
                    with self.assertRaises(error):
                        export_endpoint.run_export(args)
                else:
                    self.assertEqual(export_endpoint.run_export(args), 9)
            record = candidate / "evidence/export-finalize-failure.json"
            found = self.found(f"test:{TASK}:{letter * 40}")
            if letter == "b":  # finalize succeeded; the manifest is gone, as if removed by hand
                self.assertFalse(record.exists()); self.assertEqual(found["class"], "keep", found["reason"])
            else:
                self.assertEqual(json.loads(record.read_text())["exitCode"], None if moved else 9)
                self.assertEqual(found["class"], "failed", found["reason"])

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

    def test_an_interrupted_export_is_failed_once_the_machine_restarted(self) -> None:
        candidate_id, candidate = self.interrupted("a")
        bare, bare_path = self.interrupted("c", app=False)
        evidence = (candidate / "evidence/export-preflight.json").read_bytes()
        with self.booted(LATER_BOOT):
            item = self.found(candidate_id)
            self.assertEqual((item["class"], item["action"], item["payloadBytes"]), ("failed", "prune-failed", 100))
            self.assertIn("interrupted", item["reason"]); self.assertIn("restarted", item["reason"])
            self.assertEqual((self.found(bare)["class"], self.found(bare)["action"]), ("failed", None))
            self.assertEqual(self.apply()["removed"], [candidate_id])
            self.assertEqual(self.found(candidate_id)["class"], "pruned")
        self.assertFalse((candidate / APP).exists()); self.assertTrue((bare_path / "evidence").is_dir())
        self.assertEqual((candidate / "evidence/export-preflight.json").read_bytes(), evidence)
        self.assertEqual(json.loads((candidate / "payload-pruned-v1.json").read_text())["reason"], "failed export (interrupted)")

    def test_an_interrupted_export_that_cannot_be_proved_over_is_kept(self) -> None:
        candidate_id, candidate = self.interrupted("a")
        with self.booted(BOOT):
            self.assert_kept(candidate_id, candidate, "has not restarted")
        with self.booted(BOOT.lower()):
            self.assert_kept(candidate_id, candidate, "has not restarted")
        with self.booted(None):
            self.assert_kept(candidate_id, candidate, "boot session cannot be read")
        preflight = candidate / "evidence/export-preflight.json"
        recorded = json.loads(preflight.read_text())
        for value in (None, "", "yesterday", 7):
            preflight.write_text(json.dumps({**recorded, "bootSession": value}))
            with self.booted(LATER_BOOT):
                self.assert_kept(candidate_id, candidate, "records no boot session")
        preflight.write_text(json.dumps({**recorded, "candidateId": f"test:{TASK}:{'b' * 40}"}))
        with self.booted(LATER_BOOT):
            self.assert_kept(candidate_id, candidate, "preflight record is not bound")
        preflight.unlink()
        with self.booted(LATER_BOOT):
            self.assert_kept(candidate_id, candidate, "no export preflight record")

    def test_a_restart_does_not_override_a_lease_or_a_process(self) -> None:
        candidate_id, candidate = self.interrupted("a")
        with self.booted(LATER_BOOT):
            lease = retention._try_exclusive(candidate / ".export-lease.lock")
            try:
                self.assert_kept(candidate_id, candidate, "holds its lease")
            finally:
                retention._release(lease)
            self.assert_kept(candidate_id, candidate, "running process", (f"godot --export-debug macOS {candidate}/{APP}",))

    def test_the_export_endpoint_records_the_boot_session_in_its_preflight(self) -> None:
        (self.root / "artifacts").mkdir()
        config.save_config(self.conf())
        for letter, boot in (("a", BOOT), ("b", None)):
            candidate = self.root / "artifacts" / TASK / (letter * 40)
            args = type("Args", (), {"tool": "gamepad", "root_id": "test", "task": TASK, "candidate": letter * 40,
                                     "manifest": str(candidate / "manifest.json"), "temporary_root": str(self.root.resolve()),
                                     "output_bytes": 7, "temporary_bytes": None, "command": ["/usr/bin/false"]})()
            with self.booted(boot), mock.patch.object(retention, "export_preflight", return_value={}), \
                    mock.patch.object(export_endpoint.subprocess, "run", return_value=mock.Mock(returncode=1)):
                self.assertEqual(export_endpoint.run_export(args), 1)
            preflight = json.loads((candidate / "evidence/export-preflight.json").read_text())
            self.assertEqual(preflight.get("bootSession"), boot)

    def assert_failed_only_after_a_restart(self, candidate_id: str, candidate: Path, why: str) -> None:
        for boot, expected in ((BOOT, "has not restarted"), (None, "boot session cannot be read")):
            with self.booted(boot):
                self.assert_kept(candidate_id, candidate, why)
                self.assertIn(expected, self.found(candidate_id)["reason"])
        with self.booted(LATER_BOOT):
            self.assertEqual(self.found(candidate_id)["class"], "failed", self.found(candidate_id)["reason"])

    def test_a_validate_whose_exit_was_not_seen_is_kept_until_a_restart(self) -> None:
        # ARC-DEV-3939: interrupted (null), a record from before the field (missing), killed by a signal, nonsense.
        candidate_id, candidate = self.failed("a")
        self.rewrite(candidate, "preflight", bootSession=BOOT)
        for change in ({"validateExit": None}, {"drop": "validateExit"}, {"validateExit": -9}, {"validateExit": 0},
                       {"validateExit": True}, {"validateExit": "9"}, {"validateExit": 137}):
            self.rewrite(candidate, "observation", validateExit=9)
            self.rewrite(candidate, "observation", **change)
            self.assert_failed_only_after_a_restart(candidate_id, candidate, "validate exited by itself")
        self.rewrite(candidate, "preflight", drop="bootSession")
        with self.booted(LATER_BOOT):
            self.assert_kept(candidate_id, candidate, "records no boot session")
        with mock.patch.object(clean, "_processes", return_value=[]), mock.patch("sys.stderr"), self.booted(LATER_BOOT):
            self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[candidate_id]), 2)
        self.assertTrue((candidate / APP).exists())

    def test_a_finalize_whose_exit_was_not_seen_is_kept_until_a_restart(self) -> None:
        candidate_id, candidate = self.failed("a", validated=True)
        self.rewrite(candidate, "preflight", bootSession=BOOT)
        for change in ({"exitCode": -15}, {"drop": "exitCode"}, {"exitCode": 0}, {"exitCode": 128}):
            self.rewrite(candidate, "finalize-failure", exitCode=9)
            self.rewrite(candidate, "finalize-failure", **change)
            self.assert_failed_only_after_a_restart(candidate_id, candidate, "finalize exited by itself")
        for status in (9, None):  # the endpoint saw finalize exit, or says it never ran: no restart needed
            self.rewrite(candidate, "finalize-failure", exitCode=status)
            with self.booted(BOOT):
                self.assertEqual(self.found(candidate_id)["class"], "failed", self.found(candidate_id)["reason"])

    def test_a_name_never_overrides_a_finalize_record_that_shows_no_end(self) -> None:
        candidate_id, candidate = self.failed("a", validated=True)  # no boot session in the preflight
        self.rewrite(candidate, "finalize-failure", exitCode=-9)
        with self.booted(LATER_BOOT):
            self.assert_kept(candidate_id, candidate, "records no boot session")
            with mock.patch.object(clean, "_processes", return_value=[]), mock.patch("sys.stderr"):
                self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[candidate_id]), 2)
        self.assertTrue((candidate / APP).exists())

    def test_a_named_candidate_with_a_boot_session_also_needs_a_restart(self) -> None:
        # Without a boot session the owner's word alone decides: test_the_owner_can_name_an_unrecorded_candidate.
        candidate_id, candidate = self.failed("a", validated=True, recorded=False)
        self.rewrite(candidate, "preflight", bootSession=BOOT)
        for boot in (BOOT, None):
            with self.booted(boot), mock.patch.object(clean, "_processes", return_value=[]), \
                    mock.patch("sys.stderr") as errors:
                self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[candidate_id]), 2)
            self.assertIn("finalize exited by itself", "".join(str(call.args[0]) for call in errors.write.call_args_list))
            self.assertTrue((candidate / APP).exists())
        for value in ("", "yesterday", None):  # a recorded but unusable id is not "without one"
            self.rewrite(candidate, "preflight", bootSession=value)
            with self.booted(LATER_BOOT), mock.patch.object(clean, "_processes", return_value=[]), mock.patch("sys.stderr"):
                self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[candidate_id]), 2)
        self.rewrite(candidate, "preflight", bootSession=BOOT)
        with self.booted(LATER_BOOT), mock.patch.object(clean, "_processes", return_value=[]), mock.patch("sys.stdout"):
            self.assertEqual(clean.run(self.root, do_apply=True, as_json=False, owner_named=[candidate_id]), 0)
        self.assertFalse((candidate / APP).exists())

    def test_the_export_endpoint_records_the_exit_of_validate_only_when_it_received_one(self) -> None:
        (self.root / "artifacts").mkdir()
        config.save_config(self.conf())
        outcomes = (("a", mock.Mock(returncode=1), 1, "failed"), ("b", mock.Mock(returncode=-15), -15, "keep"),
                    ("c", KeyboardInterrupt(), None, "keep"), ("d", OSError("no shell"), None, "keep"))
        for letter, outcome, status, expected in outcomes:
            candidate = self.root / "artifacts" / TASK / (letter * 40)
            args = type("Args", (), {"tool": "gamepad", "root_id": "test", "task": TASK, "candidate": letter * 40,
                                     "manifest": str(candidate / "manifest.json"), "temporary_root": str(self.root.resolve()),
                                     "output_bytes": 7, "temporary_bytes": None, "command": ["/usr/bin/false"]})()
            with self.booted(BOOT), mock.patch.object(retention, "export_preflight", return_value={"tool": "gamepad"}), \
                    mock.patch.object(export_endpoint.subprocess, "run", side_effect=[outcome]):
                if status is None:
                    with self.assertRaises(type(outcome)):
                        export_endpoint.run_export(args)
                else:
                    self.assertEqual(export_endpoint.run_export(args), status)
            observation = json.loads((candidate / "evidence/export-observation.json").read_text())
            self.assertEqual((observation["successfulValidation"], observation["validateExit"]), (False, status))
            with self.booted(BOOT):
                found = self.found(f"test:{TASK}:{letter * 40}")
            self.assertEqual(found["class"], expected, found["reason"])

    @unittest.skipUnless(os.path.exists("/usr/sbin/sysctl") and os.uname().sysname == "Darwin", "macOS boot session")
    def test_the_boot_session_of_this_machine_is_readable_and_stable(self) -> None:
        first = retention.boot_session()
        self.assertIsNotNone(first); self.assertEqual(retention.boot_session(), first)


if __name__ == "__main__":
    unittest.main()
