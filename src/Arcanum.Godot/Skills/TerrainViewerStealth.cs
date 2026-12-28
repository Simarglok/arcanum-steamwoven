using Arcanum.Session;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SKILLS-008: prowling in the AREA view. The palette's Prowl action stands for the original's skill-bar prowling button: it
// toggles the session hero's concealment and its followers' (no check, no action points). While the hero is concealed its
// steps follow the stealth gait (ledger ST3): below master it never runs, a master runs while it has fatigue. The viewer draws
// the stand and, ARC-RENDER-2539, the stealth walk (animation 3) below prowling expert, and standing the crouch (animation 5, AreaHeroCrouch).
public partial class TerrainViewerApp
{
    private protected string? _prowlNotice;
    private readonly AreaHeroCrouch _heroCrouch = new();

    // Per world frame, after the hero's poses are known: whether a standing hero crouches, and in which frame.
    private void ProcessHeroCrouch()
    {
        var crouch = _heroCrouch.Observe(_areaSession?.Version.Owner, HeroConcealed,
            _worldActor.DownPose is not null || _worldActor.AttackPose is not null || _worldActor.Session is { State.Phase: not MovementPhase.Settled });
        if (_worldActor.Crouch == crouch) return;
        _worldActor.Crouch = crouch;
        PublishWorldSelection();
    }

    private protected void PaletteProwlToggle()
    {
        if (!GaitControlsActive || _areaSession is not { } session) { _prowlNotice = "prowl: no area session"; BindGaitPalette(); return; }
        // ARC-UI-022: the skill bar's button press becomes the latest recent action (0x57EFA0).
        RecordRecentAction(Arcanum.Simulation.Hotkeys.HotkeyEntry.ForSkill(Arcanum.Simulation.Hotkeys.SkillBarButton.Prowling));
        var result = session.ToggleHeroConcealment(session.Version);
        _prowlNotice = result.Disposition == GameSessionDisposition.Rejected ? $"prowl refused: {result.Failure}"
            : session.IsConcealed(SessionCombatant.Hero) ? "prowling (concealed)" : "prowling off";
        GD.Print($"ARC-SKILLS-008 prowl disposition={result.Disposition} failure={result.Failure} concealed={session.IsConcealed(SessionCombatant.Hero)} " +
            $"followers={session.QueryConcealment().Npcs.Count}");
        BindGaitPalette(); RefreshReadyStatus();
    }

    private protected bool HeroConcealed => _areaSession is { } session && session.IsConcealed(SessionCombatant.Hero);

    // A concealed hero runs only as a master of prowling with fatigue left (ST3).
    private protected bool StealthAllowsRun() => !HeroConcealed || _areaSession!.QueryHeroSkills() is { } skills
        && StealthRules.Gait(skills[Skill.Prowling].Training, HeroFatigue() is > 0).CanRun;

    // ARC-RENDER-2539 (0x42EDC0): the concealment flag is set and the prowling training is below expert (none or apprentice).
    private bool HeroSneaks() => HeroConcealed && _areaSession!.QueryHeroSkills() is { } skills
        && StealthRules.Gait(skills[Skill.Prowling].Training, true).Walk == StealthWalk.StealthWalk;

    private string StealthSummary() => !HeroConcealed ? "" : StealthAllowsRun() ? "; prowling: a master, runs allowed" : "; prowling: walks only";
}
