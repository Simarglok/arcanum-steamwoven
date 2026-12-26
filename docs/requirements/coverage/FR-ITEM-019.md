# [FR-ITEM-019](../items-economy.md#fr-item-019) — Gambling and an item stake with an NPC

Status: Implemented

## Implemented

Read in the exe and built (ARC-UI-1740, [ledger](../../research/ledger/items.md#gambling-bets-arc-ui-1740)): the bet gate 0x579840 (`GamblingRules.Gate`, SK5: Expert and Master look at the player's training) and the price limit 0x4C6520 are rules in Simulation; the bet 0x579B60 is `GameSessionOwner.Gamble` (the Gambling check against the merchant's level on the one saved d100, an armed fate point makes it a success; a win moves the item free (flags 9), a loss only pays its price and the item stays with the merchant (flags 0x11, ARC-UI-2215); the next roll is saved).

The barter window (`AreaBarter.CheckGamble`/`Gamble`) shows the merchant's refusal and confirm lines from the generated NPC files (the fallback text without them), prints the won or lost line, costs the merchant reaction on a win (`GamblingRules.WonReaction`), and the viewer draws the bet box in the original's arts (344 gate passes, 345 rest, 346 refused) and plays the trade sound.

The saved roll is in the snapshot (schema 101, `gamblingRoll`; saves of schema 100 and lower upgrade with none, and a bad value is refused on load), so reloading does not reroll; a refused bet puts the roll back.

A session the player starts throws the roll as its first draw (ARC-UI-1807, the original draws it when the skill module starts, 0x4C5BD0, right after the clock seed); tests, smokes and a loaded save of schema 100 or lower, which hold none, throw it at the first barter window instead; the opening shop's docked window has the bet box too (ARC-UI-1806, [barter](../../world/barter-runtime.md#gambling-in-the-opening-shop-arc-ui-1806));

a follower window's bet reads the ordinary buy quote and a win costs the follower reaction (ARC-UI-1808, GB6); the live smoke checks the gate hover on the live window and runs the bet itself on detached gambler sessions (a synthetic hero with Gambling points; the real merchant's wares, prices and item prototypes; a session seed chosen for a winning and a losing saved roll), the merchant's level set by the smoke because the live merchant seldom gambles (ARC-UI-1809).

Session tests also cover a lost bet on an ammunition stack stake (price × count, the stack stays, units above the stack refused with nothing rerolled) and on a shown container's item or stack (ARC-UI-2234).

Evidence: `GamblingStateTests`, `AreaBarterGambleTests`, smoke stage `barter`.

## Left

None.

## Documents

[Gambling](../../research/skills-evidence.md#gambling), [barter](../../world/barter-runtime.md), [barter window](../../rendering/terrain-viewer.md#barter-window-arc-ui-050)
