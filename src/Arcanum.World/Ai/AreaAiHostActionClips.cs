// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Animation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

// The body clips of an NPC's action goals: the skill animation of goals 34 and 86, the throw of goal 37 and the casting animation of goal 83, timed by the NPC's own ART whether or not anything draws it.
public sealed partial class AreaAiHost
{
    private const int UnreadSkillRate = 7;
    // The numbers of nearly every installed ART of the two animations (63 of animation 12, 67 of animation 14; ledger R5754-5): they time the clip of a body whose ART the scene cannot read (null, not missing), which is then not drawn. NOT READY: an NPC outside the map window has no body in the scene, so it is timed so too (#6286).
    private static readonly ActionClip UnreadSkillClip = ActionClip.Of(9, 8, UnreadSkillRate), UnreadThrowClip = ActionClip.Of(11, 4, 12);

    // Each NPC's last action clip; a clip shows only while its run lives.
    private readonly Dictionary<string, AreaAiActionPlay> _actionPlays = new(StringComparer.Ordinal);

    /// <summary>The clip of an action goal playing on the NPC's body at <paramref name="nowMs"/> and its frame, or null: none, ended, or its run is gone.</summary>
    public (AreaAiActionPlay Play, int Frame)? ActionPose(string id, long nowMs) =>
        _actionPlays.TryGetValue(id, out var play) && play.Frame(nowMs) is { } frame && !Ended(play.Run) ? (play, frame) : null;

    /// <summary>The NPCs with a clip on their body at <paramref name="nowMs"/>.</summary>
    public IEnumerable<string> ActingNpcs(long nowMs) => _actionPlays.Keys.Where(id => ActionPose(id, nowMs) is not null);

    // The ART of an action animation on the body the NPC has now: the scene reads it once per body, when an action first asks.
    private (AreaAiAttackArt? Art, ActionClip Clip)? ActionArt(AreaAiNpc npc, int number)
    {
        var answer = _scene.AttackArt(npc, new(number, 0, 0));
        if (answer is { Missing: true }) return null;
        return answer is { Frames: >= 1 and <= RealTimeCombatRules.MaxFrames, ActionFrame: >= 0 and <= RealTimeCombatRules.MaxFrames } art
            ? (art, ActionClip.Of(art.Frames, art.ActionFrame, art.RawFramesPerSecond))
            : (null, number == WeaponArtRules.ThrowAnimation ? UnreadThrowClip : UnreadSkillClip);
    }

    private static int NumberOf(AiActionAnimation animation) => animation == AiActionAnimation.Throw ? WeaponArtRules.ThrowAnimation : ActionClip.SkillAnimation;

    /// <summary>Whether the NPC's body has the skill animation (0x436220's test); an ART that is there and does not read counts as one.</summary>
    public bool HasSkillArt(string npc) => HasActionArt(npc, AiActionAnimation.PickLocks);

    /// <inheritdoc/>
    public bool HasActionArt(string id, AiActionAnimation animation) => TryNpc(id, out var npc) && ActionArt(npc, NumberOf(animation)) is not null;

    /// <summary>
    /// An action animation's start (0x42BD40, 0x42CB10): the skill animation (12) of goals 34 and 86 or the throw (14) of goal 37, with the frames, action frame and rate of the NPC's own ART: the time to the
    /// showing of its action frame, and from there to the stand. A body without the file starts nothing (<see cref="AiActionStart.NoArt"/>). A stoned object (spell flag 0x10000) or a stunned or paralysed critter
    /// cannot start. NOT READY: goal 67's timed lock pick, which nothing in the installed game starts (ledger R5754-3), has only a length, its loops (rate × 10 ÷ max(frames − 2, 1) + 1, halved from apprentice on)
    /// of the whole clip, and no picture.
    /// </summary>
    [OriginalFunction(0x42BD40, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x42CB10, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x42D300, OriginalFunctionScope.Partial)]
    public AiActionSwing BeginAction(string id, AiActionAnimation animation)
    {
        if (!TryNpc(id, out var npc)) return new(AiActionStart.CannotStart);
        if (ActionArt(npc, NumberOf(animation)) is not var (art, clip)) return new(AiActionStart.NoArt);
        if (!CanAct(id)) return new(AiActionStart.CannotStart);
        if (animation == AiActionAnimation.PickLocks)
        {
            var loops = (art?.RawFramesPerSecond ?? UnreadSkillRate) * 10 / Math.Max(clip.Frames - 2, 1) + 1;
            if (NpcSkill(id, Skill.PickLocks)?.Training is { } training && training >= SkillTraining.Apprentice) loops /= 2;
            return new(AiActionStart.Started, Math.Max(loops * clip.WholeMs, 1));
        }
        if (art is not null && RunOf(id) is { } run) _actionPlays[id] = new(run.Handle, _nowMs, art, clip);
        return new(AiActionStart.Started, clip.ActionMs, clip.WholeMs - clip.ActionMs);
    }
}
