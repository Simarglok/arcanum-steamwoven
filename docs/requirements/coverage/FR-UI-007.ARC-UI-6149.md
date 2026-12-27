# [FR-UI-007](FR-UI-007.md), ARC-UI-6149

The load and save windows tell a failed load by `MainMenu.mes` 5001 and a failed save by 5003, stored, with icon 442 and sound 3004, in the open window, whose list and selection stay; the cause is in the log. Confirm and Delete with nothing selected, a delete and the kept auto-save (asked for first) say nothing (ledger SL6, MW33). Unit tests hold the list's rules, the self-test a damaged save, the native smoke a load that fails. The status does not change.
