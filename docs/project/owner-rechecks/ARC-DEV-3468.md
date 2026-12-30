## ARC-DEV-3468 — the project's icon on the Mac and at the start (2026-12-30)

The macOS package shows the wheel on a parchment tile, which turns to dark iron in the Dark icon style. The start-up splash
shows the project icon instead of Godot's logo. The original has none of this: compare with the picture you chose.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Open the folder of the new macOS package in Finder, then start the game and look at the Dock. | The wheel on parchment in both places, no grey tile. | open |
| 2 | System Settings, Appearance, icon style Dark; look at the same icon in Finder and in the Dock, then set your style back. | The wheel on the dark iron tile. | open |
| 3 | Start the packaged game and watch the first second. | The wheel on a dark ground, no Godot logo, and the launcher appears on the same ground. | open |
