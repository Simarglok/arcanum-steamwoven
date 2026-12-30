## ARC-RENDER-6722 — the ground stays whole when the world is zoomed far out in a large window (2026-12-30)

On a Mac, a large window with the world zoomed almost all the way out made the picture stop for seconds, and after it the ground could stay torn: the same pieces of rock several times with straight cuts between them. A change of the window's size at such a zoom could do it too. The original has no zoom.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | HD off, a window of 2560 × 1440 or full screen, on the main map: zoom the world out with the wheel as far as it goes, then back in, twice. | The picture does not stop. The ground is whole at every zoom. | open |
| 2 | Zoomed far out, change the window between Windowed and Fullscreen and back, then zoom in to the hero. | The ground is whole, without repeated pieces or straight cuts. | open |
| 3 | The same as step 1 with HD on. | The same. | open |
