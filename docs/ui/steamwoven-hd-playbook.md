# Steamwoven HD playbook: how the HD epics are worked

Working practice for the HD epics, written 2026-12-06 (ARC-DEV-4194,
[#4194](https://github.com/Simarglok/arcanum-steamwoven/issues/4194)) from the owner's review
thread of 2026-11-25 to 2026-12-04. The rules themselves live in the
[TRD](steamwoven-interface-trd.md); where this page and the TRD differ, the TRD wins and this page
is fixed. This page adds what the TRD does not hold: the map of the epics, the order of work, how a
look is approved, the centring and edge
check, the review checklist and the lessons. Used by the subagents
[`steamwoven-hd`](../../.claude/agents/steamwoven-hd.md) and
[`steamwoven-look-reviewer`](../../.claude/agents/steamwoven-look-reviewer.md).

## The HD epics

| Epic | Scope | Parts |
| --- | --- | --- |
| [#2446](https://github.com/Simarglok/arcanum-steamwoven/issues/2446) Steamwoven interface | The HD option's interface: a 4K kit on the centred 4:3 composition | Window backgrounds #2928 to #2935; buttons, hardware and shadows: sub-epic [#3544](https://github.com/Simarglok/arcanum-steamwoven/issues/3544) (batch trackers #2481, #2482); every window drawn from the kit, install and fallback path: sub-epic [#3545](https://github.com/Simarglok/arcanum-steamwoven/issues/3545); kit checks and image tooling: sub-epic [#3546](https://github.com/Simarglok/arcanum-steamwoven/issues/3546); pictures #3315, #3152 then #2486; fonts #2202, #2203 |
| [#3538](https://github.com/Simarglok/arcanum-steamwoven/issues/3538) World drawing in HD | Relit look, HD terrain, HD town maps of the single-player game | Relit and terrain #2208, #3451, #3452, #3454; town maps #3179, #3180, #3086, #3080. Vormantown (multiplayer module) is #3176 under #3868 |
| [#3542](https://github.com/Simarglok/arcanum-steamwoven/issues/3542) Packages and install | HD pack tooling section only | #2362 (ARC-DEV-003, deferred by the owner), #3509 |

Animation art (stealth walk, armed walk) and script sounds are not HD work: they sit in #4049 and #3535.

## What the HD option is

- HD on is the Steamwoven interface ([#3142](https://github.com/Simarglok/arcanum-steamwoven/issues/3142));
  HD off is the Original look in the same composition (#2936).
- One centred 4:3 composition, scale `s = min(W/800, H/600)`; the sides show the world (play screen,
  in-play windows) or black (full-screen menus). The full-width layout is gone (#2892, #2926).
- A missing kit part draws the HD pack's frame of the original art, then the Legacy frame
  (SWI-RUN-3, [#3143](https://github.com/Simarglok/arcanum-steamwoven/issues/3143)). There is no
  generated chrome.
- A window's kit background is whole or absent: a missing or wrong-sized piece makes the whole
  background missing ([the kit runtime](steamwoven-interface-trd.md#the-kit-runtime-arc-ui-2461)), and the
  window's fixtures, fields and many of its parts are drawn only over the kit background. So accepted parts
  of a window without its background stay invisible in the game (#3341, #3358): plan by window, not by
  batch of parts.
- An accepted master reaches the game only when it is installed into the baked set (`kit_install.py parts`,
  [Accepted results](#running-an-hd-task-in-orca); the task runs the whole-kit check after its merge; the viewer's start-up `kit:` line and its per-part skip lines,
  ARC-DEV-3475).

## Where a part comes from

In this order (TRD [Asset kit](steamwoven-interface-trd.md#asset-kit) and
[Generation pipeline](steamwoven-interface-trd.md#generation-pipeline)):

1. **Rule P, pack first** (owner 2026-11-25, #3206): a good frame of the old HD pack, cut with an
   analytic alpha, plus the shared runtime shadow. Generate only where the frame is missing or poor.
2. **Codex where the pack fails.** A good pack frame keeps its own symbol (not recomputed, redrawn or
   recoloured); Codex makes the part where the frame is missing or poor, with the neighbouring pack frames
   as the style sample. The one exception is a symbol the pack reads wrongly, named by the owner (arts 74,
   56, 86): Codex redraws only that symbol on the pack frame, one symbol for all states. Parts under about
   40 units are made by Codex, generated large and scaled down (#3272). Simple geometry is drawn by rule
   (the triangles 757/758).
3. **Rule E, repeat the original** (owner 2026-11-26, #3269, #3270): cells inside a lit sign only where
   the original's frames show them (wells 359/360, arts 9/10, 299, the pilot glyphs); a sign solid in the
   original stays solid (the plus and minus 23/24/770/771, the triangles 757/758); signs at rest are
   solid; lamps carry a fine lattice; a sign keeps the original's share of its dome or well.
4. **Method A for surfaces** (SWI-GEN-5): wood by Codex, metal, text and runtime zones from the original
   by mask; seam target at most 1.8 (SWI-GEN-5); a window's wood keeps its own
   light to the strips, as the original's (SWI-VER-5).
5. **Difference cut from the old HD frame** for labels and fixtures on a surface (#3299, #3321): inpaint
   the ground under the part and take the difference (lighter = fill with alpha, darker = a translucent
   shadow layer).
6. **Backgrounds carry no parts.** Sockets, grids, rings, count fields, pits, doll corners and covers are
   kit parts (some are still drawn as plain stand-ins until their part exists, see the kit runtime in the
   TRD); under them the ground is what the original shows (black cells, #3342, #3360). The lens ring is
   one part, `hardware.lens_ring` (#3296). One exception (owner decision 2026-12-24, #5491): the world map's
   background `backdrop.mapmain` keeps the Travel button's dome (art 813) painted in, because the original's
   art 138 has it; it is a row of `KNOWN` in `painted_controls.py`, and any other painted part still fails.
7. **Rings.** A part has no ring of its own where the socket draws one (757/758 and 145 to 148, #3347);
   centre it on the socket first, then compare diameters. Every round button or tab in a brass-ringed
   socket, in any window, has exactly one ring, drawn by a separate hardware ring part as on the bottom
   strip (#4226), top strip (#4390/#4398) and menu strips (#4391; owner decision 2026-12-11, #2929). The
   background carries no ring (clear it with `socket_arc_clean.py`); the button part is a ringless dome;
   the ring part is retoned to the original's measured profile (`ring_retone.py`), anchored to its
   button and centred by its inner brass edge on the visible dome. Baking the ring into the background
   or into the button part is not an option.
8. **Shadows.** The shared soft shadow (#3249); it grows with the part's diameter (#3348), except on
   the buttons whose own shadow was measured on the original (`AreaKitRoundParts.OwnShadows`, #5924). Thin parts lying
   on a surface (needles, pointers) get a close sharp shadow whose strength is measured on the original
   (the alignment needle: 0.49, #3321).

Codex runs through the `steamwoven-codex-images` skill only (pinned model). Small parts: show the
real-size row before anything else.

**Context before drawing (owner rule 2026-12-09, #2486).** Before a record or item picture is drawn, read what
the game says about it: its in-game description, its ingredients and the recipe chain behind them, from the
player's own data at run time through the repository's readers (`tools/steamwoven_ui/schematics/schematic_context.py`
for schematic records). The review sheets carry it as a "context" line per record (the ingredients are never
cut); the prompt subject is written from it in our own words, never pasted. Nothing read goes into git.
Without the data the sheet says "context unavailable" and the drawing is judged on the original alone.
**A moderation refusal is set aside at once (owner decision 2026-12-26, #2486).** The owner's words: «Чертежи где Codex сообщит об отказе модерации откладывать, будем делать через другой сервис.» So no second attempt and no other wording: run `python3 -B tools/steamwoven_ui/schematics/schematic.py refused --arts ART`, which puts everything another service needs into `local/steamwoven-ui/work/ARC-UI-2486/other-service/<art>/` and a row into its `list.tsv`, name the record in the report and go on with the next one. `tidy` of #2486 waits until those records are done. The one exception so far: on 2026-12-29 the owner let the refused records be asked once more [beside a peaceful picture](steamwoven-interface-trd.md#a-refused-record-beside-a-peaceful-picture-arc-ui-6347), one request each.
The folder the owner works from is made of that raw material by `python3 -B tools/steamwoven_ui/schematics/schematic_other.py pack`
([TRD](steamwoven-interface-trd.md#the-pack-for-another-image-service-arc-ui-6178)); pictures that came back go through its `return`.

Composition first: before accepting a generated redraw, write down the original's composition (which parts exist, how many, where they sit, how they connect) and check the result against it part by part; redraw when it differs.

Detail reference for a schematic redraw (owner method, 2026-12-10): search the game's art for pictures of the item the schematic creates (inventory icon, paper-doll or worn art, ground art, related items), choose those that look the same as the schematic drawing or close to it, and pass them as the reference: they have better detail. The game art of the item gives what to depict (construction, silhouette, details); the schematic stays the source of how (style: palette, parchment, grid, lighting). From the owner's lesson file: point corrections are checked against the originals, not against the previous generation; a second original picture of the item helps more than more prompt text; the owner accepts the result. A drawing that follows the item's game art more closely than the old schematic outline may fail the outline gates: report the gate numbers per region and do not bend the drawing to pass. `python3 -B tools/steamwoven_ui/schematics/schematic.py items --arts ART` finds and draws the candidates; the chosen one becomes the record's `detail_art` in `prompts/schematic/records.json`. How the reference is found (514, Mind Marvel): the schematic's product item comes from the schematic data (name key and product id); its prototype holds the item art id, which the item-art rule turns into the inventory, ground and paper-doll art names (`AreaObjectArt.ResolveItemInventory`, the tables `art/item/item_inven.mes`, `item_ground.mes`, `item_paper.mes`); the related items' arts (ingredients) are candidates too. Each candidate is shown at 4x nearest beside the schematic original and judged by region (parts, count, arrangement, viewpoint) by the worker; that judgement is the default. A Codex text assessment needs a runner change (the runner only generates images) and is not used unless the owner asks for it. What the 514 run showed (facts): the icon (46 x 32) gave the make of the parts and the liquid-filled glass but not the tube routes, which came from the schematic and the 3D sketch; the first two attempts took the icon's arrangement (parallel horizontal flasks filling the width) as the layout and were rejected, and the third, with the prompt stating that the icon's arrangement is not the layout and giving the measured part boxes, matched the original's parts on the outline overlay; a drawing that shows full glass where the original shows almost none cannot pass the silhouette and outline gates (they measure the original's ink), so those two gates are reported per region and the drawing is not bent to pass. The record was then corrected by the owner's remarks and edited locally (batch runner, the accepted picture as the base, only the named parts changed): the fourth attempt made the two flasks identical in glass and liquid and the tubes long S-curves, two further edits added the brass sleeves on the left flask ends and shortened the right ones (measured about a half of the old length, the owner asked for a third and accepted the result); the owner accepted the final picture with the failed gates (silhouette overlap, outline, fit bound) recorded as his decision. Sheets for the owner: the first line of every sheet says what he must decide (`DECIDE: ...`) or that it is reference only; a full-slice list page opens with "REFERENCE: all records of the slice, nothing to decide here" and labels a row only with what needs his eye (`CHANGED THIS ROUND`); the long notes go to a notes file, and only the question's own sheet is shown for a question.

The drawing style of the records (pen and wash, visible strokes, owner decision 2026-12-26) and how a slice starts with it: [TRD, drawing style of the schematic records](steamwoven-interface-trd.md#drawing-style-of-the-schematic-records-arc-ui-4240).

## Look rules of 2026-12-25

What the owner refused in looks that day, as rules for making and judging every HD picture. The light is
[TRD SWI-KIT-8](steamwoven-interface-trd.md#asset-kit); the common brass is SWI-KIT-9, which comes into the
TRD with [#2934](https://github.com/Simarglok/arcanum-steamwoven/issues/2934).

- **L1. Sharpness is not taken from the original.** The original gives form, place, light and colour. Correct
  tone only broadly, never pixel by pixel. A new picture is at least as crisp as the old HD pack in its
  drawing, letters, rims and wear. Before anyone recommends it, compare the whole picture at full size,
  at 1:1 and 2x: original | old pack | new.
- **L2. A quiet surface stays quiet.** Fine contrast is no aim there: the old pack's paper is full of
  upscaling ripple. Ask what the real material looks like.
- **L3. No even outline round a part.** Black pixels round a small part of the original are shadow in patches.
  A part ends in its own material and stands on its ground by a short soft shadow.
- **L4. What is drawn on a surface lies in it.** A mark on a map is ink in the paper: no bevel, glow or shadow.
- **L5. A step of one original pixel is no shape.** Rings are even circles and slanted edges are straight. A
  piece of a ring painted into a button's face is a defect.
- **L6. Look up an unclear detail, never invent it.** Before drawing, find a larger drawing of the same thing
  elsewhere in the original, for example on the world map.

## How a look is approved

- **One composite per question**: original | before | after, every alternative labelled; for a new picture
  also the comparison of [L1](#look-rules-of-2026-12-25), original | old pack | new; a real-size row at
  2560x1440 (viewed at 100 %); every state (idle, hover, pressed, lit frames); the part at its real place
  in the game for any wiring change. Backgrounds also at 1920x1080 and 1024x768; filter or cell questions
  also at a fractional scale (1920x1080, 1366x768).
- **Measure before you change, and show the numbers** beside the picture: socket centre offset in
  original units (target 0.00; accepted so far up to 0.05), mean colour of a region (RGB), stroke share of
  the dome, shadow darkening in percent, per-state pixel shift.
- **Buttons and hardware parts**: the composite also carries everything in
  [Centring and edges](#centring-and-edges); without it, it is not shown to the owner.
- **The owner's OK on the latest composite** before any merge of a look change. A regeneration after the
  OK needs a new OK (#3204 was merged four minutes after a regeneration; never again).
- **Image archive** (SWI-PRV-6, #3277): every image goes in with `image_archive.py add`; the accepted one is
  `mark ... final`; a part later replaced is marked `intermediate` with a note naming the replacing task;
  files taken from a "refused" Codex run are noted as such.
- **Decisions** go to the owner as options with the recommendation first; meanwhile only work that does
  not depend on the answer.
- **Instructions are checked against the original.** A reviewer's or the owner's visual instruction is
  measured against the original's pixels before it is carried out; when it contradicts the original, show
  the measurement and do not carry it out. Cases where this saved a wrong change: the alpha of 568 that
  would have cut away its stone button, the bottom grid line of the pack (present in art 221), the plus and
  minus stroke ("twice as thick" against a measured 0.08 of the dome versus the original's 0.09).

## Centring and edges

Owner remark 2026-12-08 (ARC-DEV-4213,
[#4213](https://github.com/Simarglok/arcanum-steamwoven/issues/4213)): off-centre button parts and bad
edges where a part meets something else are a repeated error. Every composite of a button or hardware
part carries both of these, apart from the other numbers and pictures:

- **(a) Centre offsets.** For each layer of the part (plate, glyph, ring, state overlay) and in each
  state, the offset of its centre from the centre of the original's socket, x and y, in original units:
  target 0.00, at most 0.05. The pressed state moves the whole button by the original's shift; measure
  its offset from the socket centre plus that shift. A part with no socket (a strip plate, a frame) is
  measured against the centre of its place in the original. Where the TRD places a part on the socket the drawn
  background has, not the original's
  ([socket domes, #3347](steamwoven-interface-trd.md#generation-pipeline);
  [#3373](https://github.com/Simarglok/arcanum-steamwoven/issues/3373)), or keeps a deviation the owner
  accepted ([the sheet's disc buttons](steamwoven-interface-trd.md#fixtures-the-required-elements-as-kit-parts-arc-ui-3098),
  #3321), measure against that centre and state its offset from the original's.
- **(b) Join crops.** 4x crops of every join (part and background, part and socket ring, part and
  neighbouring part) on the real kit background, at 2560x1440 and at a fractional scale (1920x1080 or
  1366x768), each beside the original's same join. No gap, light or dark fringe, halo, step, doubled
  ring or seam of a different tone. This look check is on top of the join check of
  [TRD SWI-VER-5](steamwoven-interface-trd.md#verification) and the fit tool's halo gate (SWI-VER-3)
  and replaces neither.

A composite without (a) and (b) is not shown to the owner, and the look reviewer marks it
"not judged".

Before a composite run `python3 -B tools/steamwoven_ui/checks/socket_check.py --masters <the candidate masters>`
(ARC-DEV-4214, [TRD SWI-VER-8 and 9](steamwoven-interface-trd.md#verification)); it measures the faces of
socketed parts only (the two lens rings' painted circle, in the masters, step folders and baked steps, is `ring_centre.py`, TRD SWI-VER-11, run by `kit_check.py`), so (a) for other layers (a `round_kit` overlay among them) and (b) stay by hand.

Before the composite of a new or changed window background run
`python3 -B tools/steamwoven_ui/checks/painted_controls.py --masters <the candidate masters> --backdrop <its id>`
(ARC-DEV-5356, [TRD SWI-VER-12](steamwoven-interface-trd.md#verification),
[command](../workflow/toolchain.md#steamwoven-controls-painted-into-a-background-arc-dev-5356)): it names every button, arrow,
tab, ring and brass fitting painted into the background, which the live ones hide until they move (#5350, #4407). An empty
dark socket is not seen by it. A part pasted into a background for a capture stays in the capture's own set: only the
tool's clean output goes to the archive and to the shared `masters/`, never a file of a capture set (`masters-A`, #4407).

## Judge only kit parts, with the overlay

Before judging a look in the game, turn on the [source overlay](steamwoven-interface-trd.md#source-overlay-arc-ui-4215)
(**Ctrl+U**, HD on): judge only the elements outlined as kit parts (green). A stand-in, an HD pack frame or a Legacy frame is
unfinished or fallback art, and the summary says which windows still lack their kit background.

## Review checklist

1. **The composite itself.** Labels, the same scale in every column, a real-size row, all states, a real
   background (a draft one is labelled), the capture path really draws the part (a smoke that hid the
   quantity pane showed its text fallback instead, #2615).
2. **Geometry.** [Centring and edges](#centring-and-edges) (a) and (b), judged first. Centred on the socket; per-state shift as the original (the whole button moves, not one
   layer); lines only where the original has them and reaching the frame; nothing crossing digits or text;
   two rings usually mean an offset, not a size.
3. **Material and tone.** Brass to the accepted tone (#3259, #3260); mean colour of parchment and stone
   against the original; no flat plastic stone; no baked grain or dot grid from an upscale (dome 357,
   #3365); concave where the original is concave (the wells 358 to 360 are recesses, not glass domes).
4. **States.** Hover as subtle as the original's; pressed glow is a narrow halo at the sign, the dome
   stays dark; a pressed button sinks as a whole.
5. **Symbols.** Share of the dome or well; stroke judged at real size (the original's big pixels read
   bolder: about 1.5 times the measured stroke reads like it); rule E cells; no Codex inventions (a frowning
   skull, a lamp-post tree, a broken gear).
6. **Shadows.** Present, of the right kind, strength matched to the original (a needle shadow must not read
   as a second needle).
7. **Runtime.** All-or-nothing per window; missing-part log lines; no nearest filter at a fractional scale
   (uneven cells), except the two arrow wells 359 and 360 (owner 2026-11-26, accepted in the game 2026-12-25, #3352).
8. **Look rules.** [L1 to L6](#look-rules-of-2026-12-25), each one by name; the comparison of L1 is in the
   composite.
9. **Scope.** A defect outside the task is a new issue, not a wider PR; a fix that changes an accepted part
   marks the old `final/` image as superseded.

## Groups: one full check run for several tasks

Owner decision 2026-12-25 ([decisions](../architecture/decisions.md)), for HD interface work only: tasks go
into `main` in groups, with one full run of the checks and one PR for a group. It is an exception to
"one result, one PR, at most three components" ([Definition of Ready](../workflow/tasks.md#definition-of-ready));
every single task still follows that rule for its own result and components.

- **Which tasks.** A group is a part of the screen: the top strip; the bottom strip; the windows in the game
  between the strips (the inventory family; the map, reading and schematics); the menus. Shared parts and tools
  are a group of their own. A group holds three to five tasks; two are fine.
- **Never in a group.** Click and walk handling, the save schema and drawing code shared by all windows each
  go alone.
- **Workspaces.** Every task keeps its issue, its own workspace, its own tests and its own review. Picture tasks
  run side by side in child workspaces and open no PR. One lead workspace of the group merges their branches,
  does the code, installs the accepted pictures into the shared kit and makes the PR.
- **What the lead does for a picture task.** A picture task ends when its branch is pushed and reviewed and the
  owner has accepted its look; its candidates stay in its `work/<TASK>`. The lead then does *Accepted results* of
  [where files go](#running-an-hd-task-in-orca) for each joined task under that task's code (backup first), and
  after the merge the tidy of each `work/<TASK>`. This goes before the texts that give these steps to the task itself.
- **Joining.** Each task enters the lead branch as its own merge commit, so a failing task can be left out and
  the others go on. The review of the joined diff covers the joining and what changed after the single reviews.
- **Checks.** During the work a task runs only the build, its own tests and the captures it needs. The full set
  of checks runs once, on the joined head, before the one [merge turn](../workflow/tasks.md#merge-turn); in the turn only what it asks for.
- **PR.** It closes all issues of the group, with one `Closes #N` for each; a task left out is not named so.
  After the merge the lead deletes the joined tasks' branches on GitHub (`git push origin --delete BRANCH`, each by its name).
- **Looks.** The owner still accepts every look on its own. A task that is late goes with the next group.
- **Merge line.** While another epic has priority in the merge line, at most one HD entry waits in it.

## Running an HD task in Orca

For the calling session (an Orca task worker; a CLI session follows the same
steps, minus the card) that runs `steamwoven-hd`
([Orca](../workflow/orca.md)):

- **Kit folder.** Which runs from a workspace find the main checkout's
  `local/steamwoven-ui/baked` by themselves is stated in
  [TRD SWI-PRV-4](steamwoven-interface-trd.md#the-kit-runtime-arc-ui-2461); a run
  that does not would silently draw the pack. Pass `ARC_STEAMWOVEN_KIT` to every
  smoke run (the bar smoke's `column` variant sets its own empty kit, so it passes
  with any value, ARC-DEV-4257) and every run from the workspace's source (the main checkout's
  folder for accepted masters), and to any run, a launcher run included, that
  shows masters the owner has not accepted: the task's own
  `local/steamwoven-ui/work/<TASK>/baked`, baked with
  `kit_install.py --masters ... --out ...` from a copy of the accepted `masters/`
  plus the task's candidates; candidates never reach the shared `masters/` and
  `baked/`. The start-up `ARC-DEV-3475 kit:` line confirms the folder.
- **Pictures of one window.** Capture the inventory, loot, barter and the other windows in the game with
  `./arcanum smoke pr --stages bar --windows NAME,...`, not with the whole `bar` stage
  ([command](../workflow/toolchain.md#steamwoven-in-game-centring-of-kit-parts-arc-dev-4216), ARC-DEV-5929).
- **Foreground.** Run `steamwoven-hd` with `run_in_background: false`, so the
  worker does not sit idle with an open dispatch; continue it with `SendMessage`.
- **Executable readings.** When it returns needing one, run `arc-exe-reader`
  yourself, then continue the same `steamwoven-hd` with `SendMessage` (a fresh
  start loses its measurements).
- **Look review.** `steamwoven-look-reviewer` on every new composite; apply its
  fixes yourself.
- **Composite and OK.** Save, show and announce the composite as in
  [Orca, Images](../workflow/orca.md#images); the owner's OK on the latest composite
  reaches the worker through the coordinator, which relays the owner's words
  verbatim and counts as the owner's word
  ([relayed owner answers](../workflow/orca.md#relayed-owner-answers)); the worker
  records it as "owner, relayed by the coordinator".
- **Where files go** (ARC-DEV-4433, [local data](../workflow/local-data.md)); `<TASK>` is the code, `ARC-UI-N`:
  - *Captures* of the game (smoke `ARC_*_CAPTURE` paths, screenshots, frame dumps) are written only to
    `local/steamwoven-ui/work/<TASK>/cap*` of the main checkout (`cap`, `cap-after`, ...), as an absolute path:
    never the workspace, `/tmp`, `composites/` or another task's folder. The ones worth keeping go into the
    archive with `image_archive.py add`.
  - *Accepted results* are placed after the owner's OK on the look and before the PR is opened: the accepted
    masters are installed into the shared kit with `kit_install.py parts` (below) and registered with
    `image_archive.py pipeline <TASK> MAIN/local/steamwoven-ui/masters/NAME.png --status final` (`MAIN` is the
    absolute path of the main checkout). `pipeline` leaves a path that already has a row unchanged, `--status`
    included: when it counts the file as left alone, set that row with
    `image_archive.py mark <TASK OF THE ROW> masters/NAME.png final --pipeline --note "replaced by <TASK>"`.
    The accepted image is marked with `image_archive.py mark <TASK> composite/NAME.png final`, which puts it into
    `archive/<TASK>/final/`. Nothing goes there before the OK; if a PR is already open and waits for the OK, do
    this right after the OK and before the merge.
  - *Install into the shared kit* (ARC-UI-6065) only with this command, never with a script of the task or a copy by hand:

    ```sh
    python3 -B tools/steamwoven_ui/kit/kit_install.py hashes --parts ID,ID > WORK/expect.json   # when you take the kit's masters as the base
    python3 -B tools/steamwoven_ui/kit/kit_install.py parts <TASK> --from WORK/accepted --parts ID,ID --expect WORK/expect.json
    ```

    `WORK/accepted` is laid out like the kit's `masters/` (`ID.png`, a part's own `steps/STEP/ID.png` with its `.json`), with
    provenance records under `provenance/<kind>/`. The run waits up to 15 minutes (`--timeout`) for the lock
    `work/kit-install.lock`, so sessions start it at once and do not wait for each other. Under the lock it stops before
    writing when a part changed since `expect.json` was taken (another task installed it: rebuild on the new master, take
    the hashes again), copies what it replaces to `backup-pre-<TASK>/` (`-2`, `-3` for a later round; on the first write of
    a day also the whole kit to `backup-full-<date>/`), writes, bakes
    only these parts and compares the whole kit: a changed file that is not of the list fails the run and is named.
    `--dry-run` checks and writes nothing; `--root COPY` rehearses on a copy of the kit. The command takes the
    lock itself: started inside a `lockf` on the same file it stops at once and says so.
    `kit_install.py restore backup-pre-<TASK>` puts the kit back as it was before that run. The copies are kept 14 days, the full ones
    until three newer are there; only `./arcanum tidy --kit-copies` removes them ([the rule](../workflow/local-data.md#copies-of-the-shared-kit-arc-dev-6405)).
  - *The whole kit after the merge* (ARC-DEV-6220): no package or daily build touches the kit, so the HD task that installed
    accepted masters (of a group, the joining worker) runs this once after its merge, from a checkout of the merged
    `origin/main`, never from its branch (an older `kit.json` names the wrong parts as missing):

    ```sh
    git fetch origin main && git switch --detach origin/main
    python3 -B tools/steamwoven_ui/kit/kit_install.py
    ```

    It takes the same lock, bakes what is missing or older than its master and compares every step set with `kit.json`. Its
    last line, `KIT install PASS` or `KIT install FAIL` with every missing part named (exit 1), goes into `worker_done`. A
    missing part of the task's own group is repaired by that worker; a part of another group is only reported to the
    coordinator. `--dry-run` only compares. A PNG in `masters/` that is not a `kit.json` part gives a `WARN` line and is not baked.
  - *The HD archive, once at the end of the task* (ARC-DEV-6660): a task that installed into the kit or the pack runs `./arcanum hd-archive --publish` after its last
    install (the kit run above and the pack's `mirror` included), then `--status`; both results go into `worker_done`
    ([rule and permission](../workflow/hd-pack.md#the-hd-archive-in-the-cloud-folders-arc-dev-6660)).
  - *The candidate set after the merge* (`work/<TASK>/masters*` and `baked*`, ARC-DEV-5388): leave it where it is and
    delete nothing by hand; `./arcanum tidy --task <TASK> --apply --strict` deletes it with the folder when every
    picture in it is, by content, in the shared `masters/` (a baked picture counts by its master). First run it without
    `--apply`: it names each picture that is not there. For each named picture: the owner accepted it, then place it as
    under *Accepted results* (that step was missed); it was accepted and installed and a later task has replaced it since,
    then it stays `final` and the replacement is noted with
    `image_archive.py replaced <TASK> master/ID.png --by <LATER TASK>` (`--part ID` when the file has another name; the later
    task's archive must hold its own `final` picture of the part); the owner did not accept it, then keep it in the archive with
    `image_archive.py add <TASK> FILE --kind master --status rejected` (`intermediate` does not pass); it is an old copy
    of a shared master of another task, then it passes by itself while that task's archive holds it as `final` or `rejected`
    and this task never archived it; when no archive does, leave the shared one alone and add the old copy as `rejected`, with
    `--note "replaced by <THAT TASK>"`.
    An accepted item picture (`inventory-N*.png`, `paper-N*.png`) passes by itself while the task's archive holds it as `final`
    with the kind `master`: its place is the [HD pack](../workflow/hd-pack.md#item-pictures-arc-ui-6180), which takes it from there.
    A free word in the archive's name (`paper-161-bands.png`) does not stop it (ARC-DEV-6644), but `hd_pack.py items-plan` reads
    over such a file: archive an item picture under its plain name.
    When only a baked picture is named, `FILE` is that master, taken from where it was made. Never mark an accepted
    picture `rejected` to pass the check. A file it calls "not recognised" is moved out of the set to
    where it belongs, or the folder stays and the report says why. A `backup*` folder or file inside `work/<TASK>` is moved to
    `local/steamwoven-ui/backup-pre-<TASK>/`, never deleted by hand.
  - *Before `worker_done`*, after the end-of-task `./arcanum tidy --task <TASK> --apply --strict` when the PR
    merged, run two dry runs: `./arcanum local-sweep` and `./arcanum tidy --task <TASK>`. Report the sweep's
    last line (`LOCAL-SWEEP ...`) with every line that names the task, and the size left in `work/<TASK>` that
    `tidy` prints (`nothing to remove` is 0; when it stays, say why). `./arcanum local-sweep --apply` runs
    only with the owner's OK.
- **Measuring.** `tools/steamwoven_ui/shared/pngio.py` or ImageMagick `magick`, scratch
  output in `mktemp -d`.

## Order of work

1. The kit in the packaged game: the owner's look check of #3473; #3475 is merged.
2. **By window**, each = its background, the missing parts from #3544, the wiring from #3545, the smoke and
   the owner's OK on an in-game capture; one task per thread, the background first, joined into
   [groups](#groups-one-full-check-run-for-several-tasks):
   inventory family (#3296, #2928, then #3338, #3358, #3301; #3370 any time) → character sheet (#2929,
   #3364) → schematic window (#4229 constructor tool, #2933, #4230, #3352) → logbook (#2930, #3309, #3310) →
   world map (#2932, #3112) → reading (#2931, #3034) → menus (#2934, #2935, #3169, #3373, #3182).
   Shared by all windows: #3335, then #3042 and #3189 after the first background; #3085 then #3095 last.
3. **World HD in parallel**: #3451 and #3452, then #2208, then the owner's call on #3454; town maps #3179,
   then #3180, #3086, #3080.
4. **Tooling only when it blocks** (#3351, #3350, #3368).
5. At most two or three kit threads and one world thread at a time: the owner's composite checks are the
   bottleneck, so composites are batched into one or two review windows a day.

## Open owner decisions

| Issue | Decision |
| --- | --- |
| #3454 | Relit shader rework: decide after #3451 and #3452 |
| #2202 | The owner's own check of the fonts in the game |
| #3072 to #3075 | Fit tool improvements: defer or close (little use under rule P) |
| #2362 | HD pack build and import tooling: deferred by the owner |
