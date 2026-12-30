using Arcanum.Data.Combat;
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
    /// <summary>
    /// The part of the stage "pad-turn" where a spell and then a scroll ask for a thing of the bag in the hero's turn: the page tells the points, A takes exactly these, and with three points left it tells the fatigue in place of the fourth. The scroll identifies the thing it is given and is spent.
    /// </summary>
    /// <param name="fresh">Brings a turn of the hero with all his points.</param>
    private async Task PadBagChoiceInRoundAsync(string look, GameSessionOwner session, Func<int, Task> go, Func<JoyButton, Task> press, Func<Func<bool>, int, Task<bool>> until, Func<string, Task> picture, Func<string> state, Func<Task> fresh)
    {
        SessionCombatRound? Round() => session.QueryCombatRound();
        string Told() => string.Join("; ", _pad.Layers.Top.Elements().Where(element => element.Id.StartsWith("points ", StringComparison.Ordinal)).Select(element => $"{element.Text}: {element.Detail}"));
        // The first installed thing of the sort, laid into the bag.
        var made = new List<string>();
        string Lay(SessionItemType type, Func<CombatItemFields, bool> fits)
        {
            var data = _barterData!.Value.Data!;
            var (number, row) = Enumerable.Range(1, 20000).Select(n => (n, data.Prototype(n))).First(at => at.Item2 is { Object: { } its, Item: { } facts } && its.Type == (int)type && fits(facts));
            var item = session.CreateItemForHero(session.Version, new(type, number, row!.Object.Name, row.Object.Description), AreaInventoryHost.DiagnosticInsertCheck, AreaEvents.ItemScriptHost).Item;
            PadTurnRequire(item is not null && session.QueryHeroGrid().Items.Any(placed => placed.Entity == item), $"{look}: the bag has the {type} {number}");
            made.Add(item!);
            return item!;
        }
        var records = SpellRecordsNow()!;
        string Scroll() => Lay(SessionItemType.Scroll, facts => facts.Spells[0] is var spell && spell >= 0 && spell < records.Length && records[spell].Areas is [{ Targets: var mask }, ..] && SpellUiRules.TargetsInventory(mask));
        var (scroll, thing) = (Scroll(), Lay(SessionItemType.Weapon, facts => facts.MagickTechComplexity > 0 && (facts.Flags & ItemSpellPaneRules.IdentifiedFlag) == 0));
        await PadLendWandAsync(async wand =>
        {
            foreach (var (name, open) in new (string, Action)[] { ("spell", () => ActivateSpell(9, wand)), ("scroll", () => { OpenInventory(); UseHeroItem(scroll, AreaItemUseSource.UseIcon, shift: false); }) })
            {
                var byScroll = name == "scroll";
                var what = $"{look}, {name}";
                async Task Choice()
                {
                    session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                    open();
                    PadTurnRequire(await until(() => _pad.Layers.Top.Layer.Id == PadPages.BagChoice && _pad.Layers.Focus is not null, 60), $"{what}: the bag asks for a thing: {state()}");
                    PadTurnRequire((_itemAiming?.Item == scroll) == byScroll, $"{what}: who asks: {_itemAiming}");
                    if (byScroll) _pad.Layers.SetFocus("bag " + thing);
                    await go(8);
                }
                // As the player has it, and with the largest text inside the margin of a television.
                async Task Pictures(string file)
                {
                    var (settings, usual) = (_gameSettings, Told());
                    foreach (var large in new[] { false, true })
                    {
                        if (large) { _gameSettings = settings with { PadPreferences = settings.PadPreferences with { TextSize = PadTextSize.Largest, Margin = PadMargin.Television } }; ConfigureControllers(); await go(4); }
                        var texts = _pad.Canvas!.Marks.Where(mark => mark.Kind == PadMarkKind.Text).ToArray();
                        foreach (var word in usual.Split("; ").SelectMany(line => line.Split(": ")).Where(word => word.Length > 0))
                            PadTurnRequire(texts.Any(mark => mark.Text == word && mark.Box.Right <= PadPicture.Width - _pad.Look.Side && mark.Box.Y >= _pad.Look.Edge), $"{what}: '{word}' is whole, large {large}: {state()}");
                        await picture($"{look}-9-bag-{file}{(large ? "-150" : "")}".Replace(' ', '-').ToLowerInvariant());
                    }
                    _gameSettings = settings; ConfigureControllers(); await go(4);
                }
                async Task Leave()
                {
                    CancelTargetModes("pad smoke");
                    if (InventoryOpen) EndInventory();
                    await go(4);
                }
                await fresh();
                var points = Round()!.ActionPoints;
                await Choice();
                PadTurnRequire(Told() == $"Takes: {TurnBasedRules.CastSpellCost} of {points} points", $"{what}: the points are told, '{Told()}': {state()}");
                await Pictures(name);
                PadTurnRequire(!byScroll || !session.QueryItemIdentified(thing), $"{what}: the thing is not identified yet");
                await press(JoyButton.A);
                await Leave();
                PadTurnRequire(await until(() => HeroCombat.HeroIdle && Round()?.ActionPoints == points - TurnBasedRules.CastSpellCost, 300), $"{what}: A takes what was told of {points}: {Round()}, {state()}");
                if (byScroll)
                {
                    PadTurnRequire(session.QueryItemIdentified(thing) && session.IsItemDestroyed(scroll), $"{what}: A identifies the thing and spends the scroll: {ItemAimHost.Last}");
                    scroll = Scroll();
                }
                await fresh();
                session.ConsumeActionPoints(session.Version, SessionCombatant.Hero, Round()!.ActionPoints - 3, CombatWorldOrNull()!);
                await Choice();
                PadTurnRequire(Told().StartsWith($"Takes: {TurnBasedRules.CastSpellCost} points, you have 3; Too few points: takes ", StringComparison.Ordinal), $"{what}: the fatigue is told, '{Told()}': {state()}");
                await Pictures(name + "-few");
                await press(JoyButton.B);
                await Leave();
                PadTurnRequire(Round() is { ActionPoints: 3, Actor.IsHero: true }, $"{what}: B takes nothing: {state()}");
                PadTurnRequire(!byScroll || !session.IsItemDestroyed(scroll), $"{what}: B keeps the scroll");
            }
        }, PadTurnRequire);
        foreach (var item in made) if (!session.IsItemDestroyed(item)) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        await fresh();
    }
}
