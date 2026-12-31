# The hero says every order (ARC-UI-6895)

2026-12-31, F1: one reader, the functions read in the decompiled C of the retail 1.0.7.4 executable; nothing run. Source: [#6895](https://github.com/Simarglok/arcanum-steamwoven/issues/6895), gap G5 of [ARC-RES-6888](ARC-RES-6888.md).
It continues OL1, OL2 and OL14 ([social](social.md#companion-orders-and-loyalty-arc-res-064)) and BM5f, TB3, TB19 and TB28 ([interface](ui-audio.md)). Prose and addresses only.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6895-1 | keys 0x54DE50 and 0x4C3BE0, menu pick 0x56B180, order 0x4C31A0, callback 0x568430 (set by 0x567330), speech display 0x568540 | Each order reaches 0x4C31A0 as a text. After the sleeping filter it goes to the callback at once, without a listener or a voice, before the followers are looked at; so it is said also when nobody is reached. The display removes the speaker's old bubble and makes a new one in the PC's colour for the usual time. It turns nobody (no listener) and writes nothing to the message window. | Original, built in both rule modes (`AreaOrderVoice`, `SayOrder`) |
| R6895-2 | preset copy 0x4C3BE0, order 0x4C31A0 | The text is handed on as it is, so the `#` before the installed texts of F1 to F5 is seen in the bubble. | Doubtful behaviour: kept in Original, left out of the bubble in Steamwoven (`OrderBubbleShowsMark`), whatever sent the order |
| R6895-3 | preset copy 0x4C3BE0, order 0x4C31A0 | F6 is a text like the others: said, moving the filter's counter for a hero who is out, and naming no follower (OL14). | Original, built in the Original rules; in Steamwoven F6 is "follow" (D2) and he says the same text (a keyword of "follow" when the text is none) |

Not read: the text of an order with more than 127 characters (the copy's buffer).
