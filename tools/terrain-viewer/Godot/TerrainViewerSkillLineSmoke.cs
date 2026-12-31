using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The lines that tell how a repair, a lock, a trap or a refused pocket ended (ledger ARC-UI-6770) in the stages "area-hero", "item-aim", "disarm", "pickpocket" and "pad".
public partial class ViewerToolsApp
{
    /// <summary>Forgets the lines over <paramref name="actor"/> and answers what the message window was given last, for <see cref="RequireSkillLine"/> after the act.</summary>
    private AreaMessageEntry? WatchSkillLine(string actor = HeroFloater)
    {
        _floaters?.Field.Remove(actor);
        // A stored message keeps a hover text out of the window for 3 s (ML2): the lines of the steps before are over.
        _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
        return _messageLog.LastPosted;
    }

    private string SkillText(int line) => (_gameBarContent?.Texts ?? AreaGameBarTexts.Project("no game bar")).SkillLine(line);

    /// <summary>The act was told by this line, once over the one who acted and once in the message window (<paramref name="window"/>), or by nothing over him when <paramref name="floats"/> is false; null: by nothing at all.</summary>
    private void RequireSkillLine(AreaMessageEntry? before, int? number, string what, Action<bool, string> require, string actor = HeroFloater, bool window = true, bool floats = true)
    {
        var lines = _floaters?.Field.Lines(actor) ?? [];
        var seen = $"{what}: posted '{_messageLog.LastPosted?.Title}', over {actor} [{string.Join(", ", lines.Select(line => $"{line.Color} {line.Text}"))}]";
        if (number is not { } line) { require(ReferenceEquals(_messageLog.LastPosted, before) && lines.Count == 0, "nothing is told of " + seen); return; }
        var (text, colour) = (SkillText(line), SkillResultLines.Good(line) || line == PickPocketRules.NotAllowedLine ? FloaterColor.White : FloaterColor.Red);
        require(window ? !ReferenceEquals(_messageLog.LastPosted, before) && _messageLog.LastPosted is { Kind: AreaMessageKind.Hover } posted && posted.Title == text : ReferenceEquals(_messageLog.LastPosted, before), "the message window is told of " + seen);
        require(lines.Count(shown => shown.Text == text && shown.Color == colour) == (floats ? 1 : 0), "it is told once over the actor of " + seen);
        GD.Print($"ARC-UI-6770 native-smoke skill-line {what} line={line} text=\"{text}\" over={(floats ? colour.ToString() : "-")} window={window}");
    }

    /// <summary>A person of the map follows the hero and tries the lock of a container, locked for it, as the attempt node of his skill goal does (no walk): the line of the outcome floats over him.</summary>
    private void FollowerPickTold(GameSessionOwner session, AreaObjectRecord container, Action<bool, string> require)
    {
        var ai = _aiForSmoke;
        _aiForSmoke = true;
        // One the AI host has the sheet of, which the attempt reads.
        var follower = session.QueryMapInventory(new(CurrentAreaMap))!.Holders.Where(holder => holder.Kind == SessionHolderKind.Npc && !holder.Dead && session.QueryCompanion(holder.Entity).Standing == CompanionStanding.Free)
            .Select(holder => holder.Entity).FirstOrDefault(entity => AreaAiHostNow()?.Find(entity) is { Dead: false, Off: false } && FloaterPlace(entity) is not null) ?? string.Empty;
        require(session.ForceJoinParty(session.Version, follower).Disposition != GameSessionDisposition.Rejected, "a person of the town follows: " + follower);
        try
        {
            var baseline = AreaObjectTargets.ContainerBaseline(container, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(container).Fields!);
            var lockable = new SessionOpenable(new(CurrentAreaMap), AreaUseScriptHost.EntityId(container));
            session.SetOpenableLocked(session.Version, lockable, baseline, locked: true);
            require(session.QueryOpenable(lockable, baseline).Locked, "the container is locked");
            ProcessAreaAi();
            var told = WatchSkillLine(follower);
            AreaAiHostNow()!.AttemptPickLocks(follower, InventoryTargetOf(container.Key), null);
            ProcessAreaAi();
            RequireSkillLine(told, session.QueryOpenable(lockable, baseline).Locked ? SkillResultLines.LockFailure : SkillResultLines.LockSuccess, "lock pick by a follower", require, follower);
        }
        finally
        {
            session.LeaveParty(session.Version, follower, new PartyLeave(Force: true));
            _aiForSmoke = ai;
        }
    }

    // ARC_SKILL_LINE_CAPTURE=PREFIX saves the view while the line stands over the hero.
    private async Task SaveSkillLineViewAsync(string name, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_SKILL_LINE_CAPTURE") is not { Length: > 0 } prefix) return;
        if (_hud is not null) _hud.Visible = false;
        for (long until = 0; HeroLines.Count > 0 && !_floaters!.DrawnForSelfTest().Any(line => line.Owner == HeroFloater && line.Alpha > 200) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var shot = GetViewport().GetTexture().GetImage();
        require(shot.SavePng($"{prefix}-{name}.png") == Error.Ok, "the view was not saved: " + name);
    }
}
