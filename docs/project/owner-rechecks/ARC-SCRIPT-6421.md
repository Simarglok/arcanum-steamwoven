## ARC-SCRIPT-6421 — the guards of Qintarra warn a murderer (2026-12-28)

Two guards on the Qintarra map have no conversation of their own; a script starts theirs. It never opened. Now it does, once, when the hero is known for the massacre of Stillwater.

| # | Step | Expected, as in the original | Status |
| --- | --- | --- | --- |
| 1 | With a hero who has the reputation for killing the people of Stillwater, come to Qintarra and walk up to the guards. | A guard starts the talk himself: the dialog window opens with his warning that he knows what the hero has done. | open |
| 2 | Choose the reply that you are leaving. | The window closes. The guards do not start this talk again. | open |
| 3 | Load the save from before step 1 and choose the reply that threatens them. | The guard answers with one last line, the window closes and the fight begins. | open |
| 4 | With a hero without that reputation, walk up to the same guards and click on one. | Nobody starts a talk; after the click the guard says one line over his head and no window opens. | open |
