# Item identify and repair services (ARC-UI-1731)

Status: **Implemented bounded component**, ARC-UI-1731 (2026-11-13): the two windows the dialog replies `ii` and `ri` open, so a townsperson
identifies or repairs the hero's items for money. A Player reply with `ii` ends the talk and opens the **item identify window** (the original's
inventory window in mode 5); `ri` opens the **item repair window** (mode 6). With the game's art the viewer draws the original look (ARC-UI-1765, ledger IS8–IS11: the hero's own window with the NPC's image and its generated quote line); without it, or behind the switch, a diagnostic list (the hero's items, one quote per line).

- **Rules:** `ItemServiceRules` (the price 100, the identified test of 0x464370, the line ranges, the kept price), `TradeRules.UncheckedSalePrice` (0x461F80
  with the sale check off) and `ItemDurabilityRules.RepairQuote` (0x578760) in [`Arcanum.Simulation.Items`](../../src/Arcanum.Simulation/Items/ItemServiceRules.cs).
- **Session:** `GameSessionOwner.RepairForService` (the item part of the NPC's paid repair, 0x4C8E60: the NPC's Repair level and training, two draws, no fate, the
  forced amount) in [`GameSessionRepair.cs`](../../src/Arcanum.Session/Skills/GameSessionRepair.cs); the identify mark is `MarkItemIdentified` and the payment `GiveGoldToNpc`.
- **World:** `AreaItemService` in [`AreaItemService.cs`](../../src/Arcanum.World/Items/AreaItemService.cs): the window's model (the hero's items with their quotes, the rest that quotes, the click that pays,
  the kept price, the payment); the dialog host's window port offers `ii` and `ri` (`AreaConversationHost.TakeItemServiceRequest`).
- **Viewer:** [`AreaItemServicePanel`](../../src/Arcanum.Godot/Items/AreaItemServicePanel.cs) and
  [`TerrainViewerAreaItemService.cs`](../../src/Arcanum.Godot/Items/TerrainViewerAreaItemService.cs); the windows are the interface modes `InventoryKind5` and `InventoryKind6`
  ([interface modes](../architecture/interface-modes.md)).
- **Requirements:** [FR-DIALOG-004](../requirements/story-social-ai.md#fr-dialog-004), [FR-ITEM-008](../requirements/items-economy.md#fr-item-008),
  [FR-ITEM-011](../requirements/items-economy.md#fr-item-011), [FR-UI-004](../requirements/ui-media-lifecycle.md#fr-ui-004).
- **Evidence:** rows IS1–IS7 of the [verification ledger](../research/ledger/items.md#item-identify-and-repair-windows-arc-ui-1731), the repair rules DU7, DU8, RP1–RP5, TC7.

## Flow (ledger IS1–IS3, R6387-1 to R6387-4)

1. The reply's action ends the talk (`DialogEndKind.ItemIdentifyWindow` or `ItemRepairWindow`); the host names the window and the speaker once; the talk does not resume.
2. The viewer opens the window when nothing else owns input and the barter data is loaded (the gold pile kind and the item prototypes are the barter's data). A hero that is not alive
   refuses it; the window closes with a replaced session, a dead hero or a map change.
3. **The pointer rests on an item** (35 ms, HK25): the message window describes it and the window quotes it at once: identify costs 100 (an identified item is refused: "already identified"); repair costs `trunc(P / 2) × damage / maximum`,
   at least 2, where P is the hero's sale price of the item to the NPC with the sale check off (the NPC's multiplier, the hero's haggle, the damage scaling of TC7), a broken item only
   from a master of Repair, an undamaged item "nothing to repair". The same item again does nothing; an empty place clears the quote line and the price (the description stays in the message window, as in the original).
4. **One click** (the left release) on any item quotes it again and pays: a hero with fewer coins than the kept price gets the "no money" line; else identify marks the item identified, repair
   runs the NPC's forced Repair skill on the item (`RepairForService`), and the hero's coins move to the NPC. The price and the line of a paid service are then cleared,
   and the message window describes the item anew, an identified one by its true name (R6387-5).
5. **A pad** steps over the items with the D-pad, which quotes as a rest does; confirm pays for the item it stands on, or quotes the first one when it stands on none.

## Rule settings

- **Stale price (IS5).** The original keeps the last quoted price across a refused quote: after resting on A, a click on a refused B pays A's price for nothing.
  The Original setting keeps that (`ItemRuleProfile.ServiceKeepsStalePrice`); Steamwoven clears the price at a refused quote (owner rule 2026-10-28 for gameplay slips).
- **Answer of a click (R6387-3, doubtful).** The original empties the quote line at the end of every click, so "not enough money" and "already identified" are never read. Original keeps that
  (`ItemRuleProfile.ServiceClickClearsLine`); Steamwoven leaves the answer of a click that paid nothing.
- **Release of the reply click (R6387-4, doubtful).** In the original it pays for an item that happens to lie under the pointer (`ItemRuleProfile.ServiceReplyReleasePays`); Steamwoven only quotes it.
- **Repair price (TC7).** The existing switch `RepairQuoteCountsDamageTwice` decides the damage scaling of the quote.

## Not modelled

- The NPC's name (IS8: not drawn by the original in these modes either).
- ARC-UI-1908: the NPC's image follows the portrait rule of 0x553D10 (IW27): an NPC the hero leads (the leader chain reaches it, `QueryPcLeader`) that stores a portrait is drawn with it, 32 by 32 by 0x4CE680 at the image's corner (the art stays halved); the loot and barter windows draw it at its own size (`AreaInventoryView.HolderPortrait`, `AreaLootArtLayout.HolderPortrait`). ARC-UI-2444 (ledger PO10): the portrait number is the one 0x4CEB80 shows, `AreaLootArtLayout.ShownPortrait`: an NPC that stores the hero's own portrait shows the catalogue's next one for its base race and gender (a spell-written base stat wins over the stored one, ARC-UI-2492), else the previous, else none (the art decides); the host reads the catalogue through `AreaInventoryHost.PortraitCatalogueSource`.
- The network branches (a client sends a request), the item refresh and the round view.
- The repairer's own injuries (blindness, crippled arms): the effectiveness is read before the difficulty and the run is forced, so only the level and training count (RP5).
- A payment the session refuses after the service ran (a full record store) leaves the service done, as the original leaves a moved item whose payment failed.
