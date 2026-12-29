using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static void PadChoiceRequire(bool value, string why)
    {
        if (value) return;
        GD.Print("pad-choice smoke FAIL: " + why);
        throw new InvalidOperationException("PAD_CHOICE_SMOKE_FAILED");
    }

    /// <summary>
    /// The native stage "pad-choice" (only when named, with a hero, on a window with people): the choice of a target with the mouse and its keys.
    /// </summary>
    private async Task RunPadChoiceStageAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && !TalkMapActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (long until = 0; SpellRecordsNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || !TalkMapActive || SpellCasterNow() is null || SpellRecordsNow() is null)
        { GD.Print($"native-smoke pad-choice NONE map={_readyMapName} (needs a hero, a whole map with its hosts and the spell data)"); return; }
        GD.Print("native-smoke pad-choice PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Mouse = PadChoiceMouse(session) }));
    }

    // A key as the keyboard sends it: Godot's own state of the keys and the client's input see it.
    private void PadChoiceKey(Key key, bool down)
    {
        using var input = new InputEventKey { Keycode = key, PhysicalKeycode = key, Location = key == Key.Alt ? KeyLocation.Left : KeyLocation.Unspecified, Pressed = down, ShiftPressed = down && key == Key.Shift, AltPressed = down && key == Key.Alt };
        Godot.Input.ParseInputEvent(input);
        Godot.Input.FlushBufferedEvents();
    }

    // Every spell that opens a cursor or is cast at once, activated under each state of Alt and Shift as the keyboard has them: which cursor opens with which mask, whether the hero is the target at once, and what Alt does while
    // the cursor is open. The expected answer is the rule's own for those keys, so the way from the keys to the rule is what is proved.
    private int PadChoiceMouse(GameSessionOwner session)
    {
        var records = SpellRecordsNow()!;
        var seen = 0;
        var kinds = new HashSet<string>();
        for (var spell = 0; spell < records.Length; spell++)
        {
            var record = records[spell];
            var begin = record.Areas.Length > 0 ? record.Areas[0].Targets : 0;
            if (!record.Data.Enabled || SpellUiRules.TargetsInventory(begin) || SpellUiRules.CastsAtOnce(begin)) continue;
            foreach (var (alt, shift) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                var expected = SpellUiRules.Activate(true, true, begin, record.Resist.Aggressive, alt, shift, session.QueryActionPointCheck(SessionCombatant.Hero, TurnBasedRules.CastSpellCost));
                // One spell of each different answer is enough to cast at the hero; the cursor itself is opened for all.
                if (expected.Kind == SpellActivationKind.CastAtPlayer && !kinds.Add($"at once {record.Resist.Aggressive}")) continue;
                if (alt) PadChoiceKey(Key.Alt, true);
                if (shift) PadChoiceKey(Key.Shift, true);
                var casts = _spellCasts;
                ActivateSpell(spell);
                var what = $"spell {spell}, Alt {alt}, Shift {shift}";
                PadChoiceRequire(_spellTargeting is { } open && open.Spell == spell && open.Mask == expected.Mask && open.Item is null, $"{what}: the cursor has the mask 0x{expected.Mask:X}, not 0x{_spellTargeting?.Mask ?? 0:X}: {_spellNotice}");
                PadChoiceRequire(_spellCasts - casts == (expected.Kind == SpellActivationKind.CastAtPlayer ? 1 : 0), $"{what}: cast at the hero at once only with Shift on a spell that may hit him ({expected.Kind}, {_spellCasts - casts} casts)");
                // Alt pressed and let go while the cursor is open.
                foreach (var down in alt ? new[] { false, true, false } : [true, false])
                {
                    PadChoiceKey(Key.Alt, down);
                    var mask = down ? SpellUiRules.AltPressed(expected.Mask, record.Resist.Aggressive) : SpellUiRules.AltReleased(expected.Mask, record.Resist.Aggressive);
                    PadChoiceRequire(_spellTargeting?.Mask == mask, $"{what}: Alt {(down ? "down" : "up")} makes the mask 0x{mask:X}, not 0x{_spellTargeting?.Mask ?? 0:X}");
                }
                if (shift) PadChoiceKey(Key.Shift, false);
                kinds.Add($"aggressive {record.Resist.Aggressive} alt {alt} shift {shift} {expected.Kind}");
                CancelSpellCast("the smoke goes on"); FinishGoalForPadChoice();
                seen++;
            }
        }
        PadChoiceRequire(seen > 200 && kinds.Count >= 8, $"the keys were tried on every kind of spell: {seen}, {string.Join("; ", kinds)}");
        GD.Print($"pad-choice mouse {seen} activations: {string.Join("; ", kinds.Order())}");
        return seen;
    }

    // A cast of the smoke leaves no goal behind that the next one would meet.
    private void FinishGoalForPadChoice() { for (var i = 0; i < 40 && HeroCast.Playing is not null; i++) AreaSmokeFrame(); }
}
