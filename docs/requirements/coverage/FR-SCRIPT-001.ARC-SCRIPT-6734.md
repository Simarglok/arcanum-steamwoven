# [FR-SCRIPT-001](FR-SCRIPT-001.md), ARC-SCRIPT-6734

The talk a deferred call, a used object, a door or a container script asks for is tested inside the script's run, as a heartbeat's is and as in the original (0x447282 calls 0x567460), so a run or a combat focus the NPC gets afterwards does not refuse it (ledger [R6734-1 to R6734-3](../../research/ledger/ARC-SCRIPT-6734.md)). Tests: `AreaWaitingScriptTalkTests`; smoke stages `talk-teleport`, `door-talk`, `scenery-use`. The status does not change.
