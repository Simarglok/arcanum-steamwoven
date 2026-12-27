# Original verification ledger

Status: **Research**, work item ARC-RES-048 (2026-10-17); later rows from the tasks named in their sections. One place that records, for every
game-mechanics anomaly and decision input this project took from an earlier source reading, what the retail
1.0.7.4 executable does at the same function. It applies the
[original executable check](original-executable-check.md) to the decisions of the domain studies,
and its verdicts decide which differences become switches of the two rule settings of owner
decision D8 (see [the AI plan](npc-combat-ai-plan.md#owner-decisions-2026-10-16)).

The combat-core anomalies A1–A10 were checked by ARC-COMBAT-001 and are not repeated here (A11 and A12 are in
[Turn-based round](ledger/combat.md#turn-based-round-arc-combat-003); the item wear rules are in [Equipment](ledger/items.md#equipment-arc-world-028); critter art names and missing art in [Art names](ledger/data.md#art-names-and-missing-art-arc-res-050); the effect list is in [Durable effects](ledger/character.md#durable-effects-arc-world-029), blessings and curses in [Blessings and curses](ledger/character.md#blessings-and-curses-arc-world-035); experience and levels in [Experience and levels](ledger/character.md#experience-and-levels-arc-world-030); auto-level schemes in [Auto-level schemes](ledger/character.md#auto-level-schemes-arc-world-036); the skill state rules in [Skill rules](ledger/skills.md#skill-rules-arc-skills-001), the hero's skill reads in [Hero skills](ledger/skills.md#hero-skills-arc-skills-002), the dialog skill cases in [Dialog skill gates](ledger/skills.md#dialog-skill-gates-arc-skills-004); the prototype load phase in [Prototype phase](ledger/data.md#prototype-phase-arc-data-026); the phase of other rule files in [Load phases](ledger/data.md#load-phases-arc-data-027); `map.patch` in [Map patch](ledger/data.md#map-patch-arc-data-028); audio in [Audio](ledger/ui-audio.md#audio-arc-res-052); the logbook in [Logbook](ledger/ui-audio.md#logbook-arc-ui-008); the map list size in [Limits census](ledger/data.md#limits-census-arc-data-029); sector residency and loading in [Main-map streaming](ledger/world.md#main-map-streaming-arc-data-030); terrain types and template paths in [Terrain templates](ledger/world.md#terrain-templates-arc-data-031); the AI parameter rows, tick, gate and danger setter in [NPC AI core loop](ledger/npc-ai.md#npc-ai-core-loop-arc-res-054); the implemented functions that stood at F0 in [Implemented functions](ledger/data.md#implemented-functions-arc-dev-025); flee, surrender and back-off in [NPC AI morale](ledger/npc-ai.md#npc-ai-morale-arc-res-058); hostility, targeting, the enemy list and the attack fan-out in [NPC AI hostility and targeting](ledger/npc-ai.md#npc-ai-hostility-and-targeting-arc-res-057); sight, hearing, line of fire and witnesses in [NPC AI awareness](ledger/npc-ai.md#npc-ai-awareness-arc-res-056); healing, the AI action lists, spell and item eligibility, the item search and grenades in [NPC AI support and magic](ledger/npc-ai.md#npc-ai-support-and-magic-arc-res-059); tech degrees, schematics, assembly, tech items and item durability in [Technology](ledger/technology.md#technology-arc-res-062); the schematic and tech text data in [Schematic data](ledger/technology.md#schematic-data-arc-technology-001); item durability in [Item durability](ledger/items.md#item-durability-arc-world-053); NPC inventory changes across maps in [NPC inventory changes](ledger/items.md#npc-inventory-changes-arc-world-055); tech degrees and expertise in [Tech degrees](ledger/technology.md#tech-degrees-arc-technology-002); found schematics in [Schematic knowledge](ledger/technology.md#schematic-knowledge-arc-technology-003); the component gate and assembly in [Schematic assembly](ledger/technology.md#schematic-assembly-arc-technology-004); the schematic window, its callers and script action 129 in [Schematic window](ledger/technology.md#schematic-window-arc-technology-005); the NPC schematic crafter, `su` and action 129 for an NPC in [NPC schematic crafter](ledger/technology.md#npc-schematic-crafter-arc-technology-006); the spell record parse in [Spell records](ledger/magic.md#spell-records-arc-magic-001) and its components in [Spell components](ledger/magic.md#spell-components-arc-magic-002); spell cost and payment in [Spell cost and payment](ledger/magic.md#spell-cost-and-payment-arc-magic-003); companion orders, loyalty, the wait expiry, the level-up message, script action 139 and follower links across maps in [Companion orders and loyalty](ledger/social.md#companion-orders-and-loyalty-arc-res-064); the character editor's point buys and refunds in [Character point pool](ledger/character.md#character-point-pool-arc-world-052); the dialog's met-before condition, conversation start and end, the insult and the "force good reaction" fate in [Dialog reaction binding](ledger/social.md#dialog-reaction-binding-arc-world-043); how AI actions become goals, movement and attacks in [NPC AI action execution](ledger/npc-ai.md#npc-ai-action-execution-arc-res-066); learning, unlearning and mastery in [Spell book](ledger/magic.md#spell-book-arc-magic-004); areas, routes, time and landing of world-map travel in [World-map travel](ledger/world.md#world-map-travel-arc-res-068); the combat orders, the no-attack flag, follower joins and the post-fight cleanup in [NPC AI followers in combat](ledger/npc-ai.md#npc-ai-followers-in-combat-arc-res-067); the resistance, the saving throw and the fail-chance predictor in [Spell resistance](ledger/magic.md#spell-resistance-arc-magic-005); the PC's reputations, their table, reaction sum, faction tests and the dialog `RP` in [Reputations](ledger/social.md#reputations-arc-world-044); the invocation check, its range, line of fire, forbidden flags and item gate in [Spell invocation](ledger/spell-runs.md#spell-invocation-arc-magic-006); the area test, the target collection, a component's re-aim and the AI notice in [Spell target areas](ledger/spell-runs.md#spell-target-areas-arc-magic-007); the `gd_*` files, their open, the run count and the entry fetch in [Generated dialog files](ledger/data.md#generated-dialog-files-arc-data-042); the NPC `g:` greeting, its slots, generators, override lines and the reputation greeting in [Reputation greetings](ledger/social.md#reputation-greetings-arc-world-058); the phrases of generated Player replies and the healer menu reply in [Generated Player phrases](ledger/social.md#generated-player-phrases-arc-script-043); a run's creation, stage, times and cap in [Spell runs](ledger/spell-runs.md#spell-runs-arc-magic-009); the reading window, its texts, paging and sounds and the reading script actions in [Reading window](ledger/ui-audio.md#reading-window-arc-ui-049); the charge-cell branch of the spell payment, its owner, count, need and take in [Charge cells](ledger/technology.md#charge-cells-arc-technology-007); the character sheet's spell page in [Spell page](ledger/magic.md#spell-page-arc-magic-008); item spell slots, magick against technology for a device and the technology failure in [Tech devices](ledger/technology.md#tech-devices-arc-technology-008); ammunition stacks, their merge, count, use and removal in [Ammunition](ledger/items.md#ammunition-arc-world-066), NPC gold and the move of an item between critters in [NPC gold and transfers](ledger/items.md#npc-gold-and-transfers-arc-world-071); the decay of items on the ground in [Item decay](ledger/items.md#item-decay-arc-world-062); the drop's placement, junk piles, their room and dissolve in [Junk piles](ledger/items.md#junk-piles-arc-world-063); a run's processing, scheduler, events and interrupts in [Spell run processing](ledger/spell-runs.md#spell-run-processing-arc-magic-010); the heal skill in [Heal](ledger/skills.md#heal-arc-skills-005), pick locks in [Pick locks](ledger/skills.md#pick-locks-arc-skills-006), the Repair skill's run in [Repair](ledger/skills.md#repair-arc-skills-007), the concealment toggle and stealth gait in [Stealth](ledger/skills.md#stealth-arc-skills-008), the PC background, its reader and every rule that reads it in [Backgrounds](ledger/character.md#backgrounds-arc-world-069), the script skill commands in [Script skill commands](ledger/skills.md#script-skill-commands-arc-skills-009), pick pocket in [Pick pocket](ledger/skills.md#pick-pocket-arc-skills-010), and the per-target stage, no-stack and cancels in [Spell per-target stage](ledger/spell-runs.md#spell-per-target-stage-arc-magic-011); the AI's script hooks, script conditions and actions on AI state and the dialog refusals in [NPC AI script and dialog surface](ledger/npc-ai.md#npc-ai-script-and-dialog-surface-arc-res-070); the Damage and Heal components in [Spell damage and heal](ledger/spell-runs.md#spell-damage-and-heal-arc-magic-012); the walk to a clicked tile in [Long and far routes](ledger/world.md#long-and-far-routes-arc-world-060) the attack's approach in [Attack approach](ledger/combat.md#attack-approach-arc-world-073), the ranged hero attack's reach test, throw, thrown range and wall blocker in [Ranged hero attack](ledger/combat.md#ranged-hero-attack-arc-combat-015), the casting goal and the cast host in [Cast host and casting goal](ledger/spell-runs.md#cast-host-and-casting-goal-arc-magic-014), the spell UI's activation, cursor and cast in [Spell UI](ledger/spell-runs.md#spell-ui-arc-magic-015), the item spell executors, their events and the activation wrappers in [Item spell triggers](ledger/spell-runs.md#item-spell-triggers-arc-magic-020), the spells' eye-candy table, art and timing in [Spell eye candy](ledger/spell-runs.md#spell-eye-candy-arc-magic-017), where the PC's actions charge their action points and the keys of a round in [Turn-based host](ledger/combat.md#turn-based-host-arc-combat-020), F7, F8 and the save windows in [Save list](ledger/ui-audio.md#save-list-arc-ui-010), a companion's walk through critters in [Companion walks through critters](ledger/world.md#companion-walks-through-critters-arc-world-075), the weapon button and the item spell pane in [Item spell pane](ledger/spell-runs.md#item-spell-pane-arc-ui-016), the hotkey bar's entries, keys, recent actions and save in [Hotkey bar](ledger/spell-runs.md#hotkey-bar-arc-ui-022), its art, buttons and drag in [Hotkey bar art and drag](ledger/spell-runs.md#hotkey-bar-art-and-drag-arc-ui-027), its hover descriptions in [Hotkey bar hover descriptions](ledger/spell-runs.md#hotkey-bar-hover-descriptions-arc-ui-035), and the top strip's maintained-spell slots in [Maintain bar](ledger/spell-runs.md#maintain-bar-arc-magic-026))
([original check](combat-core-evidence.md#original-executable-check-arc-combat-001)). Domain
documents keep their own tables; where a ledger row contradicts a domain document, this ledger is
the newer evidence, and the domain document's "likely intent" column is superseded by the verdict.
Owner decisions that rest on a contradicted fact are listed under
[Decisions to revisit](#decisions-to-revisit) and stay unchanged until the owner answers.

## Inputs and method

- The owner's unchanged GOG install, `Arcanum.exe` 1.0.7.4, SHA-256
  `9bd80511f8663a41a25a20a701959e394e0065e4ffc68a8dc69fe19c23678d52` (re-hashed by every reader).
- The questions and the function addresses came from an earlier reading of a source reconstruction that
  the project no longer uses (owner decision 2026-10-18; its provenance is in git history). Function names
  in backticks are labels from that reading; the address is the reference.
- Read only with Xcode's `llvm-objdump` at those addresses, following the method's steps. Every
  function named below keeps its direct branches inside `.text`; none reaches the GOG `.IIDKing`
  section, so none is patched.
- Two independent readings (method step 6): a first reader per domain, then a second reader that
  did not see the first verdicts and re-read the rows that set or change a decision (most reconstruction slips
  and original bugs, and every row flagged as a decision input). [Second reading](#second-reading)
  lists the rows read once, the agreement and the one difference in classification.
- No bytes, listings or decompiled code are stored; scratch output stayed in the session
  scratchpad. Addresses are the retail virtual addresses.

## Verdicts and what they mean for the two settings

| Verdict | Meaning | Rule settings (D8) |
| --- | --- | --- |
| **Reconstruction slip** | The original differs from the earlier reading, which was wrong. | No switch: Steamwoven and Original both follow the original. |
| **Original bug** | The original does what the earlier reading said, and it looks unintended. | Switch candidate: Original keeps the bug; Steamwoven fixes it only when the owning slice records a fix under D2. |
| **Original** | The original does what the earlier reading said, and it is plausibly intended (or the "anomaly" was a misreading). | No switch: both settings follow it. |
| **Reconstruction change** | The earlier reading marked a deliberate change to the original; the row states the original. | The original behaviour is the Original setting; whether Steamwoven keeps the change is a D2 decision. |
| **Not checked** | No code to compare (data, labels, editor-only) or out of scope; the reason is given. | Unchanged. |

## Areas

The sections up to ARC-DEV-6036 live in the file of their area; this index keeps one line for each with its rows. Search a row by its ID in the folder, for example `grep -n "^| WT3 " docs/research/ledger/*.md | cut -c1-300`.

A later task writes its rows into a file of its own in [`ledger/`](ledger/), `ARC-SCRIPT-6100.md`, also when they continue a section of an area file (it links the section). It needs no line here. A row ID is a letter and the task's number, so two tasks never take the same one:

```markdown
# What was read, in a few words (ARC-SCRIPT-6100)

Source: the issue and the section this continues.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6100-1 | what does it (0x401000) | What the original does. | Original |
```

A row that turns out wrong or is built later is corrected where it stands. `tools/docs_check.py` checks the file names and the row IDs, and that the area files get no new row.

| Section | Area | Rows |
| --- | --- | --- |
| <a id="magic-arc-res-043-load-map-arc-res-040"></a>[Magic (ARC-RES-043, load map ARC-RES-040)](ledger/magic.md#magic-arc-res-043-load-map-arc-res-040) | [Magic: spells, costs and the spell book](ledger/magic.md) | MG1–MG20, LM5–LM20 |
| <a id="skills-levels-and-character-arc-res-044-arc-res-031-arc-res-027"></a>[Skills, levels and character (ARC-RES-044, ARC-RES-031, ARC-RES-027)](ledger/character.md#skills-levels-and-character-arc-res-044-arc-res-031-arc-res-027) | [Character](ledger/character.md) | SK1–SK8, LM1–LM17 |
| <a id="npc-ai-reaction-and-companions-arc-res-039-arc-res-028-arc-res-024"></a>[NPC AI, reaction and companions (ARC-RES-039, ARC-RES-028, ARC-RES-024)](ledger/npc-ai.md#npc-ai-reaction-and-companions-arc-res-039-arc-res-028-arc-res-024) | [NPC AI](ledger/npc-ai.md) | P1–P7, LM3–LM18 |
| <a id="reaction-runtime-arc-world-026"></a>[Reaction runtime (ARC-WORLD-026)](ledger/social.md#reaction-runtime-arc-world-026) | [Reaction, reputation and companions](ledger/social.md) | R2–R4 |
| <a id="turn-based-round-arc-combat-003"></a>[Turn-based round (ARC-COMBAT-003)](ledger/combat.md#turn-based-round-arc-combat-003) | [Combat](ledger/combat.md) | TB1–TB15 |
| <a id="scripts-event-queue-and-randomness-arc-res-042-arc-res-045-arc-script-007-arc-res-046-arc-world-019"></a>[Scripts, event queue and randomness (ARC-RES-042, ARC-RES-045, ARC-SCRIPT-007, ARC-RES-046, ARC-WORLD-019)](ledger/scripts.md#scripts-event-queue-and-randomness-arc-res-042-arc-res-045-arc-script-007-arc-res-046-arc-world-019) | [Scripts and events](ledger/scripts.md) | X1–X11, TE1–TE2, OQ2–OQ3 |
| <a id="world-movement-and-data-arc-res-047-arc-res-029-arc-res-034-arc-data-021-clock"></a>[World, movement and data (ARC-RES-047, ARC-RES-029, ARC-RES-034, ARC-DATA-021, clock)](ledger/world.md#world-movement-and-data-arc-res-047-arc-res-029-arc-res-034-arc-data-021-clock) | [World, maps and movement](ledger/world.md) | LA1–LA2 |
| <a id="leaving-a-building-through-a-locked-portal-arc-res-049"></a>[Leaving a building through a locked portal (ARC-RES-049)](ledger/world.md#leaving-a-building-through-a-locked-portal-arc-res-049) | [World, maps and movement](ledger/world.md) | LV1–LV5 |
| <a id="rendering-body-blends-and-wading-arc-render-018"></a>[Rendering: body blends and wading (ARC-RENDER-018)](ledger/world.md#rendering-body-blends-and-wading-arc-render-018) | [World, maps and movement](ledger/world.md) | BL1–BL5 |
| <a id="equipment-arc-world-028"></a>[Equipment (ARC-WORLD-028)](ledger/items.md#equipment-arc-world-028) | [Items and inventory](ledger/items.md) | EQ1–EQ14 |
| <a id="item-identify-and-repair-windows-arc-ui-1731"></a>[Item identify and repair windows (ARC-UI-1731)](ledger/items.md#item-identify-and-repair-windows-arc-ui-1731) | [Items and inventory](ledger/items.md) | IS1–IS7 |
| <a id="art-names-and-missing-art-arc-res-050"></a>[Art names and missing art (ARC-RES-050)](ledger/data.md#art-names-and-missing-art-arc-res-050) | [Data and loading](ledger/data.md) | MA1–MA8 |
| <a id="durable-effects-arc-world-029"></a>[Durable effects (ARC-WORLD-029)](ledger/character.md#durable-effects-arc-world-029) | [Character](ledger/character.md) | EF1–EF10 |
| <a id="experience-and-levels-arc-world-030"></a>[Experience and levels (ARC-WORLD-030)](ledger/character.md#experience-and-levels-arc-world-030) | [Character](ledger/character.md) | XP1–XP12 |
| <a id="real-time-combat-arc-combat-004"></a>[Real-time combat (ARC-COMBAT-004)](ledger/combat.md#real-time-combat-arc-combat-004) | [Combat](ledger/combat.md) | RT1–RT13 |
| <a id="character-sheet-arc-ui-007"></a>[Character sheet (ARC-UI-007)](ledger/character.md#character-sheet-arc-ui-007) | [Character](ledger/character.md) | CS1–CS7 |
| <a id="hero-attack-arc-combat-005"></a>[Hero attack (ARC-COMBAT-005)](ledger/combat.md#hero-attack-arc-combat-005) | [Combat](ledger/combat.md) | FA1–FA10 |
| <a id="map-transitions-arc-data-025"></a>[Map transitions (ARC-DATA-025)](ledger/world.md#map-transitions-arc-data-025) | [World, maps and movement](ledger/world.md) | TR1–TR5 |
| <a id="prototype-phase-arc-data-026"></a>[Prototype phase (ARC-DATA-026)](ledger/data.md#prototype-phase-arc-data-026) | [Data and loading](ledger/data.md) | — |
| <a id="audio-arc-res-052"></a>[Audio (ARC-RES-052)](ledger/ui-audio.md#audio-arc-res-052) | [Interface windows and audio](ledger/ui-audio.md) | SN3–SN31 |
| <a id="load-phases-arc-data-027"></a>[Load phases (ARC-DATA-027)](ledger/data.md#load-phases-arc-data-027) | [Data and loading](ledger/data.md) | LP1–LP6 |
| <a id="roofs-arc-render-021"></a>[Roofs (ARC-RENDER-021)](ledger/world.md#roofs-arc-render-021) | [World, maps and movement](ledger/world.md) | RF1–RF11 |
| <a id="starting-kit-arc-world-034"></a>[Starting kit (ARC-WORLD-034)](ledger/character.md#starting-kit-arc-world-034) | [Character](ledger/character.md) | WB1–WB8 |
| <a id="blessings-and-curses-arc-world-035"></a>[Blessings and curses (ARC-WORLD-035)](ledger/character.md#blessings-and-curses-arc-world-035) | [Character](ledger/character.md) | BC1–BC6 |
| <a id="auto-level-schemes-arc-world-036"></a>[Auto-level schemes (ARC-WORLD-036)](ledger/character.md#auto-level-schemes-arc-world-036) | [Character](ledger/character.md) | AL1–AL14 |
| <a id="map-patch-arc-data-028"></a>[Map patch (ARC-DATA-028)](ledger/data.md#map-patch-arc-data-028) | [Data and loading](ledger/data.md) | MP1–MP8 |
| <a id="logbook-arc-ui-008"></a>[Logbook (ARC-UI-008)](ledger/ui-audio.md#logbook-arc-ui-008) | [Interface windows and audio](ledger/ui-audio.md) | LB1–LB23 |
| <a id="limits-census-arc-data-029"></a>[Limits census (ARC-DATA-029)](ledger/data.md#limits-census-arc-data-029) | [Data and loading](ledger/data.md) | LC1 |
| <a id="main-map-streaming-arc-data-030"></a>[Main-map streaming (ARC-DATA-030)](ledger/world.md#main-map-streaming-arc-data-030) | [World, maps and movement](ledger/world.md) | SS1–SS8 |
| <a id="terrain-templates-arc-data-031"></a>[Terrain templates (ARC-DATA-031)](ledger/world.md#terrain-templates-arc-data-031) | [World, maps and movement](ledger/world.md) | TR1–TR5 |
| <a id="ai-parameters-and-follow-consent-arc-data-033"></a>[AI parameters and follow consent (ARC-DATA-033)](ledger/npc-ai.md#ai-parameters-and-follow-consent-arc-data-033) | [NPC AI](ledger/npc-ai.md) | AP1–AP6 |
| <a id="npc-ai-core-loop-arc-res-054"></a>[NPC AI core loop (ARC-RES-054)](ledger/npc-ai.md#npc-ai-core-loop-arc-res-054) | [NPC AI](ledger/npc-ai.md) | CL1–CL13 |
| <a id="implemented-functions-arc-dev-025"></a>[Implemented functions (ARC-DEV-025)](ledger/data.md#implemented-functions-arc-dev-025) | [Data and loading](ledger/data.md) | IF1–IF12 |
| <a id="guard-conditions-arc-script-014"></a>[Guard conditions (ARC-SCRIPT-014)](ledger/scripts.md#guard-conditions-arc-script-014) | [Scripts and events](ledger/scripts.md) | SG1–SG6 |
| <a id="tile-and-sector-scripts-arc-script-017"></a>[Tile and sector scripts (ARC-SCRIPT-017)](ledger/scripts.md#tile-and-sector-scripts-arc-script-017) | [Scripts and events](ledger/scripts.md) | TS1–TS3 |
| <a id="object-variables-and-calls-arc-script-018"></a>[Object variables and calls (ARC-SCRIPT-018)](ledger/scripts.md#object-variables-and-calls-arc-script-018) | [Scripts and events](ledger/scripts.md) | OV1–OV4 |
| <a id="story-state-and-story-actions-arc-script-019"></a>[Story state and story actions (ARC-SCRIPT-019)](ledger/scripts.md#story-state-and-story-actions-arc-script-019) | [Scripts and events](ledger/scripts.md) | SS1–SS5 |
| <a id="item-insert-script-arc-res-055"></a>[Item insert script (ARC-RES-055)](ledger/scripts.md#item-insert-script-arc-res-055) | [Scripts and events](ledger/scripts.md) | IS1–IS4 |
| <a id="npc-ai-awareness-arc-res-056"></a>[NPC AI awareness (ARC-RES-056)](ledger/npc-ai.md#npc-ai-awareness-arc-res-056) | [NPC AI](ledger/npc-ai.md) | AW1–AW19 |
| <a id="npc-ai-morale-arc-res-058"></a>[NPC AI morale (ARC-RES-058)](ledger/npc-ai.md#npc-ai-morale-arc-res-058) | [NPC AI](ledger/npc-ai.md) | MR1–MR16 |
| <a id="npc-ai-hostility-and-targeting-arc-res-057"></a>[NPC AI hostility and targeting (ARC-RES-057)](ledger/npc-ai.md#npc-ai-hostility-and-targeting-arc-res-057) | [NPC AI](ledger/npc-ai.md) | HS1–HS22 |
| <a id="spell-records-arc-magic-001"></a>[Spell records (ARC-MAGIC-001)](ledger/magic.md#spell-records-arc-magic-001) | [Magic: spells, costs and the spell book](ledger/magic.md) | SR1–SR16 |
| <a id="spell-components-arc-magic-002"></a>[Spell components (ARC-MAGIC-002)](ledger/magic.md#spell-components-arc-magic-002) | [Magic: spells, costs and the spell book](ledger/magic.md) | SC1–SC12 |
| <a id="spell-cost-and-payment-arc-magic-003"></a>[Spell cost and payment (ARC-MAGIC-003)](ledger/magic.md#spell-cost-and-payment-arc-magic-003) | [Magic: spells, costs and the spell book](ledger/magic.md) | PC1–PC12 |
| <a id="npc-ai-support-and-magic-arc-res-059"></a>[NPC AI support and magic (ARC-RES-059)](ledger/npc-ai.md#npc-ai-support-and-magic-arc-res-059) | [NPC AI](ledger/npc-ai.md) | SP1–SP21 (SP19–SP21 ARC-WORLD-088) |
| <a id="technology-arc-res-062"></a>[Technology (ARC-RES-062)](ledger/technology.md#technology-arc-res-062) | [Technology](ledger/technology.md) | TC1–TC10 |
| <a id="schematic-data-arc-technology-001"></a>[Schematic data (ARC-TECHNOLOGY-001)](ledger/technology.md#schematic-data-arc-technology-001) | [Technology](ledger/technology.md) | SD1–SD6, TC11 |
| <a id="item-durability-arc-world-053"></a>[Item durability (ARC-WORLD-053)](ledger/items.md#item-durability-arc-world-053) | [Items and inventory](ledger/items.md) | DU1–DU8 |
| <a id="tech-degrees-arc-technology-002"></a>[Tech degrees (ARC-TECHNOLOGY-002)](ledger/technology.md#tech-degrees-arc-technology-002) | [Technology](ledger/technology.md) | TD1–TD9 |
| <a id="schematic-knowledge-arc-technology-003"></a>[Schematic knowledge (ARC-TECHNOLOGY-003)](ledger/technology.md#schematic-knowledge-arc-technology-003) | [Technology](ledger/technology.md) | SK1–SK4, TC12 |
| <a id="schematic-assembly-arc-technology-004"></a>[Schematic assembly (ARC-TECHNOLOGY-004)](ledger/technology.md#schematic-assembly-arc-technology-004) | [Technology](ledger/technology.md) | SA1–SA6 |
| <a id="schematic-window-arc-technology-005"></a>[Schematic window (ARC-TECHNOLOGY-005)](ledger/technology.md#schematic-window-arc-technology-005) | [Technology](ledger/technology.md) | SW1–SW14 |
| <a id="npc-schematic-crafter-arc-technology-006"></a>[NPC schematic crafter (ARC-TECHNOLOGY-006)](ledger/technology.md#npc-schematic-crafter-arc-technology-006) | [Technology](ledger/technology.md) | NC1–NC8 |
| <a id="skill-rules-arc-skills-001"></a>[Skill rules (ARC-SKILLS-001)](ledger/skills.md#skill-rules-arc-skills-001) | [Skills](ledger/skills.md) | SR1–SR14 |
| <a id="dialog-reaction-binding-arc-world-043"></a>[Dialog reaction binding (ARC-WORLD-043)](ledger/social.md#dialog-reaction-binding-arc-world-043) | [Reaction, reputation and companions](ledger/social.md) | DR1–DR7 |
| <a id="hero-skills-arc-skills-002"></a>[Hero skills (ARC-SKILLS-002)](ledger/skills.md#hero-skills-arc-skills-002) | [Skills](ledger/skills.md) | HK1–HK2 |
| <a id="character-point-pool-arc-world-052"></a>[Character point pool (ARC-WORLD-052)](ledger/character.md#character-point-pool-arc-world-052) | [Character](ledger/character.md) | CP1–CP12 |
| <a id="spell-book-arc-magic-004"></a>[Spell book (ARC-MAGIC-004)](ledger/magic.md#spell-book-arc-magic-004) | [Magic: spells, costs and the spell book](ledger/magic.md) | SB1–SB11 |
| <a id="spell-resistance-arc-magic-005"></a>[Spell resistance (ARC-MAGIC-005)](ledger/magic.md#spell-resistance-arc-magic-005) | [Magic: spells, costs and the spell book](ledger/magic.md) | RS1–RS10 |
| <a id="spell-invocation-arc-magic-006"></a>[Spell invocation (ARC-MAGIC-006)](ledger/spell-runs.md#spell-invocation-arc-magic-006) | [Magic: casting and spell runs](ledger/spell-runs.md) | IV1–IV12 |
| <a id="spell-target-areas-arc-magic-007"></a>[Spell target areas (ARC-MAGIC-007)](ledger/spell-runs.md#spell-target-areas-arc-magic-007) | [Magic: casting and spell runs](ledger/spell-runs.md) | TA1–TA16, MG24–MG27 |
| <a id="spell-runs-arc-magic-009"></a>[Spell runs (ARC-MAGIC-009)](ledger/spell-runs.md#spell-runs-arc-magic-009) | [Magic: casting and spell runs](ledger/spell-runs.md) | RN1–RN14, MG28–MG29 |
| <a id="spell-run-processing-arc-magic-010"></a>[Spell run processing (ARC-MAGIC-010)](ledger/spell-runs.md#spell-run-processing-arc-magic-010) | [Magic: casting and spell runs](ledger/spell-runs.md) | RP1–RP14, MG30–MG32 |
| <a id="spell-per-target-stage-arc-magic-011"></a>[Spell per-target stage (ARC-MAGIC-011)](ledger/spell-runs.md#spell-per-target-stage-arc-magic-011) | [Magic: casting and spell runs](ledger/spell-runs.md) | PT1–PT10, MG33–MG34 |
| <a id="spell-damage-and-heal-arc-magic-012"></a>[Spell damage and heal (ARC-MAGIC-012)](ledger/spell-runs.md#spell-damage-and-heal-arc-magic-012) | [Magic: casting and spell runs](ledger/spell-runs.md) | DH1–DH10, MG35–MG38, DF4 |
| <a id="cast-host-and-casting-goal-arc-magic-014"></a>[Cast host and casting goal (ARC-MAGIC-014)](ledger/spell-runs.md#cast-host-and-casting-goal-arc-magic-014) | [Magic: casting and spell runs](ledger/spell-runs.md) | CG1–CG8, MG39–MG41 |
| <a id="spell-ui-arc-magic-015"></a>[Spell UI (ARC-MAGIC-015)](ledger/spell-runs.md#spell-ui-arc-magic-015) | [Magic: casting and spell runs](ledger/spell-runs.md) | SU1–SU14, MG42 |
| <a id="spell-eye-candy-arc-magic-017"></a>[Spell eye candy (ARC-MAGIC-017)](ledger/spell-runs.md#spell-eye-candy-arc-magic-017) | [Magic: casting and spell runs](ledger/spell-runs.md) | EC1–EC13 |
| <a id="queued-cast-arc-magic-019"></a>[Queued cast (ARC-MAGIC-019)](ledger/spell-runs.md#queued-cast-arc-magic-019) | [Magic: casting and spell runs](ledger/spell-runs.md) | QC1–QC6, MG43 |
| <a id="item-spell-triggers-arc-magic-020"></a>[Item spell triggers (ARC-MAGIC-020)](ledger/spell-runs.md#item-spell-triggers-arc-magic-020) | [Magic: casting and spell runs](ledger/spell-runs.md) | IT1–IT10 |
| <a id="item-use-and-moves-arc-magic-022"></a>[Item use and moves (ARC-MAGIC-022)](ledger/spell-runs.md#item-use-and-moves-arc-magic-022) | [Magic: casting and spell runs](ledger/spell-runs.md) | IU1–IU10 |
| <a id="combat-and-life-item-triggers-arc-magic-023"></a>[Combat and life item triggers (ARC-MAGIC-023)](ledger/spell-runs.md#combat-and-life-item-triggers-arc-magic-023) | [Magic: casting and spell runs](ledger/spell-runs.md) | IC1–IC6 |
| <a id="life-item-triggers-outside-the-attack-arc-magic-024"></a>[Life item triggers outside the attack (ARC-MAGIC-024)](ledger/spell-runs.md#life-item-triggers-outside-the-attack-arc-magic-024) | [Magic: casting and spell runs](ledger/spell-runs.md) | IC7–IC9, MG46 |
| <a id="spell-missile-and-caster-facing-arc-magic-018"></a>[Spell missile and caster facing (ARC-MAGIC-018)](ledger/spell-runs.md#spell-missile-and-caster-facing-arc-magic-018) | [Magic: casting and spell runs](ledger/spell-runs.md) | SM1–SM9, MG44 |
| <a id="target-picker-arc-magic-021"></a>[Target picker (ARC-MAGIC-021)](ledger/spell-runs.md#target-picker-arc-magic-021) | [Magic: casting and spell runs](ledger/spell-runs.md) | SU15–SU19, MG45 |
| <a id="item-spell-pane-arc-ui-016"></a>[Item spell pane (ARC-UI-016)](ledger/spell-runs.md#item-spell-pane-arc-ui-016) | [Magic: casting and spell runs](ledger/spell-runs.md) | IP1–IP9 |
| <a id="hotkey-bar-arc-ui-022"></a>[Hotkey bar (ARC-UI-022)](ledger/spell-runs.md#hotkey-bar-arc-ui-022) | [Magic: casting and spell runs](ledger/spell-runs.md) | HK1–HK9 |
| <a id="hotkey-bar-art-and-drag-arc-ui-027"></a>[Hotkey bar art and drag (ARC-UI-027)](ledger/spell-runs.md#hotkey-bar-art-and-drag-arc-ui-027) | [Magic: casting and spell runs](ledger/spell-runs.md) | HK10–HK16 |
| <a id="hotkey-bar-item-icons-arc-ui-032"></a>[Hotkey bar item icons (ARC-UI-032)](ledger/spell-runs.md#hotkey-bar-item-icons-arc-ui-032) | [Magic: casting and spell runs](ledger/spell-runs.md) | HK17–HK19 |
| <a id="hotkey-bar-hover-descriptions-arc-ui-035"></a>[Hotkey bar hover descriptions (ARC-UI-035)](ledger/spell-runs.md#hotkey-bar-hover-descriptions-arc-ui-035) | [Magic: casting and spell runs](ledger/spell-runs.md) | HK20–HK23 |
| <a id="maintain-bar-arc-magic-026"></a>[Maintain bar (ARC-MAGIC-026)](ledger/spell-runs.md#maintain-bar-arc-magic-026) | [Magic: casting and spell runs](ledger/spell-runs.md) | MB1–MB9 |
| <a id="spell-pane-arc-ui-053"></a>[Spell pane (ARC-UI-053)](ledger/spell-runs.md#spell-pane-arc-ui-053) | [Magic: casting and spell runs](ledger/spell-runs.md) | SPN1–SPN7 |
| <a id="spell-destroy-component-arc-dev-259"></a>[Spell destroy component (ARC-DEV-259)](ledger/spell-runs.md#spell-destroy-component-arc-dev-259) | [Magic: casting and spell runs](ledger/spell-runs.md) | DS1–DS4 |
| <a id="spell-run-endings-of-a-critter-arc-dev-301"></a>[Spell run endings of a critter (ARC-DEV-301)](ledger/spell-runs.md#spell-run-endings-of-a-critter-arc-dev-301) | [Magic: casting and spell runs](ledger/spell-runs.md) | UE1–UE5 |
| <a id="centre-of-a-radius-cast-arc-dev-327"></a>[Centre of a radius cast (ARC-DEV-327)](ledger/spell-runs.md#centre-of-a-radius-cast-arc-dev-327) | [Magic: casting and spell runs](ledger/spell-runs.md) | RC1–RC5 |
| <a id="summon-component-and-the-objects-it-creates-arc-res-101"></a>[Summon component and the objects it creates (ARC-RES-101)](ledger/spell-runs.md#summon-component-and-the-objects-it-creates-arc-res-101) | [Magic: casting and spell runs](ledger/spell-runs.md) | SUM1–SUM16 |
| <a id="magic-audit-executable-reads-arc-dev-357"></a>[Magic audit executable reads (ARC-DEV-357)](ledger/spell-runs.md#magic-audit-executable-reads-arc-dev-357) | [Magic: casting and spell runs](ledger/spell-runs.md) | XR1–XR15 |
| <a id="small-executable-reads-illuminate-unseen-force-on-objects-disarm-arc-res-1109"></a>[Small executable reads: Illuminate, Unseen Force on objects, Disarm (ARC-RES-1109)](ledger/spell-runs.md#small-executable-reads-illuminate-unseen-force-on-objects-disarm-arc-res-1109) | [Magic: casting and spell runs](ledger/spell-runs.md) | IW1–IW6, UO1–UO6, DW1–DW2 |
| <a id="bottom-strip-counters-3-and-4-arc-ui-2311"></a>[Bottom strip counters 3 and 4 (ARC-UI-2311)](ledger/spell-runs.md#bottom-strip-counters-3-and-4-arc-ui-2311) | [Magic: casting and spell runs](ledger/spell-runs.md) | BC1–BC11 |
| <a id="follower-panel-and-menu-arc-res-1107"></a>[Follower panel and menu (ARC-RES-1107)](ledger/ui-audio.md#follower-panel-and-menu-arc-res-1107) | [Interface windows and audio](ledger/ui-audio.md) | FP1–FP13 |
| <a id="hidden-options-arc-res-1107"></a>[Hidden options (ARC-RES-1107)](ledger/ui-audio.md#hidden-options-arc-res-1107) | [Interface windows and audio](ledger/ui-audio.md) | OH1–OH6 |
| <a id="open-facts-of-the-steamwoven-interface-census-arc-res-2490"></a>[Open facts of the Steamwoven interface census (ARC-RES-2490)](ledger/ui-audio.md#open-facts-of-the-steamwoven-interface-census-arc-res-2490) | [Interface windows and audio](ledger/ui-audio.md) | OF1–OF11 |
| <a id="objflag-component-of-the-cast-host-arc-dev-358"></a>[ObjFlag component of the cast host (ARC-DEV-358)](ledger/spell-runs.md#objflag-component-of-the-cast-host-arc-dev-358) | [Magic: casting and spell runs](ledger/spell-runs.md) | OB1–OB5 |
| <a id="readers-of-the-drunk-and-shielded-spell-flags-arc-res-126"></a>[Readers of the drunk and shielded spell flags (ARC-RES-126)](ledger/spell-runs.md#readers-of-the-drunk-and-shielded-spell-flags-arc-res-126) | [Magic: casting and spell runs](ledger/spell-runs.md) | SFR1–SFR5 |
| <a id="spell-runs-at-the-players-change-of-map-arc-magic-058"></a>[Spell runs at the player's change of map (ARC-MAGIC-058)](ledger/spell-runs.md#spell-runs-at-the-players-change-of-map-arc-magic-058) | [Magic: casting and spell runs](ledger/spell-runs.md) | MX1–MX6 |
| <a id="dying-animation-end-in-play-arc-magic-3592"></a>[Dying animation end in play (ARC-MAGIC-3592)](ledger/spell-runs.md#dying-animation-end-in-play-arc-magic-3592) | [Magic: casting and spell runs](ledger/spell-runs.md) | DE1–DE3 |
| <a id="created-pieces-that-block-arc-magic-5460"></a>[Created pieces that block (ARC-MAGIC-5460)](ledger/spell-runs.md#created-pieces-that-block-arc-magic-5460) | [Magic: casting and spell runs](ledger/spell-runs.md) | CPB1–CPB4 |
| <a id="doors-containers-and-locks-arc-res-065"></a>[Doors, containers and locks (ARC-RES-065)](ledger/world.md#doors-containers-and-locks-arc-res-065) | [World, maps and movement](ledger/world.md) | LK1–LK13 |
| <a id="npc-ai-action-execution-arc-res-066"></a>[NPC AI action execution (ARC-RES-066)](ledger/npc-ai.md#npc-ai-action-execution-arc-res-066) | [NPC AI](ledger/npc-ai.md) | EX1–EX23 |
| <a id="npc-ai-action-goals-arc-world-089"></a>[NPC AI action goals (ARC-WORLD-089)](ledger/npc-ai.md#npc-ai-action-goals-arc-world-089) | [NPC AI](ledger/npc-ai.md) | AG1–AG16 |
| <a id="npc-ai-viewer-host-arc-world-092"></a>[NPC AI viewer host (ARC-WORLD-092)](ledger/npc-ai.md#npc-ai-viewer-host-arc-world-092) | [NPC AI](ledger/npc-ai.md) | AH1–AH4 |
| <a id="dialog-skill-gates-arc-skills-004"></a>[Dialog skill gates (ARC-SKILLS-004)](ledger/skills.md#dialog-skill-gates-arc-skills-004) | [Skills](ledger/skills.md) | DS1–DS5 |
| <a id="skill-check-arc-skills-003"></a>[Skill check (ARC-SKILLS-003)](ledger/skills.md#skill-check-arc-skills-003) | [Skills](ledger/skills.md) | SC1–SC17 |
| <a id="fate-points-arc-world-054"></a>[Fate points (ARC-WORLD-054)](ledger/skills.md#fate-points-arc-world-054) | [Skills](ledger/skills.md) | FT1–FT8 |
| <a id="stealth-arc-skills-008"></a>[Stealth (ARC-SKILLS-008)](ledger/skills.md#stealth-arc-skills-008) | [Skills](ledger/skills.md) | ST1–ST6 |
| <a id="script-skill-commands-arc-skills-009"></a>[Script skill commands (ARC-SKILLS-009)](ledger/skills.md#script-skill-commands-arc-skills-009) | [Skills](ledger/skills.md) | SX1–SX8 |
| <a id="repair-arc-skills-007"></a>[Repair (ARC-SKILLS-007)](ledger/skills.md#repair-arc-skills-007) | [Skills](ledger/skills.md) | RP1–RP5 |
| <a id="pick-locks-arc-skills-006"></a>[Pick locks (ARC-SKILLS-006)](ledger/skills.md#pick-locks-arc-skills-006) | [Skills](ledger/skills.md) | PL1–PL7 |
| <a id="heal-arc-skills-005"></a>[Heal (ARC-SKILLS-005)](ledger/skills.md#heal-arc-skills-005) | [Skills](ledger/skills.md) | HL1–HL5 |
| <a id="skills-page-arc-ui-009"></a>[Skills page (ARC-UI-009)](ledger/skills.md#skills-page-arc-ui-009) | [Skills](ledger/skills.md) | SP1–SP8 |
| <a id="companion-orders-and-loyalty-arc-res-064"></a>[Companion orders and loyalty (ARC-RES-064)](ledger/social.md#companion-orders-and-loyalty-arc-res-064) | [Reaction, reputation and companions](ledger/social.md) | OL1–OL31 |
| <a id="reputations-arc-world-044"></a>[Reputations (ARC-WORLD-044)](ledger/social.md#reputations-arc-world-044) | [Reaction, reputation and companions](ledger/social.md) | RP1–RP8, RM1, A9 |
| <a id="npc-inventory-changes-arc-world-055"></a>[NPC inventory changes (ARC-WORLD-055)](ledger/items.md#npc-inventory-changes-arc-world-055) | [Items and inventory](ledger/items.md) | NI1–NI7 |
| <a id="objects-without-art-arc-data-038"></a>[Objects without ART (ARC-DATA-038)](ledger/data.md#objects-without-art-arc-data-038) | [Data and loading](ledger/data.md) | NA1 |
| <a id="world-map-travel-arc-res-068"></a>[World-map travel (ARC-RES-068)](ledger/world.md#world-map-travel-arc-res-068) | [World, maps and movement](ledger/world.md) | WT1–WT13 |
| <a id="npc-ai-followers-in-combat-arc-res-067"></a>[NPC AI followers in combat (ARC-RES-067)](ledger/npc-ai.md#npc-ai-followers-in-combat-arc-res-067) | [NPC AI](ledger/npc-ai.md) | FO1–FO20 |
| <a id="lights-on-all-maps-arc-res-069"></a>[Lights on all maps (ARC-RES-069)](ledger/world.md#lights-on-all-maps-arc-res-069) | [World, maps and movement](ledger/world.md) | LT1–LT15 |
| <a id="light-level-for-checks-arc-world-1149"></a>[Light level for checks (ARC-WORLD-1149)](ledger/world.md#light-level-for-checks-arc-world-1149) | [World, maps and movement](ledger/world.md) | LL1–LL4 |
| <a id="combat-wear-arc-combat-007"></a>[Combat wear (ARC-COMBAT-007)](ledger/combat.md#combat-wear-arc-combat-007) | [Combat](ledger/combat.md) | CW1–CW10 |
| <a id="object-damage-arc-combat-008"></a>[Object damage (ARC-COMBAT-008)](ledger/combat.md#object-damage-arc-combat-008) | [Combat](ledger/combat.md) | OD1–OD14 |
| <a id="critical-effects-arc-combat-009"></a>[Critical effects (ARC-COMBAT-009)](ledger/combat.md#critical-effects-arc-combat-009) | [Combat](ledger/combat.md) | CR1–CR15 |
| <a id="generated-dialog-files-arc-data-042"></a>[Generated dialog files (ARC-DATA-042)](ledger/data.md#generated-dialog-files-arc-data-042) | [Data and loading](ledger/data.md) | GD1–GD5 |
| <a id="reputation-greetings-arc-world-058"></a>[Reputation greetings (ARC-WORLD-058)](ledger/social.md#reputation-greetings-arc-world-058) | [Reaction, reputation and companions](ledger/social.md) | RG1–RG12 |
| <a id="placed-items-arc-world-059"></a>[Placed items (ARC-WORLD-059)](ledger/items.md#placed-items-arc-world-059) | [Items and inventory](ledger/items.md) | PI1–PI6 |
| <a id="drop-cell-arc-combat-010"></a>[Drop cell (ARC-COMBAT-010)](ledger/combat.md#drop-cell-arc-combat-010) | [Combat](ledger/combat.md) | DC1–DC8 |
| <a id="reading-window-arc-ui-049"></a>[Reading window (ARC-UI-049)](ledger/ui-audio.md#reading-window-arc-ui-049) | [Interface windows and audio](ledger/ui-audio.md) | WR1–WR16 |
| <a id="item-events-arc-script-041"></a>[Item events (ARC-SCRIPT-041)](ledger/scripts.md#item-events-arc-script-041) | [Scripts and events](ledger/scripts.md) | IE1–IE7 |
| <a id="wield-events-arc-script-042"></a>[Wield events (ARC-SCRIPT-042)](ledger/scripts.md#wield-events-arc-script-042) | [Scripts and events](ledger/scripts.md) | WE1–WE7 |
| <a id="item-use-script-arc-script-020"></a>[Item use script (ARC-SCRIPT-020)](ledger/scripts.md#item-use-script-arc-script-020) | [Scripts and events](ledger/scripts.md) | IU1–IU5 |
| <a id="freed-cells-arc-world-065"></a>[Freed cells (ARC-WORLD-065)](ledger/items.md#freed-cells-arc-world-065) | [Items and inventory](ledger/items.md) | FC1–FC3 |
| <a id="long-and-far-routes-arc-world-060"></a>[Long and far routes (ARC-WORLD-060)](ledger/world.md#long-and-far-routes-arc-world-060) | [World, maps and movement](ledger/world.md) | LR1–LR9 |
| <a id="attack-approach-arc-world-073"></a>[Attack approach (ARC-WORLD-073)](ledger/combat.md#attack-approach-arc-world-073) | [Combat](ledger/combat.md) | AP1–AP7 |
| <a id="charge-cells-arc-technology-007"></a>[Charge cells (ARC-TECHNOLOGY-007)](ledger/technology.md#charge-cells-arc-technology-007) | [Technology](ledger/technology.md) | CC1–CC8 |
| <a id="spell-page-arc-magic-008"></a>[Spell page (ARC-MAGIC-008)](ledger/magic.md#spell-page-arc-magic-008) | [Magic: spells, costs and the spell book](ledger/magic.md) | SG1–SG8 |
| <a id="tech-devices-arc-technology-008"></a>[Tech devices (ARC-TECHNOLOGY-008)](ledger/technology.md#tech-devices-arc-technology-008) | [Technology](ledger/technology.md) | DV1–DV7 |
| <a id="trap-devices-arc-technology-010"></a>[Trap devices (ARC-TECHNOLOGY-010)](ledger/technology.md#trap-devices-arc-technology-010) | [Technology](ledger/technology.md) | TP1–TP8 |
| <a id="ammunition-arc-world-066"></a>[Ammunition (ARC-WORLD-066)](ledger/items.md#ammunition-arc-world-066) | [Items and inventory](ledger/items.md) | AM1–AM7 |
| <a id="backgrounds-arc-world-069"></a>[Backgrounds (ARC-WORLD-069)](ledger/character.md#backgrounds-arc-world-069) | [Character](ledger/character.md) | BG1–BG8 |
| <a id="background-table-arc-data-044"></a>[Background table (ARC-DATA-044)](ledger/character.md#background-table-arc-data-044) | [Character](ledger/character.md) | BD1–BD8 |
| <a id="hero-background-in-the-session-arc-world-097"></a>[Hero background in the session (ARC-WORLD-097)](ledger/character.md#hero-background-in-the-session-arc-world-097) | [Character](ledger/character.md) | BD9–BD11 |
| <a id="portrait-catalogue-arc-data-045"></a>[Portrait catalogue (ARC-DATA-045)](ledger/character.md#portrait-catalogue-arc-data-045) | [Character](ledger/character.md) | PO1–PO10 |
| <a id="new-character-window-arc-ui-030"></a>[New-character window (ARC-UI-030)](ledger/character.md#new-character-window-arc-ui-030) | [Character](ledger/character.md) | NW1–NW6 |
| <a id="new-character-name-and-portrait-arc-ui-033"></a>[New-character name and portrait (ARC-UI-033)](ledger/character.md#new-character-name-and-portrait-arc-ui-033) | [Character](ledger/character.md) | NW7–NW9 |
| <a id="character-editor-in-creation-mode-arc-ui-034"></a>[Character editor in creation mode (ARC-UI-034)](ledger/character.md#character-editor-in-creation-mode-arc-ui-034) | [Character](ledger/character.md) | CM1–CM8 |
| <a id="opening-shop-arc-ui-036"></a>[Opening shop (ARC-UI-036)](ledger/character.md#opening-shop-arc-ui-036) | [Character](ledger/character.md) | OS1–OS6 |
| <a id="opening-shop-merchant-arc-ui-038"></a>[Opening shop merchant (ARC-UI-038)](ledger/character.md#opening-shop-merchant-arc-ui-038) | [Character](ledger/character.md) | OS7–OS10 |
| <a id="hero-body-arc-ui-039"></a>[Hero body (ARC-UI-039)](ledger/character.md#hero-body-arc-ui-039) | [Character](ledger/character.md) | HB1–HB4 |
| <a id="reach-and-line-of-fire-arc-combat-012"></a>[Reach and line of fire (ARC-COMBAT-012)](ledger/combat.md#reach-and-line-of-fire-arc-combat-012) | [Combat](ledger/combat.md) | RA1–RA10 |
| <a id="ranged-hero-attack-arc-combat-015"></a>[Ranged hero attack (ARC-COMBAT-015)](ledger/combat.md#ranged-hero-attack-arc-combat-015) | [Combat](ledger/combat.md) | RH1–RH7 |
| <a id="npc-ai-script-and-dialog-surface-arc-res-070"></a>[NPC AI script and dialog surface (ARC-RES-070)](ledger/npc-ai.md#npc-ai-script-and-dialog-surface-arc-res-070) | [NPC AI](ledger/npc-ai.md) | SU1–SU17 |
| <a id="window-key-modifiers-arc-input-004"></a>[Window key modifiers (ARC-INPUT-004)](ledger/ui-audio.md#window-key-modifiers-arc-input-004) | [Interface windows and audio](ledger/ui-audio.md) | WK1–WK4 |
| <a id="item-decay-arc-world-062"></a>[Item decay (ARC-WORLD-062)](ledger/items.md#item-decay-arc-world-062) | [Items and inventory](ledger/items.md) | ID1–ID9 |
| <a id="multiplayer-arc-res-072"></a>[Multiplayer (ARC-RES-072)](ledger/multiplayer.md#multiplayer-arc-res-072) | [Multiplayer](ledger/multiplayer.md) | NT1–NT16 |
| <a id="template-sector-scripts-arc-res-073"></a>[Template sector scripts (ARC-RES-073)](ledger/scripts.md#template-sector-scripts-arc-res-073) | [Scripts and events](ledger/scripts.md) | PG1–PG10 |
| <a id="turn-based-host-arc-combat-020"></a>[Turn-based host (ARC-COMBAT-020)](ledger/combat.md#turn-based-host-arc-combat-020) | [Combat](ledger/combat.md) | CT1–CT6 |
| <a id="projectiles-in-flight-arc-combat-016"></a>[Projectiles in flight (ARC-COMBAT-016)](ledger/combat.md#projectiles-in-flight-arc-combat-016) | [Combat](ledger/combat.md) | PF1–PF14 |
| <a id="save-list-arc-ui-010"></a>[Save list (ARC-UI-010)](ledger/ui-audio.md#save-list-arc-ui-010) | [Interface windows and audio](ledger/ui-audio.md) | SL1–SL8 |
| <a id="npc-gold-and-transfers-arc-world-071"></a>[NPC gold and transfers (ARC-WORLD-071)](ledger/items.md#npc-gold-and-transfers-arc-world-071) | [Items and inventory](ledger/items.md) | NT1–NT4 |
| <a id="made-item-complexity-arc-world-083"></a>[Made item complexity (ARC-WORLD-083)](ledger/items.md#made-item-complexity-arc-world-083) | [Items and inventory](ledger/items.md) | MC1 |
| <a id="weight-and-encumbrance-arc-world-085"></a>[Weight and encumbrance (ARC-WORLD-085)](ledger/items.md#weight-and-encumbrance-arc-world-085) | [Items and inventory](ledger/items.md) | WE1–WE9 |
| <a id="barter-arc-ui-050"></a>[Barter (ARC-UI-050)](ledger/items.md#barter-arc-ui-050) | [Items and inventory](ledger/items.md) | BT1–BT10 |
| <a id="merchant-stock-arc-world-090"></a>[Merchant stock (ARC-WORLD-090)](ledger/items.md#merchant-stock-arc-world-090) | [Items and inventory](ledger/items.md) | BT11 |
| <a id="merchant-restock-arc-world-093"></a>[Merchant restock (ARC-WORLD-093)](ledger/items.md#merchant-restock-arc-world-093) | [Items and inventory](ledger/items.md) | RK1–RK9 |
| <a id="container-loot-window-arc-world-101"></a>[Container loot window (ARC-WORLD-101)](ledger/items.md#container-loot-window-arc-world-101) | [Items and inventory](ledger/items.md) | LW1–LW4 |
| <a id="junk-piles-arc-world-063"></a>[Junk piles (ARC-WORLD-063)](ledger/items.md#junk-piles-arc-world-063) | [Items and inventory](ledger/items.md) | JP1–JP8 |
| <a id="body-armour-art-arc-world-112"></a>[Body armour art (ARC-WORLD-112)](ledger/items.md#body-armour-art-arc-world-112) | [Items and inventory](ledger/items.md) | BA1–BA13 |
| <a id="weapon-art-arc-render-037"></a>[Weapon art (ARC-RENDER-037)](ledger/items.md#weapon-art-arc-render-037) | [Items and inventory](ledger/items.md) | WA1–WA10 |
| <a id="keys-on-the-heros-ring-arc-world-123"></a>[Keys on the hero's ring (ARC-WORLD-123)](ledger/items.md#keys-on-the-heros-ring-arc-world-123) | [Items and inventory](ledger/items.md) | KY1–KY5 |
| <a id="item-aiming-and-use-with-a-target-arc-res-113"></a>[Item aiming and use with a target (ARC-RES-113)](ledger/items.md#item-aiming-and-use-with-a-target-arc-res-113) | [Items and inventory](ledger/items.md) | IA1–IA16 |
| <a id="partial-rows-by-risk-arc-res-1104"></a>[Partial rows by risk (ARC-RES-1104)](ledger/items.md#partial-rows-by-risk-arc-res-1104) | [Items and inventory](ledger/items.md) | VP1–VP17, VPG1–VPG3 |
| <a id="partial-rows-by-risk-items-slice-2-arc-res-1104"></a>[Partial rows by risk, items slice 2 (ARC-RES-1104)](ledger/items.md#partial-rows-by-risk-items-slice-2-arc-res-1104) | [Items and inventory](ledger/items.md) | VP18–VP83, VPG4–VPG7 |
| <a id="main-menu-arc-ui-011"></a>[Main menu (ARC-UI-011)](ledger/ui-audio.md#main-menu-arc-ui-011) | [Interface windows and audio](ledger/ui-audio.md) | MM1–MM7 |
| <a id="hero-death-arc-ui-026"></a>[Hero death (ARC-UI-026)](ledger/ui-audio.md#hero-death-arc-ui-026) | [Interface windows and audio](ledger/ui-audio.md) | PD1–PD9 |
| <a id="companion-walks-through-critters-arc-world-075"></a>[Companion walks through critters (ARC-WORLD-075)](ledger/world.md#companion-walks-through-critters-arc-world-075) | [World, maps and movement](ledger/world.md) | LR10–LR11 |
| <a id="thrown-weapons-arc-combat-017"></a>[Thrown weapons (ARC-COMBAT-017)](ledger/combat.md#thrown-weapons-arc-combat-017) | [Combat](ledger/combat.md) | TW1–TW7 |
| <a id="second-projectile-and-scatter-arc-combat-018"></a>[Second projectile and scatter (ARC-COMBAT-018)](ledger/combat.md#second-projectile-and-scatter-arc-combat-018) | [Combat](ledger/combat.md) | PS1–PS6 |
| <a id="boomerangs-arc-combat-019"></a>[Boomerangs (ARC-COMBAT-019)](ledger/combat.md#boomerangs-arc-combat-019) | [Combat](ledger/combat.md) | BR1–BR7 |
| <a id="hero-knockdown-arc-combat-021"></a>[Hero knockdown (ARC-COMBAT-021)](ledger/combat.md#hero-knockdown-arc-combat-021) | [Combat](ledger/combat.md) | UC1–UC5 |
| <a id="right-release-arc-combat-022"></a>[Right release (ARC-COMBAT-022)](ledger/combat.md#right-release-arc-combat-022) | [Combat](ledger/combat.md) | RR1–RR5 |
| <a id="pool-of-blood-arc-render-041"></a>[Pool of blood (ARC-RENDER-041)](ledger/combat.md#pool-of-blood-arc-render-041) | [Combat](ledger/combat.md) | BP1–BP9 |
| <a id="dying-animation-arc-render-040"></a>[Dying animation (ARC-RENDER-040)](ledger/combat.md#dying-animation-arc-render-040) | [Combat](ledger/combat.md) | DA1–DA6; R5781-1 in [ARC-COMBAT-5781](ledger/ARC-COMBAT-5781.md); R6321-1 in [ARC-COMBAT-6321](ledger/ARC-COMBAT-6321.md); R6345-1, R6345-2 in [ARC-COMBAT-6345](ledger/ARC-COMBAT-6345.md) |
| <a id="poison-sources-arc-res-1329"></a>[Poison sources (ARC-RES-1329)](ledger/combat.md#poison-sources-arc-res-1329) | [Combat](ledger/combat.md) | PZ1–PZ10 |
| <a id="inventory-window-arc-ui-015"></a>[Inventory window (ARC-UI-015)](ledger/ui-audio.md#inventory-window-arc-ui-015) | [Interface windows and audio](ledger/ui-audio.md) | IW1–IW9 |
| <a id="inventory-grid-arc-ui-019"></a>[Inventory grid (ARC-UI-019)](ledger/ui-audio.md#inventory-grid-arc-ui-019) | [Interface windows and audio](ledger/ui-audio.md) | IW10–IW15, IWA1 |
| <a id="inventory-drop-and-use-arc-ui-025"></a>[Inventory drop and use (ARC-UI-025)](ledger/ui-audio.md#inventory-drop-and-use-arc-ui-025) | [Interface windows and audio](ledger/ui-audio.md) | IW16–IW19 |
| <a id="quantity-window-arc-ui-029"></a>[Quantity window (ARC-UI-029)](ledger/ui-audio.md#quantity-window-arc-ui-029) | [Interface windows and audio](ledger/ui-audio.md) | QW1–QW6 |
| <a id="hero-gold-pile-in-the-grid-arc-ui-090"></a>[Hero gold pile in the grid (ARC-UI-090)](ledger/ui-audio.md#hero-gold-pile-in-the-grid-arc-ui-090) | [Interface windows and audio](ledger/ui-audio.md) | HG1–HG3 |
| <a id="combat-hud-arc-ui-017"></a>[Combat HUD (ARC-UI-017)](ledger/ui-audio.md#combat-hud-arc-ui-017) | [Interface windows and audio](ledger/ui-audio.md) | CH1–CH12 |
| <a id="message-log-arc-ui-023"></a>[Message log (ARC-UI-023)](ledger/ui-audio.md#message-log-arc-ui-023) | [Interface windows and audio](ledger/ui-audio.md) | ML1–ML8 |
| <a id="npc-ai-turn-based-host-arc-world-095"></a>[NPC AI turn-based host (ARC-WORLD-095)](ledger/npc-ai.md#npc-ai-turn-based-host-arc-world-095) | [NPC AI](ledger/npc-ai.md) | TH1–TH6 |
| <a id="npc-ai-turn-based-host-tail-arc-world-099"></a>[NPC AI turn-based host tail (ARC-WORLD-099)](ledger/npc-ai.md#npc-ai-turn-based-host-tail-arc-world-099) | [NPC AI](ledger/npc-ai.md) | TH7–TH10 |
| <a id="npc-ai-casting-host-arc-world-102"></a>[NPC AI casting host (ARC-WORLD-102)](ledger/npc-ai.md#npc-ai-casting-host-arc-world-102) | [NPC AI](ledger/npc-ai.md) | AC1–AC4 |
| <a id="ai-cast-pass-arc-magic-1835"></a>[AI cast pass (ARC-MAGIC-1835)](ledger/npc-ai.md#ai-cast-pass-arc-magic-1835) | [NPC AI](ledger/npc-ai.md) | AP1–AP7 |
| <a id="npc-ai-queued-cast-arc-world-104"></a>[NPC AI queued cast (ARC-WORLD-104)](ledger/npc-ai.md#npc-ai-queued-cast-arc-world-104) | [NPC AI](ledger/npc-ai.md) | AC5–AC7 |
| <a id="npc-ai-spell-missile-arc-world-105"></a>[NPC AI spell missile (ARC-WORLD-105)](ledger/npc-ai.md#npc-ai-spell-missile-arc-world-105) | [NPC AI](ledger/npc-ai.md) | AC8 |
| <a id="npc-ai-skill-goals-host-arc-world-109"></a>[NPC AI skill goals host (ARC-WORLD-109)](ledger/npc-ai.md#npc-ai-skill-goals-host-arc-world-109) | [NPC AI](ledger/npc-ai.md) | AK1–AK3 |
| <a id="npc-ai-throw-host-arc-world-113"></a>[NPC AI throw host (ARC-WORLD-113)](ledger/npc-ai.md#npc-ai-throw-host-arc-world-113) | [NPC AI](ledger/npc-ai.md) | TA1–TA2 |
| <a id="npc-ai-item-use-arc-world-108"></a>[NPC AI item use (ARC-WORLD-108)](ledger/npc-ai.md#npc-ai-item-use-arc-world-108) | [NPC AI](ledger/npc-ai.md) | NU1–NU4 |
| <a id="npc-ai-heal-skill-tool-arc-world-116"></a>[NPC AI heal skill tool (ARC-WORLD-116)](ledger/npc-ai.md#npc-ai-heal-skill-tool-arc-world-116) | [NPC AI](ledger/npc-ai.md) | HI1–HI2 |
| <a id="npc-waypoints-and-standpoints-arc-dev-117"></a>[NPC waypoints and standpoints (ARC-DEV-117)](ledger/npc-ai.md#npc-waypoints-and-standpoints-arc-dev-117) | [NPC AI](ledger/npc-ai.md) | WS1–WS12 |
| <a id="trap-state-arc-world-076"></a>[Trap state (ARC-WORLD-076)](ledger/technology.md#trap-state-arc-world-076) | [Technology](ledger/technology.md) | TT1–TT10 |
| <a id="generators-encounter-creatures-and-body-decay-arc-res-1103"></a>[Generators, encounter creatures and body decay (ARC-RES-1103)](ledger/npc-ai.md#generators-encounter-creatures-and-body-decay-arc-res-1103) | [NPC AI](ledger/npc-ai.md) | PO1–PO12 |
| <a id="partial-rows-by-risk-ai-slice-1-arc-res-1104"></a>[Partial rows by risk, AI slice 1 (ARC-RES-1104)](ledger/npc-ai.md#partial-rows-by-risk-ai-slice-1-arc-res-1104) | [NPC AI](ledger/npc-ai.md) | VA1–VA21, VAG1–VAG6 |
| <a id="partial-rows-by-risk-ai-slice-2-arc-res-1104"></a>[Partial rows by risk, AI slice 2 (ARC-RES-1104)](ledger/npc-ai.md#partial-rows-by-risk-ai-slice-2-arc-res-1104) | [NPC AI](ledger/npc-ai.md) | VB1-1–VB4-20, VBG1–VBG18 |
| <a id="partial-rows-by-risk-goals-and-time-slice-1-arc-res-5387"></a>[Partial rows by risk, goals and time slice 1 (ARC-RES-5387)](ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-1-arc-res-5387) | [NPC AI](ledger/npc-ai.md) | VG1–VG18, VGG1–VGG3 |
| <a id="partial-rows-by-risk-goals-and-time-slice-2-arc-res-5396"></a>[Partial rows by risk, goals and time slice 2 (ARC-RES-5396)](ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-2-arc-res-5396) | [NPC AI](ledger/npc-ai.md) | VH1–VH17, VHG1, VHG2 |
| <a id="partial-rows-by-risk-goals-and-time-slice-3-arc-res-5399"></a>[Partial rows by risk, goals and time slice 3 (ARC-RES-5399)](ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-3-arc-res-5399) | [NPC AI](ledger/npc-ai.md) | VI1–VI20, VIG1–VIG3 |
| <a id="partial-rows-by-risk-goals-and-time-slice-4-arc-res-5425"></a>[Partial rows by risk, goals and time slice 4 (ARC-RES-5425)](ledger/npc-ai.md#partial-rows-by-risk-goals-and-time-slice-4-arc-res-5425) | [NPC AI](ledger/npc-ai.md) | VJ1–VJ9, VJG1, VJG2 |
| <a id="partial-rows-by-risk-combat-slice-1-arc-res-1104"></a>[Partial rows by risk, combat slice 1 (ARC-RES-1104)](ledger/combat.md#partial-rows-by-risk-combat-slice-1-arc-res-1104) | [Combat](ledger/combat.md) | VC1–VC16, VCG1–VCG4 |
| <a id="spot-trap-roll-arc-magic-057"></a>[Spot trap roll (ARC-MAGIC-057)](ledger/technology.md#spot-trap-roll-arc-magic-057) | [Technology](ledger/technology.md) | SP1–SP3 |
| <a id="trap-effects-arc-world-107"></a>[Trap effects (ARC-WORLD-107)](ledger/technology.md#trap-effects-arc-world-107) | [Technology](ledger/technology.md) | TT11–TT16 |
| <a id="technology-item-scripts-and-generic-item-flags-arc-res-112"></a>[Technology item scripts and generic item flags (ARC-RES-112)](ledger/technology.md#technology-item-scripts-and-generic-item-flags-arc-res-112) | [Technology](ledger/technology.md) | TI1–TI10 |
| <a id="aptitude-and-expertise-consumers-arc-res-114"></a>[Aptitude and expertise consumers (ARC-RES-114)](ledger/technology.md#aptitude-and-expertise-consumers-arc-res-114) | [Technology](ledger/technology.md) | XA1–XA10 |
| <a id="pick-pocket-arc-skills-010"></a>[Pick pocket (ARC-SKILLS-010)](ledger/skills.md#pick-pocket-arc-skills-010) | [Skills](ledger/skills.md) | PP1–PP11 |
| <a id="npc-firearms-level-arc-world-106"></a>[NPC firearms level (ARC-WORLD-106)](ledger/skills.md#npc-firearms-level-arc-world-106) | [Skills](ledger/skills.md) | NF1 |
| <a id="inventory-window-art-arc-ui-051"></a>[Inventory window art (ARC-UI-051)](ledger/ui-audio.md#inventory-window-art-arc-ui-051) | [Interface windows and audio](ledger/ui-audio.md) | IW20–IW25 |
| <a id="loot-window-art-arc-ui-052"></a>[Loot window art (ARC-UI-052)](ledger/ui-audio.md#loot-window-art-arc-ui-052) | [Interface windows and audio](ledger/ui-audio.md) | IW26–IW32 |
| <a id="round-view-arc-ui-054"></a>[Round view (ARC-UI-054)](ledger/ui-audio.md#round-view-arc-ui-054) | [Interface windows and audio](ledger/ui-audio.md) | IW33–IW34 |
| <a id="steal-window-arc-ui-065"></a>[Steal window (ARC-UI-065)](ledger/ui-audio.md#steal-window-arc-ui-065) | [Interface windows and audio](ledger/ui-audio.md) | IW35–IW36 |
| <a id="barter-window-art-arc-ui-064"></a>[Barter window art (ARC-UI-064)](ledger/ui-audio.md#barter-window-art-arc-ui-064) | [Interface windows and audio](ledger/ui-audio.md) | BW1–BW5 |
| <a id="cursor-art-arc-ui-056"></a>[Cursor art (ARC-UI-056)](ledger/ui-audio.md#cursor-art-arc-ui-056) | [Interface windows and audio](ledger/ui-audio.md) | CU1–CU6, CUA1 |
| <a id="hovered-object-arc-ui-057"></a>[Hovered object (ARC-UI-057)](ledger/ui-audio.md#hovered-object-arc-ui-057) | [Interface windows and audio](ledger/ui-audio.md) | OH1–OH9 |
| <a id="menu-window-art-arc-ui-058"></a>[Menu window art (ARC-UI-058)](ledger/ui-audio.md#menu-window-art-arc-ui-058) | [Interface windows and audio](ledger/ui-audio.md) | MW1–MW34 |
| <a id="generated-player-phrases-arc-script-043"></a>[Generated Player phrases (ARC-SCRIPT-043)](ledger/social.md#generated-player-phrases-arc-script-043) | [Reaction, reputation and companions](ledger/social.md) | GP1–GP7 |
| <a id="trainer-reply-arc-script-1150"></a>[Trainer reply (ARC-SCRIPT-1150)](ledger/social.md#trainer-reply-arc-script-1150) | [Reaction, reputation and companions](ledger/social.md) | DTR1–DTR9 |
| <a id="rumor-reply-arc-script-1304"></a>[Rumor reply (ARC-SCRIPT-1304)](ledger/social.md#rumor-reply-arc-script-1304) | [Reaction, reputation and companions](ledger/social.md) | RMR1–RMR9 |
| <a id="story-reply-arc-script-1321"></a>[Story reply (ARC-SCRIPT-1321)](ledger/social.md#story-reply-arc-script-1321) | [Reaction, reputation and companions](ledger/social.md) | STY1–STY4 |
| <a id="healer-reply-arc-script-1732"></a>[Healer reply (ARC-SCRIPT-1732)](ledger/social.md#healer-reply-arc-script-1732) | [Reaction, reputation and companions](ledger/social.md) | HLR1–HLR12 |
| <a id="insult-line-arc-script-1505"></a>[Insult line (ARC-SCRIPT-1505)](ledger/social.md#insult-line-arc-script-1505) | [Reaction, reputation and companions](ledger/social.md) | INS1–INS6 |
| <a id="directions-replies-arc-script-1533"></a>[Directions replies (ARC-SCRIPT-1533)](ledger/social.md#directions-replies-arc-script-1533) | [Reaction, reputation and companions](ledger/social.md) | DIR1–DIR9 |
| <a id="quest-state-reply-arc-script-1532"></a>[Quest-state reply (ARC-SCRIPT-1532)](ledger/social.md#quest-state-reply-arc-script-1532) | [Reaction, reputation and companions](ledger/social.md) | DQR1–DQR5 |
| <a id="unchosen-pre-made-heroes-arc-world-114"></a>[Unchosen pre-made heroes (ARC-WORLD-114)](ledger/scripts.md#unchosen-pre-made-heroes-arc-world-114) | [Scripts and events](ledger/scripts.md) | PM1–PM3 |
| <a id="script-triggers-arc-script-047"></a>[Script triggers (ARC-SCRIPT-047)](ledger/scripts.md#script-triggers-arc-script-047) | [Scripts and events](ledger/scripts.md) | TG1–TG11 |
| <a id="heartbeat-world-questions-arc-script-049"></a>[Heartbeat world questions (ARC-SCRIPT-049)](ledger/scripts.md#heartbeat-world-questions-arc-script-049) | [Scripts and events](ledger/scripts.md) | HW1–HW4 |
| <a id="talk-commands-arc-script-050"></a>[Talk commands (ARC-SCRIPT-050)](ledger/scripts.md#talk-commands-arc-script-050) | [Scripts and events](ledger/scripts.md) | FL1–FL9, GA1–GA3, ML1 |
| <a id="tile-script-actors-arc-script-052"></a>[Tile-script actors (ARC-SCRIPT-052)](ledger/scripts.md#tile-script-actors-arc-script-052) | [Scripts and events](ledger/scripts.md) | TD1–TD3 |
| <a id="script-stores-arc-dev-100"></a>[Script stores (ARC-DEV-100)](ledger/scripts.md#script-stores-arc-dev-100) | [Scripts and events](ledger/scripts.md) | GV1–GV4 |
| <a id="virgils-line-on-the-first-entry-into-shrouded-hills-arc-script-4142"></a>[Virgil's line on the first entry into Shrouded Hills (ARC-SCRIPT-4142)](ledger/scripts.md#virgils-line-on-the-first-entry-into-shrouded-hills-arc-script-4142) | [Scripts and events](ledger/scripts.md) | FVL1–FVL5 |
| <a id="doc-roberts-after-the-shrouded-hills-bank-robbery-arc-script-4165"></a>[Doc Roberts after the Shrouded Hills bank robbery (ARC-SCRIPT-4165)](ledger/scripts.md#doc-roberts-after-the-shrouded-hills-bank-robbery-arc-script-4165) | [Scripts and events](ledger/scripts.md) | DOC1–DOC6 |
| <a id="script-call-site-census-arc-res-4148"></a>[Script call-site census (ARC-RES-4148)](ledger/scripts.md#script-call-site-census-arc-res-4148) | [Scripts and events](ledger/scripts.md) | SC1–SC35 |
| <a id="script-stats-arc-dev-157"></a>[Script stats (ARC-DEV-157)](ledger/scripts.md#script-stats-arc-dev-157) | [Scripts and events](ledger/scripts.md) | GS1–GS4 |
| <a id="script-reactions-and-start-map-areas-arc-dev-178"></a>[Script reactions and start-map areas (ARC-DEV-178)](ledger/scripts.md#script-reactions-and-start-map-areas-arc-dev-178) | [Scripts and events](ledger/scripts.md) | GR1, GR2, GA4 |
| <a id="town-map-unfog-arc-dev-205"></a>[Town-map unfog (ARC-DEV-205)](ledger/scripts.md#town-map-unfog-arc-dev-205) | [Scripts and events](ledger/scripts.md) | UF1–UF4 |
| <a id="dialog-script-stores-arc-dev-152"></a>[Dialog script stores (ARC-DEV-152)](ledger/scripts.md#dialog-script-stores-arc-dev-152) | [Scripts and events](ledger/scripts.md) | DG1–DG4 |
| <a id="dialog-reply-gates-and-rumor-conditions-arc-dev-171"></a>[Dialog reply gates and rumor conditions (ARC-DEV-171)](ledger/scripts.md#dialog-reply-gates-and-rumor-conditions-arc-dev-171) | [Scripts and events](ledger/scripts.md) | IQ1, RU1–RU4 |
| <a id="dialog-condition-and-action-codes-arc-res-092"></a>[Dialog condition and action codes (ARC-RES-092)](ledger/scripts.md#dialog-condition-and-action-codes-arc-res-092) | [Scripts and events](ledger/scripts.md) | DCC1–DCC11, DAC1–DAC12, DCX1 |
| <a id="dialog-quest-log-conditions-arc-dev-180"></a>[Dialog quest log conditions (ARC-DEV-180)](ledger/scripts.md#dialog-quest-log-conditions-arc-dev-180) | [Scripts and events](ledger/scripts.md) | QL1–QL5 |
| <a id="dialog-combat-action-arc-dev-190"></a>[Dialog combat action (ARC-DEV-190)](ledger/scripts.md#dialog-combat-action-arc-dev-190) | [Scripts and events](ledger/scripts.md) | CA1–CA5 |
| <a id="dialog-story-state-and-area-codes-arc-dev-191"></a>[Dialog story state and area codes (ARC-DEV-191)](ledger/scripts.md#dialog-story-state-and-area-codes-arc-dev-191) | [Scripts and events](ledger/scripts.md) | SV1–SV6 |
| <a id="dialog-pc-stat-conditions-arc-dev-192"></a>[Dialog PC stat conditions (ARC-DEV-192)](ledger/scripts.md#dialog-pc-stat-conditions-arc-dev-192) | [Scripts and events](ledger/scripts.md) | PQ1–PQ5 |
| <a id="dialog-hostile-check-after-a-reply-arc-dev-193"></a>[Dialog hostile check after a reply (ARC-DEV-193)](ledger/scripts.md#dialog-hostile-check-after-a-reply-arc-dev-193) | [Scripts and events](ledger/scripts.md) | HR1–HR4 |
| <a id="dialog-item-conditions-arc-dev-194"></a>[Dialog item conditions (ARC-DEV-194)](ledger/scripts.md#dialog-item-conditions-arc-dev-194) | [Scripts and events](ledger/scripts.md) | IH1–IH4 |
| <a id="dialog-item-hand-over-arc-dev-199"></a>[Dialog item hand-over (ARC-DEV-199)](ledger/scripts.md#dialog-item-hand-over-arc-dev-199) | [Scripts and events](ledger/scripts.md) | TK1–TK4 |
| <a id="dialog-companion-state-and-actions-arc-dev-195"></a>[Dialog companion state and actions (ARC-DEV-195)](ledger/scripts.md#dialog-companion-state-and-actions-arc-dev-195) | [Scripts and events](ledger/scripts.md) | CF1–CF7 |
| <a id="dialog-npc-counters-arc-dev-196"></a>[Dialog NPC counters (ARC-DEV-196)](ledger/scripts.md#dialog-npc-counters-arc-dev-196) | [Scripts and events](ledger/scripts.md) | KC1–KC4 |
| <a id="dialog-spell-college-rank-arc-dev-197"></a>[Dialog spell college rank (ARC-DEV-197)](ledger/scripts.md#dialog-spell-college-rank-arc-dev-197) | [Scripts and events](ledger/scripts.md) | CK1–CK3 |
| <a id="dialog-follower-name-and-kill-arc-dev-227"></a>[Dialog follower name and kill (ARC-DEV-227)](ledger/scripts.md#dialog-follower-name-and-kill-arc-dev-227) | [Scripts and events](ledger/scripts.md) | PN1–PN5 |
| <a id="dialog-window-actions-arc-dev-229"></a>[Dialog window actions (ARC-DEV-229)](ledger/scripts.md#dialog-window-actions-arc-dev-229) | [Scripts and events](ledger/scripts.md) | WN1–WN4 |
| <a id="dialog-newspaper-queue-and-npc-origin-arc-dev-230"></a>[Dialog newspaper queue and NPC origin (ARC-DEV-230)](ledger/scripts.md#dialog-newspaper-queue-and-npc-origin-arc-dev-230) | [Scripts and events](ledger/scripts.md) | NQ1–NQ8 |
| <a id="event-run-dialog-actions-arc-script-3916"></a>[Event-run dialog actions (ARC-SCRIPT-3916)](ledger/scripts.md#event-run-dialog-actions-no-installed-run-reaches-a-talk-arc-script-3916) | [Scripts and events](ledger/scripts.md) | TZ70–TZ75 |
| <a id="combat-point-destroy-arc-script-3963"></a>[Combat-point destroy of an NPC attachee (ARC-SCRIPT-3963)](ledger/scripts.md#combat-point-destroy-of-an-npc-attachee-no-installed-script-reaches-it-arc-script-3963) | [Scripts and events](ledger/scripts.md) | TZ84–TZ85 |
| <a id="destroy-points-in-a-parent-run-arc-script-3918"></a>[Destroy points inside a parent run (ARC-SCRIPT-3918)](ledger/scripts.md#destroy-points-inside-a-parent-run-no-installed-one-is-left-unapplied-arc-script-3918) | [Scripts and events](ledger/scripts.md) | TZ90–TZ91 |
| <a id="scenery-use-slot-emptied-arc-script-3990"></a>[Scenery use slot emptied during the walk (ARC-SCRIPT-3990)](ledger/scripts.md#scenery-use-slot-emptied-during-the-walk-no-installed-script-reaches-it-arc-script-3990) | [Scripts and events](ledger/scripts.md) | TZ88–TZ89 |
| <a id="unanswered-script-questions-arc-script-4058"></a>[Unanswered script questions (ARC-SCRIPT-4058)](ledger/scripts.md#a-question-the-host-cannot-answer-fails-its-line-arc-script-4058) | [Scripts and events](ledger/scripts.md) | UQ1–UQ5 |
| <a id="line-loop-tails-arc-script-4063"></a>[Line-loop tails (ARC-SCRIPT-4063, ARC-SCRIPT-4083)](ledger/scripts.md#the-tails-of-the-per-line-failure-loop-for-as-a-false-action-the-budget-end-arc-script-4063-arc-script-4083) | [Scripts and events](ledger/scripts.md) | LLT1–LLT5 |
| <a id="damaged-dialog-operations-arc-script-5413"></a>[Damaged dialog operations (ARC-SCRIPT-5413)](ledger/scripts.md#damaged-dialog-operations-arc-script-5413) | [Scripts and events](ledger/scripts.md) | DSC1–DSC7 |
| <a id="operations-behind-a-final-line-arc-script-5411"></a>[Operations behind a final line (ARC-SCRIPT-5411)](ledger/scripts.md#operations-behind-a-final-line-arc-script-5411) | [Scripts and events](ledger/scripts.md) | FLT1–FLT3 |
| <a id="animated-scenery-arc-render-035"></a>[Animated scenery (ARC-RENDER-035)](ledger/world.md#animated-scenery-arc-render-035) | [World, maps and movement](ledger/world.md) | AS1–AS7 |
| <a id="followers-across-maps-arc-res-076"></a>[Followers across maps (ARC-RES-076)](ledger/social.md#followers-across-maps-arc-res-076) | [Reaction, reputation and companions](ledger/social.md) | FM1–FM14 |
| <a id="npc-recognition-arc-dev-172"></a>[NPC recognition in the hover name (ARC-DEV-172)](ledger/social.md#npc-recognition-in-the-hover-name-arc-dev-172) | [Reaction, reputation and companions](ledger/social.md) | NR1–NR3 |
| <a id="refused-join-arc-script-4639"></a>[Refused join (ARC-SCRIPT-4639)](ledger/social.md#refused-join-arc-script-4639) | [Reaction, reputation and companions](ledger/social.md) | RF1–RF3 |
| <a id="prototype-extraction-arc-res-085"></a>[Prototype extraction (ARC-RES-085)](ledger/data.md#prototype-extraction-arc-res-085) | [Data and loading](ledger/data.md) | PX1–PX6 |
| <a id="sector-cache-arc-dev-102"></a>[Sector cache (ARC-DEV-102)](ledger/world.md#sector-cache-arc-dev-102) | [World, maps and movement](ledger/world.md) | CX1–CX6 |
| <a id="sector-fold-arc-dev-104"></a>[Sector fold (ARC-DEV-104)](ledger/world.md#sector-fold-arc-dev-104) | [World, maps and movement](ledger/world.md) | CX7–CX9 |
| <a id="sector-eviction-history-arc-dev-106"></a>[Sector eviction history (ARC-DEV-106)](ledger/world.md#sector-eviction-history-arc-dev-106) | [World, maps and movement](ledger/world.md) | CX10, CX11 |
| <a id="same-tile-draw-order-arc-dev-173"></a>[Same-tile draw order (ARC-DEV-173)](ledger/world.md#same-tile-draw-order-arc-dev-173) | [World, maps and movement](ledger/world.md) | SO1–SO3 |
| <a id="sleep-wait-and-beds-arc-res-1102"></a>[Sleep, wait and beds (ARC-RES-1102)](ledger/world.md#sleep-wait-and-beds-arc-res-1102) | [World, maps and movement](ledger/world.md) | SWB1–SWB22 |
| <a id="npc-walks-through-doors-arc-ai-4169"></a>[NPC walks through doors (ARC-AI-4169)](ledger/world.md#npc-walks-through-doors-arc-ai-4169) | [World, maps and movement](ledger/world.md) | DN1–DN3 |
| <a id="world-map-window-arc-ui-073"></a>[World map window (ARC-UI-073)](ledger/ui-audio.md#world-map-window-arc-ui-073) | [Interface windows and audio](ledger/ui-audio.md) | WM1–WM139 |
| <a id="right-button-in-the-game-view-arc-res-1109"></a>[Right button in the game view (ARC-RES-1109)](ledger/ui-audio.md#right-button-in-the-game-view-arc-res-1109) | [Interface windows and audio](ledger/ui-audio.md) | RB1–RB5 |
| <a id="screen-size-and-layout-arc-res-093"></a>[Screen size and layout (ARC-RES-093)](ledger/ui-audio.md#screen-size-and-layout-arc-res-093) | [Interface windows and audio](ledger/ui-audio.md) | SZ1–SZ14 |
| <a id="function-audit-wave-3-groups-g-and-i-arc-res-121"></a>[Function audit wave 3, groups G and I (ARC-RES-121)](ledger/census-triage-gi.md#function-audit-wave-3-groups-g-and-i-arc-res-121) | [Function audit, groups G and I](ledger/census-triage-gi.md) | 1,042 functions: 1,011 not relevant, 18 not implemented, 13 implemented (registry rows since ARC-DEV-389); GI-1..GI-9 |
| <a id="function-triage-of-the-exe-band-0x55-0x59-arc-res-120"></a>[Function triage of the exe band 0x55-0x59 (ARC-RES-120)](ledger/census-triage-h2.md#function-triage-of-the-exe-band-0x55-0x59-arc-res-120) | [Function triage, slice H2](ledger/census-triage-h2.md) | 1,143 added: 41 implemented, 152 not implemented, 950 not relevant |
| <a id="function-triage-of-the-exe-bands-0x46-0x49-and-0x4a-arc-res-110"></a>[Function triage of the exe bands 0x46, 0x49 and 0x4A (ARC-RES-110)](ledger/census-triage-d.md#function-triage-of-the-exe-bands-0x46-0x49-and-0x4a-arc-res-110) | [Function triage, slice D](ledger/census-triage-d.md) | FT1–FT9 |
| <a id="function-audit-0x4b0000-0x4cffff-arc-res-109"></a>[Function audit of 0x4B0000–0x4CFFFF (ARC-RES-109)](ledger/function-audit-4b-4c.md) | [Function audit, slice E of V1](ledger/function-audit-4b-4c.md) | one state per function start, 12 rows marked |
| <a id="function-triage-of-the-exe-bands-0x50-to-0x54-arc-res-119"></a>[Function triage of the exe bands 0x50 to 0x54 (ARC-RES-119)](ledger/census-triage-h1.md#function-triage-of-the-exe-bands-0x50-to-0x54-arc-res-119) | [Function triage, slice H1](ledger/census-triage-h1.md) | FH1–FH15 |
| <a id="executable-triage-0x44-0x45-arc-res-108"></a>[Executable triage 0x44-0x45 (ARC-RES-108)](ledger/census-triage-0x44-0x45.md) | [Executable triage](ledger/census-triage-0x44-0x45.md) | 389 added: 95 implemented, 68 not implemented, 226 not relevant |
| <a id="function-triage-of-0x420000-0x43ffff-arc-res-118"></a>[Function triage of 0x420000-0x43FFFF (ARC-RES-118)](ledger/census-triage-b.md#function-triage-of-0x420000-0x43ffff-arc-res-118) | [Function triage, slice B](ledger/census-triage-b.md) | 364 added: 39 implemented, 169 not implemented, 156 not relevant |
| <a id="executable-triage-of-0x40-0x41-arc-res-117"></a>[Executable triage of 0x40-0x41 (ARC-RES-117)](ledger/census-triage-a.md#executable-triage-of-0x40-0x41-arc-res-117) | [Executable triage, slice A](ledger/census-triage-a.md) | 402 added: 37 implemented, 68 not implemented, 297 not relevant |
| <a id="light-scheme-of-an-old-version-sector-arc-render-4653"></a>[Light scheme of an old-version sector (ARC-RENDER-4653)](ledger/world.md#light-scheme-of-an-old-version-sector-arc-render-4653) | [World, maps and movement](ledger/world.md) | OLS1–OLS3 |
| <a id="pixel-offsets-of-a-walking-npc-arc-render-5144"></a>[Pixel offsets of a walking NPC (ARC-RENDER-5144)](ledger/world.md#pixel-offsets-of-a-walking-npc-arc-render-5144) | [World, maps and movement](ledger/world.md) | WO1–WO10 |
| <a id="walking-pace-by-speed-arc-world-5458"></a>[Walking pace by Speed (ARC-WORLD-5458)](ledger/world.md#walking-pace-by-speed-arc-world-5458) | [World, maps and movement](ledger/world.md) | WP1–WP7 |

## Decisions to revisit

These owner decisions or accepted proposals rest on a fact of the earlier reading that the original does not share.
Nothing below is changed by this ledger; each needs the owner's word or its owning slice.

1. **Reputation D1** ([reaction study](npc-reaction-reputation-evidence.md#source-anomalies-and-decisions)):
   the default "source parse" (signed effects get origin = faction = adjustment) is a reconstruction slip. The
   original keeps the written scope, which is the other reading D1 offered; under D8 a reconstruction slip gets
   no switch. **Decided 2026-10-17:** the owner chose the written scope in both settings.
2. **Dodge 5 × level** ([attack resolver](../world/attack-resolver-runtime.md), ARC-COMBAT-001,
   `SkillCheckRules.Effectiveness` of `Skill.Dodge`): implemented from the earlier reading; the original uses 2 × level. Under D8 both
   settings follow the original; ARC-WORLD-023 changed the resolver to 2 × level.
3. **Skills §9.5** ([skills study](skills-evidence.md#9-consequences-for-steamwoven-project-policy-proposals)):
   SK1, SK2, SK4 and SK5 are reconstruction slips, so the Original setting reproduces none of them; SK2's "one point
   per click" becomes a design choice, not a fix. SK8 stays a switch candidate; SK7 is the original's
   code.
4. **Window jump and door "leaving" test** ([locomotion](locomotion-evidence.md#anomalies) LA4/W3/D3,
   [first building](first-building-evidence.md) U4, ARC-WORLD-018 door admission and the research
   probes): the original swaps the tiles. **Settled by ARC-RES-049** ([rows LV1–LV5](ledger/world.md#leaving-a-building-through-a-locked-portal-arc-res-049)):
   the start-map counts do not change, and the step evidence decides these portals as the original
   does. The direction-5 side effect never opens a walking step; it stays a switch candidate only
   where a goal attempt runs without the traversal (using a door directly, not traced).
5. **SCR S2 choices** ([census](scr-census.md#anomalies-for-s1-s)): X7 (quotient, not sum) and X8
   (masked counters) are settled by the original, so neither is an Original-setting option; X10 stays a
   switch candidate. Implemented by ARC-SCRIPT-008 ([dispatcher core](../scripting/scr-dispatcher-runtime.md)):
   X7 and X8 as the original in both modes, X10 and X3 tile as Original switches. X6: the S1 admission refusal of negative gotos (`NegativeGoto`) is stricter than
   the original, which reads −1..−4 as control codes; whether the Original setting admits them is
   open (the census decides whether any data uses them).
6. **Tile script 2498 self-removal** ([Virgil script attachments](virgil-script-attachments.md),
   ARC-RES-037): held only in the earlier reading; in the original the removal does not persist. ARC-SCRIPT-008: it persists in
   Steamwoven (D2 fix) and not in the Original setting (`TileScriptChangesDiscarded`).
7. **Starting hero `*n` / `/n`** ([starting hero](starting-hero-evidence.md), SH-07 and the runtime's
   refusal): the original parses the factor, so backgrounds 5 and 11 double their reaction adjustment.
   **Implemented 2026-10-18 by ARC-WORLD-035** as the recommended option (read the factor as the original does, both
   modes; `/0` refused in both, it would divide by zero), put to the owner, who had not answered by then.
8. **Magic slices** ([magic core](magic-core-evidence.md)): MG1, MG2 (mastery `ceil(cost / 2)` at run
   time) and MG8 are reconstruction slips; O9 and O10 are answered by the reconstruction-change rows.
9. **AI stages** ([AI plan](npc-combat-ai-plan.md)): P1, P2, P3, LM1, LM2, LM13 and LM18 are reconstruction slips
   (P3 with a different reading than the plan expected); P4–P7 are the original's behaviour.
10. **Companion wait timeout** ([companions](companion-follow-evidence.md#open-questions) O3, event
    queue TE8): the timeout is real for leaders without extraordinary charisma.
11. **Auto-level A1 and LM11** ([Virgil auto-level](virgil-auto-level.md#anomalies-s)): no recursion
    in the original; followers rise at PC level 50 as the 1.0.7.4 notes say.

## Second reading

Four second readers re-read 77 decision-bearing rows from the executable without the first
verdicts: magic (MG1–MG12, MG15, MG18, MG19, the reconstruction changes, O9, LM9, LM20), skills (every basic
and tech formula, SK1–SK5, SK8, LM1, LM2, LM11, LM17, auto-level A1–A3, A6), AI and scripts (P1–P4,
P7, LM13, LM18, reputation P1 and A2, the wait timer, X1–X3, X6–X8, X10, TE1) and world (LA1, LA4,
wilderness A1, the clock functions). **Every observed behaviour agrees, and so does every verdict
but one classification**: the clock's day carry on a sum above (not equal to) one day was rated
"Original" by the first reader and "Original bug" by the second; the ledger records it as an
off-by-one bug of the original. Two readers saw single lines of an early draft of this file
through a repository-wide search after forming most of their verdicts; they say so in their
notes. For magic the lines shown were MG1, MG2, MG4, MG8, MG19, O9, LM9 (verdicts already formed)
and LM20 (read from the executable afterwards); for skills SK1–SK8, LM1, LM2, LM11, A1 and LM17
(verdicts already formed). The results did not change.

Read once (first reading only; P5, LM3 and LM4 were re-read by ARC-RES-054): LM10, LM3, LM12, MG13–MG17, MG20, LM5–LM7, LM19, SK6, SK7, auto-level
A4 and A5, LM16, P5, P6, LM4, LM8, reputation A3 (A5 was re-read by ARC-WORLD-044), X4, X5, X9, TE2–TE7, TE9, OQ1–OQ3, the
random facts, LA2, LA3, the window rows, wilderness A3 and A6, the combat fields and inheritance,
the lock hours and the follow rows.

Details the second reading added or sharpened:

- **TE1**: the delay is `seconds × 8000` modulo 2^32, so it wraps above 536,870 s; a zero product
  becomes 1 ms before the × 8, i.e. 8 ms. The separate signed overflow above 2,147,483 s that the
  study lists does not occur.
- **Clock current day/month**: the exchanged getters have no caller and no stored pointer in the
  executable; the bug is dead code.
- **Effect min/max**: `min` and `max` are recognised case-insensitively and then told apart by a
  lowercase second letter, so `MIN` acts as max.
- **SK8**: another use-skill callback (0x428E10) does map the requested flag to a forced success,
  so the drop in 0x42A2A0 looks unintended.
- **Shell and reflection at END**: a run cast before a reflection shield appeared is reflected at
  END (source and target swap) and the reflector pays again.
- **Wilderness A1**: the original also clears each moved light's "modified" mark, which the earlier reading omitted.

## Not checked

- Data questions: wilderness A4/A5, P7's label in `ai_params.mes`, how often shipped scripts reach
  SK1. (`xp_level.mes` entries 50/51 behind A1 are answered by [XP12](ledger/character.md#experience-and-levels-arc-world-030): the table is
  strictly increasing.) (LM15 labels and the LM17 keys
  are answered by the [combat-domain data census](combat-data-census.md): the description header's
  labels match the art, and no shipped `Resist:` uses an LM17 key.)
- Code left for later: wilderness A2 (editor only); locomotion W4 and the frame-time clamp;
  companion C2, C4, C10; how often the loyalty step runs in play (read statically as [OL19](ledger/social.md#companion-orders-and-loyalty-arc-res-064), an observation is still needed); what a teleport does after it is processed (W9; its followers and the destination map are read by [FM1–FM14](ledger/social.md#followers-across-maps-arc-res-076)); poison ticks on a switched-off critter ([TE11](ledger/scripts.md#scripts-event-queue-and-randomness-arc-res-042-arc-res-045-arc-script-007-arc-res-046-arc-world-019)); reputation A6
  and A7; the first-tick marker after a load (OQ2, H1).
