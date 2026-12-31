using Arcanum.Data;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4516: the hero's knockdown over a world: <see cref="AreaHeroKnockdownHost"/> (the one drive the viewer and the kit share) with the kit's live side, the hero body's installed ARTs
/// (their frames and rates time the fall, the get-up, the stun and the dying) and the NPCs' stunned ART for the AI host. The pose is the host's; drawing it stays the viewer's.
/// </summary>
public sealed partial class QuestWorld
{
    private QuestKnockdownLive? _knockdownLive;

    /// <summary>Gives the hero its knockdown, with the ARTs of <paramref name="body"/> (null: the session hero's own race and gender); called again it swaps the body, as the viewer's body swap does.</summary>
    public AreaHeroKnockdownHost StartKnockdown(HeroBody? body = null)
    {
        var hero = Session.QueryHero() ?? throw new InvalidOperationException("QUEST_NO_HERO");
        var wanted = body ?? HeroBody.For(hero.Race, hero.Gender) ?? throw new InvalidOperationException("QUEST_NO_HERO_BODY");
        var profile = (wanted.IsMonster ? MonsterArts(wanted) : OwnArts(wanted)).Profile;
        if (_knockdownLive is null)
        {
            _knockdownLive = new(this);
            WireHeroBody();
        }
        _knockdownLive.Profile = profile;
        return Actions.Knockdown!;
    }

    // The hero's knockdown and fidgets over the body of the moment: asked once, and again for the body a load builds.
    private void WireHeroBody()
    {
        if (_knockdownLive is not null)
        {
            Actions.Knockdown = new(_knockdownLive);
            Actions.HeroStun = run => _ai?.StepHeroStun(run);
        }
        WireFidgets();
    }

    private static DatArchive ArtArchive(string path) => DatArchive.Open(path, AreaArtArchives.Options);

    private HeroBodyLoad OwnArts(HeroBody body)
    {
        using var archive = ArtArchive(Path.Combine(_root, "arcanum1.dat"));
        return HeroBodyArt.Load(archive, body);
    }

    // As the viewer's ReadHeroMonsterBody: from the art archives of the shown window, by the monster name tables of the content stack (the stack stays the world's: the reader of it is not disposed).
    private HeroBodyLoad MonsterArts(HeroBody body)
    {
        var opened = new List<DatArchive>();
        try
        {
            foreach (var path in Area.ArtSources.Values.Where(File.Exists)) opened.Add(ArtArchive(path));
            return HeroBodyArt.LoadMonster(opened, body, new AreaExtraArt(_stack).MappedName);
        }
        finally { foreach (var archive in opened) archive.Dispose(); }
    }

    /// <summary>The hero body's ARTs the knockdown draws with.</summary>
    public ActorDiagnosticProfile HeroProfile => _knockdownLive?.Profile ?? throw new InvalidOperationException("QUEST_KNOCKDOWN_NOT_STARTED");

    /// <summary>How often the hero going down ended what it was doing.</summary>
    public int HeroStops => _knockdownLive?.Stops ?? 0;

    // The viewer's NpcAnimationClip: the hero's stun from its body's ART (only after a knockdown was asked for), an NPC's poses read from its body's visual; null ends the goal at once.
    private AreaAiScene WithKnockdown(AreaAiScene scene) => scene with { AnimationClip = StunClip, AttackArt = ActionArt, HeroHasCrouchArt = () => (_extraArt ??= new(_stack)).HeroHasCrouchArt(Session), HeroFallCut = () => Actions.Knockdown?.FallCut == true, HeroIdle = _fidgets is null ? scene.HeroIdle : HeroIdle };

    private AiAnimationClip? StunClip(string entity, int animation)
    {
        if (_fidgets is not null && animation == TimedFidgetRules.StandAnimation) return FidgetStandClip(entity);
        if (entity == AiSchedulerRules.Pc) return _knockdownLive is not null && animation == AreaFallenPoses.Stunned && _knockdownLive.Profile.StunArt.Resource is var own ? new(own.FramesPerGroup, own.RawFramesPerSecond) : null;
        // ARC-DEV-4742: an NPC's fall, get-up, stun and death poses time its knockdown as in the viewer (a critical miss can knock the attacker down).
        if (animation is not (AreaFallenPoses.FallDown or AreaFallenPoses.GetUp or AreaFallenPoses.Stunned or (>= AreaFallenPoses.Decapitation and <= AreaFallenPoses.SeveredLeg))) return null;
        // ARC-COMBAT-5673: a companion away from its home map has them too, from its template's body.
        if (BodyVisualOf(entity) is not { } visual) return null;
        var load = AreaFallenPoses.Load(visual, Area.ArtSources.GetValueOrDefault(visual.Entry.Source), animation);
        if (AreaFallenPoses.StandsIn(animation, load)) return FidgetStandClip(entity);
        return load.Pose is null ? null : new(load.Frames.Count, load.FramesPerSecond);
    }

    private sealed class QuestKnockdownLive(QuestWorld world) : IHeroKnockdownLive
    {
        public ActorDiagnosticProfile Profile { get; set; } = ActorDiagnosticProfile.HumanFixedArea;
        public int Stops { get; private set; }
        public GameSessionOwner? Session => world.Session;
        public AreaKnockdownBody? Body => world.Hero.Session is AreaGridSession grid
            ? new(world.Area.Generation, Profile, grid.State.Phase == MovementPhase.Settled, world.Hero.State.Facing, world.Hero.StandingFacing) : null;
        public long Milliseconds => world.FrameCount * 50L;
        public bool ViolenceFilter => world._ai?.ViolenceFilter == true;
        public GoalRun? DownRun => world.Actions.Runs.DownRun;
        public (int Animation, int Frame)? HeroArt => world._ai?.ArtOf(AiSchedulerRules.Pc);
        public bool InTurnBasedRound => world._round?.InRound == true;
        public bool ChargeGetUp(int actionPoints) => world._round?.ChargeAction(actionPoints, "get up") ?? true;
        public void StopHeroForKnockdown() { Stops++; world.Actions.StopRoute("HERO_DOWN"); }
        public void ClearHeroArt() => world._ai?.ClearHeroArt();
        public void GotUp() => world.Hero.Centre();
        public void Log(string line) => world.Note(new("knockdown", "pc", line));
    }
}
