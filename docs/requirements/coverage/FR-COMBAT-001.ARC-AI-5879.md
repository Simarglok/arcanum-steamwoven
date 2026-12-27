# [FR-COMBAT-001](FR-COMBAT-001.md), ARC-AI-5879

Outside a round a companion follows the hero by the original's run: one gait from start to end, segments walked without a look at the hero, a blocked step ends the run, and a companion that cannot act stands ([R5879](../../research/ledger/ARC-AI-5879.md)). Three switches keep what plays worse in Original: `FollowWaitsForAiPass`, `FollowRunEndsBesideLeader`, `FollowerAlwaysRuns`. The status does not change.
