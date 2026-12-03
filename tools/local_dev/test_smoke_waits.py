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
COUNTED = re.compile(r"\bfor \((?:var|int|long) (\w+) = \d+[^;\n]*; ([^;\n]*); [^\n{]*?(?:\b\1(?:\+\+| \+= )|\+\+\1\b)")
WHILE = re.compile(r"\bwhile \(")
EMPTY_FOR = re.compile(r"\bfor \(")
# A comparison that counts as it goes: `++waited > 1800`, `frames++ < 60`, `budget-- > 0`, `n++ == 600`.
STEPPED = re.compile(r"(?:\+\+\w+|\w+\+\+|--\w+|\w+--) ?(?:[<>]=?|==|!=)")
# A local stepped by itself: `n++`, `--budget`, `waited += 1`, `n = n + 1`. A member (`state.Count++`) is not a loop counter.
STEP = re.compile(r"(?<![\w.])(\w+) ?(?:\+\+|--|[+-]= )|(?:\+\+|--)(\w+)\b(?![.\[(])|(?<![\w.])(\w+) = \3 [+-] ")
IF = re.compile(r"\bif \(")
NESTED_COUNTER = re.compile(r"\bfor \((?:var|int|long) (\w+)")
LEAVES = re.compile(r"\b(?:break|return)\b")
GIVES_UP = re.compile(r"\b(?:break|return|throw)\b")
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


def after_header(source: str, start: int) -> str:
    """The source after the parenthesis that closes the loop header opening at or after `start`."""
    depth = 0
    for index in range(source.index("(", start), len(source)):
        depth += (source[index] == "(") - (source[index] == ")")
        if depth == 0:
            return source[index + 1:]
    return ""


def compares(name: str, text: str) -> bool:
    """True when the text compares the local `name` with something."""
    local = rf"(?<![\w.]){name}(?![\w.(\[])"
    return re.search(rf"{local} ?(?:[<>]=?|==|!=)|(?:(?<![=-])>|<|[<>=!]=) ?{local}", text) is not None


def loops_stepped_in_the_body(source: str):
    """(start, header, condition, body) of each loop whose header steps nothing for it: a `while`, and a `for` with an empty incrementor."""
    for pattern in (WHILE, EMPTY_FOR):
        for match in pattern.finditer(source):
            rest = after_header(source, match.start())
            header = source[match.start(): len(source) - len(rest)]
            inside = header[header.index("(") + 1:-1]
            if pattern is EMPTY_FOR:
                parts = inside.split(";")
                if len(parts) != 3 or parts[2].strip():
                    continue
                inside = parts[1]
            yield match.start(), header, inside.strip(), loop_body(rest)


def gives_up_on(counters: set, body: str) -> bool:
    """True when an `if` of the body that looks at a count leaves the loop in its own branch."""
    for match in IF.finditer(body):
        rest = after_header(body, match.start())
        test = body[match.start(): len(body) - len(rest)]
        if GIVES_UP.search(loop_body(rest)) and (STEPPED.search(test) or any(compares(name, test) for name in counters)):
            return True
    return False


def counts_in_the_body(header: str, condition: str, body: str) -> bool:
    if STEPPED.search(header):
        return True
    # A nested loop's own counter ends that loop, not this one.
    counters = {"".join(names) for names in STEP.findall(body)} - set(NESTED_COUNTER.findall(body))
    bounds = {name for name in counters if compares(name, condition)}
    if bounds and ("&&" in condition or LEAVES.search(body)):
        return True
    # Beside a clock bound a count only matters when it ends the wait itself; a traced first frame does not.
    if "SmokeWaiting(" in condition:
        return gives_up_on(counters - bounds, body)
    if STEPPED.search(body) and GIVES_UP.search(body):
        return True
    return bool(GIVES_UP.search(body)) and any(compares(name, body) for name in counters - bounds)


def unmarked_counted_waits(source: str):
    """The (line number, line) of each counted wait of the source that has no `// frames:` comment above it."""
    found = []

    def report(start: int):
        number = source.count("\n", 0, start) + 1
        lines = source.split("\n")
        if number < 2 or not MARK.match(lines[number - 2]):
            found.append((number, lines[number - 1].strip()[:160]))

    for match in COUNTED.finditer(source):
        body = loop_body(after_header(source, match.start()))
        if "await " not in body:
            continue
        counter, condition = match.group(1), match.group(2).strip()
        if not condition:
            report(match.start())
        elif re.search(rf"\b{counter}\b", condition):
            if "&&" in condition or LEAVES.search(body):
                report(match.start())
        elif re.search(rf"\b{counter} ?(?:>|>=|==) ?\w", body) and GIVES_UP.search(body):
            report(match.start())
    for start, header, condition, body in loops_stepped_in_the_body(source):
        if "await " in body and counts_in_the_body(header, condition, body):
            report(start)
    return sorted(set(found))


class SmokeWaitTests(unittest.TestCase):
    def test_no_viewer_wait_is_bounded_by_a_count_of_frames(self):
        hits = [f"{path.name}:{number}: {line}" for path in sorted(GODOT.glob("*.cs"))
                for number, line in unmarked_counted_waits(path.read_text(encoding="utf-8"))]
        self.assertEqual([], hits, "bound a wait on real time or a background read with SmokeWaiting; a loop that really counts says why in `// frames: <why>` above it")

    def test_the_scan_finds_each_form_of_counted_wait(self):
        for sample in (
            "for (var i = 0; i < 600 && Records() is null; i++) await Frame();",
            "for (var i = 1; i <= 600 && Records() is null; i += 1) await Frame();",
            "for (var i = 0; i < 600 && Records() is null; i++, host += 50) await Frame();",
            "for (var i = 0; i < 600; i++)\n{\n    await Frame();\n    if (Done()) { Note(); break; }\n}",
            "for (var wait = 0; Pending > 0 && wait < 3600; wait++)\n{\n    await Frame();\n}",
            "for (var wait = 0; wait < 900; wait++)\n{\n    if (Done()) return true;\n    await Frame();\n}",
            "for (var wait = 0; ; wait++)\n{\n    await Frame();\n    if (Done()) return;\n}",
            "while (!Done() && frames++ < 60) await Frame();",
            "while (!Done())\n{\n    if (++waited > 1800) throw new E();\n    await Frame();\n}",
            "for (var wait = 0; !Done(); wait++)\n{\n    if (wait > 600) throw new E();\n    await Frame();\n}",
            # ARC-DEV-3730: the counter stepped in the loop body.
            "while (!Done() && n < 600) { await Frame(); n++; }",
            "while (600 > n && !Done())\n{\n    await Frame();\n    n += 1;\n}",
            "while (budget > 0 && !Done()) { await Frame(); --budget; }",
            "while (n < 600)\n{\n    await Frame();\n    if (Done()) break;\n    n++;\n}",
            "while (!Done())\n{\n    if (n++ == 600) break;\n    await Frame();\n}",
            "while (!Done())\n{\n    n++;\n    if (n > 600) throw new E();\n    await Frame();\n}",
            "for (var n = 0; n < 600 && !Done();) { await Frame(); n++; }",
            "for (var n = 0; !Done(); )\n{\n    await Frame();\n    if (++n == 600) return;\n}",
            "for (; !Done();)\n{\n    await Frame();\n    n++;\n    if (n >= 600) break;\n}",
            "while (!Done() && n < 600) { await Frame(); n = n + 1; }",
            # A clock bound beside a count does not hide the count.
            "while (frames++ < 60 && SmokeWaiting(ref until)) await Frame();",
            "while (n < 600 && SmokeWaiting(ref until)) { await Frame(); n++; }",
            "for (long until = 0; SmokeWaiting(ref until);) { await Frame(); if (n++ == 600) break; }",
            "while (SmokeWaiting(ref until))\n{\n    await Frame();\n    n++;\n    if (n > 600) { Note(); throw new E(); }\n}",
        ):
            self.assertEqual(1, len(unmarked_counted_waits(sample)), sample)

    def test_the_scan_passes_marked_clock_bounded_and_plain_loops(self):
        for sample in (
            "// frames: counts throws\nfor (var i = 0; i < 6 && !hit; i++) await Throw();",
            "for (long until = 0; Records() is null && SmokeWaiting(ref until);) await Frame();",
            "for (var i = 0; i < 3; i++) await Frame();",
            "for (var i = 0; i < 50 && !Done(); i++) Tick();",
            "// frames: counts inputs\nwhile (n < 30 && !Done()) { await Move(); n++; }",
            "while (n < 3) { await Frame(); n++; }",
            "while (!Done() && state.Turn < 32) { await Frame(); turns++; }",
            "for (long until = 0; !Done() && SmokeWaiting(ref until);) { await Frame(); seen++; }",
            "for (long until = 0; SmokeWaiting(ref until, 10_000);) { await Frame(); if (seen++ < 8) Trace(); if (Done()) return; }",
            "while (n < 600 && !Done()) { Tick(); n++; }",
            "while (!Done()) { for (var i = 0; i < 3; i++) Tick(); if (Bad()) break; await Frame(); }",
        ):
            self.assertEqual([], unmarked_counted_waits(sample), sample)


if __name__ == "__main__":
    unittest.main()
