using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerFollowerSkills"/> asks of the client.</summary>
internal interface IFollowerSkillsPort
{
    /// <summary>The option Follower Skills is on.</summary>
    bool FollowerSkillsOn { get; }
    AreaAiHost? AiHost();
    AreaInventoryHost? InventoryHost { get; }
    /// <summary>The lock a target of the lockpicks has now; null when it is none or gone.</summary>
    SessionPickLockTarget? LockOf(string target);
    /// <summary>The trap host of the shown map.</summary>
    AreaTraps? Traps();
    string NameOf(string entity);
    void SayFollowerLine(string follower, LoyaltyLines lines);
    void ShowPortalNotice(string text);
    /// <summary>The hero pays for the skill in a round; says so when he cannot.</summary>
    bool ChargeDisarm();
}

/// <summary>
/// Who picks a lock or disarms a trap: the hero, or with the option Follower Skills the follower with the strictly best effectiveness minus difficulty (the chooser 0x4C9050; the hero is scored first, ties keep him), and what hands the job over. The lock
/// pick is the follower's own skill goal: he walks within range 1 and picks with his own lockpicks if he holds any; the disarm is made at once from where he stands. A line of his (4700 to 4799 of his dialog override or of the gender pair's file) floats over him.
/// The left Ctrl keeps the lock for the hero (0x571CB0), either Ctrl the trap (0x57A620); a device without these keys says it itself. NOT READY: the lock pick's witnesses are #2084's, the others #1860.
/// </summary>
internal sealed class ViewerFollowerSkills(ViewerScene scene, IFollowerSkillsPort client)
{
    /// <summary>A test's state of the Ctrl keys instead of the keyboard's (null: the keyboard).</summary>
    internal bool? LeftCtrlForSelfTest, RightCtrlForSelfTest;
    /// <summary>A test's score of a user instead of the session's (null: the session's).</summary>
    internal Func<SessionNpcSkillUser?, int?>? ScoreForSelfTest;

    // The Ctrl keys as the key events report them (the mouse event says only that some Ctrl is held); an unspecified location counts as the left key, as left Alt does.
    private bool _left, _right;

    /// <summary>Tracks the Ctrl keys from the key events.</summary>
    public void Track(InputEventKey key)
    {
        if (key.Keycode != Key.Ctrl) return;
        if (key.Location == KeyLocation.Right) _right = key.Pressed; else _left = key.Pressed;
    }

    /// <summary>The follower who acted last, for the smoke and the log.</summary>
    internal string? LastHandOver { get; set; }

    /// <summary>The left Ctrl is held. A key-up lost to a focus change cannot leave it held: some Ctrl must still be down. A held Ctrl that no key event told the side of (its press was dropped: a pending load, a mode that takes no keys) counts as the left one.</summary>
    public bool LeftCtrlHeld()
    {
        if (LeftCtrlForSelfTest is { } forced) return forced;
        if (!Godot.Input.IsKeyPressed(Key.Ctrl)) { _left = _right = false; return false; }
        return _left || !_right;
    }

    public bool EitherCtrlHeld() => LeftCtrlHeld() || (RightCtrlForSelfTest ?? _right && Godot.Input.IsKeyPressed(Key.Ctrl));

    /// <summary>The chooser runs: the option is on, the player does not keep the job for the hero, a host runs the followers.</summary>
    public bool Allowed(bool myself) => client.FollowerSkillsOn && !myself && client.AiHost() is not null && scene.Session is not null;

    /// <summary>The follower who would pick this lock; null: the hero. Every candidate is scored with the hero's first lockpicks (0x571CB0 to 0x462760; none: without), not with the ones he armed. A hero who is gone or down hands nothing over.</summary>
    public SessionNpcSkillUser? LockUser(string target, bool myself) =>
        Allowed(myself) && scene.Session!.QueryHeroLife() is { Status.IsActive: true } && client.LockOf(target) is { } wanted && HeroLockpicks is var lockpicks && client.InventoryHost is not null
            ? client.AiHost()!.ChooseSkillUser(ScoreForSelfTest ?? (user => scene.Session!.QueryPickLockScore(user, wanted, lockpicks))) : null;

    public string NameOf(SessionNpcSkillUser user) => client.NameOf(user.Loaded.Entity);

    /// <summary>The first lockpicks the hero holds.</summary>
    public SessionLockpick? HeroLockpicks => scene.Session is { } session ? client.InventoryHost?.FirstLockpicks(session, scene.Kit.Lockpicks) : null;

    /// <summary>The chance of the one who would pick the lock, with the lockpicks he himself uses.</summary>
    public SessionActionChance? LockChance(string target, SessionNpcSkillUser? user) => client.LockOf(target) is { } wanted
        ? scene.Session?.Chances.PickLock(user, wanted, user is null ? HeroLockpicks : client.AiHost()?.HeldLockpicks(user.Loaded.Entity)) : null;

    /// <summary>The follower who would disarm the trap the party knows on this object; null: the hero.</summary>
    public SessionNpcSkillUser? TrapUser(AreaObjectRecord row, bool myself) =>
        Allowed(myself) && client.InventoryHost is not null && client.Traps() is { NpcDisarmReady: true } traps && traps.DisarmScoreInputs(row) is { } trap
            ? client.AiHost()!.ChooseSkillUser(ScoreForSelfTest ?? (user => scene.Session!.QueryDisarmScore(user, trap.Trapped, trap.Baseline, trap.Difficulty, trap.Light))) : null;

    /// <summary>The chance of the one who would disarm it.</summary>
    public SessionActionChance? TrapChance(AreaObjectRecord row, SessionNpcSkillUser? user) => client.Traps()?.DisarmScoreInputs(row) is { } trap
        ? scene.Session?.Chances.DisarmTrap(user, trap.Trapped, trap.Baseline, trap.Difficulty, trap.Light) : null;

    /// <summary>
    /// The lockpick press on a door, window or container (<paramref name="target"/> is the goal's target string): when the chooser picks a follower, his pick starts and his line floats. False: the hero does it (the caller starts the hero's own skill goal). A
    /// follower whose start the table or the gate refuses (the hero's own turn in a round) leaves the press handled with nothing started, as 0x571CB0 returns after the starter whatever it answers, and the line was already said.
    /// </summary>
    public bool HandOverLockpick(string target, string name, bool myself)
    {
        if (LockUser(target, myself) is not { } chosen || client.AiHost() is not { } host) return false;
        var follower = chosen.Loaded.Entity;
        var started = host.StartPickLocks(follower, target, host.FirstLockpicks(follower));
        LastHandOver = follower;
        client.SayFollowerLine(follower, FollowerSkillRules.HandOverLines);
        GD.Print($"ARC-COMBAT-1777 lockpick {(started ? "handed over" : "hand-over refused")} follower={follower} target={target}");
        client.ShowPortalNotice($"{name}: {client.NameOf(follower)} {(started ? "picks the lock" : "cannot pick the lock now")}");
        return true;
    }

    /// <summary>
    /// The Disarm Traps press on <paramref name="row"/>: when the chooser picks a follower, the disarm is his roll through the session, the hero's press having paid its action points (0x57A320: 4 of the PC in a turn-based round, whoever acts), and his line
    /// floats over him. Null: the hero does it, or the press was <paramref name="refused"/> for its points.
    /// </summary>
    public AreaTrapDisarm? DisarmByFollower(AreaObjectRecord row, bool myself, out bool refused)
    {
        refused = false;
        if (TrapUser(row, myself) is not { } chosen || client.Traps() is not { } traps) return null;
        if (!client.ChargeDisarm()) { refused = true; return null; }
        if (traps.DisarmByNpc(row, chosen, client.InventoryHost!.InsertCheck) is not { } disarm) return null;
        var follower = chosen.Loaded.Entity;
        LastHandOver = follower;
        client.SayFollowerLine(follower, FollowerSkillRules.HandOverLines);
        GD.Print($"ARC-COMBAT-1777 disarm handed over follower={follower} entity={AreaUseScriptHost.EntityId(row)} outcome={disarm.Outcome}");
        return disarm;
    }
}
