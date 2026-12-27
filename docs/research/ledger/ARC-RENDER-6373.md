# The size of a spell missile (ARC-RENDER-6373)

Source: [#6373](https://github.com/Simarglok/arcanum-steamwoven/issues/6373). It continues [R6290-2](ARC-RENDER-6290.md). Prose and addresses only. The 1.0.7.4 executable, 2026-12-28.

| ID | Function (address) | Original 1.0.7.4 | Verdict |
| --- | --- | --- | --- |
| R6373-1 | object rectangle 0x43DFD0 | With parameter 0, as the body pass calls it, the rectangle is the body frame's size and hotspot times the object's scale (field 12). The percent of an eye-candy art's index does not reach it. With parameter 2 the same art in an overlay slot of field 6 takes the percent. | Original (kept), both rule modes |
| R6373-2 | missile prototype (0x4248A0, 0x4685A0, 0x468860) | The executable asks for prototype 5028, whose file is number 5048 (0x468860 adds 20). It is a projectile (type 4) with the object scale 100 and without the shrunk flag. | Original |
| R6373-3 | missile arts (entry 6·spell + 1) | 4 of the 12 installed missiles have an index with a percent: spells 0 (Disarm) and 2 (Unseen Force) at 50, spells 16 (Stone Throw) and 122 at 75. The original draws them at 100. | Original (kept) |

**Evidence.** R6373-1 stands on two proofs beside each other: the reading of the exported function, and one run of it in the emulator of the
[function oracle](../original-executable-check.md#function-emulation-oracle) with a model written for this question (class 14 arts of all eight indices in field 1, the do-not-light flag, 3,200 random frames,
offsets and scales from 25 to 125; the frame, field and screen calls are stubs). No body rectangle depended on the index: at scale 100 all were the frame's own size, at another scale the frame times that scale (within
one pixel; the rounding itself is R6290-1). In the control the same arts as an overlay took their 50 to 200 %. The model was not kept as a registered oracle function, so there is no receipt.
R6373-2 and the numbers of R6373-3 are held by `AreaSpellMissileBodyTests` (opt-in `DAT_ROOT`).

**Where the percent came from.** The viewer had it since the missile was first drawn (commit de01cbacc, ARC-MAGIC-018). That change gave no evidence for it: its SM2 row says nothing about a size, and its own table of differences
already said that the original draws a missile at its object's scale. It carried over the rule of eye-candy parts (EC12), which holds for the overlay slots only.

**What the viewer takes.** `AreaSpellMissileBody.Place` draws the frame at its full size around its hotspot. The missile object has no scale of its own that could change, so none is passed.

**Left.** The light of a missile's entry (0x458C00) is still not drawn, see [the differences](../../world/spell-cast-host.md).
