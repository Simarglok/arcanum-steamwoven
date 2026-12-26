"""ARC-DEV-3671: a smoke wait on real time or on a background read is bounded by the clock, never by a count of frames.

Native smokes run uncapped, so a count of frames runs out before the time it waits for has passed (#3464, #3466). Such a wait is written
`for (long until = 0; !ready && SmokeWaiting(ref until);)` (TerrainViewerSmokeWaits.cs). A counted loop that awaits and can end early stays
only where the count is what bounds it (the synthetic world clock steps once per iteration, an input or draw takes a frame or so, the loop
counts attempts), and says so in a `// frames: <why>` comment on the line above.
"""
from __future__ import annotations

from pathlib import Path
import re
import tempfile
import unittest

from tools.local_dev.source_files import source_files

GODOT = Path(__file__).resolve().parents[2] / "tools" / "terrain-viewer" / "Godot"
CLIENT = GODOT.parents[2] / "src" / "Arcanum.Godot"
WHILE = re.compile(r"\bwhile \(")
FOR = re.compile(r"\bfor \(")
# `do {`, or an unbraced `do` before an `await` or an assignment; the word in a message is followed by none of them.
DO = re.compile(r"\bdo\b(?=\s*\{|\s+await\b|\s+[\w.\[\]]+ ?[-+*/]?=(?!=))")
# A string or character literal (kept, so that `//` inside it is not a comment) or a comment (blanked).
LITERAL_OR_COMMENT = re.compile(r"""("(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])+')|//[^\n]*|/\*.*?\*/""", re.S)
ELSE = re.compile(r"\s*else\b")
# A comparison that counts as it goes: `++waited > 1800`, `frames++ < 60`, `budget-- > 0`, `n++ == 600`.
STEPPED = re.compile(r"(?:\+\+\w+|\w+\+\+|--\w+|\w+--) ?(?:[<>]=?|==|!=)")
# A local stepped by itself: `n++`, `--budget`, `waited += 1`, `n = n + 1`. A member (`state.Count++`) is not a loop counter.
STEP = re.compile(r"(?<![\w.])(\w+) ?(?:\+\+|--|[+-]= )|(?:\+\+|--)(\w+)\b(?![.\[(])|(?<![\w.])(\w+) = \3 [+-] ")
IF = re.compile(r"\bif \(")
NESTED_COUNTER = re.compile(r"\bfor \((?:var|int|long) (\w+)")
LEAVES = re.compile(r"\b(?:break|return)\b")
GIVES_UP = re.compile(r"\b(?:break|return|throw)\b")
MARK = re.compile(r"^\s*// frames: \S")


def without_comments(source: str) -> str:
    """The source with every comment turned into spaces, so that offsets and line numbers stay."""
    return LITERAL_OR_COMMENT.sub(lambda match: match.group(1) or re.sub(r"[^\n]", " ", match.group()), source)


def split_statement(rest: str):
    """(the inside of the block or the single statement that opens `rest`, the source after it)."""
    rest = rest.lstrip()
    if not rest.startswith("{"):
        end = rest.find(";") + 1
        return rest[:end], rest[end:]
    depth = 0
    for index, char in enumerate(rest):
        depth += (char == "{") - (char == "}")
        if depth == 0:
            return rest[1:index], rest[index + 1:]
    return rest, ""


def loop_body(rest: str) -> str:
    return split_statement(rest)[0]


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


def stepped(text: str) -> set:
    return {"".join(names) for names in STEP.findall(text)}


def while_loops(source: str):
    """(start, header, condition, body, body span) of each `while` and `do ... while` loop."""
    for match in WHILE.finditer(source):
        rest = after_header(source, match.start())
        header = source[match.start(): len(source) - len(rest)]
        body = loop_body(rest)
        end = len(source) - len(split_statement(rest)[1])
        yield match.start(), header, header[header.index("(") + 1:-1].strip(), body, (match.start(), end)
    for match in DO.finditer(source):
        body, rest = split_statement(source[match.end():])
        tail = WHILE.match(rest.lstrip())
        if not tail:
            continue
        rest = rest.lstrip()
        header = rest[: len(rest) - len(after_header(rest, 0))]
        end = len(source) - len(rest) + len(header)
        yield match.start(), header, header[header.index("(") + 1:-1].strip(), body, (match.start(), end)


def loops(source: str):
    """(start, header, condition, body, incrementor) of each `while`, `do ... while` and `for` loop."""
    for start, header, condition, body, _ in while_loops(source):
        yield start, header, condition, body, ""
    for match in FOR.finditer(source):
        rest = after_header(source, match.start())
        header = source[match.start(): len(source) - len(rest)]
        parts = header[header.index("(") + 1:-1].split(";")
        if len(parts) == 3:
            yield match.start(), header, parts[1].strip(), loop_body(rest), parts[2].strip()


def nested_loops(condition: str, body: str):
    """(counters, body without the nested `while` conditions): a nested loop's own counter ends that loop, not the one around it."""
    loops = list(while_loops(body))
    outside = list(body)
    for *_, (start, end) in loops:
        outside[start:end] = " " * (end - start)
    outside = "".join(outside)
    counters = set(NESTED_COUNTER.findall(body))
    for _, _, inner, inner_body, _ in loops:
        counters |= {name for name in stepped(inner) | stepped(inner_body)
                     if compares(name, inner) and not any(compares(name, text) for text in (condition, outside))
                     and name not in stepped(outside)}
    plain = body
    for _, header, *_ in loops:
        plain = plain.replace(header, "while ()")
    return counters, plain


def branches(rest: str):
    """The branches of an `if` whose test ends where `rest` starts, with every `else` after it."""
    while True:
        branch, rest = split_statement(rest)
        yield branch
        other = ELSE.match(rest)
        if not other:
            return
        rest = rest[other.end():].lstrip()
        if IF.match(rest):
            rest = after_header(rest, 0)


def gives_up_on(counters: set, body: str) -> bool:
    """True when an `if` of the body that looks at a count leaves the loop in one of its branches."""
    for match in IF.finditer(body):
        rest = after_header(body, match.start())
        test = body[match.start(): len(body) - len(rest)]
        if ((STEPPED.search(test) or any(compares(name, test) for name in counters))
                and any(GIVES_UP.search(branch) for branch in branches(rest))):
            return True
    return False


def counted(header: str, condition: str, body: str, incrementor: str) -> bool:
    """True when a count can end the loop, whatever the counter starts at and whichever way it steps."""
    # A `for` with a stepping incrementor and no condition has nothing but the count to go by.
    if STEPPED.search(header) or (not condition and stepped(incrementor)):
        return True
    nested, plain = nested_loops(condition, body)
    counters = (stepped(body) | stepped(incrementor)) - nested
    # A `for`'s own counter bounds it however the condition uses it: `i * 16 < limit`, `Within(i)`.
    bounds = {name for name in counters
              if compares(name, condition) or (name in stepped(incrementor) and re.search(rf"(?<![\w.]){name}\b", condition))}
    if bounds and ("&&" in condition or LEAVES.search(body)):
        return True
    # Beside a clock bound a count only matters when it ends the wait itself; a traced first frame does not.
    if "SmokeWaiting(" in condition:
        return gives_up_on(counters - bounds, plain)
    if STEPPED.search(plain) and GIVES_UP.search(body):
        return True
    return bool(GIVES_UP.search(body)) and any(compares(name, plain) for name in counters - bounds)


def unmarked_counted_waits(source: str):
    """The (line number, line) of each counted wait of the source that has no `// frames:` comment above it."""
    found = []
    lines = source.split("\n")
    source = without_comments(source)

    for start, *loop in loops(source):
        if "await " in loop[2] and counted(*loop):
            number = source.count("\n", 0, start) + 1
            if number < 2 or not MARK.match(lines[number - 2]):
                found.append((number, lines[number - 1].strip()[:160]))
    return sorted(set(found))


def waits_in(*folders: Path) -> list[str]:
    return [f"{path.name}:{number}: {line}" for folder in folders for path in source_files(folder)
            for number, line in unmarked_counted_waits(path.read_text(encoding="utf-8"))]


class SmokeWaitTests(unittest.TestCase):
    def test_a_counted_wait_is_found_in_a_subfolder(self):
        with tempfile.TemporaryDirectory() as folder:
            deep = Path(folder, "Smoke", "Waits")
            deep.mkdir(parents=True)
            (deep / "Planted.cs").write_text("while (!Done() && frames++ < 60) await Frame();\n")
            self.assertEqual(1, len(waits_in(Path(folder))))

    def test_no_viewer_wait_is_bounded_by_a_count_of_frames(self):
        hits = waits_in(GODOT, CLIENT)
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
            # ARC-DEV-3780: `do ... while`, and a `for` whose incrementor steps another variable.
            "do { await Frame(); n++; } while (n < 600 && !Done());",
            "do\n{\n    await Frame();\n}\nwhile (!Done() && frames++ < 60);",
            "do\n{\n    await Frame();\n    if (++n > 600) throw new E();\n} while (!Done());",
            "do await Frame(); while (!Done() && frames++ < 60);",
            "do { await Frame(); if (n++ == 600) break; } while (SmokeWaiting(ref until));",
            "for (var i = 0; n < 600 && !Done(); i++) { await Frame(); n++; }",
            "for (var i = 0; !Done(); i++)\n{\n    await Frame();\n    n++;\n    if (n > 600) break;\n}",
            "for (var i = 0; n < 600 && !Done(); i++, n++) await Frame();",
            "for (; !Done(); n++)\n{\n    await Frame();\n    if (n > 600) throw new E();\n}",
            "for (long until = 0; SmokeWaiting(ref until); n++) { await Frame(); if (n > 600) break; }",
            # Every branch of the `if` that looks at a count is read.
            "while (SmokeWaiting(ref until)) { await Frame(); n++; if (n < 600) continue; else break; }",
            "while (SmokeWaiting(ref until))\n{\n    await Frame();\n    n++;\n    if (n < 600) { Note(); }\n    else if (Bad()) { Note(); }\n    else { throw new E(); }\n}",
            # A nested loop's counter that the outer body tests too bounds the outer loop.
            "while (!Done()) { await Frame(); while (queue.Count > seen) { Drain(); seen++; } if (seen > 600) break; }",
            "do // wait\n{ await Frame(); n++; } // until\nwhile (n < 600 && !Done());",
            "do x = await Frame(); while (n++ < 600);",
            "while (SmokeWaiting(ref until)) { await Frame(); n++; if (n < 600) { Note(); } // later\n else { break; } }",
            # A counter stepped around a nested loop as well as in it is still the outer loop's.
            "while (!Done()) { while (n < 3) { Tick(); n++; } n++; if (n > 600) break; await Frame(); }",
            # ARC-DEV-3806: the `for`'s own counter with no literal start, counting down, or declared outside.
            "for (var i = start; i < start + 600 && !Done(); i++) await Frame();",
            "for (var i = 600; i > 0 && !Done(); i--) await Frame();",
            "for (i = 0; i < 600 && !Done(); i++) await Frame();",
            "for (var i = limit; i > 0; --i) { await Frame(); if (Done()) break; }",
            "for (i = 600; !Done(); i -= 1)\n{\n    await Frame();\n    if (i == 0) throw new E();\n}",
            "for (var i = 600; !Done(); i--) { await Frame(); if (i <= 0) return; }",
            "for (var i = first; ; i++) { await Frame(); if (Done()) return; }",
            "for (var i = first; i < list.Count; i++) { await Frame(); if (Done()) break; }",
            "for (var i = 0; i * 16 < 5000 && !Done(); i++) await Frame();",
            "for (i = first; i - first < 600; i++) { await Frame(); if (Done()) break; }",
            "for (var i = 0; Within(i) && !Done(); i++) await Frame();",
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
            "// frames: counts inputs\ndo { await Move(); n++; } while (n < 30 && !Done());",
            "do { await Frame(); n++; } while (n < 3);",
            "do { await Frame(); } while (!Done() && SmokeWaiting(ref until));",
            "for (var i = 0; i < 3; i++) { await Frame(); seen++; }",
            "for (var i = first; i < list.Count; i++) await Frame();",
            "for (var i = 600; i > 0; i--) await Frame();",
            "for (var node = first; node != null && !Done(); node = node.Next) await Frame();",
            "// frames: counts inputs\nfor (i = 600; i > 0 && !Done(); i--) await Move();",
            "while (!Done()) { var n = 0; while (n < 3) { Tick(); n++; } if (Bad()) break; await Frame(); }",
            "while (!Done()) { var n = 0; do { n++; } while (n < 3); if (Bad()) break; await Frame(); }",
            "while (!Done()) { while (n++ < 3) Tick(); if (Bad()) break; await Frame(); }",
            "while (SmokeWaiting(ref until)) { await Frame(); n++; if (n < 3) Trace(); else Note(); if (Done()) break; }",
            "// while (n++ < 600) await Frame();\nTick(\"http://x\"); /* do { n++; } while (n < 600 && !Done()); await */",
        ):
            self.assertEqual([], unmarked_counted_waits(sample), sample)


if __name__ == "__main__":
    unittest.main()
