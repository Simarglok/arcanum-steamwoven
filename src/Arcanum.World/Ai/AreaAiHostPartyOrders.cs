// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using System.Collections.Immutable;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// The hero's followers: the attack event told to them, their leaves, orders, waits and skill users, and the facts of a leader.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// ARC-WORLD-115 (I9 host part): tell followers (0x4A9B80, <see cref="FollowerRules.TellFollowers"/>) of <paramref name="leader"/>
    /// about <paramref name="other"/>: the leader's direct followers in its follower array's order (0x4411C0, the array of any leader: ARC-WORLD-2116; the waiting ones are out of it), the ones that stand on this map
    /// (the hero's followers that follow it, or an NPC leader's followers this host runs), each through the follower rule (never ordered;
    /// <paramref name="accidental"/> is the attack event's bit: a follower told of a stray hit does nothing, ARC-AI-5476). A lock or focus and a complaint's −5 toward the hero go through the
    /// session (<see cref="GameSessionOwner.ApplyFollowerRule"/>; the −5 is written only toward a player character, so an NPC leader's follower complains in words alone); the reaction to an attack by the other (case 5) is
    /// <see cref="MoraleRules.ReactToAttack"/> through the setter, as a victim's. The complaint's upset line is said through <see cref="FollowerSpeaks"/> under the hero (ARC-AI-1527) and through <see cref="AiBarks"/> with the NPC leader as listener (ARC-DEV-2367).
    /// </summary>
    private void TellFollowers(string leader, string other, FollowerSide side, bool accidental)
    {
        if (Find(other) is null) return;
        var followers = (leader == Pc
                ? _session.QueryParty().Followers.Where(f => f.Standing == CompanionStanding.Following && _followers.ContainsKey(f.Entity)).Select(f => f.Entity)
                : _session.QueryFollowers(leader).Where(Walks))
            .Where(f => !Unresolved(f)).ToArray();
        if (followers.Length == 0) return;
        foreach (var outcome in FollowerRules.TellFollowers(this, leader, other, followers, side, accidental, _session.Rules.Combat))
        {
            var follower = outcome.Follower;
            Trace(follower).Event = $"told {side} {outcome.Step}{(outcome.Upset == UpsetReason.None ? "" : " " + outcome.Upset)} {other}";
            switch (outcome.Step)
            {
                case FollowerRuleStep.ReactToAttack:
                    React(follower, other);
                    break;
                case FollowerRuleStep.Lock or FollowerRuleStep.Focus or FollowerRuleStep.Complain:
                    // ARC-AI-1527 (0x414370): the complaint's upset line is the follower's, said whether or not the reaction step below can run.
                    // ARC-DEV-2367 (NLD7, 0x414370 → 0x418780): the float takes the follower's LEADER as listener, of any type: the hero's through the PC-listener path, an NPC leader's through the bark path (its gender pair, name and turn).
                    if (outcome.Line is { } upset)
                    {
                        if (leader == Pc) Speak(follower, upset);
                        else Bark(follower, upset, leader);
                    }
                    var facts = ReactionFacts(follower);
                    if (outcome.Step == FollowerRuleStep.Complain && leader == Pc && facts is null) break;
                    var result = _session.ApplyFollowerRule(_session.Version, new SessionFollowerRuleRequest
                    {
                        // The hero as leader never is the other side (the rule says nothing then): no reaction facts. A fight on the hero under an NPC leader carries them as the setter's rule 8 asks.
                        Outcome = outcome, Leader = Combatant(leader)!, Target = Combatant(other)!, Setter = SetterFacts(follower),
                        Complaint = leader == Pc && facts is { } f ? new SessionPeaceReaction(f.Npc, f.Pc) : null,
                        Reaction = other == Pc && outcome.Step != FollowerRuleStep.Complain && facts is { } hero ? new SessionDangerReaction(hero.Npc, hero.Pc, Row(follower)?.HostileReaction ?? 0) : null,
                    });
                    Trace(follower).Setter = $"follower rule {outcome.Step} {other} {result.Disposition} {result.Failure}";
                    break;
            }
        }
    }

    /// <summary>
    /// ARC-WORLD-117: a follower's combat facts for an order (<see cref="CompanionOrderFacts.Combat"/>): the setter's facts of an attack
    /// order's lock, its reaction facts toward the hero (a complaint's change, a stop's peace with the hero's side), its combat-mode
    /// facts and the stop's interrupt, which the session makes before the combat-mode exit (0x4AA4A0): it ends the follower's walk, attack or flight run with its end nodes, which crouch a concealed
    /// follower (0x42B090), so the exit reads the pose it left and the AI pass after an order finds the follower idle. Missing reaction or combat-mode facts stay null, as the session's defaults.
    /// </summary>
    public SessionPeaceFacts OrderFacts(string follower)
    {
        ArgumentNullException.ThrowIfNull(follower);
        return new()
        {
            Setter = SetterFacts(follower),
            Reaction = ReactionFacts(follower) is { } facts ? new SessionPeaceReaction(facts.Npc, facts.Pc) : null,
            CombatMode = NpcCombatMode(follower),
            Interrupt = () =>
            {
                InterruptRuns(follower, GoalInterruptRules.OrdinaryActions);
                return NpcCombatMode(follower);
            },
        };
    }

    /// <summary>
    /// The combat-mode exit of the critters that go to another map with the hero (0x4D3E20), on the map being left: each one's runs are interrupted at level 5 first (0x4D3D60), so a concealed one crouches and the
    /// toggle (0x4B3F80) refuses its exit, as it does for a stunned, stoned or paralysed one. The runs of a critter out of combat mode end with this host.
    /// </summary>
    [OriginalFunction(0x4D3E20, OriginalFunctionScope.Partial)]
    public void LeaveCombatModeForAnotherMap(IEnumerable<string> travelling)
    {
        ArgumentNullException.ThrowIfNull(travelling);
        foreach (var npc in travelling)
        {
            if (!_session.QueryCombatMode(SessionCombatant.Critter(npc))) continue;
            InterruptRuns(npc, LeaveLevel);
            LeaveCombatMode(npc);
        }
    }

    /// <summary>
    /// The start of a journey over the world map (0x5615D0 calls 0x4AA4A0 for the PC, ledger FO5): every NPC of the hero's follower tree makes peace with its focus, has its run interrupted, leaves combat mode and gets NO_ATTACK
    /// (<see cref="GameSessionOwner.StopAttacking"/> with this host's <see cref="OrderFacts"/>). The end of the journey lifts NO_ATTACK (<see cref="AreaWorldMap"/>).
    /// The session takes the call whole or not at all: when it refuses (an NPC whose combat facts do not read), each NPC is stopped by itself in the same order, so that only that one is left out; the result keeps
    /// the refusal and holds the steps of the others.
    /// </summary>
    public SessionPeaceResult StopPartyAttacks()
    {
        var tree = _session.QueryFollowerTree(SessionEventKinds.PlayerEntity);
        var facts = tree.ToDictionary(npc => npc, OrderFacts, StringComparer.Ordinal);
        var stop = _session.StopAttacking(_session.Version, new SessionStopAttackingRequest { Combatant = SessionCombatant.Hero, Facts = facts });
        if (stop.Disposition == GameSessionDisposition.Rejected)
            stop = stop with
            {
                Steps = tree.SelectMany(npc => _session.StopAttacking(_session.Version, new SessionStopAttackingRequest { Combatant = SessionCombatant.Critter(npc), Facts = facts }).Steps).ToArray(),
            };
        return stop;
    }

    /// <summary>
    /// ARC-WORLD-119: the leaves since the last look. The original's removal (0x45E040, ledger FO20) nulls the leader and then interrupts the NPC's animations at priority 5 (0x424070), which ends every
    /// run of this host (its goals are of priority 4 or less); from then on it is run as any leaderless NPC. ARC-COMBAT-4112: the session tells each leave at its write (<see cref="TakeLeave"/>), so the
    /// run is already ended, before whatever the same event starts; what is left to this look is a leader lost without a leave told (a destroyed leader's followers). ARC-COMBAT-4118: a wait that ran out and an unwait whose join refused make no leave in the original; the session tells those handle writes too, and the look forgets the leader without an interrupt. A companion the host runs that the
    /// hero led and leads no more, and an NPC of the map that left the leader it had, are interrupted so. A join interrupts through its concealment call (0x45DE90 → 0x45EE30, ledger ATB37). The pump
    /// calls it before its steps and perform before it reads the run; an order's host part calls it right after the order (<see cref="AreaCompanionOrders.Send"/>). Returns those whose run was
    /// dropped by a leave since the last call.
    /// </summary>
    public IReadOnlyList<string> ObserveLeaves()
    {
        // ARC-COMBAT-4127: a follower outside the group whose run outlived its join leaves the NPCs once that run is over.
        DropLedOut();
        foreach (var companion in _followers.Keys)
        {
            var led = _session.QueryCompanion(companion).LedByPc;
            if (led) { _led.Add(companion); continue; }
            if (!_led.Remove(companion)) continue;
            Trace(companion).Event = "left the hero";
            DropForLeave(companion);
        }
        // ARC-WORLD-1840: an NPC of the map that left the leader it had without a leave of its own is interrupted the same way; an NPC that had no leader is not.
        foreach (var npc in _npcs.Keys)
        {
            var now = _session.QueryLeader(npc);
            var before = _npcLeaders.GetValueOrDefault(npc);
            if (now is null) _npcLeaders.Remove(npc); else _npcLeaders[npc] = now;
            if (before is null || before == now) continue;
            Trace(npc).Event = now is null ? "left its leader" : $"left {before} for {now}";
            DropForLeave(npc);
        }
        if (_droppedByLeave.Count == 0) return [];
        var dropped = _droppedByLeave.ToArray();
        _droppedByLeave.Clear();
        return dropped;
    }

    // ARC-COMBAT-4112: a leave the session told at its write (0x45E040's own level-5 interrupt). The host's last look at the leader is brought up to date, so the next look does not interrupt
    // a run the same event started after the leave.
    private void TakeLeave(string npc)
    {
        if (!_session.QueryCompanion(npc).LedByPc && _led.Remove(npc)) Trace(npc).Event = "left the hero";
        if (_npcs.ContainsKey(npc))
        {
            var now = _session.QueryLeader(npc);
            if (_npcLeaders.TryGetValue(npc, out var before) && before != now) Trace(npc).Event = now is null ? "left its leader" : $"left {before} for {now}";
            if (now is null) _npcLeaders.Remove(npc); else _npcLeaders[npc] = now;
        }
        DropForLeave(npc);
    }

    // ARC-COMBAT-4118 (ledger ATB38): a leader handle cleared without a leave (0x45DE50): the host's last look forgets it, so the next look interrupts nothing.
    private void ForgetLeader(string npc)
    {
        var hero = _led.Remove(npc);
        if (_npcLeaders.Remove(npc) || hero) Trace(npc).Event = "its leader was cleared without a leave";
    }

    private void DropForLeave(string npc)
    {
        var running = RunOf(npc) is not null;
        if (InterruptRuns(npc, LeaveLevel) && running && !_droppedByLeave.Contains(npc)) _droppedByLeave.Add(npc);
    }

    /// <summary>
    /// ARC-WORLD-119: the attack event an order leaves to the host (<see cref="CompanionOrderOutcome.CurseAttack"/>: the curse's, the
    /// hero on the former follower at loudness 1 with no flags, FO2), run in full as the hero's attacks are (<see cref="HeroAttacked"/>):
    /// the hero's remaining followers are told, the noise's witnesses react, and the victim, now free, reacts to the attack (fight or
    /// flee through the setter). False: an attacker or victim this host does not know (nothing runs).
    /// </summary>
    public bool OrderAttack(CompanionOrderAttack attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        if (Id(attack.Attacker) is not { } attacker || Id(attack.Victim) is not { } victim || Find(attacker) is null || Find(victim) is null) return false;
        AttackEvent(attacker, victim, attack.Flags, attack.Loudness);
        return true;
    }

    /// <summary>ARC-WORLD-1840: the critter's own leader (0x45DE00): the hero, an NPC leader (a summoner, a script's group) or none (the session's <see cref="GameSessionOwner.QueryLeader"/>).</summary>
    public string? Leader(string npc) => npc == Pc ? null : _session.QueryLeader(npc);

    /// <summary>ARC-WORLD-1840: the player character at the top of the critter's chain of leaders (0x45DDA0): the hero for a follower of the hero or of anyone the hero leads, else null.</summary>
    public string? PcLeader(string npc) => npc == Pc ? null : _session.QueryPcLeader(npc);
    public bool Waiting(string npc) => _session.QueryCompanion(npc).WaitBit;

    // The party's followers this world knows (the interface's contract): a follower left on another map, or a companion here with no record
    // (ARC-DEV-075: only a home the resolver cannot read), is in neither list.
    public IReadOnlyList<string> Followers(string id) => [.. _session.QueryFollowers(id).Where(f => Find(f) is not null)];

    /// <summary>The follower tree of a critter in the original's order, <see cref="GameSessionOwner.QueryFollowerTree"/>. One this world does not know is left out as in <see cref="Followers"/>; who follows it is not.</summary>
    [OriginalFunction(0x441260, OriginalFunctionScope.Partial)]
    public IReadOnlyList<string> FollowerTree(string id) => [.. _session.QueryFollowerTree(id).Where(f => Find(f) is not null)];

    /// <summary>
    /// ARC-WORLD-1160 (E3-a; ledger RT2 and SWB4): the NPCs near the hero as the combat-mode exit gate reads them: each active NPC of the shown map (a companion body included) that is in the combat-focus state
    /// with the hero or another critter as its focus, in the view rectangle around the hero. PROJECT: the original's rectangle is the game view's size around the hero (the vicinity list); this one is
    /// the isometric window of the original's 800 by 400 game view at its 80 by 40 tiles (|dx - dy| and |dx + dy| up to 10 cells), the viewer's own view size not being read. The gate (<see cref="Arcanum.Session.GameSessionOwner.QueryCanExitCombatMode"/>) tests the focus against the
    /// hero and the party.
    /// </summary>
    public IReadOnlyList<SessionCombatThreat> CombatThreats()
    {
        var threats = new List<SessionCombatThreat>();
        // ARC-SCRIPT-4225: the vicinity holds a companion body too (a disbanded one may fight the hero).
        foreach (var id in Bodies.ToArray())
        {
            if (!NearHero(id)) continue;
            var danger = _session.QueryDanger(id);
            if (danger.State != DangerState.CombatFocus || danger.Focus is not { } focus) continue;
            threats.Add(new(focus, Status(id)?.IsActive ?? false, Fighting: true));
        }
        return threats;
    }

    // The near area of the hero's exit gate (the source's screen-sized vicinity).
    private bool NearHero(string id) => Tile(Pc) is { } pc && Tile(id) is { } at
        && Math.Abs((at.X - pc.X) - (at.Y - pc.Y)) <= ViewHalfTiles && Math.Abs((at.X - pc.X) + (at.Y - pc.Y)) <= ViewHalfTiles;

    private const int ViewHalfTiles = 10;

    /// <summary>
    /// ARC-WORLD-1160 (E3-a; ledger SWB9, the follower recursion), ARC-WORLD-2596: the life targets of the hero's follower tree the host runs, for the rest's heal, in the order of the original's follower walk (the
    /// direct followers, then each one's own tree, <see cref="GameSessionOwner.QueryFollowerTree"/>): a follower of a follower (a companion's summon or a script group under a companion) is healed too. A critter the
    /// host holds no record of is left out, as in <see cref="Followers"/>.
    /// </summary>
    public IReadOnlyList<SessionLifeTarget> FollowerLifeTargets() =>
        [.. _session.QueryFollowerTree(Pc).Where(id => Find(id) is not null).Select(RawBuild).Where(build => build is not null).Select(build => build!.Target)];

    /// <summary>
    /// ARC-COMBAT-1777 (0x441260, 0x4C9050; ledger OH4, PL5): the users the best-follower chooser scores after the PC, in the PC's all-followers list's order (<see cref="FollowerSkillRules.AllFollowers"/>): each follower of the hero this host
    /// runs and can build a life target and a sheet for (a follower it cannot read cannot be scored). ARC-COMBAT-1878: the list recurses as the original's does: the hero's direct followers, then each one's own follower array (<see cref="GameSessionOwner.QueryFollowers"/>), so
    /// an NPC that follows a companion (a summon, a script group) is a candidate too, whether the host runs it as a carried companion or as a map NPC (<see cref="RunsFollower"/>).
    /// </summary>
    public IReadOnlyList<SessionNpcSkillUser> FollowerSkillUsers()
    {
        var users = new List<SessionNpcSkillUser>();
        foreach (var id in FollowerSkillRules.AllFollowers(Pc, leader => leader == Pc ? Followers(Pc) : _session.QueryFollowers(leader)))
            if (RunsFollower(id) && Build(id) is { } follower && _scene.Shared.NpcSheet(id) is { } sheet)
                users.Add(new SessionNpcSkillUser(follower.Target, sheet.Loaded, sheet.Modifiers, _session.QueryCompanion(id).LedByPc));
        return users;
    }

    // ARC-COMBAT-1878: a follower this host runs: a carried companion (the follower source's) or a map NPC that follows a companion (the host runs it as its own NPC). A map NPC the hero led since the host was built is the companions' and counts as gone here, as in AiLifeTarget.
    private bool RunsFollower(string id) => id != Pc && (_followers.ContainsKey(id) || _npcs.ContainsKey(id) && !_session.QueryCompanion(id).LedByPc);

    /// <summary>
    /// ARC-COMBAT-1777 (the chooser 0x4C9050): who the skill use goes to: the hero (null) or the follower with the strictly best score (<see cref="FollowerSkillRules.Choose"/>: the hero first, ties keep the earlier). <paramref name="score"/>
    /// is the session's score of a user for the use (the hero for null; <see cref="GameSessionOwner.QueryPickLockScore"/>, <see cref="GameSessionOwner.QueryDisarmScore"/>); a user that cannot be scored is left out, and a hero that cannot is the user.
    /// </summary>
    public SessionNpcSkillUser? ChooseSkillUser(Func<SessionNpcSkillUser?, int?> score)
    {
        ArgumentNullException.ThrowIfNull(score);
        if (score(null) is not { } hero) return null;
        var scores = new List<int> { hero };
        var candidates = new List<SessionNpcSkillUser?> { null };
        foreach (var user in FollowerSkillUsers())
            if (score(user) is { } value) { scores.Add(value); candidates.Add(user); }
        return candidates[FollowerSkillRules.Choose(scores)];
    }

    /// <summary>ARC-COMBAT-1777 (PL4: the finder 0x462760 returns the first lockpicks in inventory order): the first lockpicks the NPC holds, else null (a follower picks with its own lockpicks if it has any, else without).</summary>
    public string? FirstLockpicks(string id) => HeldLockpicks(id)?.Entity;

    /// <summary>The facts of the first lockpicks the NPC holds (<see cref="FirstLockpicks"/>), which its own attempt reads.</summary>
    public SessionLockpick? HeldLockpicks(string id)
    {
        foreach (var listed in _session.QueryHolderItems(id) ?? [])
            if (_scene.Combat.HeldItemFields(_session, id, listed.Entity) is { } fields && AreaLockpicks.From(listed.Entity, fields) is { } lockpicks) return lockpicks;
        return null;
    }

    /// <summary>
    /// ARC-WORLD-2117: the effective charisma (stat 7 through the getter 0x4B0490) of the NPC's DIRECT leader (0x45DE00, never the chain): the hero's, or a leading NPC's under its effects in its life state. Null without a leader or when the
    /// leader's stats are not readable here (a leader of another map, ARC-WORLD-2130): the setter then reads no extraordinary charisma, as for a leaderless NPC, and the loyalty step does not run.
    /// </summary>
    internal int? LeaderCharisma(string npc) => Leader(npc) is { } leader ? CharismaOf(leader) : null;

    /// <summary>
    /// ARC-WORLD-2135 (0x4AD950, step "another leader"): the effective charisma (0x4B0490) of the DIRECT leader (0x45DE00) of <paramref name="npc"/> when that leader is another critter than the hero, the value the follow check of a join under the hero compares with the
    /// hero's charisma. Null for an NPC the hero leads or that has no leader (no other leader), and when the leading NPC's stats are not readable here (a leader of another map): the session then refuses the join's facts that name none (<see cref="GameSessionFailure.InvalidConsentFacts"/>).
    /// </summary>
    internal int? OtherLeaderCharisma(string npc) => Leader(npc) is { } leader && leader != Pc ? CharismaOf(leader) : null;

    // The effective charisma of a critter this host can read: the hero's, or an NPC's under its effects in its life state (any life status: the getters 0x4B0490 → 0x4B0740 test the object type and the stat only).
    private int? CharismaOf(string critter)
    {
        if (critter == Pc) return _session.QueryHeroStats()?.GetEffective(CharacterStat.Charisma);
        return Build(critter) is { } build && LifeState(critter) is { } state ? build.EffectiveStat(CharacterStat.Charisma, state) : null;
    }

    /// <summary>
    /// ARC-WORLD-2117: the unforced leave (0x45DFC0 without the force flag) of a follower from its direct leader, with the leader's charisma read here: an extraordinary-charisma leader (20 or more, 0x4B0EE0) or
    /// <paramref name="mindControlled"/> refuses it (<see cref="GameSessionFailure.LeaveRefused"/>), an NPC leader's included (the session holds no NPC's stats, so the caller of an NPC-led leave is this host).
    /// <paramref name="jilt"/> (ARC-WORLD-2130, 0x4AC380 after a leave that went through) sets the JILTED flag.
    /// </summary>
    internal GameSessionMutationResult LeaveUnforced(string npc, bool mindControlled, bool jilt = false) =>
        _session.LeaveParty(_session.Version, npc, new PartyLeave(Force: false, LeaderCharisma: LeaderCharisma(npc) ?? 0, MindControlled: mindControlled, Jilt: jilt));

    // ARC-WORLD-2127: an NPC's stat-side values as the party rules read them, for the NPC leading a follower: its Persuasion training (0x4C60C0, the NPC's sheet skill), effective charisma, level, alignment
    // (the stat getter's value, AlignmentOf: the effects on that stat are applied) and max followers (stat 15 under its effects). Null when the NPC's stats are not readable here (another map's, no sheet).
    private (PersuasionTraining Persuasion, int Charisma, int Level, int Alignment, int MaxFollowers)? NpcLeaderSide(string leader)
    {
        if (Build(leader) is not { } build || LifeState(leader) is not { } state || AlignmentOf(leader) is not { } alignment || NpcSkill(leader, Skill.Persuasion) is not { } persuasion) return null;
        var training = (PersuasionTraining)(int)persuasion.Training;
        return (training, build.EffectiveStat(CharacterStat.Charisma, state), LevelOf(leader) ?? build.Level, alignment, build.MaxFollowers(state, training));
    }

    /// <summary>
    /// ARC-WORLD-2127: the facts of the wait timer (0x4AA7A0) of a follower of an NPC leader: the DIRECT leader's Persuasion training and effective charisma (0x4B0EE0, 0x4C60C0), the follower's wait index
    /// (field 300) and its mind-control flag. Null when the NPC has no NPC leader, or the leader's stats are not readable here: the caller's facts (the hero's side) then stand.
    /// </summary>
    internal PartyWaitFacts? LeaderWaitFacts(string npc)
    {
        if (Leader(npc) is not { } leader || leader == Pc || Fields(npc)?.Npc is not { } fields || NpcLeaderSide(leader) is not { } side) return null;
        return new(fields.Wait, side.Persuasion, side.Charisma, (SpellFlagsOf(npc, Fields(npc)!.Object.SpellFlags) & MindControlledSpell) != 0);
    }

    /// <summary>
    /// ARC-WORLD-2127: the facts of the unforced unwait (0x4AA8C0 → 0x4AD950 with the NPC leader as the player) of a follower waiting under an NPC leader, read here: the leader's side, the follower's alignment,
    /// level and the thresholds of its AI row, and the mind-control acceptance (a controller equal to the leader accepts both checks; with no controller record the first check accepts a mind-controlled follower whose chain of leaders reaches a player character,
    /// the join's second check none; another controller accepts neither). Null when the NPC has no NPC leader, no AI row or the leader's stats are not readable here.
    /// </summary>
    internal NpcLeaderUnwaitFacts? LeaderUnwaitFacts(string npc)
    {
        if (Leader(npc) is not { } leader || leader == Pc || NpcLeaderSide(leader) is not { } side || Fields(npc) is not { } fields || AlignmentOf(npc) is not { } alignment || Row(npc) is not { } row || Build(npc) is not { } build) return null;
        // ARC-WORLD-2144 (0x4AD950): a controller equal to the leader accepts in both checks; with no controller found the chain walk to a PC accepts the first check only (the handle is cleared at the second); another controller accepts neither.
        var mind = (SpellFlagsOf(npc, fields.Object.SpellFlags) & MindControlledSpell) != 0;
        var (first, second) = MindControlAcceptance(mind, MindController(npc), leader, () => PcLeader(npc) is not null);
        return new(side.Persuasion, side.Alignment, side.Level, side.MaxFollowers, new(row.FollowReaction, row.FollowAlignmentAbove, row.FollowAlignmentBelow, row.JoinLevelGap),
            alignment, LevelOf(npc) ?? build.Level, first, second, side.Charisma);
    }

    /// <summary>
    /// ARC-WORLD-2144 (0x4AD950's mind-control branch): whether a mind-controlled follower is accepted by the first check and by the join's second one (the handle is cleared, so the chain walk 0x45DDA0 cannot see a PC): a controller equal
    /// to the leader accepts both; no controller record accepts the first when a PC leads it up its chain; another controller accepts neither (the ordinary tests follow). Not mind controlled: neither.
    /// </summary>
    internal static (bool First, bool Second) MindControlAcceptance(bool mindControlled, string? controller, string leader, Func<bool> pcChain) =>
        !mindControlled ? (false, false) : controller is null ? (pcChain(), false) : (controller == leader, controller == leader);

    /// <summary>The unforced unwait of a follower waiting under an NPC leader with the facts read here (<see cref="LeaderUnwaitFacts"/>); null when they cannot be read.</summary>
    internal PartyMutationResult? UnwaitUnforced(string npc) =>
        LeaderUnwaitFacts(npc) is { } facts ? _session.UnwaitNpcLed(_session.Version, npc, facts) : null;

    // The setter's facts of the NPC: invulnerable (or nigh-invulnerable, or the decoy), NO_FLEE (the stored flag ORed with the session bit), the stored NO_ATTACK, the
    // direct leader's extraordinary charisma (0x4AABE0 → 0x45DE00 → 0x4B0EE0: a PC or NPC leader, stat 7 at 20 or more). ARC-WORLD-2130: the charisma is read only where the setter reads it (a FLEE
    // that NO_FLEE did not turn into COMBAT_FOCUS, or a SURRENDER, after the invulnerable test), through the facts' lazy read.
    private DangerSetterFacts SetterFacts(string npc)
    {
        var critter = Find(npc);
        return new(Invulnerable: critter is { Invulnerable: true } or { NighInvulnerable: true } or { Decoy: true }, NoFlee: critter?.NoFlee ?? false,
            FloatsLine: AiBarks is not null && Active(npc), ReadLeaderCharisma: () => LeaderCharisma(npc) >= FollowConsentRules.ExtraordinaryCharisma,
            NoAttack: Fields(npc) is { Npc: { } stored } && (stored.Flags & NoAttackNpc) != 0);
    }
}
