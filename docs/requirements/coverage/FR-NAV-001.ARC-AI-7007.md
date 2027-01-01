# [FR-NAV-001](FR-NAV-001.md), ARC-AI-7007

A step of a companion the AI host walks counts as begun only when the companion's body began it, in both rule modes: one its grid refuses meets no trap of the next tile, counts no run step and opens no door ([R7007-1](../../research/ledger/ARC-AI-7007.md)). Except: a first step given in the middle of another one is judged as it is given, so a hero who comes to its corner after that is not seen ([#7009](https://github.com/Simarglok/arcanum-steamwoven/issues/7009)). The status does not change.
