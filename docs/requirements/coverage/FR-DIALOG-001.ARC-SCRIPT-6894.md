# [FR-DIALOG-001](FR-DIALOG-001.md), ARC-SCRIPT-6894

A reply picked from an NPC that can no longer speak (it died, fell unconscious, fights or flees while the window was open) runs no action and ends the talk, in both rule modes; a trainer or healer takes no gold then ([can-speak test of a reply](../../scripting/dialog-conversation-runtime.md#can-speak-test-of-a-reply)). Tests: `DialogSpeechTests`, `DialogTrainerTests`, `AreaSilentSpeakerTests`; opt-in `DialogSilentReplyCensusRealDataTests`. The status does not change.
