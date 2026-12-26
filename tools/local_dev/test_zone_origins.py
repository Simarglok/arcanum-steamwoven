"""ARC-DEV-5895: a client or session file that this branch splits out of another file keeps the smoke zones of that file.

Reads the diff against origin/main, so it runs on the Mac (tooling_places.py). A new file is taken as split out of a file when at least 20 of
its lines, or a quarter of them and no fewer than 5, were removed from that file. In the 267 merges up to 2026-12-26 that added a client or
session file this names the two real splits and nothing else. A line counts without its access word, since a
member that leaves its class often gets another one; a line changed otherwise does not count, so a rewritten part has to name its origin unasked.
"""
from __future__ import annotations

from collections import Counter
import re
import unittest

from tools.local_dev import smoke_zones
from tools.local_dev.smoke_zones import CONTAINER_CLICK, CORE, CRASH_SITE, WALK

WATCHED = ("src/Arcanum.Godot/", "src/Arcanum.Session/")
SOURCES = ("src", "tools/terrain-viewer")
LINES, SHARE, LEAST = 20, 0.25, 5
ACCESS = re.compile(r"^(?:(?:public|internal|private|protected) )+")


def telling(line: str) -> bool:
    """A line that says where it came from: no brace, blank, comment or import."""
    line = line.strip()
    return len(line) >= 12 and not line.startswith(("//", "using ", "namespace "))


def split_out(diff: str) -> dict[str, list[str]]:
    """New file -> the files its lines were taken from, by a `git diff -U0 --no-renames`. A file that only changed its folder is not new, and
    what it holds on both sides was not removed."""
    added: dict[str, Counter[str]] = {}
    removed: dict[str, Counter[str]] = {}
    new, gone, old, path, header = set(), {}, "", "", False
    for line in diff.splitlines():
        if line.startswith("diff --git "):
            header = True
        elif header and line.startswith("--- "):
            old = "" if line == "--- /dev/null" else line[6:]
        elif header and line.startswith("+++ "):
            path, header = line[6:] if line != "+++ /dev/null" else old, False
            if line == "+++ /dev/null":
                gone[path.rpartition("/")[2]] = path
            elif not old:
                new.add(path)
        elif not header and line[:1] in ("+", "-") and telling(line[1:]):
            (added if line[0] == "+" else removed).setdefault(path, Counter())[ACCESS.sub("", line[1:].strip())] += 1
    for path in sorted(new):
        before = gone.get(path.rpartition("/")[2])
        if before is not None:
            new.discard(path)
            removed[before] = removed.get(before, Counter()) - added.get(path, Counter())
    found = {}
    for path in sorted(new):
        mine = added.get(path, Counter())
        shares = {source: sum((mine & theirs).values()) for source, theirs in removed.items()}
        sources = [source for source, count in sorted(shares.items())
                   if count >= LINES or (count >= LEAST and count >= SHARE * sum(mine.values()))]
        if sources:
            found[path] = sources
    return found


def problems(diff: str, text: smoke_zones.Text = smoke_zones.source_text) -> list[str]:
    """The new client and session files that miss a zone of a file they were split out of."""
    said = []
    for path, sources in split_out(diff).items():
        if not path.startswith(WATCHED) or not path.endswith(".cs"):
            continue
        mine = smoke_zones.zones_of(path, text=text) or set()
        for source in sources:
            missing = (smoke_zones.zones_of(source, text=text) or set()) - {CORE} - mine
            if missing and smoke_zones.COMPLETE not in mine:
                said.append(f"{path} was split out of {source} and misses its smoke zones {', '.join(sorted(missing))}: write the line "
                            f"`// smoke zones: as {source}` into it, or give it a row in TRIGGERS when {source} is gone")
    return said


def diff_of(path: str, plus: list[str] = [], minus: list[str] = [], new: bool = False, gone: bool = False) -> str:
    return "\n".join([f"diff --git a/{path} b/{path}", "--- /dev/null" if new else f"--- a/{path}", "+++ /dev/null" if gone else f"+++ b/{path}",
                      "@@ -1 +1 @@", *("-" + line for line in minus), *("+" + line for line in plus)]) + "\n"


BODY = [f"    private int StepNumber{n}() => {n};" for n in range(30)]
OWNER, PART = "src/Arcanum.Godot/Maps/TerrainViewerArea.cs", "src/Arcanum.Godot/Travel/AreaStart.cs"


class ZoneOriginTests(unittest.TestCase):
    def test_the_split_files_of_this_branch_keep_their_zones(self) -> None:
        mark = smoke_zones.git_output("merge-base", "origin/main", "HEAD").strip()
        diff = smoke_zones.git_output("diff", "-U0", "--no-renames", "--no-ext-diff", "--no-color", "--src-prefix=a/", "--dst-prefix=b/", mark, "--", *SOURCES)
        self.assertEqual([], problems(diff, lambda path: smoke_zones.source_text(path, mark)))

    def test_a_split_file_that_names_no_origin_is_red_and_with_its_line_green(self) -> None:
        diff = diff_of(OWNER, minus=BODY) + diff_of(PART, plus=BODY, new=True)
        [said] = problems(diff, lambda path: "")
        self.assertIn(f"{PART} was split out of {OWNER} and misses its smoke zones {CRASH_SITE}", said)
        opened = [line.replace("private", "internal") for line in BODY]
        self.assertEqual([said], problems(diff_of(OWNER, minus=BODY) + diff_of(PART, plus=opened, new=True), lambda path: ""))
        named = {PART: f"namespace X;\n// smoke zones: as {OWNER}\n"}
        self.assertEqual([], problems(diff, named.get))

    def test_each_origin_with_zones_is_asked_for(self) -> None:
        other = "src/Arcanum.Session/Locks/GameSessionLocks.cs"
        part = "src/Arcanum.Session/LockSteps.cs"
        walk = "src/Arcanum.Session/Movement/GameSessionCells.cs"
        diff = diff_of(other, minus=BODY[:10]) + diff_of(walk, minus=BODY[10:20]) + diff_of(part, plus=BODY[:20], new=True)
        said = " ".join(problems(diff, {part: f"// smoke zones: as {other}\n"}.get))
        self.assertIn(WALK, said)
        self.assertNotIn(CONTAINER_CLICK, said)

    def test_other_new_files_and_moved_files_need_nothing(self) -> None:
        self.assertEqual([], problems(diff_of(PART, plus=BODY, new=True), lambda path: ""))  # written anew
        self.assertEqual([], problems(diff_of(OWNER, minus=BODY[:4]) + diff_of(PART, plus=BODY, new=True), lambda path: ""))  # a few lines
        plain = "src/Arcanum.Session/Skills/GameSessionHeal.cs"  # `core` alone
        self.assertEqual([], problems(diff_of(plain, minus=BODY) + diff_of(PART, plus=BODY, new=True), lambda path: ""))
        moved = OWNER.replace("Godot/", "Godot/Travel/")
        self.assertEqual([], problems(diff_of(OWNER, minus=BODY, gone=True) + diff_of(moved, plus=BODY, new=True), lambda path: ""))
        # moved and split in one diff: only what left the file counts
        self.assertEqual({PART: [OWNER]}, split_out(diff_of(OWNER, minus=BODY, gone=True) + diff_of(moved, plus=BODY[20:], new=True)
                                                    + diff_of(PART, plus=BODY[:20], new=True)))
        self.assertEqual({}, split_out(diff_of(OWNER, minus=BODY, gone=True) + diff_of(moved, plus=BODY, new=True) + diff_of(PART, plus=BODY, new=True)))


if __name__ == "__main__":
    unittest.main()
