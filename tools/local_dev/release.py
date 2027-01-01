"""ARC-DEV-6398: `./arcanum release`: the packages in artifacts/packages as one GitHub prerelease (owner decision 2026-12-27).

The packages for macOS and Windows must be of one commit of origin/main that no release has yet. The one for SteamOS and Linux goes with them when it is
of the same commit and has no finding; else it is left out, and the output and the release text say so (ARC-DEV-7041). They are copied, the copies are opened and read (release_check.py), and
with nothing found a draft is made with the disk image, the zip, the .tar.gz and build.json (the machine-readable file the launcher reads, ARC-DEV-6399); only when
GitHub holds every file with the right size and SHA-256 does the draft become a visible prerelease, which makes its tag. A draft is
seen by nobody but the project, so a cut-off upload shows a player nothing; the next run removes that draft and starts again. A published
release or its tag is never deleted or changed. `./arcanum daily` runs it with --daily after the packages were installed.
It uses the `gh` login of this Mac for the account Simarglok and reads no token itself. Docs: docs/workflow/packaging.md#publishing-on-github-arc-dev-6398.
"""
from __future__ import annotations

import argparse
from dataclasses import dataclass
from datetime import datetime, timezone
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import tempfile
import time
from typing import Callable, Sequence

from . import licences, linux_package, package, release_check

ACCOUNT, REPOSITORY = "Simarglok", "Simarglok/arcanum-steamwoven"
WEB = f"https://github.com/{REPOSITORY}"
SCHEMA, BUILD_FILE, BUILD_LIMIT = 1, "build.json", 64 * 1024
SYSTEMS = (("macos-arm64", "mac"), ("windows-x64", "win"))
EXTRA_SYSTEMS = (("linux-x64", "linux"),)  # published when it is there and right; never a reason to hold SYSTEMS back
TAG = re.compile(r"nightly-(\d{4}-\d{2}-\d{2})(?:-(\d+))?")
MARK = "<!-- made by ./arcanum release -->"  # a draft with it is this tool's own
MAP_SMOKE_RAN = re.compile(r"^PASS\b")
TITLES = 100  # of merged PRs in the text; the rest is behind the compare link
CALL_SECONDS, UPLOAD_SECONDS = 120, 3600
CHECK_TRIES, CHECK_PAUSE = 5, 3.0  # reading a finished upload back
LOCK = "arcanum-release.lock"
PASS, FAIL = 0, 1

Gh = Callable[..., str]  # (*arguments, seconds=) -> stdout; raises ReleaseError


class ReleaseError(Exception):
    pass


class Stopped(Exception):
    """A stop signal: no failure of gh, so nothing that catches one takes it for that."""


class AlreadyPublished(ReleaseError):
    pass


@dataclass(frozen=True)
class Build:
    """One platform's package as its BUILD.txt describes it."""
    system: str
    key: str
    path: Path
    commit: str
    smoke: str
    map_smoke: str
    text: str

    @property
    def asset(self) -> str:
        return self.path.name.replace(" ", ".")  # GitHub makes this of a space anyway


def say(message: str) -> None:
    print(f"RELEASE {message}", flush=True)


def gh(*arguments: str, seconds: float = CALL_SECONDS) -> str:
    try:
        done = subprocess.run(["gh", *arguments], capture_output=True, text=True, errors="replace", check=False, timeout=seconds,
                              stdin=subprocess.DEVNULL, env=dict(os.environ, GH_PROMPT_DISABLED="1", GH_NO_UPDATE_NOTIFIER="1"))
    except subprocess.TimeoutExpired:
        raise ReleaseError(f"gh {' '.join(arguments[:2])}: no answer in {seconds:g} s") from None
    except OSError as error:
        raise ReleaseError(f"gh cannot be started: {error}") from None
    if done.returncode != 0:
        raise ReleaseError(f"gh {' '.join(arguments[:2])}: {done.stderr.strip()[:300]}")
    return done.stdout


def check_account(call: Gh) -> None:
    """The login of this Mac is the project's account; the switch is gh's own, as AGENTS.md asks for."""
    if call("api", "user", "--jq", ".login").strip() == ACCOUNT:
        return
    call("auth", "switch", "--hostname", "github.com", "--user", ACCOUNT)
    if call("api", "user", "--jq", ".login").strip() != ACCOUNT:
        raise ReleaseError(f"gh does not act as {ACCOUNT} (does GH_TOKEN or GITHUB_TOKEN override the login?)")


def read_build(output: Path, system: str, key: str) -> Build:
    platform = package.TARGETS[key]
    folder = output / platform.folder
    path = folder / (platform.image or platform.installed)
    try:
        text = (folder / "BUILD.txt").read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError) as error:
        raise ReleaseError(f"no {key} package in {folder}: {error}") from error
    rows = dict(line.split(" ", 1) for line in reversed(text.splitlines()) if " " in line)
    commit = rows.get("commit", "")
    if not re.fullmatch(r"[0-9a-f]{40}", commit) or not path.is_file():
        raise ReleaseError(f"no whole {key} package in {folder}")
    if package.CANDIDATE_NOTE in text:
        raise ReleaseError(f"the {key} package in {folder} is a candidate build for a check, which is never published")
    return Build(system, key, path, commit, rows.get("smoke", "NOT RUN"), rows.get("map-smoke", "NOT RUN"), text)


def is_ancestor(root: Path, older: str, newer: str) -> bool:
    try:
        package.git(root, "merge-base", "--is-ancestor", older, newer)
        return True
    except package.PackageError:
        return False


@dataclass(frozen=True)
class Published:
    tag: str
    commit: str


def read_releases(call: Gh) -> tuple[list[Published], list[dict[str, object]], set[str]]:
    """The published nightly releases with the commit of each tag, this tool's own left drafts, and every nightly tag there is."""
    try:
        tags = {row["ref"].removeprefix("refs/tags/"): row["object"]["sha"] for page in
                json.loads(call("api", "--paginate", "--slurp", f"repos/{REPOSITORY}/git/matching-refs/tags/nightly-")) for row in page}
        rows = [row for page in json.loads(call("api", "--paginate", "--slurp", f"repos/{REPOSITORY}/releases?per_page=100")) for row in page
                if TAG.fullmatch(row["tag_name"])]
        published = [Published(row["tag_name"], tags.get(row["tag_name"], "")) for row in rows if not row["draft"]]
        drafts = [row for row in rows if row["draft"] and MARK in (row["body"] or "")]
    except (ValueError, KeyError, TypeError, AttributeError) as error:
        raise ReleaseError(f"GitHub's list of releases cannot be read: {error!r}") from error
    return published, drafts, set(tags) | {row.tag for row in published}


def next_tag(day: str, taken: set[str]) -> str:
    """nightly-DAY, or with the next number after the day's last."""
    numbers = [int(found.group(2) or 1) for found in map(TAG.fullmatch, taken) if found and found.group(1) == day]
    return f"nightly-{day}" + (f"-{max(numbers) + 1}" if numbers else "")


def previous(root: Path, commit: str, published: Sequence[Published]) -> Published | None:
    """The published build nearest before this commit."""
    older = [row for row in published if row.commit and is_ancestor(root, row.commit, commit)]
    return min(older, key=lambda row: int(package.git(root, "rev-list", "--count", f"{row.commit}..{commit}")), default=None)


def merged_titles(root: Path, before: str, commit: str) -> list[tuple[str, str]]:
    """(number, title) of every PR merged into main after `before`, the newest first."""
    found = []
    for entry in package.git(root, "log", "--first-parent", "--format=%s%x1f%b%x1e", f"{before}..{commit}").split("\x1e"):
        subject, _, body = entry.strip().partition("\x1f")
        merge, squash = re.match(r"Merge pull request #(\d+) ", subject), re.fullmatch(r"(.*) \(#(\d+)\)", subject)
        if merge:
            found.append((merge.group(1), next((line.strip() for line in body.splitlines() if line.strip()), "")))
        elif squash:
            found.append((squash.group(2), squash.group(1)))
    return found


def plain(text: str) -> str:
    """A title that GitHub shows as it is: no mention, no HTML, no Markdown."""
    text = re.sub(r"([\\`*_\[\]])", r"\\\1", text.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;"))
    return text.replace("@", "@<!-- -->")


def notes(root: Path, tag: str, moment: str, builds: Sequence[Build], rows: Sequence[dict[str, object]], before: Published | None,
          identity: release_check.Identity) -> str:
    commit = builds[0].commit
    of = {build.key: build for build in builds}
    lines = [MARK, f"A test build of the unfinished game from [`{commit[:10]}`]({WEB}/commit/{commit}) of `main` ({moment.replace('T', ' ').replace('Z', ' UTC')}).", "",
             "**You need your own copy of the game**: *Arcanum: Of Steamworks and Magick Obscura*, from GOG or Steam; the launcher can import both. "
             "The game is tested with the GOG release 1.0.7.4; the Steam copy is less tried. This build holds no file of it.", "",
             "### Checks", ""]
    if all(MAP_SMOKE_RAN.match(build.map_smoke) for build in builds):
        lines.append("- The nightly run on this commit is green: the unit tests, the quest and dialog checks, the full map chain and the export checks.")
    else:
        lines.append("- **Made by hand: the full map chain did not run on this build.**")
    linux = of.get("linux")
    lines += [f"- macOS: the start check of the launcher and the main menu {'passed' if of['mac'].smoke.startswith('PASS') else 'did not run'}.",
              "- Windows: checked by its files only; it was not started on Windows before it was published.",
              "- SteamOS and Linux: **a first test build**, checked by its files only. GitHub starts a build of `main` on Ubuntu once a day; nobody of the project has a Steam Deck." if linux else
              "- **SteamOS and Linux: no build in this release.** It could not be made or did not pass its checks; another release may have one.",
              "", "### New since the last build", ""]
    if before is None:
        lines.append("This is the first published build.")
    else:
        # A title with a path or an address is left out: it would stay in the range and stop every later release.
        titles = [(number, "" if release_check.check_text({"title": title}, identity) else title) for number, title in merged_titles(root, before.commit, commit)]
        lines += [f"- {plain(title) or 'a merged pull request'} ([#{number}]({WEB}/pull/{number}))" for number, title in titles[:TITLES]]
        if len(titles) > TITLES:
            lines.append(f"- and {len(titles) - TITLES} more")
        lines += ["" if titles else "No merged pull request.", f"[All changes since {before.tag}]({WEB}/compare/{before.tag}...{tag})"]
    guide = f"{WEB}/blob/{commit}/{package.INSTRUCTION.as_posix()}"
    lines += ["", "### Install", "",
              f"- **macOS 13 or later, Apple Silicon** (`{of['mac'].asset}`): open the disk image and drag the app onto Applications. The app is not notarized, so "
              "macOS blocks its first start: then choose System Settings > Privacy & Security > Open Anyway.",
              f"- **Windows 11 x64** (`{of['win'].asset}`): unpack the whole zip into a folder you can write to and start `{package.PLAYER_NAME}.exe`. It is not signed, so "
              "Windows may warn: then choose More info > Run anyway.",
              *([f"- **SteamOS 3 and other 64-bit Linux** (`{linux.asset}`): in Desktop Mode unpack it, open the folder and start `{linux_package.INSTALLER}`. "
                 f"[The page for SteamOS]({WEB}/blob/{commit}/{package.STEAMOS_PAGE.as_posix()}) has every step, what to try and how to report."] if linux else []),
              f"- [The full instruction]({guide})", "", "The licences of the project and of what it ships are in the folders `licences` and `ffmpeg` of each package; FFmpeg's source archive is there too.", "",
              f"By using the Windows build you accept Microsoft's [.NET Library License]({licences.DOTNET_LIBRARY_PAGE}) for two files of .NET in it, "
              f"{' and '.join(f'`{name}`' for name in licences.DOTNET_LIBRARY_FILES)}; its text is in `licences/{licences.DOTNET_LIBRARY}`.", "",
              "| File | Bytes | SHA-256 |", "| --- | --- | --- |", *(f"| `{row['file']}` | {row['bytes']} | `{row['sha256']}` |" for row in rows)]
    return "\n".join(lines) + "\n"


def sha256(path: Path) -> str:
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest()


def commit_time(root: Path, commit: str) -> str:
    """The committer's time in UTC with Z, as build.json has it."""
    return datetime.fromtimestamp(int(package.git(root, "show", "-s", "--format=%ct", commit)), timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def remove_draft(row: dict[str, object], call: Gh) -> None:
    """Removes a draft that this tool left, and nothing else: its state is read again right before."""
    current = json.loads(call("api", f"repos/{REPOSITORY}/releases/{row['id']}"))
    if current["draft"] is not True or MARK not in (current["body"] or "") or not TAG.fullmatch(current["tag_name"]):
        raise ReleaseError(f"release {row['id']} is no draft of this tool any more; nothing is removed")
    call("api", "--method", "DELETE", f"repos/{REPOSITORY}/releases/{row['id']}")
    say(f"removed the unfinished draft {row['tag_name']} of an earlier run")


def wrong_files(release: dict[str, object], files: Sequence[Path]) -> list[str]:
    """How the release's files on GitHub differ from ours: a missing, extra or unfinished one, another size or SHA-256."""
    held = {row["name"]: row for row in release["assets"]}
    wrong = [f"{name} is not ours" for name in sorted(set(held) - {path.name for path in files})]
    for path in files:
        row = held.get(path.name)
        if row is None or row["state"] != "uploaded" or row["size"] != path.stat().st_size:
            wrong.append(f"{path.name} is missing or has another size")
        elif row.get("digest") != f"sha256:{sha256(path)}":
            wrong.append(f"{path.name} has another SHA-256")
    return wrong


def upload(tag: str, commit: str, title: str, text: Path, files: Sequence[Path], call: Gh, sleep: Callable[[float], None]) -> None:
    """The draft with every file, checked, then visible. A failure before that leaves a draft only."""
    say(f"upload {len(files)} files into the draft {tag}")
    call("release", "create", tag, *map(str, files), "--repo", REPOSITORY, "--draft", "--prerelease", "--target", commit, "--title", title,
         "--notes-file", str(text), seconds=UPLOAD_SECONDS)
    for attempt in range(CHECK_TRIES):
        drafts = [row for row in read_releases(call)[1] if row["tag_name"] == tag]
        wrong = wrong_files(drafts[0], files) if len(drafts) == 1 else [f"{len(drafts)} drafts {tag} on GitHub, not one"]
        if not wrong:
            break
        if attempt < CHECK_TRIES - 1:
            sleep(CHECK_PAUSE)
    if wrong:
        raise ReleaseError(f"the draft {tag} is not whole, so it stays invisible: {'; '.join(wrong)}")
    address = f"repos/{REPOSITORY}/releases/{drafts[0]['id']}"
    try:
        call("api", "--method", "PATCH", address, "-F", "draft=false", "-F", "prerelease=true")
    except ReleaseError as error:  # the answer may be lost although GitHub did it
        say(f"note: {error}; reading the release again")
    current = json.loads(call("api", address))
    if current["draft"]:
        raise ReleaseError(f"the draft {tag} could not be made visible")
    held = json.loads(call("api", f"repos/{REPOSITORY}/git/ref/tags/{tag}"))["object"]["sha"]
    if held != commit or not current["prerelease"]:
        raise ReleaseError(f"{tag} is published, but its tag is at {held[:10]} (wanted {commit[:10]}) or it is no prerelease; look at {WEB}/releases/tag/{tag}")


def left_out(key: str, why: object) -> None:
    say(f"WARNING the {key} package is left out, the others go on: {why}")


def extra_builds(output: Path, commit: str) -> list[Build]:
    """The installed packages of EXTRA_SYSTEMS that are of this commit; one that is not is told."""
    found = []
    for system, key in EXTRA_SYSTEMS:
        try:
            build = read_build(output, system, key)
            if build.commit != commit:
                raise ReleaseError(f"it is of {build.commit[:10]}, not of {commit[:10]}")
            found.append(build)
        except Stopped:
            raise
        except Exception as error:  # whatever is wrong with it
            left_out(key, error)
    return found


def findings(build: Build, copy: Path, work: Path, check: Callable[..., list[str]], identity: release_check.Identity) -> list[str]:
    say(f"check {build.asset}")
    place = work / f"check-{build.key}"
    place.mkdir()
    return [f"{build.asset}: {line}" for line in check(copy, build.key, build.commit, place, identity)]


def extra_is_right(build: Build, copy: Path, output: Path, work: Path, check: Callable[..., list[str]], identity: release_check.Identity) -> bool:
    try:
        shutil.copyfile(build.path, copy)
        if read_build(output, build.system, build.key).text != build.text:
            raise ReleaseError("it was replaced while it was read")
        found = findings(build, copy, work, check, identity)
        if found:
            raise ReleaseError("; ".join([f"{len(found)} findings", *found[:10]]))
        return True
    except Stopped:
        raise
    except Exception as error:  # whatever is wrong with it
        # On a full disk what it took is needed for the files of the others.
        copy.unlink(missing_ok=True)
        shutil.rmtree(work / f"check-{build.key}", ignore_errors=True)
        left_out(build.key, error)
        return False


def release(*, root: Path, output: Path, dry_run: bool, fetch: bool = True, call: Gh = gh, now: Callable[[], datetime] = lambda: datetime.now().astimezone(),
            check: Callable[..., list[str]] = release_check.check_file, identity: release_check.Identity | None = None, sleep: Callable[[float], None] = time.sleep) -> str:
    """Publishes the installed packages; the tag. ReleaseError: nothing visible was made (or its text says what was)."""
    if fetch:
        package.git(root, "fetch", "origin", "main")
    builds = [read_build(output, system, key) for system, key in SYSTEMS]
    commit = builds[0].commit
    if len({build.commit for build in builds}) != 1:
        raise ReleaseError("the packages are of two commits: " + ", ".join(f"{build.key} {build.commit[:10]}" for build in builds))
    if not is_ancestor(root, commit, "origin/main"):
        raise ReleaseError(f"{commit[:10]} is not on origin/main")
    check_account(call)
    published, drafts, taken = read_releases(call)
    done = next((row for row in published if row.commit == commit), None)
    if done:
        raise AlreadyPublished(f"{commit[:10]} is already published as {done.tag}")
    extras = extra_builds(output, commit)
    tag = next_tag(now().strftime("%Y-%m-%d"), taken)
    moment = commit_time(root, commit)
    identity = identity or release_check.Identity.of_this_machine(root)
    work = Path(tempfile.mkdtemp(prefix="arcanum-release-")).resolve()
    try:
        copies = {build.key: work / "files" / build.asset for build in (*builds, *extras)}
        (work / "files").mkdir()
        for build in builds:  # copies: a package run may replace the installed ones meanwhile
            shutil.copyfile(build.path, copies[build.key])
        if any(read_build(output, build.system, build.key).text != build.text for build in builds):
            raise ReleaseError("a package was replaced while it was read; run it again")
        found = [line for build in builds for line in findings(build, copies[build.key], work, check, identity)]
        if not found:
            builds += [build for build in extras if extra_is_right(build, copies[build.key], output, work, check, identity)]
        files = [copies[build.key] for build in builds]
        rows = [{"system": build.system, "file": build.asset, "bytes": copies[build.key].stat().st_size, "sha256": sha256(copies[build.key])} for build in builds]
        described = json.dumps({"schema": SCHEMA, "tag": tag, "commit": commit, "date": moment[:10], "time": moment, "packages": rows}, indent=2) + "\n"
        text = notes(root, tag, moment, builds, rows, previous(root, commit, published), identity)
        title = f"Nightly build {tag.removeprefix('nightly-')} ({commit[:10]})"
        found += release_check.check_text({BUILD_FILE: described, "the release text": text}, identity)
        if len(described.encode()) > BUILD_LIMIT:
            found.append(f"{BUILD_FILE} is larger than {BUILD_LIMIT} bytes")
        if found:
            raise ReleaseError("\n".join([f"{len(found)} findings, so nothing is published:", *(f"  {line}" for line in found[:40])]))
        (work / "files" / BUILD_FILE).write_text(described, encoding="utf-8")
        files.append(work / "files" / BUILD_FILE)
        if dry_run:
            say(f"dry run: would publish the prerelease {tag} on {commit}, title: {title}")
            for row in drafts:
                say(f"dry run: would first remove the unfinished draft {row['tag_name']}")
            for path in files:
                say(f"file {path.name} {path.stat().st_size} bytes sha256 {sha256(path)}")
            print(f"--- {BUILD_FILE}\n{described}--- release text\n{text}---", flush=True)
            return tag
        for row in drafts:
            remove_draft(row, call)
        (work / "notes.md").write_text(text, encoding="utf-8")
        upload(tag, commit, title, work / "notes.md", files, call, sleep)
        return tag
    except (ValueError, KeyError, TypeError) as error:
        raise ReleaseError(f"an answer of GitHub cannot be read: {error!r}") from error
    finally:
        if os.path.ismount(work / "check-mac" / "mount"):
            say(f"WARNING a disk image is still mounted: unmount it with `hdiutil detach`, then remove {work}")
        else:
            shutil.rmtree(work, ignore_errors=True)


def lock(root: Path) -> int:
    """One release at a time per repository."""
    path = Path(package.git(root, "rev-parse", "--path-format=absolute", "--git-common-dir")) / LOCK
    handle = os.open(path, os.O_RDWR | os.O_CREAT, 0o600)
    try:
        fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError as error:
        os.close(handle)
        raise ReleaseError("another ./arcanum release is running") from error
    return handle


def configure(command: argparse.ArgumentParser) -> None:
    command.add_argument("--dry-run", action="store_true", help="check the packages and print the tag, the files, build.json and the release text; send nothing")
    command.add_argument("--daily", action="store_true", help="as ./arcanum daily calls it: a commit that is already published is no failure")
    command.add_argument("--no-fetch", action="store_true", help="use origin/main as it is, without fetching it first")


def run(args: argparse.Namespace) -> int:
    def stopped(number: int, _frame: object) -> None:
        raise Stopped(f"stopped by signal {number}")
    for number in (signal.SIGTERM, signal.SIGHUP):
        signal.signal(number, stopped)
    try:
        root = package.main_checkout()
        handle = lock(root)
        try:
            tag = release(root=root, output=root / "artifacts" / "packages", dry_run=args.dry_run, fetch=not args.no_fetch)
        finally:
            os.close(handle)
    except AlreadyPublished as done:
        say(f"{'NOTHING' if args.daily else 'FAIL'} {done}")
        return PASS if args.daily else FAIL
    except (ReleaseError, Stopped, package.PackageError, OSError) as error:
        say(f"FAIL {error}")
        return FAIL
    say(f"PASS dry run {tag}, nothing was sent" if args.dry_run else f"PASS published {tag} {WEB}/releases/tag/{tag}")
    return PASS
