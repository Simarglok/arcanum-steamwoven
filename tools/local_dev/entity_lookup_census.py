#!/usr/bin/env python3
"""Census of the readers that look a critter or a held item up by one map (ARC-WORLD-5877).

A companion carried to a map of another number has no row, no seed holder and no key among the shown map's, and
neither has a critter the session created. A reader that asks the shown map alone misses both. This tool finds every
such lookup in src/ and compares it with docs/world/entity-lookup-census.tsv, which holds a verdict and a reason per
reader. The files that are the lookup themselves (OWNERS) are read by the census but not guarded.

  python3 -B tools/local_dev/entity_lookup_census.py            compare, exit 1 on a difference
  python3 -B tools/local_dev/entity_lookup_census.py --list     print every reader found, as TSV
  python3 -B tools/local_dev/entity_lookup_census.py --summary  count the verdicts
"""
from __future__ import annotations

import argparse
import collections
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CENSUS = ROOT / "docs/world/entity-lookup-census.tsv"
COLUMNS = ("file", "member", "lookup", "count", "verdict", "reason")
# right: finds a companion at home and away and a created critter. never: asks for something no companion or created
# critter is (a container, a portal, an item on the ground, a merchant without a leader). open: wrong away, with the
# issue that repairs it in the reason.
VERDICTS = ("right", "never", "open")

# The lookup itself: these files answer by identity and must read the maps one by one.
OWNERS = ("src/Arcanum.World/Maps/RecordResolver.cs", "src/Arcanum.World/Items/AreaInventoryHost.cs",
          "src/Arcanum.World/Items/AreaInventoryMap.cs", "src/Arcanum.World/Combat/AreaCombat.cs",
          "src/Arcanum.World/Objects/AreaKnownObjects.cs")

_SHOWN = r"(?:app\.)?(?:CurrentAreaMap|_shownMap|MapNumber|live\.Map|_scene\.RuntimeMap|shownMap|(?:area\.)?[sS]napshot\.RuntimeMap|(?:_?session\.)?QueryActor\(\)\.Map\.RuntimeMap)"
LOOKUPS = (
    ("row", re.compile(r"\.TryGetRow\(|\b[mM]ap\.Row\(|[iI]nventory(?:Map)?\.Row\(")),
    ("entity-of-key", re.compile(r"\.TryGetEntity\(|[cC]ombat\??\.Entity\(")),
    ("seed-holder", re.compile(r"\.Seed\.Holders\b|\.QueryMapHolder\(|(?<![\w.])QueryMapHolder\((?!SessionMapId )|QueryMapInventory\(.*\)\??!?\.Holders")),
    ("combat-by-map", re.compile(
        r"[cC]ombat(?:Host)?!?\??\.(?:Build|Fields|Facts|Critter|HasObject|RowKey|Worn|WornItems|WornArmor|WornArmorEntity|"
        r"Target|NpcItems|NpcItemFields|NpcItemSpells|NpcHolder|HeldItemFields)\((?:\w+, )?(?:" + _SHOWN + r"|map\.RuntimeMap|runtimeMap|map(?!\w|\.))")),
    ("scene-npc", re.compile(r"[sS]cene\.Npcs\.(?:FirstOrDefault|Any|SingleOrDefault)\(")),
    ("snapshot-by-entity", re.compile(r"[sS]napshot\.Objects\.(?:First|FirstOrDefault|Single|SingleOrDefault)\([^;]*EntityId\(")),
    ("actor-seed", re.compile(r"Seeds(?:\.TryGetValue\(|\[)(?:_actor\.Map|_core\.Actor\.Map|map|runMap|home)\b")),
    # Any record of an entity asked under a named map: right only when the map is the home or the caller compares it with one.
    ("record-of-map", re.compile(r"QueryMapChange\([^;]*?(?:ForEntity\(|MapKey\(|HomeKey\(|Placement\.Key\(|SessionNpcName\.Key\(|(?<![\w.])Key\()")),
    ("actor-record", re.compile(r"_maps\.Get\((?:new SessionMapId\(_actor|_actor\.Map)")),
)
_MEMBER = re.compile(
    r"^\s{4,8}(?!return\b|await\b|throw\b|else\b|new\b|using\b|if\b|foreach\b|var\b|yield\b|case\b)"
    r"(?:(?:public|private|protected|internal|static|override|sealed|virtual|async|readonly|partial|required|new)\s+)*"
    r"[\w<>\[\]?,.()\s]*?\s(?P<name>[A-Za-z_]\w*)\s*(?:<[\w, ]+>)?(?:\(|=>|\{|=(?!=)|$)")
_STATEMENT = re.compile(r"^\s{8}\S.*;\s*$")

GUIDE = """A reader looks a critter or a held item up on one map only, so it misses a companion carried from another map
and a critter the session created. Do not add it to the census to silence this. Ask by identity instead:
  a critter, alive or dead:        IAreaKnownObjects.Critter(entity)     (src/Arcanum.World/Objects/AreaKnownObjects.cs)
  the critter drawn under a key:   IAreaKnownObjects.CritterOf(key)
  an item, held, taken or lying:   IAreaKnownObjects.Item(entity)
  its combat fields and worn set:  AreaCombatHost.Build/Fields/Worn/WornItems/HeldItemFields without a map number
  its list in the session:         GameSessionOwner.QueryNpcHolder(npc), inside the session NpcHolderSeed
Only a reader that can never be asked for a companion or a created critter belongs in
docs/world/entity-lookup-census.tsv, with the verdict "never" or "right" and the reason."""


def source_files(root: Path = ROOT):
    return sorted(p for p in (root / "src").rglob("*.cs") if not {"bin", "obj"} & set(p.relative_to(root).parts))


def scan_text(text: str) -> collections.Counter:
    """The lookups of one file: (member, lookup kind) to the number of lines that make one."""
    found: collections.Counter = collections.Counter()
    member = "-"
    depth_statement = False
    for line in text.splitlines():
        code = line.split("//", 1)[0]
        if not code.strip():
            continue
        declared = _MEMBER.match(code)
        modifiers = re.match(r"^\s{4,8}(?:public|private|protected|internal|static|override)\b", code)
        interface_member = re.match(r"^    \S", code)
        if declared and (modifiers or interface_member) and not (depth_statement and not modifiers and not interface_member):
            member = declared["name"]
        depth_statement = bool(_STATEMENT.match(code))
        for kind, pattern in LOOKUPS:
            if pattern.search(code):
                found[member, kind] += 1
    return found


def scan(root: Path = ROOT, owners=OWNERS) -> dict[tuple[str, str, str], int]:
    readers = {}
    for path in source_files(root):
        name = path.relative_to(root).as_posix()
        if name in owners:
            continue
        for (member, kind), count in scan_text(path.read_text(encoding="utf-8-sig")).items():
            readers[name, member, kind] = count
    return readers


def load(path: Path = CENSUS) -> dict[tuple[str, str, str], tuple[int, str, str]]:
    lines = path.read_text(encoding="utf-8").splitlines()
    if tuple(lines[0].split("\t")) != COLUMNS:
        raise ValueError(f"{path.name}: the first line must name the columns {COLUMNS}")
    rows = {}
    for number, line in enumerate(lines[1:], 2):
        cells = line.split("\t")
        if len(cells) != len(COLUMNS) or not cells[3].isdigit() or cells[4] not in VERDICTS or len(cells[5].strip()) < 10:
            raise ValueError(f"{path.name}:{number}: needs {len(COLUMNS)} cells, a count, a verdict of {VERDICTS} and a reason")
        if cells[4] == "open" and not re.search(r"#\d+", cells[5]):
            raise ValueError(f"{path.name}:{number}: an open reader names the issue that repairs it")
        key = (cells[0], cells[1], cells[2])
        if key in rows:
            raise ValueError(f"{path.name}:{number}: a second row of {key}")
        rows[key] = (int(cells[3]), cells[4], cells[5])
    return rows


def differences(found, known) -> list[str]:
    out = []
    for key, count in sorted(found.items()):
        listed = known[key][0] if key in known else 0
        if count > listed:
            out.append(f"new lookup: {key[0]} {key[1]} ({key[2]}): {count} found, {listed} in the census")
    for key, (listed, _, _) in sorted(known.items()):
        if found.get(key, 0) < listed:
            out.append(f"stale row: {key[0]} {key[1]} ({key[2]}): {found.get(key, 0)} found, {listed} in the census")
    return out


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--list", action="store_true", help="print every reader found, as TSV")
    parser.add_argument("--summary", action="store_true", help="count the verdicts of the census")
    args = parser.parse_args(argv)
    found = scan()
    if args.list:
        for (name, member, kind), count in sorted(found.items()):
            print(name, member, kind, count, sep="\t")
        return 0
    known = load()
    if args.summary:
        for verdict, count in sorted(collections.Counter(row[1] for row in known.values()).items()):
            print(f"{verdict}\t{count}")
        return 0
    wrong = differences(found, known)
    if wrong:
        print("\n".join(wrong), file=sys.stderr)
        if any(line.startswith("new") for line in wrong):
            print(GUIDE, file=sys.stderr)
        return 1
    print(f"entity lookup census: {len(known)} readers, PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
