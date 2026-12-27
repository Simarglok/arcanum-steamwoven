# [FR-MAGIC-007](FR-MAGIC-007.md), ARC-MAGIC-5765

A spell that takes the hero's weapon (an enemy mage's Disarm) takes a found, bought or made one as well as a starting-kit one, unless it carries item spells, and with the `auto switch` setting on the hero wields the best weapon it still holds, as at the end of the original's damage step 0x4B4390 ([R5765-1 to R5765-4](../../research/ledger/ARC-MAGIC-5765.md)).

## Left

A spell that cripples an arm would not drop what the arm held; no installed spell does it (#6324).

The hero's worn weapon that carries item spells stays in the hand (#6327).
