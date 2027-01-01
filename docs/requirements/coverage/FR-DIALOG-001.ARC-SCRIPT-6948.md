# [FR-DIALOG-001](FR-DIALOG-001.md), ARC-SCRIPT-6948

An NPC that is destroyed while the hero talks to it ends the talk at once, in both rule modes, and its script does not go on ([can-speak test of a reply](../../scripting/dialog-conversation-runtime.md#can-speak-test-of-a-reply)). Tests: `AreaSilentSpeakerTests`; opt-in `QuestScenarioTalkEndsWithItsNpc6948RealDataTests`. The status does not change.
