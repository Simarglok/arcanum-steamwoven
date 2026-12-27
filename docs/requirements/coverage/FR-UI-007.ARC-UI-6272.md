# [FR-UI-007](FR-UI-007.md), ARC-UI-6272

A save of another map chosen over a standing scene, whose map does not load, keeps its window: the load window, in play and in the main menu, comes back with its row and says `MainMenu.mes` 5001 with icon 442 and sound 3004, and "Last Save" gives the menu back with the same text and sound; the cause is in the log (ledger MW33, LS6, MM4). The game that was running goes on whole: hero, followers, clock and log. The native smoke holds all of it (`failed-load-over-scene`). The status does not change.
