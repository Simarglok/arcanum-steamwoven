# The gamepad's look starts in the prototype

Owner decision 2027-01-01 ([#7081](https://github.com/Simarglok/arcanum-steamwoven/issues/7081)): the [prototype](../ui/console-interface/pad-prototype.md) in `tools/pad_prototype` is the base on which the gamepad's interface is
developed. It is brought to the wanted look first and carried into the game after that; later improvements go the same way.

## The rule

- **A new page, element, look or change** of the gamepad's interface, of what it shows or how it is handled, is made in the prototype first. The owner looks at it there. Only then a task carries it into the game.
- **The task of the game** takes the numbers, names and colour roles of the scene over and compares its picture with the scene: both in one composite, same theme, size and text.
- **Only a fault** is mended in the game at once: a wrong word, a crash, something that cannot be read or reached. The prototype follows, in the same PR or by an issue.
- When the game has to differ (a place, a number, something the prototype did not know), the same PR changes the scene, or names an issue that does.
- A part of the kit that is new lies in `library/proposed/` of the prototype until `tools/pad_kit` has it.

## Who does what

| Who | Does |
| --- | --- |
| Designer's model (Codex; which one: the coordinator) | Ideas, a plan of the variants with their numbers, reviews of the look from pictures and the page. Writes no code of the repository |
| Claude worker | Every line of the prototype and of the game, the checks, the pictures for the review |
| Coordinator | Hands the findings of a review to the worker, decides small choices of the gamepad and says so |
| Owner | Plays the page with the pad and chooses; the answer is the line of the choice |

## The steps

1. The issue names the element and the scene it belongs to. A worker adds it to that scene, or [a new one](../ui/console-interface/pad-prototype.md#adding-a-page-of-the-interface), from the designer's plan. Several scenes can be built side by side: each is a folder that touches no other.
2. `./arcanum pad-prototype --check` passes. Pictures for the review come from `check.mjs --art --pictures` and go into the [image archive](tasks.md#review-publication-and-merge), never into git.
3. The designer's model reviews; the findings that hold are built. Each round adds one to `round` in the table of its scene.
4. The owner gets the path that the command prints and the lines to compare. The line of the answer goes into the issue, and the first set of the scene becomes that choice.
5. The prototype merges before the game's task and apart from it (a [train](tasks.md#trains) may carry it). The task for the game follows and takes the numbers over.

A change of `tools/pad_prototype` alone is no change of what the player sees: it needs no composite and no answer of the owner before its merge.
