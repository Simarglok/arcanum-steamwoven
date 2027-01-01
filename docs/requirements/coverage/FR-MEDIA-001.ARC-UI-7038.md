# [FR-MEDIA-001](FR-MEDIA-001.md), ARC-UI-7038

The loading picture stands until the main menu has been drawn whole under it, with the movies played, skipped by a key, switched off or without a decoder; movie 8 still comes after the picture, and work left after it puts the picture back; between two movies the screen is black ([rules](../../research/startup-loading-picture.md#in-steamwoven)). Evidence: `StartupScreenTests` and, on original data, the smoke stage `start-screen`. The status does not change.
