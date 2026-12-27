# [FR-SOCIAL-004](FR-SOCIAL-004.md), ARC-AI-5766

The attack order works on a door, a window, a container, a scenery, a trap and an item on the ground: the follower locks on it, walks up, wears it down with its own weapon and follows its leader again once it is broken ([R5766](../../research/ledger/ARC-AI-5766.md)). A trap or a script on the object runs for the follower. An object it cannot break: Original strikes for ever, Steamwoven gives up (`OrderedAttackOnUnbreakableNeverEnds`).
