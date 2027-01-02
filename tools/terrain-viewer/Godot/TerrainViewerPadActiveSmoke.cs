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

    private string PadActiveState() => $"screen {_pad.Layers.Top.Layer.Id}, kept {_areaSession!.QueryMaintainBar().Slots.Count(slot => slot.State != MaintainSlotState.Empty)}, fatigue {_areaSession.QueryHeroLife()?.Status.Fatigue}, "
        + $"row {string.Join(", ", PadActiveRowShown().Select(element => $"{element.Id} '{element.Text}'"))}, {_spellNotice}, {_pad.Layers.Notice?.Invoke()}";

    private void PadActiveEndAll()
    {
        var session = _areaSession!;
        foreach (var kept in session.QueryMaintainBar().Slots.Where(kept => kept.State != MaintainSlotState.Empty).ToArray())
            if (session.QueryMaintainBar().SlotOf(kept.Run) is { } place) SpellCasterNow()!.StopMaintainedSpell(place);
    }

    // A spell of the hero that is cast at the press and then kept up for fatigue.
    private async Task<int> PadActiveCastAsync(string look, Action<bool, string> require, Func<int, Task> frames)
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
        for (long until = 0; (HeroCast.Playing is not null || !Kept()) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await frames(1); }
        require(Kept(), $"{look}: the spell {spell} is kept up: {PadActiveState()}");
        // The cost is asked about every half second.
        await frames(40);
        return spell;
    }

    /// <summary>
    /// The row of the spells that are kept up, on the page that is open, in the world or in the hero's turn: the picture in its place over the health, the cost a minute beside the fatigue, the D-pad held down that leads there, A held that ends
    /// one and X held that ends all. The hero keeps up one spell (<see cref="PadActiveCastAsync"/>) and has none when it returns.
    /// </summary>
    private async Task PadActiveAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, bool, Task> button, bool all)
    {
        var (session, page) = (_areaSession!, _pad.Layers.Top);
        async Task Hold(JoyButton what) { await button(what, true); await frames(60); await button(what, false); await frames(2); }
        var places = session.QueryMaintainBarOpenSlots();
        var run = session.QueryMaintainBar().Slots.Single(slot => slot.State == MaintainSlotState.Shown).Run;
        var row = PadActiveRowShown();
        require(row.Any(element => element.Id == $"active {run}" && element.Picture is { Length: > 0 }), $"{look}: the spell stands over the health: {PadActiveState()}");
        require(row.Any(element => element.Id == "active cost" && element.Text.StartsWith('\u2212')), $"{look}: with what it takes a minute: {PadActiveState()}");
        require(row.Count(element => element.Id == $"active {run}" || element.Id.StartsWith("active hollow", StringComparison.Ordinal)) == places, $"{look}: {places} places: {PadActiveState()}");
        require(row.All(mine => _pad.Hud.Elements.Except(row).Where(other => other.Role != "plate" && other.Kind != PadElementKind.Panel).All(other => mine.Id == "active cost" || !PadSlotsMeet(mine.Box, other.Box))), $"{look}: and covers nothing: {PadActiveState()}");

        await Hold(JoyButton.DpadDown);
        require(_pad.Layers.Top is PadActiveSpellsPage && _pad.Layers.Focus == $"active {run}" && !_worldGate.IsOpen, $"{look}: the D-pad held down leads to it and the world stands: {PadActiveState()}");
        var told = _pad.Layers.Top.Elements();
        require(told.Any(element => element.Id == "active name" && element.Text.Length > 0) && told.Any(element => element.Id == "active line 1"), $"{look}: the plate tells of it: {PadActiveState()}");
        await button(JoyButton.B, true); await button(JoyButton.B, false); await frames(4);
        require(_pad.Layers.Top == page && session.QueryMaintainBar().SlotOf(run) is not null, $"{look}: B leads back and ends nothing: {PadActiveState()}");
        await Hold(JoyButton.DpadDown);
        await Hold(all ? JoyButton.X : JoyButton.A);
        // The run ends with its own effect.
        for (long until = 0; session.QueryMaintainBar().SlotOf(run) is not null && SmokeWaiting(ref until);) { AreaSmokeFrame(); await frames(1); }
        await frames(4);
        require(session.QueryMaintainBar().SlotOf(run) is null && _pad.Layers.Top == page, $"{look}: {(all ? "X" : "A")} held ends it, and the last one closes the layer: {PadActiveState()}");
    }

    // The warning, the places without a spell and a written thing that was given; the stage's world is open and its clock goes .02 a frame.
    private async Task PadActiveWorldAsync(string look, PadPreferences usual, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, bool, Task> button)
    {
        var session = _areaSession!;
        await PadActiveCastAsync(look, require, frames);
        require(PadActiveRowShown().All(element => element.Id != "active lasts"), $"{look}: a rested hero is not warned: {PadActiveState()}");
        session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue - 1 }); await frames(40);
        require((SpellCasterNow()!.ForecastUpkeep().Lasts is < 30) == PadActiveRowShown().Any(element => element.Id == "active lasts"), $"{look}: the warning stands by the forecast {SpellCasterNow()!.ForecastUpkeep().Lasts}: {PadActiveState()}");
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 }); await frames(40);
        PadEmptySlotsChoose(usual); await frames(4);
        await PadActiveAsync(look, require, frames, button, all: _gameSettings.HdInterface);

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

    private bool PadActiveKnows() => _areaSession!.QueryHeroSpellBook() is { Ranks.IsDefault: false } book && Enumerable.Range(0, book.Ranks.Length)
        .Any(college => Enumerable.Range(0, Math.Min(book.Ranks[college], SpellCostRules.Ranks)).Any(rank => SpellCasterNow()!.Record(college * SpellCostRules.Ranks + rank).MaintainPeriod > 0));
}
