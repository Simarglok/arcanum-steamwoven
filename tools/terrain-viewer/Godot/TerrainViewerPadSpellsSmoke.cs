using Arcanum.Data.Characters;
using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the stage "pad" for the tab Spells of the page Character, in both rule modes with HD on and off: it opens on the college the pane remembers and a college under the focus becomes the pane's; the mouse's pane stands there with
    /// the same college; A casts and only the choice of a target stands there then; A held ends one that is active; a spell of the held weapon is cast from it, and one for a thing opens the bag.
    /// </summary>
    private async Task PadSpellsAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> shift, Func<bool> drawn)
    {
        var (session, settings) = (_areaSession!, _gameSettings);
        var (rules, college) = (session.Rules.Mode, _spellCollege);
        PadElement[] Rows(string list) => [.. _pad.Layers.Top.Elements().Where(element => element.List == list)];
        string State() => $"{StackText()} focus '{_pad.Layers.Focus}' notice '{_pad.Layers.Notice?.Invoke()}' {_spellNotice}";
        void Rest() => session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
        async Task Down(string to)
        {
            // frames: one press for each row at most, not a wait
            for (var i = 0; i < 24 && _pad.Layers.Focus != to; i++) await press(JoyButton.DpadDown);
            require(_pad.Layers.Focus == to, $"the D-pad reaches '{to}': {State()}");
        }
        try
        {
            for (long until = 0; (_spellData?.Data is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) { AdoptSpellData(); await frames(1); }
            require(_spellData?.Data is not null && SpellCasterNow() is not null, "the spells are read and the hero can cast");
            var known = PadSmokeSpell(session, require);
            var home = known / SpellBookRules.Ranks;
            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Original, false), (RuleMode.Steamwoven, false), (RuleMode.Original, true) })
            {
                var look = $"spells, {mode}, {(hd ? "HD" : "Original look")}";
                require(session.SelectRules(mode) != GameSessionDisposition.Rejected, look + " chosen");
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await frames(3);
                Rest(); _spellCollege = home;
                await PadGoToPartAsync(PadSpellsPart, require, frames, press);
                require(drawn() && _pad.Layers.Top is PadCharacterPage && _spellCollege == home, $"{look}: the page is the pad's and leaves the college: {State()}");

                // ---- the book ----
                var spells = AreaSpellCasting.Known(session, _spellData!.Data);
                var ranks = session.QueryHeroSpellBook()!.Ranks;
                _pad.Layers.SetFocus($"college {home}"); await frames(2);
                require(Rows("colleges").Where(row => row.Id.StartsWith("college ", StringComparison.Ordinal)).Select(row => row.Grey).SequenceEqual(ranks.Select(rank => rank == 0)), $"{look}: the colleges without a spell are dim");
                foreach (var row in Rows("spells"))
                {
                    var number = int.Parse(row.Id["spell ".Length..], System.Globalization.CultureInfo.InvariantCulture);
                    var one = spells.FirstOrDefault(spell => spell.Spell == number);
                    require(one is null ? row.Grey && !row.Detail.Contains("fatigue", StringComparison.Ordinal) : !row.Grey && row.Text == one.Name && row.Detail.EndsWith($"{one.Cost} fatigue", StringComparison.Ordinal), $"{look}: '{row.Text}' '{row.Detail}' is as the pane has it, with what the cast takes");
                    require(_pad.Canvas!.Picture(row.Picture!) == Art(HotkeyBarRules.SpellIcon(number)!.Value)?[0] && _pad.Canvas.Picture(row.Picture!) is not null, $"{look}: its icon is the pane's");
                }
                // frames: one press for each college at most, not a wait
                for (var i = 0; i < SpellBookRules.Colleges && _pad.Layers.Focus != $"college {(home + 1) % SpellBookRules.Colleges}"; i++) await press(JoyButton.DpadDown);
                require(_spellCollege == (home + 1) % SpellBookRules.Colleges && session.QuerySpellCollege() == _spellCollege, $"{look}: the college under the focus is the pane's and the save's: {_spellCollege} {session.QuerySpellCollege()}");
                await shift();
                require(!drawn() && SheetOpen && _sheetPanel!.Visible, $"{look}: with a key the original's sheet stands there: {State()}");
                ((IViewerPadSpellsHost)this).SpellCollege = home;
                await press(JoyButton.LeftStick);
                require(drawn() && _spellCollege == home && _pad.Layers.Focus == $"college {home}", $"{look}: what was chosen in the pane meanwhile stays: {_spellCollege} {State()}");

                // ---- a cast ----
                await press(JoyButton.DpadRight);
                await Down($"spell {known}");
                await press(JoyButton.A);
                require(!SheetOpen && _spellTargeting?.Spell == known && _spellTargeting.Item is null && _pad.Layers.Top is PadChoicePage, $"{look}: A closes the page, and the choice of a target stands there: {State()}");
                require(session.QueryHotkeys().Recent[0] is { Kind: Arcanum.Simulation.Hotkeys.HotkeyKind.Spell } recent && recent.Index == known, $"{look}: it is the last action, as after a press in the pane");
                await press(JoyButton.B);
                require(PadWorldShown(), $"{look}: B leads to the world: {State()}");

                // ---- a kept-up spell ----
                Rest();
                if (StartMaintainedSpellForSmoke(session, SessionSpellCaster.Hero, [SessionSpellCaster.Hero]) is { } kept)
                {
                    await PadGoToPartAsync(PadSpellsPart, require, frames, press);
                    require(Rows("active") is [{ Grey: false } row] && row.Id == $"kept {kept.Run}" && _pad.Layers.Top.Elements().Single(element => element.Id == $"kept {kept.Run} name").Text == AreaSpellsPage.SpellName(_spellData.Data, kept.Spell.Data.Number), $"{look}: the active spell has its place: {State()}");
                    _pad.Layers.SetFocus($"kept {kept.Run}"); await frames(2);
                    var stops = _maintainStopsForSelfTest;
                    await press(JoyButton.A);
                    require(_maintainStopsForSelfTest == stops, $"{look}: a short press ends nothing: {State()}");
                    await PadStickHeldAsync(PadLayer.LongHold + .2, frames, button: JoyButton.A);
                    require(_maintainStopsForSelfTest == stops + 1 && session.QuerySpellRuns()[kept.Run] is null && Rows("active") is [{ Grey: true }] or [], $"{look}: A held ends it: {State()}");
                    await press(JoyButton.B);
                }
                else require(false, look + ": a spell is kept up");
                await PadSpellAmountsAsync(look, mode, require, frames, press, State);
                await PadSpellEffectsAsync(look, mode, require, frames, press);
                await PadHeldSpellsAsync(look, known, require, frames, press, Rest, Rows, Down, State);
            }
            GD.Print($"ARC-GPAD-6612 pad spells PASS spell={known}");
        }
        finally
        {
            CancelTargetModes("pad smoke"); CloseOtherInterfaceWindows(); _spellPane?.HidePane();
            session.SelectRules(rules); (_gameSettings, _spellCollege) = (settings, college); SyncInterfaceHd();
        }
    }

    // Harm and Minor Healing tell what they do now, by the caster's aptitude at the moment the page is drawn; the Original rules tell nothing.
    private async Task PadSpellAmountsAsync(string look, RuleMode mode, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string> state)
    {
        const int effect = 399;
        var session = _areaSession!;
        string[] Told() => [.. _pad.Layers.Top.Elements().Where(element => element.Id.StartsWith("fact ", StringComparison.Ordinal)).Select(element => $"{element.Text} {element.Detail}".TrimEnd())];
        int Aptitude() => SpellCasterNow()!.Facts(SessionSpellCaster.Hero)!.Aptitude;
        await PadGoToPartAsync(PadSpellsPart, require, frames, press);
        foreach (var (spell, name, min, max) in new[] { (55, "Damage", 3, 40), (60, "Heals", 5, 30) })
        {
            string Line() => $"{name} {min + (max - min) * Math.Max(0, Aptitude()) / 100} (max {max})";
            _pad.Layers.SetFocus($"college {spell / SpellBookRules.Ranks}"); await frames(2);
            _pad.Layers.SetFocus($"spell {spell}"); await frames(2);
            require(_pad.Layers.Focus == $"spell {spell}", $"{look}: the page shows spell {spell}: {state()}");
            if (mode == RuleMode.Original) { require(!Told().Any(line => line.StartsWith(name, StringComparison.Ordinal)), $"{look}: the page tells no amount: {string.Join(", ", Told())}"); continue; }
            var before = Line();
            require(Told().Contains(before), $"{look}: '{before}' is told: {string.Join(", ", Told())}");
            var change = Aptitude() > 40 ? -30 : 40 - Aptitude() + 10;
            require(session.AddHeroEffect(session.Version, new(effect, [new EffectChange(EffectAttributeKind.Stat, 16, EffectChangeOperator.Add, change)]), EffectCause.Spell).Disposition == GameSessionDisposition.Changed, look + ": his aptitude changes");
            try { await frames(2); require(Line() != before && Told().Contains(Line()), $"{look}: with the page open it is '{Line()}' then: {string.Join(", ", Told())}"); }
            finally { session.RemoveHeroEffect(session.Version, effect); }
        }
        await press(JoyButton.B);
    }

    // Shield of Protection, Hardened Hands, Tempus Fugit and Summon Undead tell their effects by the names and rules the game has read, and the page changes with the aptitude; the Original rules tell none of it.
    private async Task PadSpellEffectsAsync(string look, RuleMode mode, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        const int effect = 399;
        var session = _areaSession!;
        string[] Told() => [.. _pad.Layers.Top.Elements().Where(element => element.Id.StartsWith("fact ", StringComparison.Ordinal)).Select(element => $"{element.Text} {element.Detail}")];
        async Task At(int spell) { _pad.Layers.SetFocus($"college {spell / SpellBookRules.Ranks}"); await frames(2); _pad.Layers.SetFocus($"spell {spell}"); await frames(2); }
        string Shield() { var now = 25 + 25 * SpellCasterNow()!.Facts(SessionSpellCaster.Hero)!.Aptitude / 100; return now == 50 ? "+50" : now == 0 ? "0 (max +50)" : $"+{now} (max +50)"; }
        await PadGoToPartAsync(PadSpellsPart, require, frames, press);
        foreach (var (spell, lines) in new[] { (30, new[] { "Armor class +10" }), (45, ["Unarmed damage +2"]), (79, ["Speed +10", "Speed of all others -10"]), (14, ["Brings Air Elemental"]), (57, ["At best Undead Champion"]) })
        {
            await At(spell);
            require(mode == RuleMode.Original ? !Told().Intersect(lines).Any() : lines.All(Told().Contains), $"{look}: spell {spell} tells its effects or nothing: {string.Join(", ", Told())}");
        }
        if (mode == RuleMode.Steamwoven)
        {
            await At(30);
            var before = Shield();
            require(Told().Contains("Resists damage, fire " + before) && Told().Contains("Resists electricity " + before), $"{look}: the shield's resistances are '{before}': {string.Join(", ", Told())}");
            require(session.AddHeroEffect(session.Version, new(effect, [new EffectChange(EffectAttributeKind.Stat, 16, EffectChangeOperator.Add, SpellCasterNow()!.Facts(SessionSpellCaster.Hero)!.Aptitude > 0 ? -40 : 40)]), EffectCause.Spell).Disposition == GameSessionDisposition.Changed, look + ": his aptitude changes");
            try { await frames(2); require(Shield() != before && Told().Contains("Resists electricity " + Shield()), $"{look}: with the page open they are '{Shield()}' then: {string.Join(", ", Told())}"); }
            finally { session.RemoveHeroEffect(session.Version, effect); }
        }
        await press(JoyButton.B);
    }

    // The weapon in the hand is lent two spells: one at a person and one at a thing in the bag.
    private async Task PadHeldSpellsAsync(string look, int aimed, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Action rest, Func<string, PadElement[]> rows, Func<string, Task> down, Func<string> state)
    {
        const int identify = 9;
        var weapon = _areaSession!.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == EquipmentSlot.Weapon);
        require(weapon is not null, "the hero holds a weapon");
        var complexity = Math.Clamp(2 - (SpellCasterNow()?.Facts(SessionSpellCaster.Hero)?.Aptitude ?? 0), 2, EquipmentLimits.MaxMagnitude);
        (_lentItemSpellsForSelfTest, _weaponPaneCache) = (new(weapon!.Entity, SessionSpellCaster.Hero, 14, [aimed, identify, 10000, 10000, 10000], 7, complexity, ItemSpellPaneRules.IdentifiedFlag), null);
        try
        {
            foreach (var (slot, bag) in new[] { (0, false), (1, true) })
            {
                rest();
                await PadGoToPartAsync(PadSpellsPart, require, frames, press);
                _pad.Layers.SetFocus("spells held"); await frames(2);
                require(rows("spells").Length == 2 && _pad.Layers.Top.Elements().Any(element => element is { Text: "Left", Detail: "7 charges" }) && _pad.Canvas!.Picture(weapon.Entity) is not null, $"{look}: the weapon's two spells and its charges: {state()}");
                await press(JoyButton.A); await down($"held {slot}");
                await press(JoyButton.A);
                require(_spellTargeting?.Item == weapon.Entity && !SheetOpen && _itemPaneItem is null, $"{look}: A casts from the weapon: {state()}");
                require(InventoryOpen == bag && StackText() == (bag ? "Game>Inventory>SpellTarget" : "Game>SpellTarget"), $"{look}: {(bag ? "the bag opens for a spell on a thing" : "the choice of a target")}: {state()}");
                // frames: B once for the choice and once for the bag, not a wait
                for (var i = 0; i < 2 && !PadWorldShown(); i++) await press(JoyButton.B);
                require(PadWorldShown(), $"{look}: B leads to the world from the {(bag ? "bag" : "choice")}: {state()}");
            }
        }
        finally { (_lentItemSpellsForSelfTest, _weaponPaneCache) = (null, null); }
    }

    // A college spell of the hero's that is cast at a person; without one he learns the first of a college.
    private int PadSmokeSpell(GameSessionOwner session, Action<bool, string> require)
    {
        var spell = LearnSmokeSpell(session, _spellRecords!, record => record.Data is { Enabled: true, IsTechnology: false } && record.Data.Number < SpellRecord.CollegeSpells && record.Areas.Length > 0
            && (record.Areas[0].Targets & 0x40) != 0 && !SpellUiRules.CastsAtOnce(record.Areas[0].Targets) && !SpellUiRules.TargetsInventory(record.Areas[0].Targets) && (record.Areas[0].Targets & SpellUiRules.DamagedBit) == 0, require);
        require(spell is not null, "the hero knows a spell for a person");
        return spell!.Data.Number;
    }

    // The page with a mage's book, two spells kept up and a staff, for the image archive.
    private async Task PadSpellsCaptureAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<string, Task> save)
    {
        var session = _areaSession!;
        for (long until = 0; (_spellData?.Data is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) { AdoptSpellData(); await frames(1); }
        var known = PadSmokeSpell(session, require);
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
        var kept = StartMaintainedSpellForSmoke(session, SessionSpellCaster.Hero, [SessionSpellCaster.Hero]);
        var weapon = session.QueryEquipment().Worn.First(worn => worn.Slot == EquipmentSlot.Weapon);
        (_lentItemSpellsForSelfTest, _weaponPaneCache, _spellCollege) = (new(weapon.Entity, SessionSpellCaster.Hero, 14, [known, 9, 10000, 10000, 10000], 7, 60, ItemSpellPaneRules.IdentifiedFlag), null, known / SpellBookRules.Ranks);
        try
        {
            await PadGoToPartAsync(PadSpellsPart, require, frames, press);
            _pad.Layers.SetFocus($"college {known / SpellBookRules.Ranks}"); await frames(2);
            await save("spells-college");
            await press(JoyButton.A);
            await save("spells");
            await press(JoyButton.DpadDown);
            await save("spells-not-learned");
            foreach (var (id, name) in new[] { ("spells known", "known"), ("spells held", "held") }) { _pad.Layers.SetFocus(id); await frames(2); await save("spells-" + name); }
            if (kept is { } active) { _pad.Layers.SetFocus($"kept {active.Run}"); await frames(2); await save("spells-active"); }
            foreach (var (spell, name) in new[] { (55, "harm"), (60, "heal"), (34, "kill"), (11, "upkeep"), (30, "shield"), (15, "strength"), (13, "air"), (46, "weaken"), (57, "undead"), (79, "tempus") })
            {
                _pad.Layers.SetFocus($"college {spell / SpellBookRules.Ranks}"); await frames(2);
                _pad.Layers.SetFocus($"spell {spell}"); await frames(2);
                await save("spells-" + name);
                var rules = session.Rules.Mode;
                session.SelectRules(RuleMode.Original); await frames(2);
                await save($"spells-{name}-original");
                session.SelectRules(rules); await frames(2);
            }
            await press(JoyButton.B);
        }
        finally
        {
            (_lentItemSpellsForSelfTest, _weaponPaneCache) = (null, null);
            if (kept is { } run && session.QueryMaintainBar().SlotOf(run.Run) is { } slot) SpellCasterNow()!.StopMaintainedSpell(slot);
        }
    }
}
