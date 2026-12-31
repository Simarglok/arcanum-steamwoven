using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The result line of an attempt at a pocket (ledger R6645-4) in the stages "pickpocket" and "pad": the message window's text and the line over the hero.
public partial class ViewerToolsApp
{
    private int _refusalsBeforePocketLine;

    /// <summary>Forgets the lines over the hero and answers what the message window was given last, for <see cref="RequirePocketLine"/> after the attempt.</summary>
    private AreaMessageEntry? WatchPocketLine()
    {
        _floaters?.Field.Remove(HeroFloater);
        // A stored message keeps a hover text out of the window for 3 s (ML2): the lines of the steps before are over.
        _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
        _refusalsBeforePocketLine = _itemRefusalMessagesPosted;
        return _messageLog.LastPosted;
    }

    private IReadOnlyList<FloaterLine> HeroLines => _floaters?.Field.Lines(HeroFloater) ?? [];

    /// <summary>What the attempt just made was told with: its line in the message window and once over the hero, white for a success and red for a failure; nothing at all for a refused one.</summary>
    private void RequirePocketLine(AreaMessageEntry? before, Action<bool, string> require)
    {
        var (result, _, _, _) = _lastPickPocket!.Value;
        var seen = $"posted '{_messageLog.LastPosted?.Title}', over the hero [{string.Join(", ", HeroLines.Select(line => $"{line.Color} {line.Text}"))}]";
        if (AreaPickPocket.ResultLine(result) is not { } number)
        {
            require(ReferenceEquals(_messageLog.LastPosted, before) && HeroLines.Count == 0, $"a refused attempt ({result.Failure}) tells nothing: {seen}");
            return;
        }
        var text = _gameBarContent!.Texts.SkillLine(number);
        var colour = number == PickPocketRules.SuccessLine ? FloaterColor.White : FloaterColor.Red;
        require(_messageLog.LastPosted is { Kind: AreaMessageKind.Hover } posted && !ReferenceEquals(posted, before) && posted.Title == text, $"the attempt is told in the message window: {seen}");
        // What the move itself had to say, such as no room, is stored before it and keeps the window, as in the original.
        require(ReferenceEquals(_messageLog.Shown, _messageLog.LastPosted) != (_itemRefusalMessagesPosted > _refusalsBeforePocketLine), $"the message window shows the line: '{_messageLog.Shown?.Title}', {seen}");
        require(HeroLines.Count(line => line.Text == text && line.Color == colour) == 1, $"the attempt is told once over the hero: {seen}");
        GD.Print($"ARC-UI-6758 native-smoke pocket-line line={number} window=\"{text}\" hero={colour} open={InventoryOpen}");
    }

    // A round in which the hero has neither points nor strength left: the attempt is refused at its charge (0x4C7160 ends before the roll), and nothing is told.
    private void RefusedChargeTellsNothing(GameSessionOwner session, string victim, string item, Action<bool, string> require)
    {
        if (InventoryOpen) EndInventory();
        var world = AreaCombatWorldNow();
        require(session.QueryCombatRound() is null && session.StartCombatRound(session.Version, world).Disposition == GameSessionDisposition.Changed, "a round starts for the refused charge");
        var fatigue = session.QueryHeroLife()!.Status.Fatigue - 1;
        try
        {
            for (var i = 0; i < 64 && session.QueryCombatRound() is { Actor.IsHero: false } round; i++) session.EndCombatTurn(session.Version, round.Actor, world);
            require(session.QueryCombatRound() is { Actor.IsHero: true }, "the hero's turn came");
            session.ConsumeActionPoints(session.Version, SessionCombatant.Hero, session.QueryCombatRound()!.ActionPoints, world);
            session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = fatigue });
            _lastPickPocket = null;
            var before = WatchPocketLine();
            HeroPickPocketAsked("pp:" + victim, item, plant: false);
            ProcessPickPocketPending();
            require(_lastPickPocket is { Result: { Disposition: GameSessionDisposition.Rejected, Charge: not null } }, "the attempt is refused at its charge: " + _inventoryStatus);
            RequirePocketLine(before, require);
            GD.Print("ARC-UI-6758 native-smoke refused-charge PASS");
        }
        finally
        {
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = fatigue });
        }
    }

    // Forgets the item sounds so far, those of releases before too: a release is a deferred call, so its sound comes a frame later.
    private async Task QuietItemSoundsAsync()
    {
        for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _itemSounds.Clear();
    }

    // The bars, whose content holds the texts of the lines; for the pictures below also the size of the window and no palette.
    private async Task PreparePocketLineViewAsync()
    {
        _gameBarForSelfTest = true;
        if (System.Environment.GetEnvironmentVariable("ARC_POCKET_LINE_CAPTURE") is { Length: > 0 } || System.Environment.GetEnvironmentVariable("ARC_SKILL_LINE_CAPTURE") is { Length: > 0 })
        {
            GetWindow().Size = new(1280, 800);
            if (_hud is not null) _hud.Visible = false;
        }
        for (long until = 0; (_gameBarPanel is not { Visible: true } || _gameBarContent is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    // ARC_POCKET_LINE_CAPTURE=PREFIX saves the view at 1280 x 800 while the line stands over the hero, the bars shown and the diagnostic palette hidden.
    private async Task SavePocketLineViewAsync(string name, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_POCKET_LINE_CAPTURE") is not { Length: > 0 } prefix) return;
        _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
        // A line begins below its box and fades in while it rises.
        for (long until = 0; HeroLines.Count > 0 && !_floaters!.DrawnForSelfTest().Any(line => line.Owner == HeroFloater && line.Alpha > 200) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var shot = GetViewport().GetTexture().GetImage();
        require(shot.SavePng($"{prefix}-{name}.png") == Error.Ok, "the view was not saved: " + name);
    }
}
