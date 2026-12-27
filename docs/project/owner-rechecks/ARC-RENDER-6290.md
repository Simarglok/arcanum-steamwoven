## ARC-RENDER-6290 — the size of small and large creatures (2026-12-27)

A creature that is not drawn at full size was up to one pixel too small and one pixel off its place. Now its size is rounded as in the original. The difference is hardly visible; the check is that nothing else moved.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Stand near a small animal by the crash site and let it walk and stop. | It does not jump when it starts or stops, and its feet stay on its tile. | open |
| 2 | Point at it and click it. | The coloured ring lies at its feet; the click works on the animal where it is drawn. | open |
