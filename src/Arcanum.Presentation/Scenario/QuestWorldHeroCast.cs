using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>ARC-DEV-4421: one hero casting goal that popped after playing its cast eye candy: the waits the table was given and when the release came, from the goal's start.</summary>
public sealed record QuestCastGoalEnd(int Run, int Spell, long PlannedReleaseMs, long PlannedEndMs, long? ReleasedAfterMs, long? EndedAfterMs);

/// <summary>
/// ARC-DEV-4421: the hero's casting goal of the scenario kit, the viewer's own <see cref="AreaHeroCastGoals"/> over the kit's live side: the cast entry's eye candy times it (its art, no overlay is added and no slot is taken),
/// a missile leaves the hero's tile, the turn is written to the hero's body. The cast log is not posted (no object break steps or guard witnesses of a hero's spell damage).
/// </summary>
public sealed partial class QuestWorld
{
    private AreaHeroCastGoals? _heroCast;
    private AreaHeroCastGoals HeroCasts => _heroCast ??= new(new QuestHeroCastLive(this));

    /// <summary>The hero's casting goals that popped after their cast eye candy played.</summary>
    public List<QuestCastGoalEnd> HeroCastGoalEnds { get; } = [];

    /// <summary>The casting goal's diagnostic lines (start, release, end, refusal).</summary>
    public List<string> HeroCastTrace { get; } = [];

    /// <summary>A hero casting goal plays or waits, or the table still holds the hero's casting run.</summary>
    public bool HeroCasting => _heroCast is { Playing: not null } or { Queue.Count: > 0 } || Actions.Runs.CastRun is not null;

    /// <summary>ARC-DEV-4773: the shared casting goal and its queue, for a scenario that reads what plays (the playing goal, the queued casts, the queued starts).</summary>
    public AreaHeroCastGoals HeroCastState => HeroCasts;

    /// <summary>The octant a casting goal last turned the hero to (0x42C850); null when none turned it.</summary>
    public int? HeroTurnedOctant { get; private set; }

    /// <summary>Clears <see cref="HeroTurnedOctant"/>, so the next goal's turn is read alone.</summary>
    public void ForgetHeroTurn() => HeroTurnedOctant = null;

    /// <summary>ARC-MAGIC-5564: the lines the message window would show for the player's casts refused for too few action points, in order (from the shared casting goal and the item cursor).</summary>
    public List<AreaMessageEntry> ActionPointRefusals { get; } = [];

    internal void NoteActionPointRefusal(int spell)
    {
        LoadSpells();
        if (AreaSpellCasting.ActionPointRefusal(Session.Rules.Interface, SpellRecords[spell]) is { } line) ActionPointRefusals.Add(line);
    }

    // The viewer's ProcessAreaSpells each frame: the goal's guards and the eye candy's frames.
    private void TickHeroCast()
    {
        if (!_spellsAsked) return;
        Actions.Casts = HeroCasts;
        HeroCasts.Tick();
    }

    private sealed class QuestHeroCastLive(QuestWorld world) : IHeroCastLive
    {
        public GameSessionOwner? Session => world.Session;
        public AreaHeroRunsHost? Runs => world.Actions.Runs;
        public SessionSpellCaster? CasterNow(bool wait) => world.SpellCaster;
        // ARC-MAGIC-5564: in a round the round's own world, as the viewer's: a refused charge passes the turn on, which an empty world rejects.
        public ISessionCombatWorld CombatWorld => world.RoundWorldOrNull() ?? world.SpellCombatWorld();
        public long NowMs => world._hostMs;
        public uint? MissileArt(int spell) => world.MissileArt(spell);

        public (CastEyeCandyAnimation Shown, CastEyeCandyAnimation Probe) StartEyeCandy(int run, int spell, long now)
        {
            var (timing, background, release, pace) = world.CastClips(spell);
            return (new(timing, background, release, now, pace), new(timing, background, release, 0, pace));
        }

        public bool LaunchMissile(SessionSpellCaster caster, HeroCastGoal goal, uint art, long now)
        {
            if (!world.SpellMissiles.LaunchHero(caster, world.HeroCell, goal.Run, goal.Spell, goal.TargetObject, goal.TargetTile, art)) return false;
            world.MissileLaunches.Add(goal.Run);
            return true;
        }

        public void PlayCastSound(int spell) => world.CastSounds.Add(spell);
        public void PlaySecondaryEyeCandy(int spell, int run) { }
        public void RemoveCastEyeCandy(int run) { }
        public bool StartGoalRun(int run, string? target) => world.Actions.Requests.Apply(new CastRequest(run, target)).Outcome == HeroRequestOutcome.Done;
        public void BeforeCastGoal() => world.Actions.StopRoute("ROUTE_REPLACED_BY_CAST");

        public void Turn(SpellFacing? facing)
        {
            if (facing is not { Kind: SpellFacingKind.Turned } turned) return;
            var octant = DiagnosticGridActor.Octant((NeighborDirection)turned.Rotation);
            world.HeroTurnedOctant = octant;
            world.Actions.SetTurnedFacing(octant, ((AreaGridSession)world.Hero.Session!).State.Facing);
        }

        public void FlushLog(string? lead) { }
        public void ShortOfActionPoints(int spell) => world.NoteActionPointRefusal(spell);
        public string SpellName(int spell) => AreaSpellsPage.SpellName(world._spellData?.Data, spell);
        public void Notice(string text) { }
        public void Refresh() { }
        public void Trace(string line) => world.HeroCastTrace.Add(line);
        public void Popped(HeroCastGoal goal) => world.HeroCastGoalEnds.Add(new(goal.Run, goal.Spell, goal.PlannedReleaseMs, goal.PlannedEndMs, goal.ReleasedMs - goal.StartMs, world._hostMs - goal.StartMs));
    }
}
