namespace Arcanum.World;

/// <summary>
/// The original's message-log entry types the viewer posts (the entry's first field, ledger ML2–ML5): 0 the level-up entry, 4 a game
/// message with sound 3004, 5 the same text layout without a sound, 6 a hover text (a bar button's name), which is shown but never
/// stored; ARC-UI-035: 7 a skill's hint and 8 a spell's hint (the hotkey bar's hover descriptions, HK20), shown like a hover text.
/// ARC-SCRIPT-1118 (PY1–PY4): the types a script's print line can name beyond 4 to 6, those whose draw needs only the line's own text: 1 the
/// poison absorbed notice (the title and <c>intgame.mes</c> 13 with the number, stored, sound 3006), 2 a curse and 3 a blessing (the title
/// and an empty body, stored, sounds 3003 and 3002), 12 a hover text without the second layout (never stored).
/// <see cref="Item"/> is not an entry type: it is the item window the original draws straight into the message window (0x554F10,
/// HK22), never stored and drawn whatever the time since the last entry. ARC-UI-1924: <see cref="StatLines"/> is the weapon or armour stat lines of the inventory windows' hot spots (0x556220, 0x5566B0, ledger IW46), drawn the same way. The other types (1–3 and 9–13) are listed in the ledger
/// and not posted by the viewer, except those just named.
/// ARC-UI-4004: <see cref="Name"/> is not an entry type either: it is a text (a hovered trap's name; ARC-UI-4072: a map marker's description) written straight into the window
/// (0x550770 with its hook unset, 0x5509C0, ledger WM60), centred in the text area, never stored and drawn whatever the time since the last entry.
/// </summary>
public enum AreaMessageKind { LevelUp = 0, PoisonAbsorbed = 1, Curse = 2, Blessing = 3, Message = 4, Plain = 5, Hover = 6, SkillHint = 7, SpellHint = 8, ScriptHover = 12, Item = 100, Object = 101, StatLines = 102, Name = 103 }
