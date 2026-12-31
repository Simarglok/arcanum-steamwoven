using Arcanum.Data.Characters;
using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the hotkey bar's smoke for what a spell's hint tells of its strength, in both looks and both rule modes: a hotkey, the maintain bar and the character sheet tell the same number, a changed aptitude and other ground
    /// under the hero change it with the next hover, the Original rules tell none and the rest of the hint is the same in both modes. No amount touches the name beside it. ARC_SPELL_HINT_CAPTURE=PREFIX saves the hints of six spells.
    /// </summary>
    private async Task SpellHintAmountsAsync(GameSessionOwner session, AreaMessageLogView log, Func<int, Task> frames, Action<bool, string> require)
    {
        const int effect = 399, harm = 55, healing = 60, shield = 30, line = 291, gap = 4;
        var (settings, rules, ground) = (_gameSettings, session.Rules.Mode, session.HeroGround);
        var capture = System.Environment.GetEnvironmentVariable("ARC_SPELL_HINT_CAPTURE");
        var told = new List<string>();
        AreaMessageEntry Hovered(HotkeyEntry entry)
        {
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            if (entry.Kind == HotkeyKind.Spell) ((IMaintainBarPort)this).DescribeSpell(entry.Index); else DescribeHotkey(session, entry, dragged: false);
            require(_messageLog.Shown is { Kind: AreaMessageKind.SpellHint }, $"the hint of spell {entry.Index} stands in the window: {_messageLog.Shown?.Kind}");
            return _messageLog.Shown!;
        }
        int Aptitude() => SpellCasterNow()!.RunObject(SessionSpellCaster.Hero)!.Aptitude;
        string Now(string name, int min, int max, string plus = "") { var now = min + (max - min) * Math.Max(0, Aptitude()) / 100; return $"{name}: {plus}{now}" + (now == max ? "" : $" (max {max})"); }
        void Same(string look)
        {
            foreach (var (spell, expected) in new[] { (harm, Now("Damage", 3, 40)), (healing, Now("Heals", 5, 30)) })
            {
                var hint = Hovered(HotkeyEntry.ForSpell(spell));
                require(hint.Amount == expected && SheetSpellEntry(spell) == hint, $"{look}: bar and sheet tell '{expected}': '{hint.Amount}' and '{SheetSpellEntry(spell)?.Amount}'");
                require(log.ShownTextForSelfTest().Contains(expected, StringComparison.Ordinal), $"{look}: '{expected}' is drawn: {log.ShownTextForSelfTest()}");
                told.Add(expected);
            }
        }
        try
        {
            foreach (var hd in new[] { false, true })
            {
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await frames(4);
                var look = hd ? "HD" : "Original look";
                require(session.SelectRules(RuleMode.Original) != GameSessionDisposition.Rejected, look + ": the Original rules");
                var plain = Enumerable.Range(0, SpellRecord.CollegeSpells).Select(spell => Hovered(HotkeyEntry.ForSpell(spell))).ToArray();
                require(plain.All(hint => hint.Amount.Length == 0) && SheetSpellEntry(harm) == plain[harm], look + ": the Original rules tell no number");
                await Pictures("original-rules");
                require(session.SelectRules(RuleMode.Steamwoven) != GameSessionDisposition.Rejected, look + ": the Steamwoven rules");
                await Pictures("steamwoven-rules");

                Same(look);
                var before = Now("Damage", 3, 40);
                var change = Aptitude() > 40 ? -30 : 50 - Aptitude();
                require(session.AddHeroEffect(session.Version, new(effect, [new EffectChange(EffectAttributeKind.Stat, 16, EffectChangeOperator.Add, change)]), EffectCause.Spell).Disposition == GameSessionDisposition.Changed, look + ": his aptitude changes");
                try
                {
                    require(Now("Damage", 3, 40) != before, look + ": the change moves the number");
                    Same(look + ", another aptitude");
                    // Another sector: no revision of the session comes with it.
                    var (revision, standing) = (session.Version, Now("Damage", 3, 40));
                    session.HeroGround = () => (ground?.Invoke() ?? new()) with { SectorAptitudeAdjustment = -20 };
                    require(Now("Damage", 3, 40) != standing && session.Version == revision, $"{look}: the ground moves the number without a revision: {standing}, {Now("Damage", 3, 40)}");
                    Same(look + ", another ground");
                    session.HeroGround = ground;

                    var fonts = TextFonts();
                    require(fonts is not null, look + ": the text fonts are read");
                    var count = 0;
                    for (var spell = 0; spell < SpellRecord.CollegeSpells; spell++)
                    {
                        var hint = Hovered(HotkeyEntry.ForSpell(spell));
                        require(hint with { Amount = "" } == plain[spell], $"{look}: the rest of spell {spell}'s hint is the original's");
                        if (hint.Amount.Length == 0) continue;
                        count++;
                        var free = line - fonts!.Title.Font.Measure(hint.Title).Width - fonts.Text.Font.Measure(hint.Amount).Width;
                        require(free >= gap, $"{look}: '{hint.Title}' and '{hint.Amount}' share a line: {free}");
                    }
                    require(count > 30 && Hovered(HotkeyEntry.ForSpell(shield)).Amount == Now("Resistances", 25, 50, "+"), $"{look}: {count} spells tell a number, the shield '{_messageLog.Shown!.Amount}'");
                }
                finally { session.HeroGround = ground; session.RemoveHeroEffect(session.Version, effect); }

                // A spell of a thing he does not hold has no caster, so no number.
                require(Hovered(HotkeyEntry.ForItemSpell("oid:nothing", harm)).Amount.Length == 0, look + ": a thing he does not hold tells no number");
            }
            GD.Print($"ARC-UI-6921 spell hints PASS {string.Join(", ", told)}");
        }
        finally
        {
            _messageLog.ClearHover();
            session.SelectRules(rules); _gameSettings = settings; SyncInterfaceHd(); await frames(4);
        }

        async Task Pictures(string part)
        {
            if (capture is not { Length: > 0 }) return;
            foreach (var spell in new[] { harm, healing, shield, 15, 34, 19 })
            {
                Hovered(HotkeyEntry.ForSpell(spell)); await frames(2);
                using var image = GetViewport().GetTexture().GetImage();
                var path = System.IO.Path.GetFullPath($"{capture}-{(InterfaceHd.Enabled ? "hd" : "original")}-{part}-{spell}.png");
                require(image.SavePng(path) == Error.Ok, "saved " + path);
            }
        }
    }
}
