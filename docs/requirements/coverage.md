# Functional coverage matrix

The status of every requirement was rechecked on **2026-12-23** against merged main [`9e70655`](https://github.com/Simarglok/arcanum-steamwoven/tree/9e7065513d9cdc139b393589db0c834c4ef9c803) (PR #5379) by ARC-RES-5366: all 191 rows against the code and tests of main, the [component catalogue](../project/status.md), the contracts in `docs/world`, `docs/rendering`, `docs/scripting`, `docs/audio`, `docs/formats`, the merged pull requests and the open issues. The recheck was a reading: it ran no builds, game runs or checks on original data; the checks named are those of the tasks that introduced them. What each recheck covered and what it did not: the [recheck log](#recheck-log); what is done, in progress and left: the [overview](#what-is-done-in-progress-and-left).

These pages are the **status of the requirements**. A requirement's description, the original behavior, acceptance and research stay in the domain documents; where the current status differs from the "Steamwoven" field of a domain document, the page here is correct. Each requirement has its own page in [`coverage/`](coverage/), and a task writes what it adds into a file of its own beside it ([how to read and update](#sections), [rule](../workflow/tasks.md#functional-requirements)).

## Status scale

| Status | Meaning |
| --- | --- |
| Implemented | The requirement's behavior works in the game path (AREA viewer, map mode) on every map the viewer opens, and is covered by the task's checks. Only reservations about parity with the original and about the main map, cases parked because no installed script reaches them, work deferred by the owner and leftovers a player does not notice are allowed; the row names them. |
| Partial — in the viewer | Part of the behavior works and is visible in the viewer; what is missing is named on the page. |
| Partial — no host | The data or rules code is merged and covered by tests, but is not yet wired into the viewer (no host, UI or caller). |
| Researched | There is research of the original (sometimes also a data read), but no code that implements the requirement itself; related code may be named on the page. |
| Not started | Neither code for the requirement nor targeted research; related mentions are named on the page. |

How a remainder is marked under "Left" on a page (since ARC-RES-5366):

| Mark | Meaning |
| --- | --- |
| an issue number | An open issue owns this remainder. |
| (no issue) | A gap that no open issue owns. The owner chooses which of these become issues. |
| deferred | The owner put it off (network play, [#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868)). |
| parked | No installed script or item reaches the case ([#4718](https://github.com/Simarglok/arcanum-steamwoven/issues/4718)); it is not a gap a player meets. |
| Reservation | Not missing behaviour: parity or a picture not compared with the running original, or a project policy. |
| None | Nothing is left; "None that a player notices" names small leftovers after it. |

A status is raised to Implemented only with evidence named on the page (a test class, a smoke stage or a document).

"Viewer" is the Godot client `src/Arcanum.Godot`: the game started from the main menu, and the [map mode](../rendering/area-map-mode.md) for the interiors and the main world map in windows (`./arcanum area`, `./arcanum map NAME`). Packages for macOS and Windows are built from it ([packaging](../workflow/packaging.md)); the Windows package has not been run on Windows. Parity with the original `Arcanum.exe` is checked against the [verification ledger](../research/original-verification-ledger.md) and the [function register](../verification/README.md); the "checked against the exe" note refers to rules, not to the picture on screen.

## Summary

The counts are worked out from the pages, so no task edits them. All requirements, then by code group:

```sh
grep -h "^Status:" docs/requirements/coverage/*.md | sort | uniq -c
grep "^Status:" docs/requirements/coverage/*.md | sed -E 's/.*(FR-[A-Z]+)-[0-9]+\.md:/\1 /' | sort | uniq -c
```

| Area | Codes |
| --- | --- |
| <a id="world-and-transitions"></a>[World and transitions](coverage/world.md) | FR-WORLD |
| <a id="objects-buildings-and-roofs"></a>[Objects, buildings and roofs](coverage/scene.md) | FR-SCENE |
| <a id="lighting-and-time"></a>[Lighting and time](coverage/lighting-time.md) | FR-LIGHT |
| <a id="character-and-skills"></a>[Character and skills](coverage/characters-skills.md) | FR-CHAR |
| <a id="combat-magic-and-technology"></a>[Combat, magic and technology](coverage/combat-magic-tech.md) | FR-COMBAT, FR-MAGIC |
| <a id="items-and-economy"></a>[Items and economy](coverage/items-economy.md) | FR-ITEM |
| <a id="dialogue-story-social-systems-and-ai"></a>[Dialogs, story, social systems and AI](coverage/story-social-ai.md) | FR-DIALOG, FR-SCRIPT, FR-SOCIAL, FR-AI |
| <a id="navigation-travel-and-runtime"></a>[Navigation, travel and runtime](coverage/world-travel-runtime.md) | FR-NAV, FR-TRAVEL, FR-RUNTIME |
| <a id="ui-media-and-lifecycle"></a>[UI, media and lifecycle](coverage/ui-media-lifecycle.md) | FR-UI, FR-MEDIA, FR-LIFECYCLE |
| <a id="data-compatibility-and-modern-goals"></a>[Data, compatibility and modern goals](coverage/content-product.md) | FR-CONTENT, FR-PRODUCT |
| <a id="network-play"></a>[Network play](coverage/network.md) | FR-NET |

The first command gives the number of requirements by status, not a percentage of game completeness: the requirements differ in size.

## What is done, in progress and left

As of **2026-12-23**, main `9e70655`. This is an overview by line of work, not a new status: a requirement's status is kept by its [own page](#sections). "In progress or planned" names open issues and epics; "left without an issue" repeats what the pages mark (no issue) and a player can notice.

| Line | Done (merged into main) | In progress or planned (open issues) | Left without an issue |
| --- | --- | --- | --- |
| World, scene and light (FR-WORLD-*, FR-SCENE-*, FR-LIGHT-*) | All maps open, the main map as a window that moves with the hero; objects, roofs, doors, sector light and carried light; sector cache and saved history | [#5116](https://github.com/Simarglok/arcanum-steamwoven/issues/5116), epics [#3535](https://github.com/Simarglok/arcanum-steamwoven/issues/3535) and [#3538](https://github.com/Simarglok/arcanum-steamwoven/issues/3538) | The picture of a window broken by an attack; the walls a spell raises stop nobody; night objects stay by day |
| Character (FR-CHAR-*) | Creation, pre-made heroes, sheet, advancement, auto-level schemes, all skills, backgrounds, Fate Points | epic [#4048](https://github.com/Simarglok/arcanum-steamwoven/issues/4048) | Speed and overload do not change the walk; no body animation for skills, lock-picking, stealing, pickup and healing; the background effects "speaks like an idiot", dark sight and the Educator's teaching |
| Combat (FR-COMBAT-*) | Real-time and turn-based combat, melee, shots, throws, boomerangs, grenades, critical effects, death, blood, decay, the kill log | epic [#3532](https://github.com/Simarglok/arcanum-steamwoven/issues/3532) | Fast Turn Based; a gun or bow does not repeat its shot; the hero's wounds from spells, fire and traps are not in the log |
| Magic and technology (FR-MAGIC-*) | All spell component types the data uses, summons, teleport, item spells, mana stores, saved spells, schematics and the assembled products | epic [#3533](https://github.com/Simarglok/arcanum-steamwoven/issues/3533) | Spells make no sound; the casting effect of an NPC is not drawn; a refused teleport answers with an English project text |
| Items and economy (FR-ITEM-*) | Inventory, containers, piles, keys, barter, gambling, repair, identify, restock, theft, trap devices | epic [#3534](https://github.com/Simarglok/arcanum-steamwoven/issues/3534) | A merchant does not speak its own trade lines; a follower's keys do not open a door for the hero; the hero's coins cannot be planted or dragged to a loot holder; the "Read" button is free in a round |
| Dialogs and scripts (FR-DIALOG-*, FR-SCRIPT-*) | All dialog codes and reply markers; no installed script line is outside its host's set; quests, rumours, journal, newspaper | epics [#4147](https://github.com/Simarglok/arcanum-steamwoven/issues/4147), [#4210](https://github.com/Simarglok/arcanum-steamwoven/issues/4210), [#4341](https://github.com/Simarglok/arcanum-steamwoven/issues/4341); unreached cases parked in [#4718](https://github.com/Simarglok/arcanum-steamwoven/issues/4718) | A reply that takes an item a follower holds does nothing |
| NPCs and party (FR-AI-*, FR-SOCIAL-*) | Day and night, beds, wandering, generators, encounters, combat AI, guards, companions with orders, menu and loyalty | epic [#3531](https://github.com/Simarglok/arcanum-steamwoven/issues/3531) | An NPC does not jump through a window or heal another with an item; an attack order on a door does nothing |
| Travel and movement (FR-NAV-*, FR-TRAVEL-*, FR-RUNTIME-*) | Pathfinding, approaches, map transitions, the world map, sleep and random encounters | epic [#4049](https://github.com/Simarglok/arcanum-steamwoven/issues/4049) | No music on a journey |
| Windows, media and lifecycle (FR-UI-*, FR-MEDIA-*, FR-LIFECYCLE-*) | Every window in the original's look, movies, slides, endings, credits, save and load, settings | epics [#3536](https://github.com/Simarglok/arcanum-steamwoven/issues/3536), [#3537](https://github.com/Simarglok/arcanum-steamwoven/issues/3537), [#3539](https://github.com/Simarglok/arcanum-steamwoven/issues/3539), [#2446](https://github.com/Simarglok/arcanum-steamwoven/issues/2446) (Steamwoven interface) | F7 with a window open; the monitor and scale settings do nothing in the game |
| Data and modern goals (FR-CONTENT-*, FR-PRODUCT-*) | Reading the player's installation and patches, HD pack and toggle, packages for macOS and Windows | [#1174](https://github.com/Simarglok/arcanum-steamwoven/issues/1174), [#1371](https://github.com/Simarglok/arcanum-steamwoven/issues/1371), [#3517](https://github.com/Simarglok/arcanum-steamwoven/issues/3517), [#3519](https://github.com/Simarglok/arcanum-steamwoven/issues/3519), epics [#1100](https://github.com/Simarglok/arcanum-steamwoven/issues/1100), [#3377](https://github.com/Simarglok/arcanum-steamwoven/issues/3377), [#3541](https://github.com/Simarglok/arcanum-steamwoven/issues/3541), [#3542](https://github.com/Simarglok/arcanum-steamwoven/issues/3542) | The original's own saves are not read |
| Network play (FR-NET-*, FR-SOCIAL-006) | Research of the original (ARC-RES-072) | deferred: [#3868](https://github.com/Simarglok/arcanum-steamwoven/issues/3868) | — |

What this overview does not claim: percentages of completeness (the requirements differ in size), verification on original data and in the game by the owner (its steps accumulate in the [recheck list](../project/owner-recheck-list.md)).

## Sections

One page per requirement, `docs/requirements/coverage/FR-WORLD-013.md`: its status, what is implemented, what is left and the documents, one statement per paragraph with a blank line between, so that two tasks that change different statements do not conflict. The area pages linked [above](#summary) list the requirements of an area.

- **Read** a requirement with the task files beside it: `cut -c1-300 docs/requirements/coverage/FR-WORLD-013*.md` shows the status and the start of every statement (a page can hold 28,000 characters), `grep -i "sector" docs/requirements/coverage/FR-WORLD-013*.md` the whole statements about a word.
- **Add** a statement in a file of the task, `FR-WORLD-013.ARC-WORLD-6100.md`, never at the end of the page. It holds statements only, no status; what is newly left or documented goes under the same headings as on the page:

  ```markdown
  # [FR-WORLD-013](FR-WORLD-013.md), ARC-WORLD-6100

  What the game does now, in one or two sentences.

  ## Left

  What this task leaves open, with its issue number.
  ```
- **Correct** a statement that is no longer true, a remainder that is done or the status where it stands, on the page or in another task's file.
- A recheck of a requirement moves the statements of its task files into the page and deletes the files.

`tools/docs_check.py` checks the names, the headings, the one status of each page and that every requirement of the register has its page.

## Recheck log

| Date | Task | Main | What was checked |
| --- | --- | --- | --- |
| 2026-10-20 | ARC-DEV-027 | [`e9a1356`](https://github.com/Simarglok/arcanum-steamwoven/tree/e9a1356) (#268) | Each row got a status by the scale, the implemented scope, the remainder and links to the documentation; no new builds, game runs or checks on original data. |
| 2026-10-27 | ARC-DEV-042 | [`0f8ffa5`](https://github.com/Simarglok/arcanum-steamwoven/tree/0f8ffa5) (#407) | Fixed the rows that main plainly contradicted: the main map opens in a window since ARC-RENDER-024 (FR-WORLD-001…004, FR-WORLD-009, FR-WORLD-011, FR-WORLD-012, FR-SCENE-001, FR-SCENE-010, FR-SCENE-015, FR-LIGHT-007), FR-WORLD-003 moved to "Partial — in the viewer"; use-transition guards (FR-WORLD-007), opening and destroying doors (FR-NAV-003, FR-SCENE-008), the AI slice I2 (FR-AI-001). The other rows were not rechecked again. |
| 2026-10-27 | ARC-DEV-044 | — | By the owner's decision the [Network play](coverage/network.md) section was added: FR-NET-001…008 with the status "Researched" from the ARC-RES-072 research (PR #411); 191 requirements in total. |
| 2026-11-11 | ARC-RES-107 | [`52f66db`](https://github.com/Simarglok/arcanum-steamwoven/tree/52f66db) (#948) | All 191 rows rechecked against the code of main (slice V4 of the [function audit plan](../research/function-audit-plan.md), also E0-a of the [missing systems plan](../project/missing-systems-plan.md)): source documents, code symbols and tests; no builds, game runs or checks on original data (docs-only). 11 rows changed status: FR-MAGIC-001, FR-MAGIC-010, FR-MAGIC-011, FR-CHAR-006, FR-CHAR-022, FR-ITEM-007 and FR-NAV-005 — "Partial — in the viewer" (host and viewer already wired); FR-LIGHT-011 — "Partial — no host" (the darkness penalty rules are merged, there is no cell light source); FR-ITEM-019 and FR-TRAVEL-005 — "Researched" (the exe read and related code exist, the behavior itself does not: gambling and the per-area teleport ban check); FR-SOCIAL-009 — "Partial — no host" (the newspaper issue queue is saved, there is no reading window). The status of FR-WORLD-015 was brought to the scale ("Partial — in the viewer" instead of a free-form wording). The "what is implemented" and "what is missing" texts were corrected in rows whose "no X" claims main had already refuted (world map and town map window, traps on maps, a journal with seven tabs, saving of runs, the NPC host and others). Claims that could not be checked stayed as they were; the rows mark them "not rechecked". |
| 2026-11-11 | ARC-RES-128 | [`c254e84`](https://github.com/Simarglok/arcanum-steamwoven/tree/c254e84) (#1048) | Slice over the 101 merges into main after `52f66db` (PRs #949…#1048 and a few merged earlier); docs-only, no runs. 53 of these merges edited matrix rows themselves (mostly ARC-MAGIC-*, ARC-UI-*, ARC-WORLD-124 and ARC-DEV-352, 359, 370, 371, 386), and the per-file counts of the section files match the summary (191: 4 / 168 / 5 / 11 / 3). The other PRs (research, exe inventory and analysis, verification tooling, the HD pack, reworks of loading and caches) did not change requirement behavior. 10 non-network rows whose status is neither "Partial — in the viewer" nor "Implemented" were rechecked against the code of main (FR-CHAR-023, FR-PRODUCT-001, FR-PRODUCT-007, FR-ITEM-019, FR-LIGHT-011, FR-LIGHT-013, FR-SOCIAL-009, FR-AI-004, FR-MEDIA-001, FR-TRAVEL-003): in FR-AI-004 the claim "it does not create creatures" is refuted by the E1-c1…c4 slices and the text was corrected (the status "Researched" stays: there is no generator spawner), the other nine are confirmed. Statuses and counts did not change. The matrix rows are not changed by #1049 (ARC-DEV-400) and #1050 (ARC-RENDER-042), merged after the slice. The other rows were not reread in full (ARC-RES-107 did that the same day); the "not rechecked" notes in five rows stayed. Added the sections "What is done, in progress and left" and "Recheck log"; updated the [overview](player-review.md#implemented-scope-at-the-current-snapshot) and the related functions table in the [README](README.md#relation-to-the-first-playable-slice). |
| 2026-11-11 | ARC-DEV-1110 | [`4dc5162`](https://github.com/Simarglok/arcanum-steamwoven/tree/4dc5162) (#1177) | Docs-only refresh (issue #1110, no runs): the rows FR-MAGIC-007, FR-MAGIC-008 and FR-MAGIC-011 (the component list, the NPC Effect component, the ObjFlag and Dispel remainders and the technology census now 81 of 83) and the overview "What is done, in progress and left" were rechecked against the code of main (`ComponentHandlers`, `ScrAdmissionSet.S33`, the technology audit); the status catalogue "Still missing" and the [missing systems plan](../project/missing-systems-plan.md) section 3.1 were refreshed the same way. Statuses and counts did not change. The other rows were not reread; the row of FR-ITEM-016 already names the placed devices (ARC-WORLD-124, -125). |
| 2026-12-23 | ARC-RES-5366 | [`9e70655`](https://github.com/Simarglok/arcanum-steamwoven/tree/9e7065513d9cdc139b393589db0c834c4ef9c803) (#5379) | All 191 rows rechecked against the code, tests, documents, merged pull requests and open issues of main; docs-only, no builds, runs or checks on original data. The real counts before the recheck were 4 / 175 / 1 / 11 / 0 (the summary said 4 / 171 / 2 / 13 / 1); after it 85 / 97 / 0 / 9 / 0. 81 rows were raised to Implemented, each with its evidence named in the row, because what was missing has been built and only reservations, parked or deferred cases and leftovers a player does not notice remain; FR-LIGHT-013 and FR-PRODUCT-007 (Researched) and FR-PRODUCT-001 (no host) moved to "Partial — in the viewer". The network rows only confirm that the work is deferred. Every remainder now names its open issue or carries one of the [marks](#status-scale). Remainders were read in the code or the contract's "Not ready" section; whether a player sees each one was not checked in a run. |
