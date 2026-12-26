// smoke zones: as src/Arcanum.World/AreaAiHost.cs
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Traps;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Items;

namespace Arcanum.World;

// An NPC's skills: healing, picking locks and pockets, repair, gambling and the checks before them.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// ARC-WORLD-108: heal (0x4A8940, <see cref="AiSupportRules.Heal"/>), the pass's first step: the healer's lists chosen for the NPC,
    /// its leader and the party; a choice goes to this pass's perform as the pass record's, an AI-action item is used at once
    /// (<see cref="UseItemAtOnce"/>). True when it chose: the pass skips the item search and the danger update. The heal skill's rung
    /// finds the NPC's healing item (ARC-WORLD-116, <see cref="HealingItem"/>) and its choice starts the skill goal 33 at perform.
    /// </summary>
    public bool Heal(string npc)
    {
        _passChoices.Remove(npc);
        var heal = AiSupportRules.Heal(this, npc, _session.AiRolls, _session.Rules.Combat);
        if (!heal.Chose) return false;
        Trace(npc).Item = $"heal {heal.Attempts[^1].Target} {heal.Attempts[^1].Step} spell={heal.Choice?.Spell.ToString() ?? "-"} item={heal.Choice?.Item ?? heal.ItemUse?.Entry?.Item ?? "-"}";
        if (heal.ItemUse is { } atOnce) UseItemAtOnce(npc, atOnce);
        else if (heal.Choice is { } choice) _passChoices[npc] = choice;
        return true;
    }

    /// <summary>ARC-WORLD-109 test and smoke seam: perform with a skill use of <paramref name="skill"/> on <paramref name="target"/> with
    /// the tool <paramref name="item"/> as the pass record's choice (the action type 3), as the heal ladder's heal skill would choose it
    /// (the skill starter 0x4350F0, goal 33).</summary>
    public void PerformSkill(string npc, string target, int skill, string? item)
    {
        ArgumentNullException.ThrowIfNull(target);
        PerformChoice(npc, new AiPassChoice(AiPassAction.UseSkill, -1, skill, item, target));
    }

    /// <summary>
    /// ARC-COMBAT-1777 (0x571CB0, ledger PL3, PL5), ARC-COMBAT-1878: the chosen follower's lock pick, as the lockpick item use hands it over. A follower that holds lockpicks (<paramref name="item"/>) uses them through the item use (0x462CC0: the use script
    /// gate, the lockable test, 4 action points of the follower in a round on its subturn, then the starter); one that holds none starts the use-item-with-skill starter (0x4352C0) with no item. Both start goal 40 with skill 14 on the lock <paramref name="target"/> (a door's
    /// entity or a container's "inv:" string): it walks within range 1 and picks at its attempt node (<see cref="AttemptPickLocks"/>), with no animation (the timed pick-lock goal 33 of 0x436220 is the AI's own pick, not this path). True when the run is in the table.
    /// NOT READY: 0x571CB0 sends lockpicks with charges, a magical flag or the no-ranged-use flag 0x100000 to the item-use goal 39 (0x435450) instead of the item use at once; the item use is called at once here (#2751).
    /// </summary>
    public bool StartPickLocks(string follower, string target, string? item)
    {
        ArgumentNullException.ThrowIfNull(follower);
        ArgumentNullException.ThrowIfNull(target);
        if (!RunsFollower(follower)) return false;
        if (item is null) StartSkillWithItem(follower, null, target, AiExecutorRules.PickLocksSkill);
        else
        {
            Trace(follower).Item = $"pick-locks item {item}";
            AiExecutorRules.UseItemNow(this, follower, item, target);
        }
        return RunOf(follower) is { Bottom: { Goal: GoalType.UseItemWithSkill, Skill: AiExecutorRules.PickLocksSkill } bottom } && bottom.Target == target;
    }

    // ---- the skill goals (ARC-WORLD-109) ----

    /// <summary>The turn to an action's target object or tile (0x42C0F0, 0x42C390): refused for an object the host does not walk (the
    /// hero, a companion the host does not run), a target without a cell, a stoned object (spell flag 0x10000) or a stunned or paralysed
    /// critter (critter flags 0x60, or the session's stun). The original's tile turn (0x42C390) refuses nothing: the animation start after it does (ledger VI4).</summary>
    [OriginalFunction(0x42C0F0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x42C390, OriginalFunctionScope.Partial)]
    public bool FaceForAction(string id, string? target, CellCoord? tile)
    {
        if (!TryNpc(id, out var npc) || !CanAct(id)) return false;
        if ((target is null ? tile : Tile(target)) is not { } there) return false;
        FaceNpc(npc, there);
        return true;
    }

    /// <summary>
    /// An action animation's start (0x42BD40, 0x42CB10, 0x42D300): the skill animation (12) of goals 34 and 86 to its action frame and
    /// rest; goal 67's pick-locks loops, as many as the pick-locks starter (0x436220, AG12) counts from the art's frame rate (rate × 10 ÷
    /// max(frames − 2, 1) + 1, halved when the NPC's pick-locks training is apprentice or more), the attempt after the last;
    /// ARC-WORLD-113: goal 37's throw animation (14) to its action frame, the throw, and rest. The art is the fixed stand-in's (NPC ART
    /// is not read yet), played at its raw rate. A stoned object (spell flag 0x10000) or a stunned or paralysed critter cannot start.
    /// </summary>
    [OriginalFunction(0x42BD40, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x42CB10, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x42D300, OriginalFunctionScope.Partial)]
    public AiActionSwing BeginAction(string id, AiActionAnimation animation)
    {
        if (!Walks(id) || !CanAct(id)) return new(AiActionStart.CannotStart);
        var art = FixedSkillArt;
        var frameMs = 1000.0 / art.RawFramesPerSecond;
        if (animation == AiActionAnimation.PickLocks)
        {
            var loops = art.RawFramesPerSecond * 10 / Math.Max(art.Frames - 2, 1) + 1;
            if (NpcSkill(id, Skill.PickLocks)?.Training is { } training && training >= SkillTraining.Apprentice) loops /= 2;
            return new(AiActionStart.Started, (int)Math.Max(1, Math.Round(loops * art.Frames * frameMs)), 0);
        }
        var action = (int)Math.Max(1, Math.Round(art.ActionFrame * frameMs));
        return new(AiActionStart.Started, action, (int)Math.Max(1, Math.Round(art.Frames * frameMs)) - action);
    }

    /// <summary>
    /// The skill invocation at the attempt's action frame (0x42A2A0 → 0x4C7090, 0x4C7160; the 4 action points are already paid): the
    /// heal skill (10) is the session's <see cref="GameSessionOwner.HealByNpc"/> with the NPC's tool item (it must be a healing item the
    /// NPC holds; without one the heal is impossible and nothing changes); its answer is the check's success, which sets the run's flag
    /// 0x40000 (ledger AK2). The pick pocket (skill 5) is <see cref="PickPocketAttempt"/> (ARC-DEV-246). ARC-AI-1854: the plain-roll skills are <see cref="PlainSkillAttempt"/>. ARC-AI-2623: gambling is <see cref="GamblingAttempt"/>. ARC-AI-2622: repair is <see cref="RepairAttempt"/>. Pick locks has its own attempt goal (67, <see cref="AttemptPickLocks"/>), so goal 34 never carries it. NOT READY: repair, which does nothing and
    /// answers false.
    /// </summary>
    [OriginalFunction(0x42A2A0, OriginalFunctionScope.Partial)]
    public bool AttemptSkill(string id, string target, int skill, string? item)
    {
        if (skill == AiExecutorRules.PickpocketSkill) return PickPocketAttempt(id, target);
        if (skill == (int)Skill.Repair) return RepairAttempt(id, target);
        if (skill == (int)Skill.Gambling) return GamblingAttempt(id, target);
        if (skill != AiPassChoice.HealSkill)
            return PlainSkillAttempt(id, target, skill);
        var heal = HealByNpc(id, target, item, out var refusal);
        Trace(id).Skill = heal is null ? $"heal {target}: {refusal}"
            : $"heal {target} {heal.Disposition} {heal.Failure} success={heal.Check?.Success} hp={heal.Heal?.HitPoints} uses={heal.UsesLeft?.ToString() ?? "-"}";
        _notices.Add(new(AreaAiNoticeKind.Skill, id, target) { Skill = skill, Heal = heal });
        return heal is { Disposition: GameSessionDisposition.Changed, Check.Success: true };
    }

    /// <summary>
    /// ARC-AI-1854 (0x4C7160, the cases with no world write): the skills that have no case of their own in the attempt (bow, melee, throwing, backstab, prowling, haggle, persuasion, firearms), dodge (its incapacity gate), spot trap
    /// (the master's second roll) and disarm traps (no trap flag on this path) are the session's plain roll (<see cref="GameSessionOwner.RollNpcSkill"/>); its success is the run's flag 0x40000. The incapacity of a dodge is
    /// <see cref="DodgeRefused"/> (ARC-AI-2625: unconscious 0x45D800, stoned, stunned or paralysed); the spot trap's target test 0x4BBDD0 is <see cref="AreaAiScene.TargetTrapClass"/>. The opposed skills read the target's stat (<see cref="OpposedStat"/>, ARC-AI-2652). NOT READY: the spot trap's null-target read (undefined in the exe), and the other skills' UI callbacks (the local PC's messages); a skill
    /// outside the 16 answers false.
    /// </summary>
    private bool PlainSkillAttempt(string id, string target, int skill)
    {
        string? refusal = null;
        SessionNpcSkillRoll? roll = null;
        int? opponent = null;
        if (skill is < 0 or > (int)Skill.DisarmTraps || !GameSessionOwner.IsPlainNpcSkill((Skill)skill)) refusal = "not ready";
        else if (!OpposedStat(target, (Skill)skill, out opponent, out refusal)) { }
        else if (Build(id) is not { } user || _scene.NpcSheet?.Invoke(id) is not { } sheet) refusal = "no sheet";
        else
        {
            var incapable = skill == (int)Skill.Dodge && DodgeRefused(id);
            var trap = skill == (int)Skill.SpotTrap ? _scene.TargetTrapClass?.Invoke(target) ?? TrapClass.None : TrapClass.None;
            roll = _session.RollNpcSkill(_session.Version, new SessionNpcSkillUser(user.Target, sheet.Loaded, sheet.Modifiers, _session.QueryCompanion(id).LedByPc), (Skill)skill, incapable, trap, opponent);
        }
        Trace(id).Skill = roll is null ? $"skill {skill} on {target}: {refusal}"
            : $"skill {skill} on {target} {roll.Disposition} {roll.Failure} success={roll.Success} check={roll.Check?.Success} critical={roll.Critical} second={roll.SecondRoll}";
        _notices.Add(new(AreaAiNoticeKind.Skill, id, target) { Skill = skill, PlainRoll = roll });
        return roll is { Disposition: GameSessionDisposition.Changed, Success: true };
    }

    /// <summary>
    /// ARC-AI-2652 (0x4C6410): the value a plain attempt's effectiveness is opposed by. A skill the table 0x5B6F64 flags as opposed by perception (0x10: prowling) or intelligence (0x20: persuasion) reads the target's effective
    /// stat through the getter 0x4B0490 (5 or 4): the hero's through the session, a critter of the shown map from its sheet and effects (<see cref="Find"/>), 0 for a target that is no critter (the getter answers 0 for any
    /// object but a critter). No target (an empty id) is no opponent (an effectiveness of 100); the other plain skills have none. A target the host holds no fields of, or a critter it holds no facts of, is refused and the attempt does nothing.
    /// </summary>
    private bool OpposedStat(string target, Skill skill, out int? value, out string? refusal)
    {
        value = null;
        refusal = null;
        var kind = SkillCheckRules.Opponent(skill);
        if (kind is not (SkillOpponent.Perception or SkillOpponent.Intelligence) || string.IsNullOrEmpty(target)) return true;
        var perception = kind == SkillOpponent.Perception;
        if (target == Pc)
        {
            value = _session.QueryHeroScriptStat(perception ? (int)CharacterStat.Perception : (int)CharacterStat.Intelligence);
            if (value is null) refusal = "no hero";
        }
        else if (Fields(target) is not { } fields) refusal = "no target";
        else if (fields.Critter is null) value = 0;
        else if (Find(target) is { } critter) value = perception ? critter.Perception : critter.Intelligence;
        else refusal = "no target sheet";
        return refusal is null;
    }

    /// <summary>
    /// ARC-AI-2623 (0x4C7160 with skill 8, the roll 0x4C6560): an NPC's gambling attempt, the session's <see cref="GameSessionOwner.RollNpcGambling"/> with the stored roll of the skill module. The skill is opposed by the target's
    /// gambling level (0x4C6410 over 0x4C5EB0): the hero's, a map NPC's from its sheet, 0 for a target that is no critter. A target the host holds no fields of, or a critter with no sheet, is not read and the attempt does nothing. The answer is
    /// the check's success (run flag 0x40000); the handler has no case of its own for the skill. The other opposed skills (prowling, persuasion) read a stat of the target: <see cref="OpposedStat"/> (ARC-AI-2652).
    /// </summary>
    private bool GamblingAttempt(string id, string target)
    {
        string? refusal = null;
        SessionNpcSkillRoll? roll = null;
        int? opponent = null;
        if (target == Pc) { if (_session.QueryHeroSkills() is { } heroSkills) opponent = heroSkills[Skill.Gambling].Level; else refusal = "no hero"; }
        else if (Fields(target) is not { } fields) refusal = "no target";
        else if (fields.Critter is null) opponent = 0;
        else if (_scene.NpcSheet?.Invoke(target) is { } targetSheet) opponent = _session.QueryNpcSkills(targetSheet.Loaded, targetSheet.Modifiers)[Skill.Gambling].Level;
        else refusal = "no target sheet";
        if (refusal is null)
        {
            if (Build(id) is not { } user || _scene.NpcSheet?.Invoke(id) is not { } sheet) refusal = "no sheet";
            else roll = _session.RollNpcGambling(_session.Version, new SessionNpcSkillUser(user.Target, sheet.Loaded, sheet.Modifiers, _session.QueryCompanion(id).LedByPc), opponent);
        }
        Trace(id).Skill = roll is null ? $"gambling on {target}: {refusal}"
            : $"gambling on {target} {roll.Disposition} {roll.Failure} success={roll.Success} check={roll.Check?.Success} roll={roll.Check?.Check.Roll} next={roll.Check?.NextGamblingRoll}";
        _notices.Add(new(AreaAiNoticeKind.Skill, id, target) { Skill = (int)Skill.Gambling, PlainRoll = roll });
        return roll is { Disposition: GameSessionDisposition.Changed, Success: true };
    }

    /// <summary>
    /// ARC-AI-2622 (0x4C7160, repair case 12): the NPC repairs the item the goal names with the session's <see cref="GameSessionOwner.RepairByNpc"/>, on the item's own fields: an item it holds or one lying loose on the shown map
    /// (<see cref="AreaCombat.HeldItemFields"/>, <see cref="AreaCombat.GroundItemFields"/>), in a junk pile or held by another NPC (ARC-AI-2663, <see cref="RepairBaseline"/>). The answer is the case's success, which sets the run's flag 0x40000.
    /// The original's repair has no target test, so a critter or a scenery target would be "healed"; here a target that is no item the host can read is refused (the answer is false, nothing changes). The roll modifier 0x4C8430 of the case is
    /// the shared check's (<see cref="Arcanum.Simulation.Skills.SkillCheckRules"/>: Repair's table 0x980, blinded +30, both arms +50 or one +20, nothing else; it only picks which critical test runs). NOT READY: the swap of a ground item's drawn
    /// art after a master's broken-art clear (the viewer draws no broken art of an item) and the repair UI callbacks of the local player. The items the PC holds (kit, taken, made) are repaired through <see cref="AreaAiScene.HeroItemCondition"/> (ARC-AI-2673).
    /// </summary>
    private bool RepairAttempt(string id, string target)
    {
        string? refusal = null;
        SessionNpcRepairResult? result = null;
        if (Build(id) is not { } user || _scene.NpcSheet?.Invoke(id) is not { } sheet) refusal = "no sheet";
        else if (RepairBaseline(id, target) is not { } baseline) refusal = "no item to repair";
        else result = _session.RepairByNpc(_session.Version, new SessionNpcSkillUser(user.Target, sheet.Loaded, sheet.Modifiers, _session.QueryCompanion(id).LedByPc), target, baseline);
        Trace(id).Skill = result is null ? $"repair {target}: {refusal}"
            : $"repair {target} {result.Disposition} {result.Failure} success={result.Success} check={result.Check?.Success} critical={result.Check?.Critical} status={result.Repair} amount={result.Amount}";
        _notices.Add(new(AreaAiNoticeKind.Skill, id, target) { Skill = (int)Skill.Repair, Repair = result });
        return result is { Disposition: GameSessionDisposition.Changed, Success: true };
    }

    // The condition baseline of the item a repair names: its fields' hp_pts, hp_adj, hp_damage and destroyed bits, for an item the NPC holds, one lying loose on the shown map, one in a junk pile (the session's own or the map's data) or one another
    // NPC of any covered map holds (ARC-AI-2663; the original's repair case works on the target handle's own fields and asks nothing of its holder, 0x4C7160), or (ARC-AI-2673) one the PC holds, whose baseline the viewer supplies (a kit item's
    // lives in the hero load, not in the session); null for any other target, a destroyed item and a critter.
    private ItemCondition? RepairBaseline(string id, string target)
    {
        if (_session.IsItemDestroyed(target)) return null;
        var fields = _scene.Combat.HeldItemFields(_session, id, target);
        if (fields is null && GroundView() is { } view)
        {
            var lying = view.Ground.Select(ground => ground.Item).Concat(view.JunkPiles.SelectMany(pile => pile.Items)).FirstOrDefault(item => item.Entity == target);
            if (lying is not null) fields = _scene.Combat.GroundItemFields(_scene.RuntimeMap, lying);
        }
        if (fields is null && MapPileOf(target) is not null && MapPileHolder(target) is { } listed) fields = _scene.Combat.GroundItemFields(_scene.RuntimeMap, listed);
        fields ??= _scene.Combat.NpcItemFields(_session, target);
        return fields is null ? _scene.HeroItemCondition?.Invoke(target) : SessionItemConditions.FromCombatFields(fields);
    }

    // The item as the standing junk pile of the map's data that lists it now holds it (its list as the session shows it), or null.
    private SessionInventoryItem? MapPileHolder(string item) =>
        _scene.Combat.MapJunkPileHolding(_session, _scene.RuntimeMap, item) is { } pile ? _session.QueryHolderItems(pile.Entity)?.FirstOrDefault(listed => listed.Entity == item) : null;

    /// <summary>The coins' inventory art, in cells, when the host does not know the art (a 1 × 1 pile): the pick-pocket check's size term (SC11).</summary>
    private const int GoldArtCells = 1;

    /// <summary>
    /// ARC-DEV-246 (MIG13 S14l, GT204–GT209): an NPC's pick pocket of gold at the attempt's action frame (goal 86 node 4 → the shared check and the pick-pocket case of 0x4C7160; only a script's steal, action 115, starts it: the AI
    /// starts no pick pocket). The session's <see cref="GameSessionOwner.PickPocketByNpc"/> with the thief's sheet and the victim's measured facts (its effective perception, its state, whether it is unaware of the thief); the victim is the PC
    /// or an NPC of the map. A noticed failure runs the victim's catching-thief script with the thief as the triggerer (<see cref="AreaAiScene.CatchingThief"/>; any answer but run default stops there) and then the attack event of the thief on the
    /// victim (loudness 1). Answers the check's success (run flag 0x40000). The thief's own caught-thief script (point 33, ARC-SCRIPT-2858) runs first (<see cref="AreaAiScene.CaughtThief"/>). NOT READY: the victim's "item stolen" mark (the session keeps no
    /// critter flags 2 of the hero, #5088), the follower-of-the-thief stop (only the PC leads here), the gold pile's art size (1 × 1) and an insert check for a thief with no pile (accepted).
    /// </summary>
    private bool PickPocketAttempt(string id, string target)
    {
        string? refusal = null;
        SessionNpcPickPocket? steal = null;
        int? victimAlignment = null;
        if (Build(id) is not { } thief || _scene.NpcSheet?.Invoke(id) is not { } sheet) refusal = "no sheet";
        else if (Find(target) is not { } victim) refusal = "no victim";
        else if (victim.Destroyed || victim.Off) refusal = "the victim is destroyed or off";
        else
        {
            var conditions = (victim.Unconscious ? SkillTargetConditions.Unconscious : 0) | (victim.Asleep ? SkillTargetConditions.Sleeping : 0) | (victim.Stunned ? SkillTargetConditions.Stunned : 0);
            var unaware = !victim.InCombatMode && See(target, id).Excess != 0 && Hear(target, id, Loudness.Normal).Excess != 0;
            victimAlignment = victim.Alignment;
            steal = new SessionNpcPickPocket(thief.Target, sheet.Loaded, sheet.Modifiers, target == Pc ? SessionSpellCaster.Hero : target,
                new(SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0), _ => SessionInsertVerdict.Accepted)
            {
                Perception = Math.Clamp(victim.Perception, -GameSessionOwner.MaxPickPocketStat, GameSessionOwner.MaxPickPocketStat),
                Conditions = conditions, Unaware = unaware, ItemWidth = GoldArtCells, ItemHeight = GoldArtCells,
            };
        }
        if (steal is null)
        {
            Trace(id).Skill = $"pick pocket {target}: {refusal}";
            _notices.Add(new(AreaAiNoticeKind.Skill, id, target) { Skill = AiExecutorRules.PickpocketSkill });
            return false;
        }
        var result = _session.PickPocketByNpc(_session.Version, steal);
        Trace(id).Skill = $"pick pocket {target} {result.Disposition} {result.Failure} success={result.Check?.Success} critical={result.Check?.Critical} moved={result.Moved} noticed={result.Noticed}";
        _notices.Add(new(AreaAiNoticeKind.Skill, id, target) { Skill = AiExecutorRules.PickpocketSkill, PickPocket = result });
        // PP5/PP13: a steal that moved coins lowers the thief's base alignment as it does the hero's (only a script's steal of gold starts an NPC's pick pocket).
        if (result.Moved > 0 && result.Check?.Success == true && victimAlignment is { } stolenFrom) LowerThiefAlignment(id, stolenFrom);
        // PP7: a noticed failure's thief script (point 33, answer ignored), then the victim's script (point 11) and (unless it stopped them) the attack event of the thief on the victim (0x4C7160).
        if (result.Noticed)
        {
            _scene.CaughtThief?.Invoke(id, target);
            if (_scene.CatchingThief?.Invoke(target, id) ?? true) AttackEvent(id, target);
        }
        return result.Check?.Success == true && result.Disposition == GameSessionDisposition.Changed;
    }

    /// <summary>
    /// ARC-AI-2624 (0x45DC90 with flag 0, ledger PP5 and PP13): after a steal that moved something, the NPC thief's base alignment (stat 19) changes as the hero's does
    /// (<see cref="Arcanum.Simulation.Skills.PickPocketRules.AlignmentAfterTheft"/> over the victim's effective alignment, the thief's effective and stored one), written as the NPC's base stat through the session's critter stat
    /// write (the entry the stat setter 0x4B0980 makes; no follower is notified for an NPC). NOT READY: the victim summoned by the thief (the original skips it; the host knows no summoner link, and no installed script lets a
    /// summoned critter be robbed by its summoner).
    /// </summary>
    internal void LowerThiefAlignment(string thief, int victimAlignment)
    {
        if (Fields(thief)?.Critter is not { } critter || critter.BaseStats.Count <= AreaCompanionData.AlignmentStat || AlignmentOf(thief) is not { } effective) return;
        var stored = critter.BaseStats[AreaCompanionData.AlignmentStat];
        if (Arcanum.Simulation.Skills.PickPocketRules.AlignmentAfterTheft(victimAlignment, effective, stored) is not { } next) return;
        next = Math.Clamp(next, AreaCompanionData.MinAlignment, AreaCompanionData.MaxAlignment);
        if (next != stored) _session.WriteCritterStat(_session.Version, new SessionMapId(_scene.RuntimeMap), thief, AreaCompanionData.AlignmentStat, next);
    }

    /// <summary>
    /// The pick-locks attempt (0x42A4E0, ledger PL1, PL3–PL5): the session's <see cref="GameSessionOwner.PickLockByNpc"/> with the NPC's sheet, the lock the scene names (<see cref="AreaAiScene.PickLockTarget"/>) and the lockpicks
    /// the goal's tool item is when the NPC holds them (anything else, or none: it picks without, as a follower, the AI and a script may). The attempt charges no action points (the goal's own was paid) and has no fate. Witnesses (PL6)
    /// and the hand-over line are the viewer's: the notice carries the answer. NOT READY: the NPC's lock pick without a scene that names the lock does nothing, and the NPC's wear of its lockpicks is none (PL4).
    /// </summary>
    [OriginalFunction(0x42A4E0, OriginalFunctionScope.Partial)]
    public void AttemptPickLocks(string id, string target, string? item) => PickLocksAttempt(id, target, item, 0, usedBy: false);

    // The shared body of the pick-locks attempt: <paramref name="modifier"/> is the invocation modifier of the use-item-with-skill goal (0 for the timed goal), and <paramref name="usedBy"/> says the lockpicks are those goal 40's use
    // script handed over (ARC-SCRIPT-2752): their own use script has run, so it does not refuse the check (the session runs none).
    private void PickLocksAttempt(string id, string target, string? item, int modifier, bool usedBy)
    {
        string? refusal = null;
        SessionPickLockResult? result = null;
        if (Build(id) is not { } picker || _scene.NpcSheet?.Invoke(id) is not { } sheet) refusal = "no sheet";
        else if (_scene.PickLockTarget?.Invoke(target) is not { } lockTarget) refusal = "no lock target";
        else
        {
            var lockpick = item is not null && _scene.Combat.HeldItemFields(_session, id, item) is { } fields ? AreaLockpicks.From(item, fields) : null;
            if (usedBy && lockpick is not null) lockpick = AreaLockpicks.WithoutUseScript(lockpick);
            result = _session.PickLockByNpc(_session.Version, new SessionNpcSkillUser(picker.Target, sheet.Loaded, sheet.Modifiers, _session.QueryCompanion(id).LedByPc), lockTarget, lockpick, modifier);
        }
        Trace(id).Skill = result is null ? $"pick locks {target}: {refusal}"
            : $"pick locks {target} {result.Disposition} {result.Failure} success={result.Check?.Success} critical={result.Check?.Critical} result={result.Outcome?.Result}";
        _notices.Add(new(AreaAiNoticeKind.Skill, id, target) { Skill = AiExecutorRules.PickLocksSkill, PickLock = result });
    }

    /// <summary>
    /// ARC-SCRIPT-2752 (0x428E10, ledger SX4): the skill invocation of the use-item-with-skill goal 40 once its refusals passed: the user, target and tool item with the goal's <paramref name="modifier"/> and no flags, no animation and no
    /// action points. Pick locks (14) is <see cref="PickLocksAttempt"/> with the modifier (the check runs at once, not as the timed goal 33 does); NOT READY: every other skill runs as the skill attempt of goal 34 does
    /// (<see cref="AttemptSkill"/>), whose checks take no modifier yet.
    /// </summary>
    public void AttemptSkillWithItem(string id, string target, string? item, int skill, int modifier)
    {
        if (skill == AiExecutorRules.PickLocksSkill) PickLocksAttempt(id, target, item, modifier, usedBy: true);
        else AttemptSkill(id, target, skill, item);
    }

    /// <summary>
    /// ARC-SCRIPT-2752 (script action 79, ledger SX3): the use-item-with-skill starter (0x4352C0) for <paramref name="npc"/>, an NPC or companion of the shown map this host runs: goal 40 on <paramref name="target"/> (an entity or a
    /// container's "inv:" string) with the tool <paramref name="item"/> (null: none), <paramref name="skill"/> and <paramref name="modifier"/>. The answer is the text the use host reports: "started", or why not (the starter's refusal, the
    /// table's, or that the NPC is not run here). The original ignores the starter's answer, so a refusal changes nothing else. A start from a node of the NPC's own run being stepped (an item use whose script asks it) is not checked here: see #2751.
    /// </summary>
    public string ScriptUseItemWithSkill(string npc, string? item, string target, int skill, int modifier)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(target);
        if (npc == Pc || !Walks(npc) || Unresolved(npc)) return "not an NPC of this host";
        var current = RunOf(npc);
        var result = AiExecutorRules.StartUseItemWithSkill(this, npc, target, skill, item, current, modifier);
        return Started(npc, current, result) ? "started" : $"not started: {(result.Refusal == AiStartRefusal.None ? "the table refused it" : result.Refusal)}";
    }

    // The heal: the healer's sheet, the target's life and the held healing item; null with the refusal when the session is not asked.
    private SessionHealResult? HealByNpc(string id, string target, string? item, out string refusal)
    {
        refusal = "";
        if (Build(id) is not { } healer || _scene.NpcSheet?.Invoke(id) is not { } sheet) { refusal = "no sheet"; return null; }
        var life = target == Pc ? SessionLifeTarget.Hero : RawBuild(target)?.Target;
        if (life is null) { refusal = "no target"; return null; }
        if (item is null || _scene.Combat.HeldItemFields(_session, id, item) is not { } fields
            || AreaHealingItems.From(item, fields) is not { } healing)
        {
            refusal = "no healing item (impossible)";
            return null;
        }
        return _session.HealByNpc(_session.Version, new SessionNpcHeal(healer.Target, sheet.Loaded, sheet.Modifiers, life, healing));
    }

    // ARC-AI-5428: what refuses an action's turn (0x42C0F0) and animation start (0x42CB10): the flags alone. The originals test no death and no unconsciousness, so this is not CanTurn.
    private bool CanAct(string id) => Fields(id) is not null && !HeldByFlags(id);

    // The spell flag 0x10000 (stoned) or the critter flags 0x60 (stunned, paralysed), as the data, a spell or the session's stun wrote them.
    private bool HeldByFlags(string id) => Stoned(id) || Stunned(id) || Paralysed(id);

    private SessionSkill? NpcSkill(string id, Skill skill) =>
        _scene.NpcSheet?.Invoke(id) is { } sheet ? _session.QueryNpcSkills(sheet.Loaded, sheet.Modifiers)[skill] : null;

    /// <summary>
    /// ARC-WORLD-116: the heal skill check (0x4AE570, skill 10, ledger SP3 as corrected by HI2): the item must be a generic item with the
    /// healing flag (refusal 1), the target the hero or an NPC (refusal 2), and the healer neither undead (critter flag 0x4) nor
    /// mechanical (0x20000000; refusal 2). The target's own flags are not read here (the heal helper's mechanical test, P4, comes first).
    /// </summary>
    public bool HealSkillAccepts(string npc, string item, string target)
    {
        if (ItemFields(item) is not { } fields || !HealingTool(fields)) return false;
        if (target != Pc && Fields(target)?.Critter is null) return false;
        return Fields(npc)?.Critter is { } healer && HealSkillUsable(healer.Flags);
    }

    /// <summary>ARC-DEV-129: the heal skill check's healer test (0x4AE570, refusal 2): a critter that is neither undead (0x4) nor
    /// mechanical (0x20000000) can use the skill.</summary>
    public static bool HealSkillUsable(uint critterFlags) => (critterFlags & (Undead | MechanicalFlag)) == 0;

    /// <summary>ARC-DEV-129: a follower the follower smoke can use: it heals with the skill (<see cref="HealSkillUsable"/>) and takes the hero's
    /// victim as its own (the danger setter's rule 1, 0x4AABE0, keeps an invulnerable or nigh-invulnerable NPC out of every fight).</summary>
    public static bool CanHealAndFight(uint objectFlags, uint critterFlags, uint critterFlags2) =>
        HealSkillUsable(critterFlags) && (objectFlags & Invulnerable) == 0 && (critterFlags2 & NighInvulnerable2) == 0;

    private static bool HealingTool(CombatFields fields) =>
        fields.Object.Type == AreaHealingItems.GenericType && fields.Generic is { } generic && (generic.Flags & SessionHealingItem.HealingFlag) != 0;
}
