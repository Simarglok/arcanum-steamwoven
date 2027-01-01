## ARC-UI-6921 — the mouse hint of a spell tells its number (2027-01-01)

Steamwoven rules, mouse and keyboard. The hint of a spell in the message window tells in red, right of the spell's name, what the spell does now and the most it can reach. A is the hero's aptitude for magick on the meter of the character sheet; a drop of the fraction is meant everywhere.

| # | Step | Expected | Status |
| --- | --- | --- | --- |
| 1 | Character sheet, page of spells, Necromantic black, rest the pointer on Harm. | "Damage: N (max 40)", N = 3 + 37 x A / 100: 3 at A 0 or below, 15 at A 34. Willpower, fatigue and text stand as before. | open |
| 2 | Put Harm on a hotkey, rest the pointer on it. | The same number. | open |
| 3 | Put on or take off something that changes A, rest the pointer on both again. | N has moved with A in both. | open |
| 4 | At A 100, or with the fate point "spell at maximum" armed, the same spell. | "Damage: 40", no bracket. | open |
| 5 | Force, Shield of Protection; Earth, Strength of Earth; Necromantic white, Minor Healing. | "Resistances: +N (max 50)", N = 25 + 25 x A / 100; "Strength: +4"; "Heals: N (max 30)". | open |
| 6 | Force, Disintegrate; Earth, Call Earth Elemental. | "Kills"; no number, and the description stands whole. | open |
| 7 | Keep up Shield of Protection, rest the pointer on it in the bar on top. | The same hint as on the sheet. | open |
| 8 | New character, editor, page of spells, Harm. | "Damage: N (max 40)" by the new hero's A. | open |
| 9 | Switch HD on and off, look at Shield of Protection. | Name and number stand apart in both looks. | open |
| 10 | Switch to the Original rules, rest the pointer on Harm. | No number: name, willpower, fatigue, description. | open |
