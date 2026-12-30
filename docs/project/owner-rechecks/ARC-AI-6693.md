## ARC-AI-6693 — a companion told to spread out (2026-12-30)

After the order "spread out" a companion near the hero kept a run that counted as an action: its turn in a turn-based fight waited for it, and its
loyalty was not checked. Now it counts for neither.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | Give a companion the order to spread out, stay near them, and start a turn-based fight at once. | The companion attacks or passes its turn without a wait, and the round goes on. | open |
| 2 | With a companion spread out and standing near, do something they hate (attack a peaceful townsman, for example). | They complain or leave within a few seconds, without the hero having to walk away first. | open |
