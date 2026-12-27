# The light of a door and a window (ARC-RENDER-6385)

Read on 2026-12-27 by this task (one reader, F1, no oracle run) in the exports of the retail 1.0.7.4 executable; the portal branch of 0x4DC210 also in the
disassembly at 0x4DCD13 to 0x4DCDFB.

| ID | Function | What it does | Verdict |
| --- | --- | --- | --- |
| R6385-1 | object colour 0x4DC210, portal branch | The art's rotation (0x502880) counts as odd, an even one as the next odd one. The light is taken at the middle of the tile edge the portal stands in: rotations 1 and 7 (the far edges) on the portal's own tile, at (+20, −10) and (−20, −10) from its centre; 3 and 5 (the near edges) on the tile beyond the edge (map y+1 and x+1, step 0x4B8FF0), at (−20, −10) and (+20, −10) from that tile's centre. Beyond the edge of the map the own tile stays. The object's offsets (fields 3 and 4) take no part. | reconstruction slip: ours took the class of the own tile and the point at its centre plus the offsets; repaired in both settings |
| R6385-2 | sampler 0x4D89E0 from that branch | The start is the indoor or outdoor ambient by the class of **the sampled tile** (0x4D70B0, 0x5038C0), plus or minus every light over the point, with no front-side test as a wall has. One colour for the whole sprite. No branch for an open or a closed portal, for day or night, no extra darkening. | in the original |
| R6385-3 | object colour 0x4DC210, wall branch | Rotations 0 and 6 start from the class of the own tile, 2 and 4 always from the outdoor ambient. So in an outer wall with outdoor ground before it, the wall and its shutter start from the same colour. In an inner wall on a near edge the original itself draws the portal with the indoor and the wall with the outdoor colour. | in the original; ours does the same |
| R6385-4 | palette callback 0x4DE0B0 | Tints the palettes of portals and walls alike with the outdoor colour. | in the original |

Not settled: from which palette the hardware path builds its texture (0x505060 was read in part). Walls and portals share that path, so it cannot tell them apart.

## The street of the owner's report

Shrouded Hills, scheme 1, 8 o'clock: outdoor (241, 230, 238), indoor (74, 80, 98). The doors and shutters stand on the indoor tiles of the houses. Mean colour of
the opaque pixels of the art's own palette, and the same after the light:

| Portal | Art | Tile, tile beyond | Light before | On the screen before | Light now, as in the original | On the screen now |
| --- | --- | --- | --- | --- | --- | --- |
| shutter at 90262,84152 (rotation 5) | (56, 48, 41) | indoor, outdoor | (74, 80, 98) | (16, 15, 16) | (241, 230, 238) | (53, 43, 38) |
| door at 90259,84154 (rotation 3) | (36, 30, 23) | indoor, outdoor | (74, 80, 98) | (10, 9, 9) | (241, 230, 238) | (34, 27, 21) |
| wall at 90262,84151, for comparison | (104, 104, 102) | indoor | (241, 230, 238) | (98, 94, 95) | the same | the same |

Measured on the game's own picture at 8 o'clock (mean inside the outline; the door over both leaves, so not the exact pixels of the table):

| Portal | Before, HD off | Before, HD on | Now, HD off | Now, HD on |
| --- | --- | --- | --- | --- |
| shutter | (16, 15, 16) | (17, 16, 16) | (53, 43, 38) | (53, 43, 38) |
| door | (11, 10, 10) | (12, 10, 10) | (35, 28, 23) | (35, 28, 23) |

The art is dark, about half or a third of the wall's, and the light made it three times darker again. The HD relit look adds nothing by day: its term is weighted by how
dark the ambient is, and world art is the original's in both settings.
