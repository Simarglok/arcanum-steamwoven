"""ARC-DEV-3671: a smoke wait on real time or on a background read is bounded by the clock, never by a count of frames.

Native smokes run uncapped, so a count of frames runs out before the time it waits for has passed (#3464, #3466). Such a wait is written
`for (long until = 0; !ready && SmokeWaiting(ref until);)` (TerrainViewerSmokeWaits.cs). A counted loop that awaits and can end early stays
only where the count is what bounds it (the synthetic world clock steps once per iteration, an input or draw takes a frame or so, the loop
counts attempts), and says so in a `// frames: <why>` comment on the line above.
"""
from __future__ import annotations

from pathlib import Path
import re
import unittest

GODOT = Path(__file__).resolve().parents[2] / "tools" / "terrain-viewer" / "Godot"
COUNTED = re.compile(r"\bfor \((?:var|int|long) (\w+) = 0; ([^;\n]*); (?:\1\+\+|\+\+\1)\)")
COUNTING_WHILE = re.compile(r"\bwhile \(([^\n]*(?:\+\+|--)[^\n]*)\)[ \t]*(?=\n|\{|await)")
LEAVES = re.compile(r"\bif \([^\n]*\)\s*\{?\s*(?:break|return)\b")
MARK = re.compile(r"^\s*// frames: \S")


def loop_body(rest: str) -> str:
    rest = rest.lstrip()
    if not rest.startswith("{"):
        return rest[: rest.find(";") + 1]
    depth = 0
    for index, char in enumerate(rest):
        depth += (char == "{") - (char == "}")
        if depth == 0:
            return rest[1:index]
    return rest


def unmarked_counted_waits(source: str):
    """The (line number, line) of each counted wait of the source that has no `// frames:` comment above it."""
    found = []
    for pattern in (COUNTED, COUNTING_WHILE):
        for match in pattern.finditer(source):
            body = loop_body(source[match.end():])
            if "await " not in body:
                continue
            if pattern is COUNTED:
                counter, condition = match.group(1), match.group(2).strip()
                if condition and not re.search(rf"\b{counter}\b", condition):
                    continue
                if condition and "&&" not in condition and not LEAVES.search(body):
                    continue
            number = source.count("\n", 0, match.start()) + 1
            lines = source.split("\n")
            if number < 2 or not MARK.match(lines[number - 2]):
                found.append((number, lines[number - 1].strip()[:160]))
    return sorted(found)


class SmokeWaitTests(unittest.TestCase):
    def test_no_viewer_wait_is_bounded_by_a_count_of_frames(self):
        hits = [f"{path.name}:{number}: {line}" for path in sorted(GODOT.glob("*.cs"))
                for number, line in unmarked_counted_waits(path.read_text(encoding="utf-8"))]
        self.assertEqual([], hits, "bound a wait on real time or a background read with SmokeWaiting; a loop that really counts says why in `// frames: <why>` above it")

    def test_the_scan_finds_each_form_of_counted_wait(self):
        for sample in (
            "for (var i = 0; i < 600 && Records() is null; i++) await Frame();",
            "for (var wait = 0; Pending > 0 && wait < 3600; wait++)\n{\n    await Frame();\n}",
            "for (var wait = 0; wait < 900; wait++)\n{\n    if (Done()) return true;\n    await Frame();\n}",
            "for (var wait = 0; ; wait++)\n{\n    await Frame();\n    if (Done()) return;\n}",
            "while (!Done() && frames++ < 60) await Frame();",
        ):
            self.assertEqual(1, len(unmarked_counted_waits(sample)), sample)

    def test_the_scan_passes_marked_clock_bounded_and_plain_loops(self):
        for sample in (
            "// frames: counts throws\nfor (var i = 0; i < 6 && !hit; i++) await Throw();",
            "for (long until = 0; Records() is null && SmokeWaiting(ref until);) await Frame();",
            "for (var i = 0; i < 3; i++) await Frame();",
            "for (var i = 0; i < 50 && !Done(); i++) Tick();",
        ):
            self.assertEqual([], unmarked_counted_waits(sample), sample)


if __name__ == "__main__":
    unittest.main()
