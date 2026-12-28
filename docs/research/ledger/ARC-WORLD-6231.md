# The restock of a holder far from the hero on the same map (ARC-WORLD-6231)

2026-12-28, one reader, the exports only, no oracle run. Source: [#6231](https://github.com/Simarglok/arcanum-steamwoven/issues/6231), found by the review of ARC-WORLD-5892.
It goes on from [RK2, RK3 and RK17](items.md) (the restock event), [R6391-3](ARC-WORLD-6391.md) (the merchant search) and [TL33](../../architecture/original-time-loop.md) (events of another map).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6231-1 | event check 0x45B620, handler 0x464180, body 0x463C60 | The event runs at its own game time however far the PC is on the open map. The check asks whether the object still exists, never whether its sector is loaded; NPCs and containers stay in memory while the map is open. F2. | Original |
| R6231-2 | event check 0x45B620 | An event of a destroyed object, or of one that cannot be found again, is freed without its handler: nothing is restocked and nothing is scheduled again. F2. | Original |
| R6231-3 | screen test 0x43DFD0 in 0x463C60 | An object outside the drawn area has an empty rectangle, so a far container is off screen and the merchant search runs. F1; whether the window origin (0x5E8808) is ever other than 0 was not followed (0x460FC0). | Original |
| R6231-4 | area search 0x440FC0, object list 0x440B40 | The area lies around the container. For NPCs the list walks an index of the whole map and loads no sector, so a merchant in a sector that is not loaded is found where it last stood. F1. | Original |

## What is built

The project holds one window of the main map, so the event of a holder outside it waits and runs when a window lists the holder ([barter](../../world/barter-runtime.md)). Both rule modes do the same.

## Limits

- The merchant is looked for where it stands when the window opens, not where it stood at the event's time: a merchant that had walked off its chest then can stand beside it now, or the other way round.
