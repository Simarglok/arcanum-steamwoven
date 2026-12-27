## ARC-UI-6312 — the world map refuses in the game's own words (2026-12-27)

When the world map could not open, or a route point could not be set, the game was silent or showed English words of the project. Now the message window at the bottom shows the game's own text, in the language of your game files.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | While an enemy attacks you, press W. | The map stays closed, you stay in combat mode and the message window shows the game's text that the map cannot be used in combat. No sound. | open |
| 2 | Travel over the world map until a random encounter stops you, and press W at once (within 4 seconds). | The map stays closed and the message window shows the game's text for it. After 4 seconds W opens the map, unless enemies attack you. | open |
| 3 | On the world map click a place behind mountains or water that cannot be reached. | No route point appears. The message window shows the game's text, nothing is written on the map. | open |
| 4 | In a town with a town map press W and click your own marker. | No route point appears. The message window shows the game's text that the path is blocked. | open |
| 5 | Set six route points on the town map, then a seventh. | The seventh is refused with the game's text in the message window. | open |
| 6 | In a cave or a house that is a map of its own, press W. | The message window shows the game's text that the map is not available. (The original may open the map there without travel; that is issue #6348.) | open |
