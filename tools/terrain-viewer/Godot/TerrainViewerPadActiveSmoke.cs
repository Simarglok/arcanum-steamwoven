using Arcanum.Data.Magic;
using Arcanum.Data.Written;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private PadElement[] PadActiveRowShown() => [.. _pad.Hud.Elements.Where(element => element.Id.StartsWith("active", StringComparison.Ordinal))];

    private string PadActiveState() => $"screen {_pad.Layers.Top.Layer.Id}, focus {_pad.Layers.Focus}, pause {PadPauseHeld}, kept {_areaSession!.QueryMaintainBar().Slots.Count(slot => slot.State != MaintainSlotState.Empty)}, fatigue {_areaSession.QueryHeroLife()?.Status.Fatigue}, "
        + $"row {string.Join(", ", PadActiveRowShown().Select(element => $"{element.Id} '{element.Text}'"))}, {_spellNotice}, {_pad.Layers.Notice?.Invoke()}";

    private void PadActiveEndAll()
    {
        var session = _areaSession!;
        foreach (var kept in session.QueryMaintainBar().Slots.Where(kept => kept.State != MaintainSlotState.Empty).ToArray())
            if (session.QueryMaintainBar().SlotOf(kept.Run) is { } place) SpellCasterNow()!.StopMaintainedSpell(place);
    }

    // A spell of the hero that is cast at the press and then kept up for fatigue. A step is a frame in which the game's own time goes on, by the clock of the stage.
    private async Task<int> PadActiveCastAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<Task> step)
    {
        var session = _areaSession!;
        var caster = SpellCasterNow()!;
        var spell = SpellRecordsNow()!.First(r => r.Data is { Enabled: true, Number: < SpellRecord.CollegeSpells } && r.Areas.Length > 0 && caster.Record(r.Data.Number) is { MaintainPeriod: > 0, MaintainCost: > 0 }
            && SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && !SpellUiRules.TargetsInventory(r.Areas[0].Targets)
            && !r.Of(SpellRunAction.Begin).Any(c => c.Type is SpellComponentType.Movement or SpellComponentType.Summon or SpellComponentType.Destroy or SpellComponentType.Damage or SpellComponentType.EnvFlag)).Data.Number;
        PadActiveEndAll();
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        PressPaneSpell(spell);
        bool Kept() => session.QueryMaintainBar().Slots.Any(slot => slot.State == MaintainSlotState.Shown);
        for (long until = 0; (HeroCast.Playing is not null || !Kept()) && SmokeWaiting(ref until);) await step();
        require(Kept(), $"{look}: the spell {spell} is kept up: {PadActiveState()}");
        // The cost is asked about every half second.
        await frames(40);
        return spell;
    }

    // One point of fatigue is left, and the next thing that comes is a payment: the hero recovers as much as the spell takes, so with a recovery before it the fatigue would last for ever. A hero at his full strength has none waiting.
    private async Task PadActiveTireAsync(Func<int, Task> frames, Func<Task> step)
    {
        var session = _areaSession!;
        void Rest() => session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        for (long until = 0; session.QueryEvents().Any(due => due.Kind == SessionEventKinds.HeroFatigue) && SmokeWaiting(ref until);) { Rest(); await step(); }
        Rest();
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue - 1 }); await frames(40);
    }

    /// <summary>
    /// The row of the spells that are kept up, on the page that is open, in the world or in the hero's turn: the picture in its place over the health, the cost a minute beside the fatigue, the D-pad held down that leads there, A held that ends
    /// one and X held that ends all. The hero keeps up one spell (<see cref="PadActiveCastAsync"/>) and has none when it returns.
    /// </summary>
    private async Task PadActiveAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<Task> step, Func<JoyButton, bool, Task> button, bool all)
    {
        var (session, page) = (_areaSession!, _pad.Layers.Top);
        async Task Hold(JoyButton what) { await button(what, true); await frames(60); await button(what, false); await frames(2); }
        var places = session.QueryMaintainBarOpenSlots();
        var run = session.QueryMaintainBar().Slots.Single(slot => slot.State == MaintainSlotState.Shown).Run;
        var row = PadActiveRowShown();
        require(row.Any(element => element.Id == $"active {run}" && element.Picture is { Length: > 0 }), $"{look}: the spell stands over the health: {PadActiveState()}");
        require(row.Any(element => element.Id == "active cost" && element.Text.StartsWith('\u2212')), $"{look}: with what it takes a minute: {PadActiveState()}");
        var seen = row.Count(element => element.Id == $"active {run}" || element.Id.StartsWith("active hollow", StringComparison.Ordinal));
        require(_pad.Controllers.Settings.Preferences.EmptySlots == PadEmptySlots.Always ? seen == places : seen <= places, $"{look}: {places} places: {PadActiveState()}");
        require(row.All(mine => _pad.Hud.Elements.Except(row).Where(other => other.Role != "plate" && other.Kind != PadElementKind.Panel).All(other => mine.Id == "active cost" || !PadSlotsMeet(mine.Box, other.Box))), $"{look}: and covers nothing: {PadActiveState()}");

        await Hold(JoyButton.DpadDown);
        require(_pad.Layers.Top is PadActiveSpellsPage && _pad.Layers.Focus == $"active {run}" && (PadPauseHeld || session.QueryCombatRound() is not null), $"{look}: the D-pad held down leads to it and the world stands: {PadActiveState()}");
        var told = _pad.Layers.Top.Elements();
        require(told.Any(element => element.Id == "active name" && element.Text.Length > 0) && told.Any(element => element.Id == "active line 1"), $"{look}: the plate tells of it: {PadActiveState()}");
        await button(JoyButton.B, true); await button(JoyButton.B, false); await frames(4);
        require(_pad.Layers.Top == page && session.QueryMaintainBar().SlotOf(run) is not null, $"{look}: B leads back and ends nothing: {PadActiveState()}");
        await Hold(JoyButton.DpadDown);
        await Hold(all ? JoyButton.X : JoyButton.A);
        // The run ends with its own effect.
        for (long until = 0; session.QueryMaintainBar().SlotOf(run) is not null && SmokeWaiting(ref until);) await step();
        await frames(4);
        require(session.QueryMaintainBar().SlotOf(run) is null && _pad.Layers.Top == page, $"{look}: {(all ? "X" : "A")} held ends it, and the last one closes the layer: {PadActiveState()}");
    }

    // The warning, the places without a spell and a written thing that was given; the stage's world is open and its clock goes .02 a frame.
    private async Task PadActiveWorldAsync(string look, PadPreferences usual, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, bool, Task> button)
    {
        var session = _areaSession!;
        async Task Step() { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); await frames(1); }
        await PadActiveCastAsync(look, require, frames, Step);
        require(!PadActiveRowShown().Any(element => element.Marked), $"{look}: a rested hero is not warned: {PadActiveState()}");
        await PadActiveTireAsync(frames, Step);
        require(SpellCasterNow()!.ForecastUpkeep().Lasts is < 30 && PadActiveRowShown().Any(element => element is { Role: "spell", Marked: true }), $"{look}: the warning stands by the forecast '{SpellCasterNow()!.ForecastUpkeep().Lasts}' at {session.QueryClockSnapshot().GameTimestampMs}, waiting {string.Join(", ", session.QueryEvents().Where(due => due.Kind is SessionEventKinds.HeroFatigue or SessionEventKinds.SpellRun).Select(due => $"{due.Kind} {due.DeadlineMs} {string.Join("/", due.Payload.Values)}"))}: {PadActiveState()}");
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 }); await frames(40);
        PadEmptySlotsChoose(usual); await frames(4);
        // Fifty frames are a second of this clock, and the NPCs of the town revise the session meanwhile.
        var (asks, revision) = (_pad._activeSpells.AsksForSelfTest, session.Version.Revision);
        for (var i = 0; i < 50; i++) await Step();
        asks = _pad._activeSpells.AsksForSelfTest - asks;
        require(asks <= 6, $"{look}: the cost is asked about every half second and when the fatigue changes: {asks} times in 50 frames with {session.Version.Revision - revision} revisions");
        GD.Print($"pad active spells {look}: {asks} looks in 50 frames, {session.Version.Revision - revision} revisions");
        // With Hold: Toggle the D-pad has its press alone, and nothing beside the row says otherwise.
        PadEmptySlotsChoose(usual with { Holds = PadHoldMode.Toggle }); await frames(4);
        require(PadActiveRowShown().Any(element => element.Id == "active cost") && !PadActiveRowShown().Any(element => element.Id == "active spells"), $"{look}: no hold is promised with Toggle: {PadActiveState()}");
        PadEmptySlotsChoose(usual); await frames(4);
        await PadActiveAsync(look, require, frames, Step, button, all: _gameSettings.HdInterface);

        bool Hollow() => PadActiveRowShown().Any(element => element.Id.StartsWith("active hollow", StringComparison.Ordinal));
        require(Hollow() == PadActiveKnows(), $"{look}: Always shows the places to a hero who knows such a spell: {PadActiveState()}");
        PadEmptySlotsChoose(usual with { EmptySlots = PadEmptySlots.Never }); await frames(200);
        require(!Hollow(), $"{look}: Never shows none: {PadActiveState()}");
        PadEmptySlotsChoose(usual); await frames(4);

        // What a script gives is named for some seconds, and Menu held reads it.
        var paper = await PadGiveWrittenAsync(WrittenSubtype.Note, require, frames); await frames(6);
        require(_pad.Layers.Top is PadWorldPage && _pad.Layers.Top.Elements().Any(element => element.Id == "given"), $"{look}: the letter that was given is named: {StackText()}");
        await button(JoyButton.Start, true); await frames(40); await button(JoyButton.Start, false);
        for (long until = 0; !ReadingOpen && SmokeWaiting(ref until);) await frames(1);
        require(ReadingOpen && _pad.Layers.Top is PadReadingPage, $"{look}: Menu held reads it: {StackText()}");
        await button(JoyButton.B, true); await button(JoyButton.B, false); await frames(4);
        require(PadWorldShown() && !_pad.Layers.Top.Elements().Any(element => element.Id == "given"), $"{look}: and its plate is gone: {StackText()}");
        session.DestroyItem(session.Version, paper, new ItemCondition(20, 0, 0, false));
    }

    // The play screen for the pictures of ARC_PAD_SLOTS_CAPTURE: with two spells, as many as the places allow, the layer, the warning, a letter that was given, and the same with HD off.
    private async Task PadActivePicturesAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, bool, Task> button, Func<string, Task> picture)
    {
        var (session, settings) = (_areaSession!, _gameSettings);
        async Task Step() { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); await frames(1); }
        var first = await PadActiveCastAsync("pictures", require, frames, Step);
        // A second one beside it, when the hero's skill and the spell allow it.
        foreach (var other in SpellRecordsNow()!.Where(r => r.Data.Number is < SpellRecord.CollegeSpells and var number && number != first && r.Areas.Length > 0 && SpellUiRules.CastsAtOnce(r.Areas[0].Targets) && SpellCasterNow()!.Record(number).MaintainPeriod > 0).Take(8))
        {
            if (session.QueryMaintainBar().Slots.Count(slot => slot.State == MaintainSlotState.Shown) >= Math.Min(2, session.QueryMaintainBarOpenSlots())) break;
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            PressPaneSpell(other.Data.Number); await Step();
            for (long until = 0; HeroCast.Playing is not null && SmokeWaiting(ref until);) await Step();
            await frames(40);
        }
        await picture("active");
        _gameSettings = settings with { HdInterface = false }; SyncInterfaceHd(); await frames(10); await picture("active-hd-off");
        _gameSettings = settings; SyncInterfaceHd(); await frames(10);
        await button(JoyButton.DpadDown, true); await frames(60); await button(JoyButton.DpadDown, false); await frames(10);
        await picture("active-layer");
        await button(JoyButton.B, true); await button(JoyButton.B, false);
        await PadActiveTireAsync(frames, Step);
        await picture("active-low");
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        var paper = await PadGiveWrittenAsync(WrittenSubtype.Note, require, frames); await frames(6);
        await picture("given");
        session.DestroyItem(session.Version, paper, new ItemCondition(20, 0, 0, false)); PadActiveEndAll(); await frames(10);
    }

    private bool PadActiveKnows() => _areaSession!.QueryHeroSpellBook() is { Ranks.IsDefault: false } book && Enumerable.Range(0, book.Ranks.Length)
        .Any(college => Enumerable.Range(0, Math.Min(book.Ranks[college], SpellCostRules.Ranks)).Any(rank => SpellCasterNow()!.Record(college * SpellCostRules.Ranks + rank).MaintainPeriod > 0));
}
