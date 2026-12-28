# [FR-DIALOG-001](FR-DIALOG-001.md), ARC-SCRIPT-6421

A script's dialog action opens its conversation with an NPC that holds no dialog script too, in both rule modes, whether or not the player has pointed at the NPC before ([NPC dialog greeting](../../scripting/dialog-greeting.md#generic-greeting-arc-dev-324)). Installed case: the heartbeat script 1570 of two Qintarra guards, script 1082 at node 49 ([TG11](../../research/ledger/scripts.md)). Such a start is still refused when the conversation can come from its node to an `lf` or `lc` operation (#3251).
