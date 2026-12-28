# Rest and click in the identify and repair windows (ARC-UI-6387)

2026-12-27, F1: the decompiled C of 0x573850, 0x5786C0, 0x578760, 0x467440, 0x4C8E60 and 0x4EE3A0 and the disassembly 0x574605 to 0x5746F4 read, nothing run. Source: [#6387](https://github.com/Simarglok/arcanum-steamwoven/issues/6387). It settles [IS3](items.md#item-identify-and-repair-windows-arc-ui-1731) and corrects IS5, IS9 and IS12.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6387-1 | still pointer (0x573850, mouse type 0, code 7; modes 5 and 6) | With no item held, the item under the pointer is compared with the remembered one (0x681458). The same: nothing. Another: remembered, described in the message window (0x57CCF0), quoted (0x5786C0, 0x578760), and the redraw shows the line and the price at once. None: the remembered item, the quote line and the price (-1) are cleared; the description stays in the message window. | Original |
| R6387-2 | left release (0x574605) | Any item under the pointer, remembered or not, is quoted again and paid for at once when the kept price is above 0. The branch asks for no earlier click and no press; the remembered item is not changed. | Original |
| R6387-3 | the tail of the release (0x5746DB) | Whatever the click did, the first byte of the line's text (0x68241C) and the price are reset and the window is redrawn. The "no money" line is written straight before that and is drawn by nobody; a refusal line is wiped in the same event. So a click that paid nothing looks like a click that did nothing. | Original (doubtful behaviour: `ServiceClickClearsLine`; Steamwoven leaves that answer on the line) |
| R6387-4 | the release of the reply click ([DH10](ui-audio.md)) | The window a reply opens takes the release of that click as any other, so an item that lies under the pointer is paid for before the player saw the window. | Original (doubtful behaviour: `ServiceReplyReleasePays`; Steamwoven only quotes it) |
| R6387-5 | the services' tails (0x467440; 0x4C8E60) → 0x4EE3A0 → 0x4604F0 → 0x57CCF0 ([XR4](spell-runs.md)) | After the payment the served item is described anew in the message window, so an identified item shows its true name and values at once. | Original |

Where a player meets it: ask any smith or merchant who offers it to identify or repair an item.
