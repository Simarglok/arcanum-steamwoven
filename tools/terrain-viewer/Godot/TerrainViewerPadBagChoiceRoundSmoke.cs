using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the stage "pad-turn" where a spell and then a scroll ask for a thing of the bag in the hero's turn: the page tells the points, A takes exactly these, and with three points left it tells the fatigue in place of the fourth.
    /// </summary>
    /// <param name="fresh">Brings a turn of the hero with all his points.</param>
    private async Task PadBagChoiceInRoundAsync(string look, GameSessionOwner session, Func<int, Task> go, Func<JoyButton, Task> press, Func<Func<bool>, int, Task<bool>> until, Func<string, Task> picture, Func<string> state, Func<Task> fresh)
    {
        SessionCombatRound? Round() => session.QueryCombatRound();
        string Told() => string.Join("; ", _pad.Layers.Top.Elements().Where(element => element.Id.StartsWith("points ", StringComparison.Ordinal)).Select(element => $"{element.Text}: {element.Detail}"));
        var scroll = PadBagThings(PadTurnRequire)["scroll"];
        await PadLendWandAsync(async wand =>
        {
            foreach (var (name, open) in new (string, Action)[] { ("spell", () => ActivateSpell(9, wand)), ("item", () => { OpenInventory(); UseHeroItem(scroll, AreaItemUseSource.UseIcon, shift: false); }) })
            {
                var what = $"{look}, {name}";
                async Task Choice()
                {
                    session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
                    open();
                    PadTurnRequire(await until(() => _pad.Layers.Top.Layer.Id == PadPages.BagChoice && _pad.Layers.Focus is not null, 60) && (_itemAiming is not null) == (name == "item"), $"{what}: the bag asks for a thing: {state()}");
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
                await press(JoyButton.A);
                await Leave();
                PadTurnRequire(await until(() => HeroCombat.HeroIdle && Round()?.ActionPoints == points - TurnBasedRules.CastSpellCost, 300), $"{what}: A takes what was told of {points}: {Round()}, {state()}");
                await fresh();
                session.ConsumeActionPoints(session.Version, SessionCombatant.Hero, Round()!.ActionPoints - 3, CombatWorldOrNull()!);
                if (name == "item" && session.QueryHeroGrid().Items.All(item => item.Entity != scroll)) scroll = PadBagThings(PadTurnRequire)["scroll"];
                await Choice();
                PadTurnRequire(Told().StartsWith($"Takes: {TurnBasedRules.CastSpellCost} points, you have 3; Too few points: takes ", StringComparison.Ordinal), $"{what}: the fatigue is told, '{Told()}': {state()}");
                await Pictures(name + "-few");
                await press(JoyButton.B);
                await Leave();
                PadTurnRequire(Round() is { ActionPoints: 3, Actor.IsHero: true }, $"{what}: B takes nothing: {state()}");
            }
        }, PadTurnRequire);
        foreach (var item in _padBagThings!.Values) if (session.QueryMadeItems().Any(made => made.Entity == item)) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
        _padBagThings = null;
        await fresh();
    }
}
