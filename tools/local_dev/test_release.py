"""ARC-DEV-6398: ./arcanum release with a fake gh and synthetic packages: what it publishes, what it refuses, what a failure leaves, and that
a planted file, path or address in a package stops it. Nothing here reaches GitHub, the owner's packages or a real disk image."""
from __future__ import annotations

import argparse
from contextlib import redirect_stdout
from datetime import datetime, timezone
import io
import json
import os
from pathlib import Path
import struct
import subprocess
import tarfile
import tempfile
import unittest
from unittest import mock
import zipfile

from tools.local_dev import licences, linux_package, package, release, release_check
from tools.local_dev.hang_guard import HANG_GUARD_SECONDS

NOBODY = release_check.Identity(("/Users/somebody", "some.body@example.org"))
PASSED = "PASS (crash-site, main)"


class FakeGitHub:
    """The part of GitHub that gh reaches: tags, releases and their files, with one fault at a time."""

    def __init__(self) -> None:
        self.login, self.logins = release.ACCOUNT, {release.ACCOUNT}
        self.tags: dict[str, str] = {}
        self.releases: list[dict] = []
        self.calls: list[tuple[str, ...]] = []
        self.fault = ""

    def add(self, tag: str, commit: str, draft: bool = False, body: str = release.MARK, assets: list[dict] | None = None) -> dict:
        row = {"id": len(self.calls) * 100 + len(self.releases) + 1, "tag_name": tag, "draft": draft, "prerelease": True, "body": body, "assets": assets or [], "target": commit}
        self.releases.append(row)
        if not draft:
            self.tags[tag] = commit
        return row

    def writes(self) -> list[tuple[str, ...]]:
        return [call for call in self.calls if call[:2] == ("release", "create") or "--method" in call]

    def visible(self) -> list[str]:
        return [row["tag_name"] for row in self.releases if not row["draft"]]

    def __call__(self, *arguments: str, seconds: float = 0) -> str:
        self.calls.append(arguments)
        if arguments[:2] == ("api", "user"):
            return self.login + "\n"
        if arguments[:2] == ("auth", "switch"):
            self.login = arguments[-1] if arguments[-1] in self.logins else self.login
            return ""
        if arguments[:2] == ("release", "create"):
            return self.create(arguments)
        path = next(text for text in arguments if text.startswith("repos/"))
        if "matching-refs" in path:
            return json.dumps([[{"ref": f"refs/tags/{tag}", "object": {"sha": sha}} for tag, sha in self.tags.items()]])
        if "git/ref/tags/" in path:
            return json.dumps({"object": {"sha": self.tags[path.rsplit("/", 1)[1]]}})
        if path.endswith("releases?per_page=100"):
            return json.dumps([self.releases[:1], self.releases[1:]])  # two pages
        row = next(row for row in self.releases if row["id"] == int(path.rsplit("/", 1)[1]))
        if self.fault == "stop" and "PATCH" in arguments:
            raise release.Stopped("stopped by signal 15")
        if "DELETE" in arguments:
            assert row["draft"], "a published release is never deleted"
            self.releases.remove(row)
            return ""
        if "PATCH" in arguments:
            if self.fault == "publish":
                raise release.ReleaseError("gh api: 502")
            row["draft"] = False
            self.tags[row["tag_name"]] = "0" * 40 if self.fault == "wrong tag" else row["target"]
            row["prerelease"] = self.fault != "no prerelease"
            if self.fault == "lost answer":
                raise release.ReleaseError("gh api: no answer")
        return json.dumps(row)

    def create(self, arguments: tuple[str, ...]) -> str:
        assert "--draft" in arguments and "--prerelease" in arguments
        files = [Path(text) for text in arguments[3:arguments.index("--repo")]]
        assets = [{"name": path.name, "size": path.stat().st_size, "state": "uploaded", "digest": f"sha256:{release.sha256(path)}"} for path in files]
        self.uploaded = {path.name: path.read_bytes() for path in files}
        self.notes = Path(arguments[arguments.index("--notes-file") + 1]).read_text()
        if self.fault == "upload":
            assets = assets[:1]
        if self.fault == "short":
            assets[1]["size"] -= 1
        if self.fault == "no digest":
            assets[1]["digest"] = None
        if self.fault == "changed":
            assets[1]["digest"] = "sha256:" + "0" * 64
        self.add(arguments[2], arguments[arguments.index("--target") + 1], True, self.notes, assets)
        if self.fault == "upload":
            raise release.ReleaseError("gh release create: connection reset")
        return ""


class ReleaseTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.repo, self.output, self.scratch = self.root / "repo", self.root / "packages", self.root / "tmp"
        self.repo.mkdir()
        self.scratch.mkdir()
        patched = mock.patch.object(release.tempfile, "tempdir", str(self.scratch)); patched.start(); self.addCleanup(patched.stop)
        self.git("init", "-q", "-b", "main")
        self.first = self.commit("start")
        self.second = self.commit("Merge pull request #7 from x/y", "ARC-UI-7: a *new* window for @someone <b>")
        self.head = self.commit("ARC-DEV-8: squashed (#8)")
        self.install(self.head)
        self.hub = FakeGitHub()
        self.found: list[str] = []
        self.checked: list[tuple[str, str]] = []

    def git(self, *arguments: str) -> str:
        who = {f"GIT_{role}_{field}": value for role in ("AUTHOR", "COMMITTER") for field, value in
               (("NAME", "t"), ("EMAIL", "t@t"), ("DATE", "2026-12-28T00:30:00+02:00"))}
        return subprocess.run(["git", *arguments], cwd=self.repo, check=True, capture_output=True, text=True, env=dict(os.environ, **who)).stdout.strip()

    def commit(self, subject: str, body: str = "") -> str:
        self.git("commit", "-q", "--allow-empty", "-m", subject, *(["-m", body] if body else []))
        self.git("update-ref", "refs/remotes/origin/main", "HEAD")
        return self.git("rev-parse", "HEAD")

    def install(self, commit: str, map_smoke: str = PASSED, only: str | None = None) -> None:
        for key, platform in package.TARGETS.items():
            if only in (None, key):
                folder = self.output / platform.folder
                folder.mkdir(parents=True, exist_ok=True)
                (folder / (platform.image or platform.installed)).write_bytes(f"{key} {commit}".encode())
                (folder / "BUILD.txt").write_text(f"commit {commit}\ndate 2026-12-28\nproduct x\nsmoke PASS (launcher)\nmap-smoke {map_smoke}\n")

    def check(self, path: Path, key: str, commit: str, work: Path, identity: object) -> list[str]:
        self.checked.append((path.name, key))
        self.assertTrue(work.is_dir())
        return self.found

    def release(self, dry_run: bool = False) -> str:
        self.printed = io.StringIO()
        with redirect_stdout(self.printed):
            return release.release(root=self.repo, output=self.output, dry_run=dry_run, fetch=False, call=self.hub, check=self.check, identity=NOBODY,
                                   now=lambda: datetime(2026, 12, 28, 4, 0, tzinfo=timezone.utc), sleep=lambda _: None)

    def refused(self, reason: str) -> None:
        with self.assertRaisesRegex(release.ReleaseError, reason):
            self.release()
        self.assertEqual(list(self.scratch.iterdir()), [])

    def test_the_packages_and_build_json_become_one_visible_prerelease(self) -> None:
        self.assertEqual(self.release(), "nightly-2026-12-28")
        self.assertEqual(self.hub.visible(), ["nightly-2026-12-28"])
        self.assertEqual(self.hub.tags, {"nightly-2026-12-28": self.head})
        described = json.loads(self.hub.uploaded.pop("build.json"))
        self.assertEqual({key: described[key] for key in ("schema", "tag", "commit", "date", "time")},
                         {"schema": 1, "tag": "nightly-2026-12-28", "commit": self.head, "date": "2026-12-27", "time": "2026-12-27T22:30:00Z"})  # UTC
        self.assertEqual([(row["system"], row["file"]) for row in described["packages"]],
                         [("macos-arm64", "Arcanum.Steamwoven.macOS.Apple.Silicon.dmg"), ("windows-x64", "Arcanum.Steamwoven.Windows.x64.zip"),
                          ("linux-x64", "Arcanum.Steamwoven.Linux.x86_64.tar.gz")])
        for row in described["packages"]:
            content = self.hub.uploaded.pop(row["file"])
            self.assertEqual((row["bytes"], row["sha256"]), (len(content), release.hashlib.sha256(content).hexdigest()))
        self.assertEqual(self.hub.uploaded, {})
        self.assertEqual([key for _, key in self.checked], ["mac", "win", "linux"])
        self.assertEqual(list(self.scratch.iterdir()), [])

    def test_a_dry_run_shows_everything_and_sends_nothing(self) -> None:
        self.hub.add("nightly-2026-12-27", self.first, draft=True)
        self.assertEqual(self.release(dry_run=True), "nightly-2026-12-28")
        self.assertEqual(self.hub.writes(), [])
        text = self.printed.getvalue()
        for part in ("nightly-2026-12-28", self.head, "Arcanum.Steamwoven.Windows.x64.zip", '"schema": 1', "### Install", "unfinished draft nightly-2026-12-27"):
            self.assertIn(part, text)

    def test_a_second_release_of_a_day_gets_the_next_number_also_after_a_tag_without_a_release(self) -> None:
        self.hub.add("nightly-2026-12-28", self.first)
        self.assertEqual(self.release(dry_run=True), "nightly-2026-12-28-2")
        self.hub.tags["nightly-2026-12-28-9"] = self.second
        self.assertEqual(self.release(), "nightly-2026-12-28-10")
        self.assertEqual(release.next_tag("2026-12-29", set(self.hub.tags)), "nightly-2026-12-29")

    def test_what_may_not_be_published_is_refused_before_anything_is_sent(self) -> None:
        self.install(self.second, only="win")
        self.refused("two commits: mac .* win ")
        self.git("checkout", "-q", "--detach")
        self.git("commit", "-q", "--allow-empty", "-m", "not on main")
        self.install(self.git("rev-parse", "HEAD"))
        self.refused("is not on origin/main")
        self.install(self.head)
        self.hub.add("nightly-2026-12-20", self.head)
        with self.assertRaises(release.AlreadyPublished):
            self.release()
        self.hub.releases.clear()
        build = self.output / "windows" / "BUILD.txt"
        build.write_text(build.read_text() + package.CANDIDATE_NOTE + "\n")
        self.refused("candidate build")
        build.unlink()
        self.refused("no win package")
        self.assertEqual((self.hub.writes(), self.checked), ([], []))

    def test_only_the_projects_account_publishes(self) -> None:
        self.hub.login = "another"
        self.release()
        self.assertEqual(self.hub.login, release.ACCOUNT)
        self.hub = FakeGitHub()
        self.hub.login, self.hub.logins = "another", {"another"}
        self.refused("does not act as Simarglok")
        self.assertEqual(self.hub.writes(), [])

    def test_a_finding_in_a_package_or_in_the_text_stops_it(self) -> None:
        self.found = ["modules/Arcanum.dat: a file of the original game's kind"]
        self.refused("2 findings, so nothing is published:\n.*dmg: modules/Arcanum.dat")
        self.found = []
        self.commit("Merge pull request #9 from x/y", "ARC-DEV-9: /Users/somebody/secret")
        self.install(self.git("rev-parse", "HEAD"))
        self.hub.add("nightly-2026-12-20", self.first)
        self.assertEqual(self.release(dry_run=True), "nightly-2026-12-28")  # a title is left out, as it would stop every later release too
        self.assertIn("- a merged pull request ([#9]", self.printed.getvalue())
        self.assertNotIn("somebody", self.printed.getvalue())
        with mock.patch.object(release, "previous", return_value=None), mock.patch.object(release, "REPOSITORY", "x"), mock.patch.object(release, "WEB", "/Users/somebody"):
            self.refused("the release text: ")
        self.assertEqual(self.hub.writes(), [])

    def test_a_failed_upload_shows_nothing_and_the_next_run_starts_again(self) -> None:
        installed = {path: path.read_bytes() for path in self.output.rglob("*") if path.is_file()}
        for fault, reason in (("upload", "connection reset"), ("short", "another size"), ("changed", "another SHA-256"), ("no digest", "another SHA-256"), ("publish", "could not be made visible")):
            self.hub = FakeGitHub()
            self.hub.fault = fault
            self.refused(reason)
            self.assertEqual((self.hub.visible(), self.hub.tags, len(self.hub.releases)), ([], {}, 1), fault)
            self.hub.fault = ""
            self.assertEqual(self.release(), "nightly-2026-12-28", fault)
            self.assertEqual(len(self.hub.releases), 1, fault)
        self.assertEqual({path: path.read_bytes() for path in self.output.rglob("*") if path.is_file()}, installed)

    def test_a_wrong_tag_or_state_after_the_last_step_is_said_and_nothing_is_changed(self) -> None:
        for fault in ("wrong tag", "no prerelease"):
            self.hub = FakeGitHub()
            self.hub.fault = fault
            self.refused("is published, but its tag is at")
            self.assertEqual(self.hub.visible(), ["nightly-2026-12-28"])

    def test_a_stop_at_the_last_step_ends_the_run(self) -> None:
        self.hub.fault = "stop"
        with self.assertRaises(release.Stopped):
            self.release()
        self.assertEqual((self.hub.visible(), list(self.scratch.iterdir())), ([], []))

    def test_a_package_replaced_while_it_is_read_is_refused(self) -> None:
        copy = release.shutil.copyfile

        def replaced(source: Path, target: Path) -> Path:
            self.install(self.second, only="win")
            return copy(source, target)
        with mock.patch.object(release.shutil, "copyfile", replaced):
            self.refused("replaced while it was read")
        self.assertEqual(self.checked, [])

    def test_whatever_is_wrong_with_the_linux_package_the_others_are_published_and_it_is_told(self) -> None:  # ARC-DEV-7041
        folder = self.output / "linux"
        archive = folder / package.LINUX.installed

        def other_commit() -> None: self.install(self.second, only="linux")
        def candidate() -> None: (folder / "BUILD.txt").write_text((folder / "BUILD.txt").read_text() + package.CANDIDATE_NOTE + "\n")
        def unreadable() -> None: (folder / "BUILD.txt").write_bytes(b"\xff")
        def missing() -> None: archive.unlink()
        def no_folder() -> None: release.shutil.rmtree(folder)
        for spoil, reason in ((other_commit, "it is of"), (candidate, "candidate build"), (unreadable, "no linux package"), (missing, "no whole linux package"), (no_folder, "no linux package"),
                              (None, "1 findings"), (None, "ValueError-like"), (None, "replaced while it was read")):
            self.install(self.head)
            self.hub, self.checked = FakeGitHub(), []
            if spoil:
                spoil()

            def check(path: Path, key: str, commit: str, work: Path, identity: object) -> list[str]:
                if key == "linux" and reason == "ValueError-like":
                    raise ValueError("ValueError-like")
                if key == "linux":
                    (work / "unpacked").write_text("much")
                return ["a file"] if key == "linux" else []
            described = release_check.check_text

            def texts(*arguments: object) -> list[str]:  # build.json is written after this, so what the left-out package took must be gone
                left = [path.name for path in self.scratch.rglob("*") if "inux" in path.name]
                self.assertEqual(left, [], reason)
                return described(*arguments)
            copy = release.shutil.copyfile

            def copied(source: Path, target: Path) -> Path:
                if source == archive and reason.startswith("replaced"):
                    self.install(self.second, only="linux")
                return copy(source, target)
            with mock.patch.object(self, "check", check), mock.patch.object(release.shutil, "copyfile", copied), mock.patch.object(release_check, "check_text", texts):
                self.assertEqual(self.release(), "nightly-2026-12-28", reason)
            self.assertEqual(self.hub.visible(), ["nightly-2026-12-28"])
            self.assertEqual(sorted(self.hub.uploaded), ["Arcanum.Steamwoven.Windows.x64.zip", "Arcanum.Steamwoven.macOS.Apple.Silicon.dmg", "build.json"])
            self.assertEqual([row["system"] for row in json.loads(self.hub.uploaded["build.json"])["packages"]], ["macos-arm64", "windows-x64"])
            self.assertRegex(self.printed.getvalue(), f"RELEASE WARNING the linux package is left out, the others go on: .*{reason}")
            self.assertIn("SteamOS and Linux: no build in this release", self.hub.notes)
            self.assertNotIn("steamos.md", self.hub.notes)
            self.assertEqual(list(self.scratch.iterdir()), [])
        self.install(self.head)
        self.hub = FakeGitHub()
        self.release()
        self.assertIn(f"/blob/{self.head}/docs/player/steamos.md", self.hub.notes)
        self.assertIn("**a first test build**", self.hub.notes)
        self.assertTrue((package.ROOT / package.STEAMOS_PAGE).is_file())

    def test_a_stop_while_the_linux_package_is_read_ends_the_run(self) -> None:  # ARC-DEV-7041
        def check(_path: Path, key: str, *_: object) -> list[str]:
            if key == "linux":
                raise release.Stopped("stopped by signal 15")
            return []
        with mock.patch.object(self, "check", check), self.assertRaises(release.Stopped):
            self.release()
        self.assertEqual(self.hub.releases, [])

    def test_a_stop_signal_ends_the_command_and_gh_failures_are_named(self) -> None:
        def stop(**_: object) -> str:
            os.kill(os.getpid(), release.signal.SIGTERM)
            return "t"
        kept = {number: release.signal.getsignal(number) for number in (release.signal.SIGTERM, release.signal.SIGHUP)}
        self.addCleanup(lambda: [release.signal.signal(number, handler) for number, handler in kept.items()])
        printed = io.StringIO()
        with mock.patch.object(release, "release", side_effect=stop), mock.patch.object(package, "main_checkout", return_value=self.repo), redirect_stdout(printed):
            self.assertEqual(release.run(argparse.Namespace(dry_run=False, daily=True, no_fetch=True)), release.FAIL)
        self.assertIn("RELEASE FAIL stopped by signal 15", printed.getvalue())
        program = self.root / "bin" / "gh"
        program.parent.mkdir()
        program.write_text("#!/bin/sh\n[ $1 = good ] && echo answer && exit 0\n[ $1 = slow ] && exec sleep 20\necho 'HTTP 502' >&2; exit 1\n")
        program.chmod(0o755)
        with mock.patch.dict(os.environ, {"PATH": f"{program.parent}:/bin:/usr/bin"}):
            self.assertEqual(release.gh("good"), "answer\n")
            for word, reason in (("bad", "HTTP 502"), ("slow", "no answer in 0.2 s")):
                with self.assertRaisesRegex(release.ReleaseError, reason):
                    release.gh(word, seconds=0.2 if word == "slow" else HANG_GUARD_SECONDS)  # 0.2 s is the limit this test checks
        with mock.patch.dict(os.environ, {"PATH": str(self.root)}), self.assertRaisesRegex(release.ReleaseError, "cannot be started"):
            release.gh("good")

    def test_a_lost_answer_to_the_last_step_is_read_back(self) -> None:
        self.hub.fault = "lost answer"
        self.assertEqual(self.release(), "nightly-2026-12-28")

    def test_nothing_published_and_no_foreign_draft_is_removed(self) -> None:
        old = self.hub.add("nightly-2026-12-20", self.first)
        foreign = self.hub.add("nightly-2026-12-21", self.first, draft=True, body="written by hand")
        self.release()
        self.assertIn(old, self.hub.releases)
        self.assertIn(foreign, self.hub.releases)
        self.assertFalse([call for call in self.hub.calls if "DELETE" in call])
        draft = self.hub.add("nightly-2026-12-22", self.first, draft=True)
        with self.assertRaisesRegex(release.ReleaseError, "no draft of this tool any more"):  # published by hand after the list was read
            release.remove_draft({**draft}, lambda *_, **__: json.dumps({**draft, "draft": False}))

    def test_the_text_says_what_ran_what_is_new_and_what_a_player_needs(self) -> None:
        self.release()
        text = self.hub.notes
        for part in (self.head[:10], "own copy of the game", "from GOG or Steam; the launcher can import both", "tested with the GOG release 1.0.7.4; the Steam copy is less tried", "full map chain and the export checks", "first published build", "Open Anyway", "Run anyway"):
            self.assertIn(part, text)
        terms = next(line for line in text.splitlines() if licences.DOTNET_LIBRARY_PAGE in line)  # ARC-DEV-6529
        for part in ("Windows", *licences.DOTNET_LIBRARY_FILES, f"licences/{licences.DOTNET_LIBRARY}"):
            self.assertIn(part, terms)
        self.assertNotIn("did not run on this build", text)
        self.hub = FakeGitHub()
        self.hub.add("nightly-2026-12-20", self.first)
        self.hub.add("nightly-2026-12-21", self.second)
        self.install(self.head, package.MAP_SMOKE_NOT_RUN, only="mac")
        self.release()
        self.assertIn("the full map chain did not run on this build", self.hub.notes)
        self.assertNotIn("nightly run on this commit is green", self.hub.notes)
        self.assertIn("ARC-DEV-8: squashed ([#8]", self.hub.notes)  # since the nearest build only
        self.assertNotIn("#7", self.hub.notes)
        self.hub.releases.pop(1), self.hub.releases.pop(), self.hub.tags.pop("nightly-2026-12-28")
        self.release()
        self.assertIn("ARC-UI-7: a \\*new\\* window for @<!-- -->someone &lt;b&gt; ([#7]", self.hub.notes)

    def test_the_command_says_pass_or_fail_and_daily_accepts_a_published_commit(self) -> None:
        for error, daily, code, said in ((release.AlreadyPublished("x"), True, 0, "RELEASE NOTHING"), (release.AlreadyPublished("x"), False, 1, "RELEASE FAIL"),
                                         (release.ReleaseError("y"), True, 1, "RELEASE FAIL y"), (None, True, 0, "RELEASE PASS published t")):
            printed = io.StringIO()
            with mock.patch.object(release, "release", side_effect=error, return_value="t"), mock.patch.object(package, "main_checkout", return_value=self.repo), \
                    mock.patch.object(release.signal, "signal"), redirect_stdout(printed):
                self.assertEqual(release.run(argparse.Namespace(dry_run=False, daily=daily, no_fetch=True)), code)
            self.assertIn(said, printed.getvalue())
        handle = release.lock(self.repo)
        with self.assertRaisesRegex(release.ReleaseError, "another"):
            release.lock(self.repo)
        os.close(handle)


def pack(files: dict[str, bytes]) -> bytes:
    """A Godot pack of format 3."""
    base = 112
    body, table = b"", struct.pack("<I", len(files))
    for name, content in files.items():
        raw = name.encode() + b"\0" * (-len(name.encode()) % 4)
        table += struct.pack("<I", len(raw)) + raw + struct.pack("<QQ", len(body), len(content)) + bytes(16) + struct.pack("<I", 0)
        body += content
    head = struct.pack("<4s5IQQ", b"GDPC", 3, 4, 7, 2, 2, base, base + len(body))
    return head.ljust(base, b"\0") + body + table


class PackageCheckTests(unittest.TestCase):
    """The check itself, on a small package of the known files; each fault is planted alone and must be found."""
    COMMIT = "ab" * 20

    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        ffmpeg = mock.patch.object(release_check.ffmpeg_build, "verify_output"); self.ffmpeg = ffmpeg.start(); self.addCleanup(ffmpeg.stop)
        self.count = 0

    def product(self, key: str) -> Path:
        self.count += 1
        product = self.root / str(self.count) / package.TARGETS[key].product
        inside = Path("Contents/Resources") if key == "mac" else Path()
        data = inside / f"data_Arcanum.TerrainViewer_{package.DATA_FOLDERS[key][0]}"
        self.data, self.pck = data, inside / f"{package.PLAYER_NAME}.pck"
        files = {data / "Arcanum.TerrainViewer.dll": self.COMMIT.encode() + b" /var/folders/x", data / "System.Private.CoreLib.dll": b"built in /Users/runner/work by a@b.com",
                 self.pck: self.packed({}), **{licences.FOLDERS[key] / name: b"text, mail author@example.org" for name in licences.needed(key)},
                 package.MOVIE_FOLDERS[key] / "SOURCE.txt": b"x"}
        files |= ({Path("Contents/Info.plist"): b"x", Path("Contents/Resources/Assets.car"): b"x", Path("Contents/MacOS") / package.PLAYER_NAME: b"x"} if key == "mac" else
                  {Path(package.TARGETS[key].executable): b"x", **({Path(name): b"x" for name in ("install.sh", "icon.png")} if key == "linux" else {})})
        for path, content in files.items():
            (product / path).parent.mkdir(parents=True, exist_ok=True)
            (product / path).write_bytes(content)
        return product

    @staticmethod
    def packed(more: dict[str, bytes]) -> bytes:
        return pack({"project.binary": b"x", "ProjectArt/splash.png": b"x", "Ai/Some.cs": b"\n", "hd-text/yrsa-wght.bin": b"\0\1\0\0x@example.org", "hd-text/yrsa-OFL.txt": b"mail@example.org",
                     "pad-kit/parts.json.bin": b"{}", "pad-kit/themes/wood/answer.focus.off.png.bin": b"\x89PNG", **more})

    def findings(self, product: Path, key: str) -> list[str]:
        return release_check.check_product(product, key, self.COMMIT, NOBODY)

    def test_a_whole_package_has_no_finding(self) -> None:
        for key in package.TARGETS:
            self.assertEqual(self.findings(self.product(key), key), [])

    def test_a_planted_file_is_found_wherever_it_lies(self) -> None:
        for key in package.TARGETS:
            self.product(key)
            for name, words in (("Arcanum.dat", "original game's kind"), ("art/hero.ART", "original game's kind"), ("hd-pack/pack.json", "no known file"),
                                ("saves/slot1.json", "no known file"), ("reports/bug-1.txt", "no known file"), (".env", "no known file")):
                for folder in (self.data, Path()):
                    product = self.product(key)
                    (product / folder / name).parent.mkdir(parents=True, exist_ok=True)
                    (product / folder / name).write_bytes(b"x")
                    found = self.findings(product, key)
                    self.assertEqual(len(found), 1, found)
                    self.assertIn(words, found[0])
            for name in ("art/hero.png", "Main.dat", "hd-text/other.bin", "pad-kit/themes/wood/plate.png.bin", "pad-kit/plate.png.bin", "pad-kit/style/notes.txt.bin"):
                product = self.product(key)
                (product / self.pck).write_bytes(self.packed({name: b"x"}))
                self.assertEqual(len(self.findings(product, key)), 1, name)
            product = self.product(key)
            (product / self.data / "System.Link.dll").symlink_to("/etc/hosts")
            self.assertIn("a link", self.findings(product, key)[0])

    def test_personal_text_is_found_in_both_encodings_and_not_repeated(self) -> None:
        for text, kind in (("/Users/other/x", "home path"), ("C:\\Users\\other\\x", "home path"), ("/home/other", "home path"), ("me@mail.example.com", "e-mail"),
                           ("Some.Body@example.org", "of this Mac's user")):
            for encoding in ("utf-8", "utf-16-le"):
                product = self.product("win")
                (product / self.data / "Arcanum.Data.dll").write_bytes(b"\7" + text.encode(encoding) + b"\7")
                found = self.findings(product, "win")
                self.assertTrue(any(kind in line for line in found), (text, encoding, found))
                self.assertFalse(any("other" in line or "mail.example" in line for line in found))
        product = self.product("mac")
        (product / self.data / "System.Private.CoreLib.dll").write_bytes(b"/Users/somebody/x")  # in a file of others too
        self.assertTrue(self.findings(product, "mac"))
        (product / self.data / "System.Private.CoreLib.dll").write_bytes(b"x")
        (product / self.pck).write_bytes(self.packed({"Main.tscn.remap": b"/Users/other"}))
        self.assertIn("Main.tscn.remap: a home path", self.findings(product, "mac")[0])

    def test_a_missing_licence_another_commit_ffmpeg_or_pack_is_found(self) -> None:
        product = self.product("win")
        (product / licences.FOLDERS["win"] / licences.GODOT).unlink()
        (product / licences.FOLDERS["win"] / licences.DOTNET).write_text(" \n")
        (product / licences.FOLDERS["win"] / licences.DOTNET_LIBRARY).unlink()  # ARC-DEV-6529
        self.assertEqual(self.findings(product, "win"), [f"licence text {name} is missing" for name in (licences.GODOT, licences.DOTNET, licences.DOTNET_LIBRARY)])
        product = self.product("win")
        self.assertIn("not the build of", release_check.check_product(product, "win", "cd" * 20, NOBODY)[0])
        self.ffmpeg.side_effect = release_check.ffmpeg_build.BuildError("another build")
        self.assertEqual(self.findings(product, "win"), ["FFmpeg: another build"])
        self.ffmpeg.side_effect = None
        (product / self.pck).write_bytes(self.packed({})[:-9])
        self.assertIn("a bad entry", self.findings(product, "win")[0])

    def test_the_zip_is_read_as_a_player_gets_it_and_nothing_leaves_its_folder(self) -> None:
        product = self.product("win")
        archive = self.root / "good.zip"
        package.zip_folder(product, archive)

        def check(number: int) -> list[str]:
            work = self.root / f"work{number}"
            work.mkdir()
            return release_check.check_file(archive, "win", self.COMMIT, work, NOBODY)
        self.assertEqual(check(1), [])
        for number, name in enumerate(("../out.dll", "Other/x.dll", "/abs.dll"), 2):
            with zipfile.ZipFile(archive, "w") as handle:
                handle.writestr(name, "x")
            self.assertIn("outside the folder", check(number)[0])
        self.assertFalse((self.root / "out.dll").exists())
        package.zip_folder(product, archive)
        damaged = bytearray(archive.read_bytes())
        with zipfile.ZipFile(archive) as handle:
            row = max(handle.infolist(), key=lambda row: row.compress_size)
        start = row.header_offset + 30 + len(row.filename)
        damaged[start:start + row.compress_size] = b"\xff" * row.compress_size
        archive.write_bytes(damaged)
        self.assertIn("cannot be read", check(8)[0])
        archive.write_bytes(b"no zip")
        self.assertIn("cannot be read", check(9)[0])

    def test_the_linux_archive_is_read_as_a_player_gets_it(self) -> None:  # ARC-DEV-7041
        product, archive, top = self.product("linux"), self.root / "x.tar.gz", package.PLAYER_NAME
        linux_package.write_archive(product, archive, 0)
        count = iter(range(99))

        def check() -> list[str]:
            work = self.root / f"tar{next(count)}"
            work.mkdir()
            return release_check.check_file(archive, "linux", self.COMMIT, work, NOBODY)

        def written(*rows: tuple[str, bytes, int]) -> None:
            with tarfile.open(archive, "w:gz") as handle:
                for name, kind, mode in rows:
                    row = tarfile.TarInfo(name)
                    row.type, row.mode, row.linkname = kind, mode, "/etc/hosts" if kind == tarfile.SYMTYPE else ""
                    handle.addfile(row)
        self.assertEqual(check(), ["Arcanum Steamwoven.x86_64: no program that starts after unpacking"])  # the made-up program is no ELF file, so it got no bit
        for name, kind in (("../out", tarfile.REGTYPE), ("Other/x", tarfile.REGTYPE), ("/abs", tarfile.REGTYPE), (f"{top}/../../out", tarfile.REGTYPE), (f"{top}/link", tarfile.SYMTYPE)):
            written((name, kind, 0o755))
            self.assertIn("outside the folder", check()[0], name)
        written((f"{top}/a", tarfile.REGTYPE, 0o644), (f"{top}/a", tarfile.REGTYPE, 0o644))
        self.assertIn("a name twice", check()[0])
        self.assertFalse((self.root / "out").exists())
        linux_package.write_archive(product, archive, 0)
        archive.write_bytes(archive.read_bytes()[:-400])
        self.assertIn("cannot be read", check()[0])
        archive.write_bytes(b"no archive")
        self.assertIn("cannot be read", check()[0])

    def test_the_image_is_read_with_everything_beside_the_app(self) -> None:
        product = self.product("mac")
        volume = product.parent

        class Mounted:
            def __init__(self, _archive, mount, *_): mount.parent.mkdir(exist_ok=True); mount.symlink_to(volume)
            def __enter__(self): return None
            def __exit__(self, *_): return None
        (volume / "README.txt").write_text("Drag it.")
        with mock.patch.object(release_check.mac_image, "mounted", Mounted):
            self.assertEqual(release_check.check_file(self.root / "x.dmg", "mac", self.COMMIT, self.root / "a", NOBODY), [])
            (volume / "notes.txt").write_text("x")
            (volume / "README.txt").write_text("from me@mail.example.com")
            found = release_check.check_file(self.root / "x.dmg", "mac", self.COMMIT, self.root / "b", NOBODY)
        self.assertEqual(found, ["notes.txt: no known file of a package", "README.txt: an e-mail address"])


if __name__ == "__main__":
    unittest.main()
