# [FR-UI-007](FR-UI-007.md), ARC-UI-6533

With HD on, eight interface fonts (ART 27, 28, 171, 230, 301, 327, 371, 483) are drawn from one table of places, `AreaHdFontPlaces`: the player's font file in the HD pack or a free font of the project, else the place's fallback, else the original's font ([how](../../ui/steamwoven-interface-fonts.md#the-fonts-of-the-places-arc-ui-6533)). With HD off the original's fonts draw as before. The choice in the launcher is [#6532](https://github.com/Simarglok/arcanum-steamwoven/issues/6532). The status does not change.
