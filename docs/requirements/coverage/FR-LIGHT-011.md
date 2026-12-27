# [FR-LIGHT-011](../lighting-time.md#fr-light-011) — Luminance for explicitly light-aware checks

Status: Partial — in the viewer

## Implemented

The darkness penalty for skill and attack checks is researched (ARC-RES-044, ARC-RES-030) and present in the rules: `SkillCheckRules.LightPenalty` (reason `Darkness`, reduced by the source's own light, absent for the undead and for masters of a range of skills), `AttackRules.LightPenalty`; the target's light and the source's own light are part of the attack and lockpicking facts (`LightLevel`, `SessionPickLockTarget.Light`), an NPC's own light is taken from its items (ARC-WORLD-106);

**ARC-MAGIC-1561:** the carried light of an NPC whose worn items the session recalculated (its best-items wield, a magick or tech point write) follows the worn items' light flags and its aptitude and is drawn in place of the saved light (ARC-RENDER-5731: also for a companion carried to another map) ([area lighting](../../rendering/area-lighting.md));

a darkness-penalty icon in the combat aim panel (ARC-UI-124);

**ARC-WORLD-1149:** the light level of a cell (`LightLuminance.Gray` over `AreaLocalLighting.LightLevel`: the grey, weights 0.30/0.59/0.11 of 255, of the colour an object there is lit with: tile ambient of the game hour, sector lights as animated, the lights creatures carry), which the viewer feeds into the hero's melee, ranged and thrown attack on an NPC (`SessionAttack.TargetLight`, `SessionHeroThrow.StruckLight`), the combat panel's hit chance (`QueryHeroAttackChance`), the hero's lockpicking of a portal and the spot roll of a trap object (its cell, `AreaTraps`), whatever the lighting toggle shows;

full light on a map without lighting;

**ARC-MAGIC-1229:** the live light of a lit eye candy (Illuminate on a critter or the hero, [IW2–IW6](../../research/ledger/spell-runs.md#small-executable-reads-illuminate-unseen-force-on-objects-disarm-arc-res-1109)) stands as a carried light where its object stands, so the sampler reads it while the spell holds and the value returns when it ends (stage `eye-light`);

**ARC-MAGIC-1280:** the overlay runs are saved ([saved runs](../../architecture/saved-runs.md#overlay-runs-arc-magic-1280)), so a loaded game shows the maintained glow again with no second cast (the stage `eye-light` saves and loads it).

An NPC's attacks on the hero and on others read the light of the target's cell (`AreaAiHost`), and so do a container's pick and a trap's disarming (ARC-UI-1127, ARC-SKILLS-1156); a concealed hero's or follower's margin reads the light at it (ARC-AI-1518, -1560).

**ARC-WORLD-6392:** a check on a door or window (the lockpick of the hero and of an NPC, the spot and disarm rolls of a trap on it) reads the light it is drawn with (`AreaLocalLighting.PortalLightLevel`), not its own tile's; an attack on one has no hit chance in the original ([ledger R6392](../../research/ledger/ARC-WORLD-6392.md)).

## Left

A throw at a door or another object rolls with the light of its tile, where the original hits without a roll: [#6465](https://github.com/Simarglok/arcanum-steamwoven/issues/6465).

The colour rules of 0x442520 and the display depth are not modelled (no issue).

## Documents

[Skills](../../research/skills-evidence.md), [combat research](../../research/combat-core-evidence.md), [hero attack](../../world/hero-attack-runtime.md)
