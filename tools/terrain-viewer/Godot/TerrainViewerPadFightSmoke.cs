using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The last part of the stage "pad-turn": LB readies the weapon without rounds, the game keeps it ready under attack and says so, the D-pad goes over the living, the world stands while the six other slots or the choice
    /// of a target are open (as Pad Pause has it), A strikes the foe down and LB puts the weapon away. Then the options switch the rounds on, LB begins one, and B leaves it.</summary>
    private async Task PadFightWithoutRoundsAsync(GameSessionOwner session, (string Entity, SessionLifeTarget Life, AreaObjectKey Key) foe, Func<int, Task> go, Func<JoyButton, Task> press,
        Func<Func<bool>, int, Task<bool>> until, Func<string, Task> picture, Func<string> state)
    {
        const string look = "without rounds";
        async Task Trigger(float to) { GetViewport().PushInput(new InputEventJoypadMotion { Axis = JoyAxis.TriggerLeft, AxisValue = to, Device = SimulatedPadId }); await go(3); }
        string Prompts() => string.Join(", ", _pad.Layers.Prompts(GlyphFamily.Xbox).Select(prompt => prompt.Line));
        var world = _pad._world;
        session.SelectRules(RuleMode.Steamwoven);
        _turnBasedSetting = false;
        // The hero strikes only when the pad says so.
        _gameSettings = _gameSettings with { AutoAttack = false };
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        await go(10);
        PadTurnRequire(_pad.Layers.Top is PadWorldPage && !HeroInCombatMode && Prompts().Contains("LB Weapon ready", StringComparison.Ordinal), $"{look}: LB readies the weapon: {Prompts()}, {state()}");
        await press(JoyButton.LeftShoulder);
        PadTurnRequire(HeroInCombatMode && session.QueryCombatRound() is null && _pad.Layers.Top is PadWorldPage && Prompts().Contains("LB Weapon away", StringComparison.Ordinal), $"{look}: the weapon is ready and no round runs: {Prompts()}, {state()}");

        // The foe comes to life again; under the Steamwoven rules he may attack by himself.
        session.Heal(session.Version, foe.Life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        RetireAiHost(); _aiHostStamp = null;
        for (long wait = 0; AreaAiHostNow() is null && SmokeWaiting(ref wait);) await go(1);
        await go(10);

        // The D-pad finds him among the living.
        // frames: each round is one press of the D-pad
        for (var i = 0; i < 12 && world.Target?.Key != foe.Key; i++)
        {
            await press(JoyButton.DpadRight);
            PadTurnRequire(world.Meant is { Thing: { Kind: PadNearKind.Person, Dead: false } }, $"{look}: the D-pad goes over the living: {world.Meant}, {state()}");
        }
        PadTurnRequire(world.Target?.Key == foe.Key && world.Word == new PadTargetWord("Attack", true), $"{look}: the foe is the target and A attacks: {world.Target?.Name} '{world.Word}', {state()}");
        await picture("real-1-ready");

        // He fights the hero now, so the weapon stays ready.
        AreaAiHostNow()!.HeroAttacked(foe.Entity);
        PadTurnRequire(await until(() => !((IViewerPadTurnPort)this).MayLeaveCombat, 200), $"{look}: the foe fights the hero: {state()}");
        await press(JoyButton.LeftShoulder);
        var words = _gameBarContent!.Texts.Text(AreaGameBarTexts.UnderAttackMessage);
        PadTurnRequire(HeroInCombatMode && _pad.Layers.Notice!() == words, $"{look}: under attack the game refuses with its words '{words}': '{_pad.Layers.Notice!()}', {state()}");
        await picture("real-2-refused");

        // The world stands while a choice is open, and goes on without the option.
        PadTurnRequire(!PadPauseHeld, $"{look}: the fight goes on by itself: {state()}");
        await Trigger(1);
        PadTurnRequire(_pad.Layers.Top is PadSlotsPage && PadPauseHeld && WorldPause, $"{look}: the world stands under the six slots: {state()}");
        var stands = AreaAiHostNow()!.Tile(foe.Entity);
        await go(30);
        PadTurnRequire(AreaAiHostNow()!.Tile(foe.Entity) == stands, $"{look}: the foe stands still meanwhile: {state()}");
        await picture("real-3-slots");
        var kept = _gameSettings;
        _gameSettings = kept with { PadPreferences = kept.PadPreferences with { PauseRealTime = false } }; ConfigureControllers();
        await go(1);
        PadTurnRequire(!PadPauseHeld, $"{look}: with Pad Pause off nothing stands: {state()}");
        _gameSettings = kept; ConfigureControllers();
        // LT was held longer than a tap, so letting it go closes the slots.
        await Trigger(1); await go(8); await Trigger(0);
        PadTurnRequire(_pad.Layers.Top is PadWorldPage && !PadPauseHeld, $"{look}: the fight goes on after the slots: {state()}");
        await press(JoyButton.X);
        PadTurnRequire(_pad.Layers.Top is PadChoicePage && PadPauseHeld, $"{look}: the world stands while the target of a spell is chosen: {state()}");
        await press(JoyButton.B);
        PadTurnRequire(await until(() => _pad.Layers.Top is PadWorldPage && !PadPauseHeld, 20), $"{look}: B leaves the choice: {state()}");

        // A strikes until he falls.
        bool Fell() => session.QueryLife(foe.Life).View?.Status is { IsDead: true };
        var orders = 0;
        PadTurnRequire(!Fell(), $"{look}: he lives until A is pressed: {state()}");
        // frames: each round is one order of the pad
        for (var i = 0; i < 40 && !Fell(); i++)
        {
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            if (session.QueryLife(foe.Life).View?.Status is { HitPoints: > 1 } status) session.ApplyDamage(session.Version, foe.Life, new LifeDamage { HitPoints = status.HitPoints - 1 });
            // frames: each round is one press of the D-pad
            for (var j = 0; j < 12 && world.Target?.Key != foe.Key && world.HasOthers; j++) await press(JoyButton.DpadRight);
            if (world.Target?.Key == foe.Key && world.Word.Acts) { orders++; await press(JoyButton.A); }
            await until(() => Fell() || HeroCombat.HeroIdle, 200);
            await go(4);
        }
        PadTurnRequire(Fell() && orders > 0 && session.QueryCombatRound() is null, $"{look}: A struck him down: {state()}");
        CancelAreaAttack(null);
        PadTurnRequire(await until(() => ((IViewerPadTurnPort)this).MayLeaveCombat, 400), $"{look}: nobody fights any more: {state()}");
        await press(JoyButton.LeftShoulder);
        PadTurnRequire(!HeroInCombatMode && Prompts().Contains("LB Weapon ready", StringComparison.Ordinal), $"{look}: LB puts the weapon away: {Prompts()}, {state()}");

        // The options switch the rounds on, on their own line.
        await press(JoyButton.Start);
        await press(JoyButton.DpadDown); await press(JoyButton.DpadDown); await press(JoyButton.DpadDown); await press(JoyButton.A);
        await go(8);
        PadTurnRequire(_mainMenu is { Window: AreaMenuWindow.Options }, $"{look}: the options are open: {state()}");
        // frames: each round is one press, a line of the page further
        for (var i = 0; i < 12 && _mainMenu!.Controls[_mainMenu.OptionsFocus].Option != AreaOption.DefaultCombatMode; i++) await press(JoyButton.DpadDown);
        PadTurnRequire(!_turnBasedSetting && _mainMenu!.Controls[_mainMenu.OptionsFocus].Option == AreaOption.DefaultCombatMode, $"{look}: the line of the rounds has the focus and nothing changed on the way: {state()}");
        await press(JoyButton.DpadRight);
        PadTurnRequire(_turnBasedSetting && _mainMenu!.Options!.CombatMode == 1, $"{look}: right switches the rounds on: {_mainMenu!.Options!.CombatMode}");
        await picture("real-4-options");
        await press(JoyButton.Start);
        PadTurnRequire(await until(() => _pad.Layers.Top is PadWorldPage, 40), $"{look}: Menu leads back to the world: {state()}");
        await go(8);
        await press(JoyButton.LeftShoulder);
        PadTurnRequire(session.QueryCombatRound() is not null && await until(() => _pad.Layers.Top is PadTurnPage && _pad.Turn.View is { MayLeave: true }, 1500), $"{look}: with rounds LB begins one: {state()}");
        await go(8);
        if (_pad.Turn.View is { AtHero: false }) { await press(JoyButton.B); await go(8); }
        PadTurnRequire(Prompts().Contains("B Weapon away", StringComparison.Ordinal), $"{look}: nobody fights, so B puts the weapon away: {Prompts()}, {state()}");
        await picture("real-5-leave");
        await press(JoyButton.B);
        PadTurnRequire(!HeroInCombatMode && session.QueryCombatRound() is null && await until(() => _pad.Layers.Top is PadWorldPage, 20), $"{look}: the round is over: {state()}");
        _pad.Tell(string.Empty); // the next stage has a clock of its own, by which the last words would stand on
    }
}
