# Folders of the interface tools

The Python tools of the Steamwoven interface (`tools/steamwoven_ui`) lie in topic
folders, one level deep (ARC-DEV-6167). `tools/local_dev/test_ui_tool_folders.py`
holds this page and the tree together: a flat file, a folder without a row here, a
test away from its module and an import that finds no file fail it.

## Choosing a folder

1. The window or bar the part belongs to decides, not the kind of script.
2. A part that several windows show goes to `controls`.
3. A script that only measures or judges what others made goes to `checks`.
4. `shared` holds only what several topics import and that has no topic itself.
5. A test lies beside its module. A new folder needs three modules and a row here.

## The folders

| Folder | What is in it |
| --- | --- |
| `kit` | The set as a whole: its list, the check of the list, baking, installing, copies, the guard of the shared kit, required fixtures, the plan for the HD pack |
| `shared` | The PNG reader and writer, the fit tool, the tone check, pinned sources, the lock of the private venvs |
| `materials` | Wood, brass, iron, paper and shadows as surfaces, and the tools that compose and measure them |
| `codex` | The prompt library and the image batches for Codex |
| `items` | The pictures of the inventory items |
| `schematics` | The schematic drawings and their window |
| `maps` | The world map and its markers |
| `books` | The logbook and the reading window |
| `sheet` | The character sheet: its pages, tabs, labels, spell colleges and skill schools |
| `inventory` | Inventory, loot and barter, with the follower's barter window and the quantity pane |
| `menus` | The menu screens and the options window |
| `strips` | The top and the bottom strip of the play screen, their gauges, panes and rings |
| `controls` | Buttons, signs, pop-up panels and small hardware of several windows |
| `icons` | Icon frames for the HD pack |
| `checks` | Where parts stand and how they look, measured on masters and rendered frames |

`image_archive.py` stays in the root of `tools/steamwoven_ui`, the only tool that
does: every line of work calls it, not only the interface, and running tasks and
`AGENTS.md` name its path. Its test is in `shared`. The data also stay in the
root: `kit.json`, `item_rules.tsv`, `schematic.requirements.lock`, `prompts/` and
`zone_specs/`.

## Imports and paths

Every module is imported by its full name
(`from tools.steamwoven_ui.shared import pngio`), never as a neighbour. A script
first puts the repository's root on `sys.path`, so it runs from any folder.
`UI_TOOLS` in a module is `tools/steamwoven_ui`, where the data lie.

## Commands typed by hand

| Command | Before ARC-DEV-6167 |
| --- | --- |
| `python3 -B tools/steamwoven_ui/image_archive.py` | the same |
| `python3 -B tools/steamwoven_ui/kit/kit_install.py` | `kit_install.py` in the root |
| `python3 -B tools/steamwoven_ui/kit/build_kit.py` | `build_kit.py` in the root |
| `python3 -B tools/steamwoven_ui/kit/kit_check.py` | `kit_check.py` in the root |
| `python3 -B tools/steamwoven_ui/kit/bake.py` | `bake.py` in the root |
| `python3 -B tools/steamwoven_ui/kit/pack_plan.py` | `pack_plan.py` in the root |
| `python3 -B tools/steamwoven_ui/codex/codex_batch.py` | `codex_batch.py` in the root |
| `python3 -B tools/steamwoven_ui/codex/prompt_library.py` | `prompt_library.py` in the root |
| `python3 -B tools/steamwoven_ui/codex/part_batch.py` | `part_batch.py` in the root |
| `python3 -B tools/steamwoven_ui/schematics/schematic.py` | `schematic.py` in the root |
| `python3 -B tools/steamwoven_ui/schematics/schematic_other.py` | `schematic_other.py` in the root |
| `python3 -B tools/steamwoven_ui/items/item_batch.py` | `item_batch.py` in the root |
| `python3 -B tools/steamwoven_ui/items/item_lettering.py` | `item_lettering.py` in the root |

A command in an old note or batch under `local/` still names the root: put the
folder of the tool before its name.
