using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Randomness;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Pockets by the pad beside the same thefts by the right button: in both rule modes, with HD on and off. It is the last part of the stage, because at its end a victim notices the hero and turns on him.
    private async Task PadPocketsAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string, Task>? save, Func<Task>? mouse = null)
    {
        var (session, map, settings, rules, ai, time) = (_areaSession!, AreaRuntimes()[CurrentAreaMap], _gameSettings, _areaSession!.Rules.Mode, _aiForSmoke, _worldTestTime);
        _aiForSmoke = true;
        await PreparePocketLineViewAsync();
        try
        {
            if (PadPocketVictim(session, map) is not { } found) { GD.Print($"ARC-GPAD-6609 pad pockets NONE map={_readyMapName} (nobody near whose pocket opens)"); require(false, "somebody whose pocket opens"); return; }
            if (save is not null) { await PadPocketCapturesAsync(found, require, frames, press, save); return; }
            if (mouse is not null) await PadPocketHandedOverAsync(found.Victim, found.Item, require, frames, press, mouse);
            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Original, false), (RuleMode.Steamwoven, false), (RuleMode.Original, true) })
            {
                require(session.SelectRules(mode) != GameSessionDisposition.Rejected, $"the rules {mode} are chosen");
                _gameSettings = settings with { HdInterface = hd }; SyncInterfaceHd(); await frames(3);
                await PadPocketAsync($"{mode}, {(hd ? "HD" : "Original look")}", mode, found.Victim, found.Item, require, frames, press);
            }
            session.SelectRules(RuleMode.Steamwoven);
            await PadPocketNoticedAsync(found.Victim, require, frames, press);
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            CancelPickPocket("pad smoke");
            session.SelectRules(rules); _gameSettings = settings; SyncInterfaceHd();
            _aiForSmoke = ai; if (!ai) { RetireAiHost(); _aiHostStamp = null; }
            RestoreWorldTestTime(time);
        }
    }

    // A person with a plain thing whose pocket opens for the hero, who stands some steps away: the attempt walks.
    private (string Victim, string Item)? PadPocketVictim(GameSessionOwner session, AreaMapRuntime map)
    {
        var inventory = _inventoryHost!.Map(CurrentAreaMap)!;
        foreach (var holder in session.QueryMapInventory(new SessionMapId(map.RuntimeMap))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .OrderBy(h => h.Entity, StringComparer.Ordinal).Take(40))
        {
            if (holder.Items.FirstOrDefault(item => item.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Ammo or SessionItemType.Key or SessionItemType.KeyRing) && item.Facts.ScriptPoints.Count == 0 && !item.Facts.NoDrop) is not { } plain
                || !inventory.TryGetRow(holder.Entity, out var row) || row.WorldX is not { } x || row.WorldY is not { } y || AreaRemovedObjects().Contains(row.Key)) continue;
            var at = map.Chart.ToChart(new(x, y));
            foreach (var (dx, dy) in new[] { (3, 0), (-3, 0), (0, 3), (0, -3), (3, 3), (-3, -3), (3, -3), (-3, 3) })
            {
                var near = new CellCoord(at.X + dx, at.Y + dy);
                if (!map.Chart.Contains(near)) continue;
                CellCoord stand;
                try { stand = AreaSmokeStandable(map, near, 1); } catch (InvalidOperationException) { continue; }
                if (Math.Max(Math.Abs(stand.X - at.X), Math.Abs(stand.Y - at.Y)) is < 2 or > 4) continue;
                AreaSmokePlace(map, stand);
                StartPickPocket(holder.Entity);
                if (InventoryOpen && _pickPocketVictim == holder.Entity) return (holder.Entity, plain.Entity);
            }
        }
        return null;
    }

    // The world runs until the attempt was made. The people of the open map draw from the same dice while the hero walks up, so dice chosen for the attempt are laid right before it, with no frame of the engine between.
    private async Task PadPocketMadeAsync(Func<int, Task> frames, Action? dice = null)
    {
        // frames: each one steps the synthetic world clock
        for (var frame = 0; frame < 600 && _lastPickPocket is null; frame++)
        {
            if (dice is null) { AreaSmokeFrame(); ProcessPickPocketPending(); await frames(1); continue; }
            // The two halves of the common smoke frame apart: the clock's tick asks for the attempt and lets the people draw, and the world's frame would make it at once with what they left.
            TickAreaClock(_talkSmokeHostMs += 100);
            dice(); ProcessPickPocketPending();
            if (_lastPickPocket is not null) break;
            _areaSmokeTime++;
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(_areaSmokeTime));
            if (frame % 50 == 49) await frames(1);
        }
        await frames(2);
    }

    // The HUD of the pad shows one of the two result lines of an attempt.
    private bool PadTellsPocketLine() => _pad.Hud.Values.Any(element => element.Text == _gameBarContent!.Texts.SkillLine(PickPocketRules.SuccessLine) || element.Text == _gameBarContent.Texts.SkillLine(PickPocketRules.FailureLine));

    private void PadPocketFated(Action<bool, string> require) => require(_areaSession!.GrantHeroFatePoint(_areaSession.Version).Disposition == GameSessionDisposition.Changed
        && _areaSession.ArmHeroFate(_areaSession.Version, FateKind.PickPocket).Disposition == GameSessionDisposition.Changed, "the fate of a picked pocket is armed");

    private async Task PadPocketAsync(string look, RuleMode mode, string victim, string item, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        var (session, layers) = (_areaSession!, _pad.Layers);
        if (!InventoryOpen) StartPickPocket(victim);
        await press(JoyButton.LeftStick);
        require(layers.Top is PadPocketPage && _pad.Canvas is { Visible: true }, $"{look}: the pocket has its page: {StackText()} {_inventoryStatus}");
        async Task Go(string id) { await PadSideAsync(id, frames); layers.SetFocus(id); await frames(2); require(layers.Focus == id, $"{look}: the focus is on {id}: {layers.Focus}"); }
        string? Told(string id) => layers.Top.Elements().FirstOrDefault(element => element.Id == id)?.Detail;
        string Sides() => PadSides(victim);
        bool Has(string holder) => session.QueryHolderItems(holder)!.Any(held => held.Entity == item);

        // An attempt by the pad: the question with the harmless answer first, one attempt, the world that goes on until it is made.
        async Task Try(string focus)
        {
            await Go(focus);
            var before = session.Version;
            await press(JoyButton.A);
            require(layers.Top is PadQuestionPage && layers.Focus == PadQuestionPage.Second, $"{look}: an attempt is asked about: {layers.Top.Layer.Id} {layers.Focus}");
            await press(JoyButton.A);
            require(layers.Top is PadPocketPage && !_pickPocketTrying && session.Version == before, $"{look}: the harmless answer tries nothing");
            require(_pad.PadPauseHeld, $"{look}: the open pocket holds the world");
            await press(JoyButton.A);
            layers.SetFocus(PadQuestionPage.First); await frames(1);
            _lastPickPocket = null;
            await press(JoyButton.A);
            require(!InventoryOpen && PadWorldShown() && _pickPocketTrying && !_pad.PadPauseHeld, $"{look}: he tries in the open map, and the world goes on: trying={_pickPocketTrying} pause={_pad.PadPauseHeld} {StackText()} {_inventoryStatus}");
            var (posted, told) = (WatchPocketLine(), PadTellsPocketLine());
            await PadPocketMadeAsync(frames);
            require(_lastPickPocket is not null && !_pickPocketTrying, $"{look}: the attempt was made: {_inventoryStatus}");
            // The notice of the pad tells it; the original's line goes into the message window behind it alone.
            require(!ReferenceEquals(_messageLog.LastPosted, posted) && HeroLines.Count == 0 && (told || !PadTellsPocketLine()), $"{look}: the outcome is told once: over the hero {HeroLines.Count}, in the HUD {PadTellsPocketLine()}");
            require(!InventoryOpen && PadWorldShown(), $"{look}: the attempt opened no window: {StackText()}");
            if (!told) await SavePocketLineViewAsync("pad", require); // else the line of a theft by the mouse still stands
        }

        // Each attempt closed the pocket: it is opened anew.
        async Task Again()
        {
            // frames: the run of the attempt before ends on the area clock
            for (var frame = 0; frame < 60 && HeroRunsHost() is { SkillRun: not null }; frame++) AreaSmokeFrame();
            StartPickPocket(victim); await frames(2);
            require(layers.Top is PadPocketPage, $"{look}: the pocket opens again: {StackText()} {_inventoryStatus}");
        }

        await Go("theirs " + item);
        require(layers.Prompts(Arcanum.Input.GlyphFamily.Xbox).All(prompt => prompt.Text != "Take all"), $"{look}: there is no Take all");
        var chance = ((IPadPocketPort)new ViewerPadPocket(this, new ViewerPadPages(this).Frame) { Seconds = () => 0, Letters = (text, size, heavy) => text.Length * size * .5 }).Chance(item, PickPocketDirection.Steal);
        require(mode == RuleMode.Original ? chance is null && Told(PadPocketPage.Chance) is null
            : chance is { Chance: { } told, Noticed: { } noticed } && Told(PadPocketPage.Chance) == PadChance.Of(told) && Told(PadPocketPage.Noticed) == PadChance.Of(noticed),
            $"{look}: the chances stand there where the rules tell them: '{Told(PadPocketPage.Chance)}' '{Told(PadPocketPage.Noticed)}'");
        PadPocketFated(require); await frames(1);
        require(mode == RuleMode.Original || Told(PadPocketPage.Chance) == "sure, takes the fate point", $"{look}: an armed fate point is told: '{Told(PadPocketPage.Chance)}'");
        var start = Sides();
        await Try("theirs " + item);
        require(!Has(victim) && _lastPickPocket is { Result: { Moved: 1, Noticed: false } } && layers.Notice!()?.StartsWith("Nobody noticed: you took ", StringComparison.Ordinal) == true, $"{look}: taken by the pad: '{layers.Notice!()}' {_inventoryStatus}");
        var taken = Sides();
        await Again();
        PadPocketFated(require); await frames(1);
        await Try("mine " + item);
        require(Has(victim) && layers.Notice!()?.StartsWith("Nobody noticed: you planted ", StringComparison.Ordinal) == true, $"{look}: planted by the pad: '{layers.Notice!()}' {_inventoryStatus}");
        require(Sides() == start, $"{look}: both sides are as before: {Sides()} / {start}");

        // The same theft by the right button on the window behind the page.
        await Again();
        PadPocketFated(require); _lastPickPocket = null;
        var panel = _inventoryPanel!;
        panel._area.SetBodyDoll(false);
        var location = panel.CurrentView!.LootGrid.Single(placed => placed.Entity == item).Location;
        panel._area.ScrollLoot(location / 10 - panel._area.LootScroll);
        panel._area.RightReleaseAt(new(AreaLootArtLayout.GridX + (location % 10 + .5f) * AreaLootArtLayout.CellPixels, AreaLootArtLayout.GridY + (location / 10 - panel._area.LootScroll + .5f) * AreaLootArtLayout.CellPixels));
        var before = WatchPocketLine();
        await PadPocketMadeAsync(frames);
        RequirePocketLine(before, require);
        require(PadTellsPocketLine(), $"{look}: an attempt of the mouse is told by its line, which the HUD of the pad shows too");
        require(Sides() == taken, $"{look}: the right button takes the same: {Sides()} / {taken}");
        await Again();
        PadPocketFated(require); await frames(1);
        await Try("mine " + item);
        await Again();
        await press(JoyButton.B);
        require(!InventoryOpen && PadWorldShown(), $"{look}: B leaves the pocket: {StackText()}");
        GD.Print($"ARC-GPAD-6609 pad pocket {look}: chance={(chance?.Chance is { } shown ? PadChance.Of(shown) : "untold")} noticed={(chance?.Noticed is { } seen ? PadChance.Of(seen) : "untold")}");
    }

    // The pad orders the attempt and the mouse is in hand when it is made: the line tells it, and the pad, taken up again at once, does not tell it a second time.
    private async Task PadPocketHandedOverAsync(string victim, string item, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse)
    {
        var layers = _pad.Layers;
        async Task Open()
        {
            // frames: the run of the attempt before ends on the area clock
            for (var frame = 0; frame < 60 && HeroRunsHost() is { SkillRun: not null }; frame++) AreaSmokeFrame();
            StartPickPocket(victim); await frames(2);
            require(layers.Top is PadPocketPage, "the pocket opens for the change of device: " + StackText());
            PadPocketFated(require);
        }
        async Task Start(string focus)
        {
            await PadSideAsync(focus, frames); layers.SetFocus(focus); await frames(2);
            _lastPickPocket = null;
            await press(JoyButton.A); layers.SetFocus(PadQuestionPage.First); await frames(1); await press(JoyButton.A);
            require(!InventoryOpen && _pickPocketTrying, "the attempt started: " + _inventoryStatus);
        }
        await Open(); await Start("theirs " + item);
        await mouse();
        require(!_pad.Plays && _pickPocketTrying, "the mouse is in hand while he walks: " + _inventoryStatus);
        _pad.Tell(string.Empty);
        var before = WatchPocketLine();
        await PadPocketMadeAsync(frames);
        RequirePocketLine(before, require);
        await press(JoyButton.LeftStick);
        require(_pad.Plays && layers.Notice!() is null, $"the pad in hand again does not tell it anew: '{layers.Notice!()}'");
        await Open(); await Start("mine " + item);
        await PadPocketMadeAsync(frames);
        require(_lastPickPocket is { Result.Moved: 1 } && layers.Notice!() is not null, "the next one is told by the pad again: " + _inventoryStatus);
        GD.Print("ARC-UI-6758 pad pocket handed over to the mouse PASS");
    }

    // Attempts without fate: first with training, where only a critical failure is noticed, until one fails unnoticed, after which the thing can be tried again; then without it, until one is noticed.
    private async Task PadPocketNoticedAsync(string victim, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        var (session, layers) = (_areaSession!, _pad.Layers);
        int unnoticed = 0, moved = 0;
        var training = session.QueryHeroSkills()![Skill.PickPocket].Training;
        void Train(SkillTraining to)
        {
            if (session.QueryHeroSkills()![Skill.PickPocket].Training != to) session.SetHeroSkillTraining(session.Version, Skill.PickPocket, to);
            require(session.QueryHeroSkills()![Skill.PickPocket] is var now && now.Training == to, $"the training is {to}: {now.Training} at level {now.Level}");
        }
        // A training needs a level of the skill.
        var scheme = session.QueryHero()!.Advancement.AutoLevelScheme;
        if (scheme != 0) session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, 0); // it would spend the points
        for (var level = 0; level < 5 && session.QueryHeroSkills()![Skill.PickPocket].Level < SkillRules.MinimumLevel(SkillTraining.Apprentice); level++)
        {
            session.OpenHeroEditor();
            session.SpendHeroPoint(session.Version, AdvancementTrack.BasicSkill, (int)Skill.PickPocket);
            session.CloseHeroEditor();
            session.AwardHeroExperience(session.Version, Math.Max(2000, (session.QueryHeroExperience()?.ToNextLevel ?? 0) * 4 / 3 + 1));
        }
        if (scheme != 0) session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, scheme);
        Train(SkillTraining.Apprentice);
        // An attempt rolls the check and then its critical, each 1 to 100. Goes on in the game's dice to the next place where both are high: such an attempt fails, and not critically.
        void FailsUnnoticed()
        {
            var (seed, draws) = session.QueryRandom();
            bool High(long at) { var dice = new SeededRandom(seed, at); return dice.TryNext(1, 100, out var check) && dice.TryNext(1, 100, out var critical) && check >= 99 && critical >= 99; }
            var last = draws + 1_000_000;
            while (draws < last && !High(draws)) draws++;
            require(High(draws) && session.RestoreRandom(new(seed, draws)), "dice for an unnoticed failure");
        }
        // frames: counts attempts
        for (var attempt = 0; attempt < 60; attempt++)
        {
            // frames: the run of the attempt before ends on the area clock
            for (var frame = 0; frame < 60 && HeroRunsHost() is { SkillRun: not null }; frame++) AreaSmokeFrame();
            if (!InventoryOpen) StartPickPocket(victim);
            await frames(2);
            require(layers.Top is PadPocketPage, "the pocket opens again: " + _inventoryStatus);
            var theirs = layers.Top.Elements().FirstOrDefault(element => element.TakesFocus && !element.Grey && element.Id.StartsWith("theirs ", StringComparison.Ordinal) && element.Picture is not null);
            if (theirs is null) await PadTriggerAsync(JoyAxis.TriggerRight, frames);
            var id = theirs?.Id ?? layers.Top.Elements().First(element => element.TakesFocus && !element.Grey && element.Id.StartsWith("mine ", StringComparison.Ordinal)).Id;
            layers.SetFocus(id); await frames(2);
            _lastPickPocket = null;
            await press(JoyButton.A); layers.SetFocus(PadQuestionPage.First); await frames(1);
            layers.Top.Do(PadQuestionPage.Choose, PadQuestionPage.First); // the press itself lets the engine's frames run, in which the attempt could be made with other dice
            require(!InventoryOpen && _pickPocketTrying, "the attempt started: " + _inventoryStatus);
            await PadPocketMadeAsync(frames, unnoticed == 0 ? FailsUnnoticed : null);
            require(_lastPickPocket is not null, "the attempt was made: " + _inventoryStatus);
            var result = _lastPickPocket!.Value.Result;
            var notice = layers.Notice!();
            if (result.Noticed)
            {
                require(!InventoryOpen && layers.Top is not PadPocketPage && notice?.Contains(" noticed it: ", StringComparison.Ordinal) == true, $"a noticed attempt closes the pocket and is told in the world: {StackText()} '{notice}'");
                if (unnoticed == 0) { GD.Print($"ARC-GPAD-6609 pad pockets a critical failure came first, after={attempt}"); require(false, "an unnoticed failure before a noticed one"); }
                GD.Print($"ARC-GPAD-6609 pad pockets noticed after={attempt} unnoticed={unnoticed} moved={moved}");
                Train(training);
                return;
            }
            if (result.Moved > 0) { moved++; continue; }
            unnoticed++;
            require(!InventoryOpen && notice?.StartsWith("It did not work, and nobody noticed", StringComparison.Ordinal) == true, $"an unnoticed failure is told in the world: {StackText()} '{notice}'");
            if (unnoticed == 1) Train(SkillTraining.None);
        }
        require(false, $"no attempt of 60 was noticed: moved={moved} unnoticed={unnoticed}");
    }

    // The page, the question and the hero's side for the image archive.
    private async Task PadPocketCapturesAsync((string Victim, string Item) found, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<string, Task> save)
    {
        var layers = _pad.Layers;
        if (!InventoryOpen) StartPickPocket(found.Victim);
        await press(JoyButton.LeftStick);
        // frames: the pictures of the pack are decoded off the main thread
        await frames(120);
        require(layers.Top is PadPocketPage, "the pocket opens for its picture: " + StackText());
        layers.SetFocus("theirs " + found.Item); await frames(2); await save("pocket");
        await press(JoyButton.A); await save("pocket-question"); await press(JoyButton.B);
        await PadTriggerAsync(JoyAxis.TriggerRight, frames); await save("pocket-plant");
        await press(JoyButton.B);
    }
}
