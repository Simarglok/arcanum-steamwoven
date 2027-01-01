# The gamepad's look starts in the prototype

Owner decision 2027-01-01 ([#7081](https://github.com/Simarglok/arcanum-steamwoven/issues/7081)): the [prototype](../ui/console-interface/pad-prototype.md) in `tools/pad_prototype` is the working tool for the look and the handling of the
gamepad's interface, and it grows with the work. Variants are judged in one picture and in motion, not on sheets.

## When a task starts there

| The task | Starts in |
| --- | --- |
| A new element, a new style, another motion or another way to handle something with the pad | the prototype |
| A choice between variants that the owner makes | the prototype: the page and the line of each variant |
| Building what was chosen there | the game, with the numbers of the prototype's table |
| A fault in the game (covered text, wrong size, a part missing), a rule, a text | the game |
| A part of the kit that all screens share | `tools/pad_kit`; the prototype shows it at once, as it reads the same files |

When the game has to differ from the prototype (a place, a number, something the game does not know), the same PR changes the prototype too, or names an issue that does.

## Who does what

| Who | Does |
| --- | --- |
| Designer's model (Codex; which one: the coordinator) | Ideas, a plan of the variants with their numbers, reviews of the look from pictures and the page. Writes no code of the repository |
| Claude worker | Every line of the prototype and of the game, the checks, the pictures for the review |
| Coordinator | Hands the findings of a review to the worker, decides small choices of the gamepad and says so |
| Owner | Plays the page with the pad and chooses; the answer is the line of the choice |

## The steps

1. The issue names the element and the scene it belongs to. A worker adds it to that scene, or [a new scene](../ui/console-interface/pad-prototype.md#adding-a-scene), from the designer's plan.
2. `./arcanum pad-prototype --check` passes. Pictures for the review come from `check.mjs --art --pictures` and go into the [image archive](tasks.md#review-publication-and-merge), never into git.
3. The designer's model reviews; the findings that hold are built. Each round adds one to `round` in the table of its scene.
4. The owner gets the path that the command prints and the lines to compare. The line of the answer goes into the issue, and the first set of the scene becomes that choice.
5. The PR of the prototype merges by itself. The task for the game follows and takes the numbers over.

A change of `tools/pad_prototype` alone is no change of what the player sees: it needs no composite and no answer of the owner before its merge.
