# The rectangle and the regions of a text bubble (ARC-UI-6568)

2026-12-28, F1 unless a row says otherwise: the exe exports read by one reader, nothing run. Source: [#6568](https://github.com/Simarglok/arcanum-steamwoven/issues/6568). It continues [TB1 to TB27](ui-audio.md) and corrects TB14's "absolute screen constants".

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6568-1 | window build 0x557810, bubble init 0x4D5B80, resize 0x4D5E20 (only from 0x5578E0 through 0x4025C0 and 0x40ECE0), slot choice 0x4D6410 | The rectangle a bubble must lie in is the game view: with the strips shown screen (0, 41, 800, 400), with them hidden (0, 0, 800, 600). In the default launch the window itself is 800 x 400 at y 41 and never changes; with `-fullscreen` it is 800 x 600 at y 0 and the bar toggle changes only the rectangle in it. All four edges are inclusive; no slot fits: slot 0, unclamped. | Built in HD "Original 4:3" and with HD Off ([#6572](https://github.com/Simarglok/arcanum-steamwoven/issues/6572)) |
| R6568-2 | anchor 0x4B8680 and 0x4D6410, draw 0x4D5F10 | The anchor and the bounds x 380 and 420, y 190 and 290 are counted from the game window's top left. With `-fullscreen` that is the screen's: y 190 and 290 with the strips shown and hidden. In the default launch they stand at screen y 231 and 331. | The viewer has the `-fullscreen` bounds in both looks, the only run in which the original's bars can be hidden; settled in [#6572](https://github.com/Simarglok/arcanum-steamwoven/issues/6572), below |
| R6568-3 | bar toggle 0x5578E0, F10 branch in 0x401560 | It works only with `-fullscreen` (0x64C680). It moves neither the window nor the scroll origin, and a live bubble keeps its slot, so one placed with the bars hidden can lie under a strip once they return. | In the original |

Decision (coordinator, 2026-12-28, ARC-UI-6572): the bounds stay 190 and 290, not the default launch's 231 and 331, because our strips can be hidden, which the original allows only with `-fullscreen`, and one set of bounds with the strips shown and hidden keeps a line from jumping on F10.

Not settled: that the strips are drawn over the game window with `-fullscreen` (F2). Screen pixels were not observed.
