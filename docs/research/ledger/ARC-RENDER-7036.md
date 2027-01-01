# The shadow under a critter on dark ground (ARC-RENDER-7036)

Source: [#7036](https://github.com/Simarglok/arcanum-steamwoven/issues/7036), a report of the owner of 2027-01-01. Nothing new was read in the executable: the original's facts are [R6237-4 and R6237-5](ARC-RENDER-6237.md).

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R7036-1 | blitter 0x505EB0 | The picture of a shadow times its grey is taken off the ground as a fixed amount, down to black. The picture reaches 184 of 255, the grey 232 and more by day, so all but the lightest ground is black in the middle of the shadow and loses its drawing. | Doubtful behaviour: Original switch `ShadowTakesFixedAmount`. Steamwoven takes a part of what the ground shows |

**Steamwoven.** With `p` the picture (0 to 1) the ground keeps `1 - s * (1 - (1 - p)^3)` of its brightness. The curve fills the picture, which is dark in its very middle alone. `s` is 217 of 255 for the round shadow (`AreaShadowRules.PartTaken`, 85 %),
the same at every hour and indoors, so nothing jumps between the hours. A shadow cast by a light has that times the light's own part of the light at the place, `(light - ambient) / light`, less a seventh for each step of distance, and every shadow in water
times 92/255, as in the original. Under the Original rules nothing changed: 255 stands for the value by day that the original reads past its table.

**Compared** on the owner's save and on lighter ground, grass and stone, with HD on and off, at 6:00, 9:00, 18:00, 0:00 and indoors: the fixed amount at 255, 150, 110 and 75, and the part at 60 % and 85 %. At 150 and 110 dark planks were still black; 75 left a
brownish stain that was nearly gone at night; 60 % was hard to see on the planks. The agent built 85 %; the owner's word on it is asked for in the pull request.

The smoke stage `object-shadows` counts the pixels under both sets of rules.
