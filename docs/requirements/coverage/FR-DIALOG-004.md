# [FR-DIALOG-004](../story-social-ai.md#fr-dialog-004) — Result of a choice, exits and special actions

Status: Implemented

## Implemented

Direct, Exit, SCR continuation through the dispatcher (ARC-SCRIPT-009; a conversation opened by a use, tile or call-script run resumes the speaker's dialog slot too, at the reply's line or the held line + 1, and its LF and LC read that slot, ARC-SCRIPT-2961, [TG10](../../research/ledger/scripts.md#script-triggers-arc-script-047); the resumed script's dialog action opens the conversation with its attachee, as Virgil's whisper in the Crash Site agent's scene, and a reply that returns to the script closes the window at once with no Close step, ARC-SCRIPT-2760, ARC-SCRIPT-2761), JO, FL (`gf`, `lf`, `rp`, `re` and `co` behind it run after its line; ARC-SCRIPT-5411, FLT1), WA/UW (asked or forced by the first operand, a join to a missing node ends the talk, ARC-SCRIPT-5410, and the one installed case gets its node by data fix DF7, ARC-SCRIPT-5437; `wa` on an NPC with no leader sets the wait flag on its free record, the `wa` condition reads that bit, schema 96; ARC-SCRIPT-1136, CF8 to CF10), SO (a newly set spread-out flag also starts goal 69 on a hero-led follower the AI host runs; ARC-SCRIPT-1135, CF4), insult `i:` (−10 to the reaction through the session, at reaction ≤ 20 the NPC ends the conversation; ARC-WORLD-043, checked against the exe; the NPC's last words are its race line 1000, as after a hostile turn, and an NPC node `i:` says that line, also as a final line (ARC-SCRIPT-5412, INS6), ARC-SCRIPT-1505, [insult line](../../scripting/dialog-conversation-runtime.md#insult-line-arc-script-1505), ledger INS1–INS4; an NPC node `m:$price,node` or `r:$price,list` runs the price screen or the rumor draw of the trainer's and rumor talks with the node's own response as the no and the way on, ARC-SCRIPT-1535, [NPC price and rumor lines](../../scripting/dialog-conversation-runtime.md#npc-price-and-rumor-lines-arc-script-1535), ledger INS3);

with the hero `tr` (PC training) and `et` (expert trainer's gate: level ≥ 9 and trained, otherwise the NPC says a generated refusal, 6200..6299 for a low level or 6300..6399 for an untrained skill, and one reply follows the clicked reply's own response, ARC-SCRIPT-5409) (ARC-SKILLS-004, DS4–DS5); consequences of LF/GF/QU/RU/RQ/RE/IN in the session (experience for a quest completed through `QU`);

action `$$` (n > 0 — the hero receives n gold from nothing; n < 0 — the hero pays −n to the NPC, and what the hero lacked is paid by the companions in array order; ARC-DEV-179, checked against the exe DAC2, GM1–GM4; the Original setting repeats the original's error: a payer with gold less than the whole sum pays nothing, and the debt is still reduced by all of the payer's gold; Steamwoven pays everything there is, DialogRuleProfile.ShortPayerPaysNothing; the installed DLGs have 1 388 action fields, three of them are forms outside the strict operand grammar: "$$ - 500" and "$$-500qu…");

`gv`, `pv`, `pf` write the session stores (ARC-DEV-152, DG3–DG4; `pf` only 0 or 1, another value is outside the subset; without a hero the hero write is ignored); data fixes DF1–DF3 in Steamwoven mode.

The viewer also executes `AL` (the hero's alignment through the session, ARC-WORLD-067), `MM` (the area becomes known in the session) and `XP` (experience through the session port; the hero and the experience rules are needed); a `t:` reply (a trainer, ARC-SCRIPT-1150, [trainer reply](../../scripting/dialog-conversation-runtime.md#trainer-reply-arc-script-1150), ledger DTR1–DTR9) opens the skill menu with the price on the reaction scale, the payment and the first-tier training (all 315 installed `t:` replies are admitted);

a `d:` or `x:` reply (directions to places, ARC-SCRIPT-1533, [directions reply](../../scripting/dialog-conversation-runtime.md#directions-reply-arc-script-1533), ledger DIR1–DIR9) lists the areas the hero does not know (left out when none, four to a page), asks the price on the reaction scale (a follower is free) and tells the NPC's direction line;

`x:` also makes the area known, `d:` does not (both installed `d:` replies are admitted, no installed `x:`), and the direction is told from where the speaker stands now (a companion's cell, else the AI host's cell of the NPC, ARC-SCRIPT-1601), and the talk reach, the hover's Talk or walk-to-talk choice and the hero-run talk checks measure from that same cell (ARC-WORLD-2238);

an `r:` reply (a rumor for a price, ARC-SCRIPT-1304, [rumor reply](../../scripting/dialog-conversation-runtime.md#rumor-reply-arc-script-1304), ledger RMR1–RMR9) draws one listed rumor the hero does not know and that is not quelled, asks the price on the reaction scale, pays the NPC, tells the rumor in the NPC's words and writes it to the logbook (all 239 installed `r:` replies are admitted);

a `c:` reply (ARC-SCRIPT-1321, [story reply](../../scripting/dialog-conversation-runtime.md#story-reply-arc-script-1321), ledger STY1–STY4) tells the story line of the game's story state (the NPC's own record 10000 + state, else the story file by the two genders at the NPC's race + 100 per state) and leaves by the reply's own response (all 212 installed `c:` replies are admitted);

a `b:` reply opens the barter window (ARC-UI-050), `su` — the schematics window (ARC-TECHNOLOGY-006), `ce` — the NPC sheet (ARC-UI-088).

An `l:` reply ends the talk and opens the world map (ARC-SCRIPT-1358, ledger VA1–VA5; Virgil's altar node 250, map mode only).

An `h:` reply opens the healer menu (ARC-SCRIPT-1732, ledger HLR1–HLR12: the NPC's class line 14000, the skill service and the submenus and spells 60, 61, 62 and 64 by the NPC's rank in the healing college, each priced on the reaction scale, paid and started on the hero through the AI host; free from a follower of the PC; the 52 installed `h:` replies are exactly the marker, 41 are admitted or gated and 11 leave to a node outside the subset).

`ii` and `ri` end the talk and open the item identify and repair windows (ARC-UI-1731, ledger IS1–IS7).

A `u:12` reply (the repair service, 8 installed in 3 files) is never offered, as in the original (the skill test refuses a PC target, ARC-SCRIPT-1534, [skill service reply](../../scripting/dialog-conversation-runtime.md#skill-service-reply-u-arc-script-1534), ledger DSV1–DSV3).

ARC-SCRIPT-4639: a refused `jo`/`uw` shows the refusal line of its reason and one reply with the clicked reply's response, the talk goes on ([RF1–RF3](../../research/ledger/social.md#refused-join-arc-script-4639)).

ARC-SCRIPT-2981: a `jo`/`fl` inside the record of a final line runs, the record's line is shown and the talk ends ([FLM4](../../research/ledger/scripts.md#final-line-to-a-node-the-dlg-lacks-arc-script-2790)).

ARC-SCRIPT-4647: an insult (`i:`) reply with `fl`, `jo`, `uw` or `et` is offered and acts as that transfer with no insult, as the original does (the nine installed ones are final lines).

ARC-SCRIPT-5413: damaged operations of the installed files are read as the original's scanner reads them, so no record stops for one ([DSC1–DSC7](../../research/ledger/scripts.md#damaged-dialog-operations-arc-script-5413)).

All reply markers run: services, training, rumours, newspapers, schematics, quest states and the healer's, thief's and gambler's skills (ARC-SCRIPT-1304, -1532, -1732, -1798; ARC-AI-1854, -2623, -2652).

Evidence: `DialogBarterTests`, `DialogSchematicsTests`, `DialogNewspaperTests`, smoke stage `barter`.

## Left

None that a player notices: a reply that joins `b:` with a joining or map command is refused (no issue, no installed line).

## Documents

[Conversation](../../scripting/dialog-conversation-runtime.md), [skill conditions](../../scripting/dialog-conversation-runtime.md#skill-gates-arc-skills-004), [dialog through the dispatcher](../../scripting/scr-dispatcher-runtime.md#dialogue-arc-script-009-slice-s3), [data fixes](../../formats/data-fixes.md)
