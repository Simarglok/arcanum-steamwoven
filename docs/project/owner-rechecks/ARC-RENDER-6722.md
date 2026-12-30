## ARC-RENDER-6722 — the ground stays whole when the world is zoomed far out in a large window (2026-12-30)

On a Mac, a large window with the world zoomed almost all the way out made the picture stop for seconds, and after it the ground could stay torn: the same pieces of ground several times with straight cuts between them. In the game only a gamepad's trigger zooms that far, with HD off and Options > Controls not on A Direct; with HD on the zoom has whole steps. The original has no zoom.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | HD off, Options > Controls on Original, a window of 2560 × 1440 or full screen, the Crash Site: hold the gamepad's left trigger until the world is zoomed out as far as it goes, then the right trigger until it is near again. Twice. | The picture does not stop. The ground is whole at every zoom. | open |
| 2 | Zoomed far out, change the window between Windowed and Fullscreen and back, then hold the right trigger until the hero is near. | The ground is whole, without repeated pieces or straight cuts. | open |
