# [FR-DIALOG-002](../story-social-ai.md#fr-dialog-002) — Availability of lines and their order

Status: Implemented

## Implemented

Gender, intelligence, LF/GF/RE/RA, `ME` ("has the NPC met the PC": false in the first conversation, true after its end; ARC-WORLD-043, checked against the exe), groups by number, first 5 admissible; with `--hero` — the session hero's facts and the skill conditions `ps`, `ha`, `sk`, `tr` by the hero's skills (ARC-SKILLS-004, checked against the exe, DS1–DS3; all 2 006 such conditions in 709 DLGs are parsed);

conditions `gv`, `pv`, `pf` (global variable, hero variable and hero flag equal the second operand; ARC-DEV-152, checked against the exe DG1–DG2; the installed DLGs have 624 `gv` conditions, no field stops on `gv`, and there are no `pv` and `pf` in the data); condition `$$` (gold of the hero and the hero's direct companions, signed rule: n ≥ 0 — not less than n, n < 0 — not more than −n; ARC-DEV-179, checked against the exe DCC5; the installed DLGs have 1 576 such fields in 81 files, all parsed, nothing stops on `$$`);

conditions `qu`, `qa` and `qb` (the hero's quest state equals, is not less than, is not more than the second operand; the state is taken from the journal written by the action `QU`: 0 unknown, 6 failed; ARC-DEV-180, checked against the exe, DCC4, QL1–QL5; the installed DLGs have 1 303, 528 and 468 such fields in 139, 96 and 84 files, nothing stops on these codes);

action `co` (flag; the hero's attack on an NPC — an attack event with loudness 1 — once at the end of the action line, after the final `fl` line if it is in the same line; ARC-DEV-190, checked against the exe, SU13, CA1–CA5; the installed DLGs have 1 329 such fields in 203 files, 1 276 are parsed, the other 53 stop on another operation of the field; the fight is started by the viewer's map AI host, without it `co` is outside the subset; after an action line that returned 1 (without `fl`, `jo`, `uw`, `et`, `ce`, `su`, `ii`, `ri`), the original's reply step checks whether the NPC has become hostile to the PC (alive and kill-on-sight): then the NPC says a generated line (group 1000, not loaded) and the conversation ends before the line transition and before the insult — ARC-DEV-193, checked against the exe, SU10, HR1–HR4; it concerns 76 fields with a lone `co`; the check needs the map AI host, like `co`; the same check at the start of a conversation, the refusal to talk in the reply step and the text of the line are not done);

conditions `ss` (signed rule over the game's story state), `ar` (the hero knows area n; n ≤ 0 — does not know area −n) and `ia` (the hero's map is in area n; n ≤ 0 — not in area −n), and the action `ss` (the story state grows up to n, a smaller value changes nothing);

ARC-DEV-191, checked against the exe, DCC7, DAC7, SV1–SV6; the installed DLGs have 703 `ss` fields in conditions and 102 in actions, 37 `ar`, 238 `ia`, nothing stops on these codes; `ia` works in map mode (the hero's map area is answered by the shown-map use host), the dialog action `mm` now marks the area as known in the session, from where `ar` reads it;

conditions `ch`, `pe`, `le`, `al`, `ma` (signed rule over the hero's Charisma, Perception, level, alignment and magick–technology aptitude), `ta` (the same over the aptitude with the opposite sign) and `na` (alignment not less than −n at n ≥ 0, not more than n at n < 0; the pairs `na 799`/`na −800` in the data divide the whole scale, so the form is intended);

ARC-DEV-192, checked against the exe, DCC2–DCC3, PQ1–PQ5; the installed DLGs have 478, 418, 88, 69, 44, 31 and 11 such fields, nothing stops on these codes; the session hero is needed, the other effects of the stat getter (Tempus Fugit, companion bonus, background) are not modeled in the session; conditions `in` and `ni` (n ≥ 0: the hero or the hero's companion has an item named n; n < 0: the NPC or its spare container has an item named −n; `ni` is the negation; the search by name counts the whole direct list, worn items too; ARC-DEV-194, checked against the exe, DCC6, IH1–IH4; the installed DLGs have 671 and 410 such fields in 112 and 87 files, nothing stops on these codes; the hero's coins in the session are a number, not a list item, the spare container is taken by the NPC's map row; the action `in` with a non-negative operand is a separate slice: the hero gives the NPC the first item named n from the hero's lists (starting kit, taken, made); ARC-DEV-199, checked against the exe, TK1–TK4; an item that only companions have is handed over by the first of them that holds it, worn or not, with the item's scripts (ARC-SCRIPT-5456, checked against the exe, [TK5](../../research/ledger/scripts.md#dialog-item-hand-over-arc-dev-199); 395 fields in 80 files), a refused transfer lays the item at the NPC's cell when the hero leads it and destroys it otherwise (`SessionDialogItemTakePort`); the installed DLGs have 383 and 223 such action fields in hero lines and NPC lines, all parsed);

conditions `fo` (the NPC's leader is the PC, including while the NPC waits) and `wt` (the NPC is abandoned) and actions `wa` (the companion waits), `lv` (forcibly leaves the party, does not become abandoned), `so` and `sc` (the "dispersed" flag on and off);

ARC-DEV-195, checked against the exe, CF1–CF7; the installed DLGs have `fo` in 2 fields, `wt` in none, `wa` 49, `lv` 83, `so` 47, `sc` 49 fields, nothing stops on them; `wa` on an NPC outside the party is a refusal (the session has no waiting NPC without a party), two `sc` fields with the free text "script-walk away" are outside the strict grammar;

condition and action `lc i v` (counter i of the four one-byte counters of the NPC's dialog attachment equals v / receives the low 8 bits of v; ARC-DEV-196, checked against the exe, KC1–KC4; the installed DLGs have 315 conditions and 213 actions, all parsed; the index is taken modulo 4, like the shift in the exe (index 4 is counter 0, a negative one counts from the end), a missing second operand is read as 0; ARC-DEV-228; a dialog started by a script not at a dialog point, with `lc`, is rejected at start, as with `lf`);

condition `sc n v` (the hero's rank in magick school n: at v > 0 not less than v, otherwise not more than −v, so `sc n 0` is rank 0; ARC-DEV-197, checked against the exe, CK1–CK3; the installed DLGs have 158 fields in 16 files, all parsed; the session hero is needed, the diagnostic PC has no spell book);

condition `pa n` (the hero has a direct companion without mind control with the name n; a negative n — has no such one; the name and the control bit are read from the companion's record; ARC-DEV-227, checked against the exe, PN1–PN5; the installed DLGs have 366 fields in 35 files, all parsed; mind control cast in the game counts since ARC-MAGIC-1841 and ARC-WORLD-5233) and action `nk` (the NPC is killed without a killer, the conversation continues; 9 fields in 4 files, all parsed; the killing is done by the viewer, like a kill by a script);

conditions `ru` and `rq` (the hero knows the rumor; the rumor is refuted; a negative number is the opposite; ARC-DEV-171, checked against the exe RU1–RU2; the installed DLGs have 223 such fields in 21 files; 20 stop on `ru`/`rq` itself (rumor 4180 and a corrupt operand), the others are parsed or stop on another code; closes B17: the lines of DLG 1696 after the first line were hidden by an unresolved `ru`, not by the intelligence gate, IQ1).

an item a companion refuses in a hand-over lies where the companion stands now, at home and away (ARC-WORLD-5887).

Every condition and action code of the executable's tables is parsed, and the `ii` and `ri` windows are built (ARC-UI-1731, -1765).

Evidence: the opt-in dialog census, `DialogRumorConditionTests`, `DialogPartyTests`, smoke stage `door-talk`.

## Left

None that a player notices: a talking follower that is itself the first holder of the item keeps it with no script run and no take-off (TK5), and 23 fields of the installed files hold a code the original's tables do not know (corrupt data, DS1), 20 of them on the rumour conditions.

## Documents

[Conversation](../../scripting/dialog-conversation-runtime.md), [skill conditions](../../scripting/dialog-conversation-runtime.md#skill-gates-arc-skills-004)
