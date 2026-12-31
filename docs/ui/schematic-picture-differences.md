# Schematic pictures that do not show the item they make

Which record pictures of the schematics window show another object than the one the schematic makes, for [#6174](https://github.com/Simarglok/arcanum-steamwoven/issues/6174): the owner returns to them after the HD pack (2026-12-26). On 2026-12-30 the owner accepted six redrawn pictures by look: with the HD option on they show the made item ([below](#what-hd-shows-now)); with it off every picture stays the original's. The other HD pictures, except 600 (its row below), keep the drawing of the original ([drawing style of the schematic records](steamwoven-interface-trd.md#drawing-style-of-the-schematic-records-arc-ui-4240)).

All 134 schematic pictures and all 126 schematics of the installed game were compared on 2026-12-26: the original picture beside the inventory and paper-doll art of the made item. That was one look, "first look" below. The arts 510 and 532 to 554 (#4240) and 562, 569, 589 to 600, 618, 619, 621, 622, 657 to 664 (#4241) and 689 to 709 (#4242) had a second look ("two looks"); the slices #4243 and #4244 give theirs to their own records and add what they find here; "measured" is a reading of the original's pixels, told below the table. `python3 -B tools/steamwoven_ui/schematics/schematic.py items --arts ART` prints a schematic's product and ingredients with their art.

The pictures of the comparison are in the local image archive, not in git: `ARC-UI-6174/composite/` (every picture beside its item; `ARC-UI-6174-mismatch.png` holds the rows below) and the studies `ARC-UI-4240-study-553.png` and `ARC-UI-4240-study-539.png` in `ARC-UI-4240/composite/`.

## Another object than the product

| Art | Schematic | The picture shows | The schematic makes | Difference | How certain |
| --- | --- | --- | --- | --- | --- |
| 515 | Illuminated Decoy (5050 of the table) | the Clockwork Decoy | 15176, the Medical Arachnid, with the picture of the folded spider; the same product as the table gives schematic 5040 (corrected there by DF8); since DF9 (ARC-TECHNOLOGY-6636) 5050 makes 15170 | another item; a slip in the original's table: its item 15170, Illuminated Decoy, exists, has the decoy's picture and is made by no schematic | read in the table and the texts ([#6636](https://github.com/Simarglok/arcanum-steamwoven/issues/6636)) |
| 530 | Hallucinite | a holder with a hole and three vials pushed through it | three loose vials | partly: the holder | first look |
| 533 | Healing Jacket | a long coat with sleeves and a high collar, devices fixed inside | the Regenerative Jacket (`i_regenarmor_m`): a short sleeveless leather corset with crossed straps and round buckles | another item | two looks |
| 553 | Feather-Weight Chainmail | the Mithril Chainmail, drawn from its paper doll `p_mitheralchain_m`: collar, short sleeve, lacing, five straps, belt | the Feather-Weight Chain (`i_featherweightchain_*`): an open net without sleeves and collar, three straps across, a round plate below | another item | two looks; laid over each other, picture and doll fit in every part |
| 597 | Dynamite | three tubes tied with string, no fuse | the same bundle with a long fuse (`i_dynamite`) | partly: the fuse | two looks |
| 619 | Helmet of Vision | an open helmet of the Greek kind: two eye openings, a nose guard, two long cheek pieces | a closed helmet with a barred visor (`HelmetOfVision`) | another item; no item art of its schematic shows the drawn helmet | two looks |
| 709 | Time Bomb | a plain wooden crate | a gift box with a red bow | another item | two looks |
| 600 | Trap Springer | the left part with the spring lies loose: its two arms end in the air | the tool put together (`i_trap_spring01`): both arms bend and go behind the brass toothed wheel | partly: the arms. **The HD drawing differs from the original on purpose** (owner, 2026-12-29: the left part "is simply torn off" the right one, and the inventory shows what joins them): it is drawn put together | two looks |
| 725 | Compound Bow | the bow without its strings, with two spoked wheels: the upper one clear, the lower one nearly lost in the light (see below) | the bow with two strings and a wheel at each end (`i_bow01`) | partly: the strings | measured |
| 767 | Droch's Warbringer | the Hand Crafted Flintlock, the subject of picture 622 | a revolver with several barrels and a green grip | another item | two looks; pictures 767 and 622 are equal pixel by pixel |

The lower wheel of 725 was read in two ways (#4243: no wheel; #6178: a very pale one). Measured for #6347 on the original picture minus the common paper: round the end of the lower limb lie broken arcs of a ring: at the left (x 16 to 18, y 165 to 170 of the 295 x 225 picture) 8 to 29 levels darker than the paper, at the right (x 36, y 164 to 168) 18 to 25, below (y 181 to 183) under 10. It is one ring about 20 units wide, where the item has its second wheel. So the original shows two wheels, and the HD drawing has both.

### What HD shows now

Owner's decisions of 2026-12-30 (ARC-UI-6174; [how they are made](steamwoven-interface-trd.md#records-that-show-the-made-item-arc-ui-6174)):

| Art | HD picture |
| --- | --- |
| 515 | unchanged: the drawing is right, the slip was in the original's table and is corrected by [DF9](../formats/data-fixes.md#schematic-products-df8) ([#6636](https://github.com/Simarglok/arcanum-steamwoven/issues/6636)) |
| 530 | the three ampoules in the loops of a leather bandolier, the owner's choice. Named exception to the fit bound: the height is scaled by 0.965, 3.5 % against the 3 % allowed (overlap 0.964, outline 0.950, both in bounds); accepted by look, the bound itself is unchanged |
| 533 | the Regenerative Jacket |
| 553 | the Feather-Weight Chain |
| 597 | the accepted bundle with a long fuse. The generator refused the request; the fuse is drawn by rule over the accepted ink |
| 619 | the closed helmet with the barred visor |
| 709 | the gift box with the bow |
| 725 | the bow of the original's picture, without strings, with both wheels drawn whole; the owner accepted it on 2026-12-31 ([#6347](https://github.com/Simarglok/arcanum-steamwoven/issues/6347)) |
| 767 | the original's picture, the pistol of 622, drawn anew; the owner accepted it on 2026-12-31 (#6347) |

Looked at and not counted: 523 (Explosive Grenade: rows of spikes, plain ribs in the small icon), 513 and 592 (Revitalizer: thin arcs above the lid, thicker tubes in the icon), 366 and 569 (the machine unfolded, the item folded; two machines, not one picture), 595 (Charged Ring: a signet ring with an oval setting, the tiny icon shows a glowing band from the side), 689 (Wheel Clan Spectacles: only the view differs, the owner looked at it), 703 (Electro-Armor: the picture is the item mirrored), 549 (one picture for the Balanced, Charged and Envenomed Swords, which differ only in colour and glow).

The pictures 657 to 664 are the title pages of the eight disciplines: emblems, whose rows in the table name a stand-in product. 659 (Explosives) shows a round bomb with a burning fuse, while its stand-in product is a bundle of dynamite. The owner decided on 2026-12-30 (#6347) that the bomb stays: it is the well-known sign of explosives.

The arts 710 to 730 (#4243) had a second look on 2026-12-27: 710 to 724 and 726 show the item they make, 725 is in the table. Looked at and not counted: 716 (Charged Accelerator Gun: its rear end has two ribbed spools, an open frame in the icon). 727 to 730 are equal to picture 598 pixel by pixel.

The records of #4244 (731, 733 to 741, 743, 768, 769, 807, 821) had a second look: each except 738 shows the item it makes. 738 could not be compared, because the art of its item, `i_elixir_of_hypnotic_suggestion`, is not in the installed game.

## Pictures without a schematic

No schematic of the installed game uses these pictures, so the player does not see them in the schematics window.

| Art | The picture shows |
| --- | --- |
| 534 | a pistol with a big round silencer, as `i_hushed_pistol` |
| 539 | a detector lamp lying on its side, as `i_magic_detector02`, which no item uses |
| 551 | the Feather-Weight Axe upright, as `i_ultralite_axe`; the schematic of that axe uses art 552 |
| 562 | nothing, it is blank |
| 692, 699, 727 to 730, 732, 742 | the Eye Gear of picture 598, eight times (692 and 699 are equal to it pixel by pixel) |
| 526 | a flared pistol with a drum of round tubes on top, the same pistol as in 534 but without the silencer; the item of that name (`i_pistol02`) has brass hammers there |
| 511, 529 | not described here |
| 789 | the Charged Axe, as `p_charged_axe` and `i_charged_axe` |
| 790 | the noise maker decoy, as `i_noise_maker_decoy`: a gear wheel above a ribbed dish |
| 513 | the Revitalizer; the table names its twin 592 |
