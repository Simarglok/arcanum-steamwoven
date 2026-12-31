## ARC-WORLD-6857 — the background "Bandit" starts the game with its gun and bullets (2026-12-31)

A new character with the background "Bandit" could not start the game: the opening shop showed no merchant and Accept answered that the new game is refused. Now he starts with his revolver and 50 bullets, as in the original. The same in both rule settings.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | New Game, New Character, a human man or woman, the background "Bandit", a name, Accept, and Accept again in the character editor. | The opening shop opens with its merchant. The hero's side shows the revolver, one pile of bullets and the suit; the bullet counter reads 50, the gold is 0. | open |
| 2 | Accept, and open the inventory once the game has started. | The game starts. He holds the revolver and wears the suit; the pile of 50 bullets lies in the bag. | open |
| 3 | Fire the revolver a few times, save, load the save. | Each shot takes its bullets from the pile, and the loaded game has the same count as before the save. | open |
