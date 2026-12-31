using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;

namespace Arcanum.World;

/// <summary>The open item cursor: the item, its use facts, the target mask (IA3) and the slot-0 spell when the mask is the spell's.</summary>
public sealed record AreaItemAim(string Item, AreaItemUseFacts Facts, ulong Mask, int? Spell, bool Charged);

/// <summary>
/// ARC-DEV-4455 (viewer rules slice S1b): what the item aiming host asks of the host program (the viewer or the quest kit): the shown map's cast host and item data, the interface mode of the cursor and the
/// inventory window it closes, the hero's requests and runs, and the notices. It decides nothing: every decision is <see cref="AreaItemAimHost"/>'s or <see cref="AreaItemAiming"/>'s.
/// </summary>
public interface IItemAimLive
{
    GameSessionOwner? Session { get; }
    /// <summary>The inventory host is built (the window and the item facts need it); without it the use goals' use does nothing.</summary>
    bool InventoryReady { get; }
    SessionSpellCaster? Caster { get; }
    AreaSpellCastMap? CastMap { get; }
    SessionSpellRecord[]? Records { get; }
    SessionItemSpells? ItemSpells(string item);
    SessionItemTileUse? ItemTileUse { get; }
    ISessionItemTriggers? ItemTriggers { get; }
    AreaItemUseFacts? UseFacts(string item);
    SessionHealingItem? HealingItem(string item);
    string ItemName(string item);
    HeroRequestHost Requests { get; }
    AreaHeroRunsHost? Runs { get; }

    // ---- the interface: mode 16, the inventory window, the status ----
    /// <summary>The inventory window is open and active (the use icon's window).</summary>
    bool WindowOpen { get; }
    void CloseWindow();
    /// <summary>Opens the hero's own inventory window (a quick slot's item whose target is an item of the pack).</summary>
    void OpenWindow();
    /// <summary>The answer of a use: the window's status line, or the map's when the window is closed (a quick slot).</summary>
    void WindowStatus(string text);
    /// <summary>Pushes the item target mode 16 (over the inventory window when asked); its leave step must call <see cref="AreaItemAimHost.Clear"/>. False when it did not open.</summary>
    bool OpenCursor(bool overInventory);
    /// <summary>Pops mode 16.</summary>
    void CloseCursor();
    void CancelOrders(string why);
    bool ShiftHeld { get; }
    (bool Dead, bool Unconscious) HeroDown { get; }
    void Notice(string text);
    /// <summary>ARC-MAGIC-5564: an item's spell was refused for too few action points (at the cursor's opener or at the use's own cast): the host posts <see cref="AreaSpellCasting.ActionPointRefusal"/>.</summary>
    void ShortOfActionPoints(int spell);
    /// <summary>The hint line of a refused pick (the spell message of the reason is posted); the text, or null for no message.</summary>
    string? PostNoTarget(int message);

    // ---- the use ----
    string? ItemUseScript(string item, bool reading, string? target);
    void ReadItem(string item, bool scriptRan);
    void ArmLockpick(string item);
    AreaItemScriptHost? ItemScripts();
    void PostScriptLines(IEnumerable<SessionScriptMessage> lines);
    bool ChargeAction(int cost, string why);
    bool InTurnBasedRound { get; }
    void SyncInventory();
    void UsedItem(string item, AiItemUseStep step, string message);
    ISessionCombatWorld? CombatWorld { get; }
    void ResumeLoadedRound();
    /// <summary>The window and status after a heal answered.</summary>
    void HealShown(string message);

    // ---- trap devices ----
    AreaUseScriptHost? UseHost { get; }
    AreaTraps? Traps { get; }
    IReadOnlyList<AreaObjectRecord>? MapRows { get; }
    IReadOnlyList<string> TrapDeviceAlarm();

    // ---- the use goals' cells ----
    AreaGridSession? Grid { get; }
    CellCoord? ApproachCell(AreaGridSession grid, long x, long y, int range);
    /// <summary><see cref="HeroAdapter.ReachCell"/>.</summary>
    CellCoord? ReachCell(AreaGridSession grid, long x, long y, int range, bool portal);

    void Log(string line);
}

/// <summary>What <see cref="AreaItemAimHost.UseInHand"/> answered: the gate, the step the use ended in (null when it did not run) and the words for the player.</summary>
public sealed record HeroItemUse(AreaItemUseGate Gate, AiItemUseStep? Step, string Message)
{
    /// <summary>The item's use facts read here.</summary>
    public bool FactsRead { get; init; } = true;
    /// <summary>The step that opens a window or a cursor or answers with its own words (a read, a heal, a target choice): run last, in place of showing the message.</summary>
    public Action? After { get; init; }
}

/// <summary>What the use of the cursor's item would take of the hero's turn.</summary>
/// <param name="WalksTo">The tile he first walks up beside, unless he stands there already; null when he uses it from where he stands.</param>
/// <param name="Cost">The points of the use itself.</param>
public readonly record struct AreaItemAimForecast(CellCoord? WalksTo, int Cost)
{
    /// <summary>The tile itself is meant and no object on it.</summary>
    public bool OnGround { get; init; }
    /// <summary>The object is a door or a window.</summary>
    public bool Portal { get; init; }
    /// <summary>The use is a skill, whose walk goes by the always-run rule (<see cref="UseItemRequest.Skill"/>).</summary>
    public bool Skill { get; init; }
}

/// <summary>
/// ARC-DEV-4455 (viewer rules slice S1b; ARC-DEV-365 T-g, ledger IA1–IA16): the item aiming cursor's host, moved out of the viewer so the quest kit runs the same code. An item the hero uses with no target and with
/// OIF_NEEDS_TARGET opens the item target mode (16) with the mask of <see cref="AreaItemAiming.Mask"/>; a press picks and applies (the use at once or the item-use goals 39 and 41), a right press cancels (IA5), a
/// press that finds nothing keeps the cursor open (IA6). Also here: the hero's item use world (0x462CC0), the trap devices (ARC-WORLD-124, ARC-WORLD-125) and the healing kit aimed at a critter (ARC-UI-1127, E8-g).
/// The drawing, the pixel pick and the interface mode stay the viewer's, behind <see cref="IItemAimLive"/>. Caller-serialized.
/// </summary>
public sealed class AreaItemAimHost(IItemAimLive live)
{
    private string? _healMessage;
    // How the running use ended where a step of it knows better than the use's last step.
    private AreaUseEnd? _end;
    // The use script of the running use ran.
    private bool _scripted;
    private (string Item, string? Target, CellCoord? Tile)? _pending;

    /// <summary>The open cursor, or null.</summary>
    public AreaItemAim? Current { get; private set; }
    /// <summary>The last aim's refusal, press or apply (the self-tests and the status line).</summary>
    public string? Last { get; private set; }
    /// <summary>The last placement a trap device use made.</summary>
    public SessionTrapDeviceUse? LastTrapDeviceUse { get; private set; }
    /// <summary>The last script trap use (ARC-WORLD-125).</summary>
    public SessionScriptTrapUse? LastScriptTrapUse { get; private set; }
    /// <summary>The last heal's target and the session's answer.</summary>
    public (string Target, SessionHealResult Result)? LastHeal { get; private set; }

    /// <summary>Where the ends of the uses are noted for a screen that tells them in its own words; null when nobody asks.</summary>
    public AreaMoveAnswers? Answers { get; init; }

    /// <summary>The leave step of mode 16: the cursor's state goes.</summary>
    public void Clear() => Current = null;

    /// <summary>Forgets the last notice (a self-test's set-up).</summary>
    public void ForgetLast() => Last = null;

    /// <summary>Forgets the last script trap use (a self-test's set-up).</summary>
    public void ForgetScriptTrap() => LastScriptTrapUse = null;

    public void Notice(string text)
    {
        Last = text;
        live.Log("ARC-DEV-365 " + text);
        live.Notice(text);
    }

    /// <summary>
    /// The cursor's opener (0x4EE060 → 0x571AA0, IA1, IA2, IA4) for an item the hero used with no target: the mask (IA3), the window closing (a mask with no inventory bit closes it), then the begin: nothing for a hero that
    /// cannot act, an apply at the hero's own tile for a mask the activation applies at once, the action points (4), and the cursor; with the object bit in the mask and Shift held the item is applied to the hero at once.
    /// </summary>
    public void Open(string item, AreaItemUseFacts facts)
    {
        if (live.Caster is not { } caster || live.ItemTileUse is null || live.Session is not { } session)
        {
            Answers?.Note(new AreaUseAnswer(live.ItemName(item), AreaUseEnd.NotUsed));
            live.WindowStatus("not used: the item cursor needs the map's cast host");
            return;
        }
        var spells = live.ItemSpells(item);
        var charged = facts.Magical || spells is { Magical: true } || spells is { Charges: not 0 };
        var records = live.Records;
        int? spell = spells is { Spells.Count: > 0 } && spells.Spells[0] is var slot && slot is >= 0 and < SpellPaymentRules.Spells && records is not null && slot < records.Length ? slot : null;
        ulong? begin = spell is { } s ? (records![s].Areas is { Length: > 0 } areas ? areas[0].Targets : 0) : null;
        var mask = AreaItemAiming.Mask(charged, facts.TrapDevice, begin);
        // IA2: the picker returns silently for a user that cannot act, before the window closes.
        var (dead, unconscious) = live.HeroDown;
        if (dead || unconscious) { Answers?.Note(new AreaUseAnswer(live.ItemName(item), AreaUseEnd.HeroDown)); live.WindowStatus("nothing happens: the hero cannot act"); return; }
        if (!SpellUiRules.TargetsInventory(mask)) live.CloseWindow();
        live.CancelOrders("an item cursor opened");
        var decision = AreaItemAiming.Begin(mask, !dead && !unconscious, live.ShiftHeld, session.QueryActionPointCheck(SessionCombatant.Hero, TurnBasedRules.UseItemCost));
        var name = live.ItemName(item);
        live.Log($"ARC-DEV-365 aim-begin item={item} mask=0x{mask:X} charged={charged} spell={spell?.ToString() ?? "-"} begin={decision}");
        switch (decision)
        {
            case AreaItemAimBegin.Nothing: Notice($"{name}: nothing happens (the hero cannot act)"); return;
            case AreaItemAimBegin.NoActionPoints:
                Answers?.Note(new AreaUseAnswer(name, AreaUseEnd.NoActionPoints));
                Notice($"{name}: not enough action points");
                // ARC-MAGIC-5564: the item's spell is a cast; a healing kit or a trap device has none.
                if (spell is { } cast) live.ShortOfActionPoints(cast);
                return;
            case AreaItemAimBegin.InventoryTarget:
                // ARC-MAGIC-1128 (IA4): the inventory bit pushes mode 16 over the inventory window, which stays and picks the item (the window's press, IW44).
                // A quick slot starts with the window closed: the original pushes the mode over the game view, where nothing passes the mask; Steamwoven opens the window first, as the spell's own opener does (0x57BC70).
                if (!live.WindowOpen && !session.Rules.Interface.QuickSlotPackTargetUnseen) live.OpenWindow();
                if (!live.OpenCursor(overInventory: live.WindowOpen))
                {
                    Answers?.Note(new AreaUseAnswer(name, AreaUseEnd.NotUsed));
                    Notice($"not used: {name}: the item cursor could not open over this window");
                    return;
                }
                Current = new AreaItemAim(item, facts, mask, spell, charged);
                Notice($"{name}: left-click an item of the pack, right click cancels");
                return;
            case AreaItemAimBegin.UseAtOwnTile:
                if (caster.Facts(SessionSpellCaster.Hero)?.Location is { } own && own != SpellLocation.None) Apply(new(item, facts, mask, spell, charged), null, own, false, false);
                else { Answers?.Note(new AreaUseAnswer(name, AreaUseEnd.NotUsed)); Notice($"not used: {name}: the hero's tile is not known here"); }
                return;
        }
        if (!live.OpenCursor(overInventory: false))
        {
            Answers?.Note(new AreaUseAnswer(name, AreaUseEnd.NotUsed));
            Notice($"not used: {name}: the interface mode did not open");
            return;
        }
        var aim = new AreaItemAim(item, facts, mask, spell, charged);
        Current = aim;
        if (decision == AreaItemAimBegin.UseOnPlayer)
        {
            Apply(aim, SessionSpellCaster.Hero, SpellLocation.None, false, true);
            return;
        }
        Notice($"{name}: left-click a target, right click cancels");
    }

    /// <summary>The refusal of a pick: the "not damaged" style message of the area test's reason, else "not a valid target".</summary>
    public void Refused(SpellPick pick)
    {
        Answers?.Note(AreaChoiceEnd.Unfit);
        if (SpellUiRules.NoTargetMessage(pick.Test.Reason) is { } message && live.PostNoTarget(message) is { } text) Notice(text);
        else Notice("not a valid target");
    }

    /// <summary>The cursor's pick for an object (and a tile) already found: the screen pick, or ARC-UI-1736 (FP6) a follower's portrait, which names the follower as the object with no tile.</summary>
    public SpellPick? PickAt(AreaItemAim aim, string? at, SpellLocation? tile)
    {
        if (live.Caster is not { } caster || live.CastMap is not { } map) return null;
        if (aim.Spell is { } spell) return caster.PickTarget(SessionSpellCaster.Hero, spell, aim.Mask, at, tile);
        var followers = map.Object(SessionSpellCaster.Hero) is { } self ? map.Party(self).Select(o => o.Id).Where(id => id != SessionSpellCaster.Hero).ToHashSet(StringComparer.Ordinal) : [];
        var mask = aim.Mask;
        return SpellUiRules.Pick(mask, SessionSpellCaster.Hero, followers, at is null ? null : map.Object(at), tile, map,
            (candidate, _) => new SpellTargetTest(candidate is not null ? live.Session is not { } session || AreaPointerPick.Accepts(session, map, candidate) : (mask & SpellUiRules.TileBit) != 0));
    }

    /// <summary>The name of an item in the hero's hands.</summary>
    public string NameOf(string item) => live.ItemName(item);

    /// <summary>The spells of an item in the hero's hands.</summary>
    public IReadOnlyList<int> SpellsOf(string item) => live.ItemSpells(item)?.Spells ?? [];

    /// <summary>The chance to heal the target with the item, or why that cannot be tried; null when there is nothing to tell (<see cref="ActionChances.Heal"/>).</summary>
    public SessionActionChance? HealChance(string item, string target) =>
        live.Session is { } session && live.HealingItem(item) is { } kit && live.Caster?.LifeTarget(target) is { } life ? session.Chances.Heal(life, kit) : null;

    /// <summary>The use of a healing item without a spell of its own.</summary>
    public bool Heals(AreaItemAim aim) => aim.Spell is null && live.HealingItem(aim.Item) is not null;

    /// <summary>A left press while the item cursor is open (the mode-16 branch of 0x54DE50, IA6) with the pick the viewer found: a target that passes is applied; with none, the message of the area test's reason, and the
    /// cursor stays open either way.</summary>
    public void Press(SpellPick? picked, bool ctrl, bool shift)
    {
        if (Current is not { } aim) return;
        if (picked is not { } pick) { Notice("no target here"); return; }
        if (!pick.Test.Passes) { Refused(pick); return; }
        Apply(aim, pick.Object?.Id, pick.Tile, ctrl, shift);
    }

    /// <summary>
    /// The apply (0x571CB0, IA7–IA10): the cursor closes (IA5), then an object target is the use at once or goal 39 (<see cref="AreaItemAiming.ApplyOnObject"/>: the slot-0 spell's range against the distance, IA8), a tile
    /// target the use on a tile at once or goal 41 for a trap device (<see cref="AreaItemAiming.ApplyOnTile"/>, IA9). <paramref name="target"/> null means a tile.
    /// </summary>
    public void Apply(AreaItemAim aim, string? target, SpellLocation tile, bool ctrl, bool shift)
    {
        if (live.Session is null || live.Caster is not { } caster) return;
        if (Current is not null) live.CloseCursor();
        var name = live.ItemName(aim.Item);
        if (target is not null)
        {
            var (decision, inRange, skill) = OnObject(aim, target, caster);
            live.Log($"ARC-DEV-365 aim-apply item={aim.Item} object={target} in-range={inRange} decision={decision}");
            if (decision == AreaItemAimObject.UseNow) { Notice(Use(aim.Item, aim.Facts, target, null)); return; }
            var request = live.Requests.Apply(new UseItemRequest(aim.Item, target, ctrl, shift, skill));
            Notice(request.Outcome == HeroRequestOutcome.Done ? $"{name}: walking to the target to use it (goal 39)" : $"not used: {name}: the use was refused ({request.Outcome})");
            return;
        }
        var onTile = AreaItemAiming.ApplyOnTile(aim.Charged, aim.Facts.TrapDevice);
        live.Log($"ARC-DEV-365 aim-apply item={aim.Item} tile={tile.X},{tile.Y} decision={onTile}");
        switch (onTile)
        {
            case AreaItemAimTile.UseNow: Notice(Use(aim.Item, aim.Facts, null, tile)); break;
            case AreaItemAimTile.TrapGoal:
                var started = live.Requests.Apply(new UseItemOnTileRequest(aim.Item, new(checked((int)tile.X), checked((int)tile.Y)), ctrl));
                Notice(started.Outcome == HeroRequestOutcome.Done ? $"{name}: walking to the tile to use it (goal 41)" : $"not used: {name}: the use was refused ({started.Outcome})");
                break;
            default: Notice($"not used: {name} thrown at a tile with the item cursor is NOT READY"); break;
        }
    }

    // Skill: the walk up is a skill's (a healing kit on somebody else), not the item use's of the original's goal 39.
    private (AreaItemAimObject Decision, bool InRange, bool Skill) OnObject(AreaItemAim aim, string target, SessionSpellCaster caster)
    {
        var inRange = true;
        if (aim.Charged && aim.Spell is { } spell && live.Records is { } records && caster.Facts(SessionSpellCaster.Hero)?.Location is { } from && caster.Facts(target)?.Location is { } there)
            inRange = Math.Max(Math.Abs((long)from.X - there.X), Math.Abs((long)from.Y - there.Y)) <= records[spell].Data.Range;
        // ARC-UI-1127 (E8-g, IA14): a healing kit aimed at another critter is the heal skill goal 33 of the original (range 1: walk next to the target, then heal); Steamwoven walks with goal 39 (the same approach and range, IA14).
        var heals = aim.Facts.HealingKit && !aim.Charged && target != AiSchedulerRules.Pc && caster.LifeTarget(target) is not null;
        return (AreaItemAiming.ApplyOnObject(aim.Charged, inRange, aim.Facts.NoRangedUse, heals), inRange, heals && !aim.Facts.NoRangedUse);
    }

    /// <summary>What <see cref="Apply"/> would do with the cursor's item there, as far as the hero's points go; null where it does nothing. Nothing is done.</summary>
    /// <param name="target">The object; null for the tile.</param>
    public AreaItemAimForecast? Forecast(AreaItemAim aim, string? target, SpellLocation tile)
    {
        ArgumentNullException.ThrowIfNull(aim);
        if (live.Session is null || live.Caster is not { } caster) return null;
        var cost = CostOf(aim);
        if (target is null) return AreaItemAiming.ApplyOnTile(aim.Charged, aim.Facts.TrapDevice) switch
        {
            AreaItemAimTile.UseNow => new(null, cost), AreaItemAimTile.TrapGoal => new(new(checked((int)tile.X), checked((int)tile.Y)), cost) { OnGround = true }, _ => null,
        };
        var (decision, _, skill) = OnObject(aim, target, caster);
        if (decision == AreaItemAimObject.UseNow) return new(null, cost);
        return caster.Facts(target) is { Location: var at, Type: var type } && at != SpellLocation.None ? new(new(checked((int)at.X), checked((int)at.Y)), cost) { Portal = type == PortalType, Skill = skill } : null;
    }

    // As the use charges (AiExecutorRules.UseItemNow): a trap device takes nothing, magic is paid by each cast it begins, everything else takes the points of a use.
    // The casts are told as one payment; no installed item that opens the cursor begins two.
    private int CostOf(AreaItemAim aim)
    {
        if (aim.Facts.TrapDevice) return 0;
        if (!aim.Charged) return TurnBasedRules.UseItemCost;
        var (spells, records) = (SpellsOf(aim.Item), live.Records);
        return TurnBasedRules.CastSpellCost * spells.TakeWhile(spell => spell != ItemSpellTriggerRules.NoSpell).Where((spell, slot) => records is not null && spell >= 0 && spell < records.Length
            && (records[spell].Data.ItemTriggers is var triggers && triggers == 0 ? slot == 0 : (triggers & ItemSpellTriggerRules.ItemUsed) != 0)).Count();
    }

    /// <summary>The use at once (0x462CC0 with a target, 0x462FC0 with a tile) with the hero as user and the item's facts; the message is the use's.</summary>
    public string Use(string item, AreaItemUseFacts facts, string? target, SpellLocation? tile)
    {
        var name = live.ItemName(item);
        if (NotReady(item, facts) is { } notReady) { Answers?.Note(new AreaUseAnswer(name, AreaUseEnd.NotUsed)); return notReady; }
        (_healMessage, _end, _scripted) = (null, null, false);
        var world = new HeroUse(this, facts);
        var used = tile is { } at ? AiExecutorRules.UseItemOnTileNow(world, AiSchedulerRules.Pc, item, at) : AiExecutorRules.UseItemNow(world, AiSchedulerRules.Pc, item, target);
        var message = world.Message ?? StepText(used, name);
        live.Log($"ARC-DEV-365 aim-use item={item} target={target ?? "-"} tile={(tile is { } t ? $"{t.X},{t.Y}" : "-")} step={used.Step} charged={used.Charged} spent={used.Spent} aborted={world.Aborted}");
        live.UsedItem(item, used.Step, message);
        NoteEnd(item, name, EndOf(used.Step));
        world.After?.Invoke();
        // ARC-UI-1127: a heal on the picked critter answers with its own line (the item cursor has closed the window).
        if (_healMessage is { } healed) { message = healed; _healMessage = null; }
        live.SyncInventory();
        return message;
    }

    /// <summary>
    /// The hero uses an item in hand (0x462CC0): the one way of the inventory window's right click and use icon and of a quick slot. The gate, the target and the refusal's words are the same for each; what the source changes is
    /// <see cref="AreaItemUse"/>'s. <paramref name="ownWindow"/> is false in the window on another's things, where a right click uses nothing and a throw is not ready. The caller lifts a <see cref="AreaItemUseGate.Throw"/>
    /// of its own window onto the cursor, and runs <see cref="HeroItemUse.After"/> or, without one, shows the message.
    /// </summary>
    public HeroItemUse UseInHand(string item, AreaItemUseSource source, bool shift, bool ownWindow = true)
    {
        var name = Answers is null ? string.Empty : live.ItemName(item);
        (_end, _scripted) = (null, false);
        var used = InHand(item, source, shift, ownWindow);
        NoteEnd(item, name, used.Step is { } step ? EndOf(step) : used.Gate switch { AreaItemUseGate.NotHeroTurn => AreaUseEnd.NotYourTurn, AreaItemUseGate.Throw when ownWindow => AreaUseEnd.Choosing, _ => AreaUseEnd.NotUsed });
        // ARC-DEV-336: the log says whether the item's facts read (an item whose facts do not read is refused with the same gate as one without the use flag).
        if (used.Step is null) live.Log($"ARC-UI-025 use item={item} source={source} gate={used.Gate} facts={(used.FactsRead ? "read" : "missing")}");
        return used;
    }

    // Before what follows the use: a cursor, a heal or a reading notes its own end over this one.
    private void NoteEnd(string item, string name, AreaUseEnd end)
    {
        end = _end ?? end;
        Answers?.Note(new AreaUseAnswer(name, end == AreaUseEnd.Nothing && _scripted ? AreaUseEnd.Scripted : end) { Spent = live.Session?.IsItemDestroyed(item) == true });
    }

    private static AreaUseEnd EndOf(AiItemUseStep step) => step switch
    {
        AiItemUseStep.ScrollTooHard => AreaUseEnd.TooHard,
        AiItemUseStep.ScriptStopped or AiItemUseStep.Nothing or AiItemUseStep.NotLockable => AreaUseEnd.Nothing,
        AiItemUseStep.Targeting => AreaUseEnd.Choosing,
        AiItemUseStep.Read => AreaUseEnd.Reading,
        AiItemUseStep.TrapDevice => AreaUseEnd.NotUsed,
        _ => AreaUseEnd.Used,
    };

    private HeroItemUse InHand(string item, AreaItemUseSource source, bool shift, bool ownWindow)
    {
        var session = live.Session!;
        var name = live.ItemName(item);
        if (source == AreaItemUseSource.RightClick && !ownWindow) return new(AreaItemUseGate.NotUsable, null, "nothing: a right click uses an item only in the hero's own window");
        if (live.UseFacts(item) is not { } facts) return new(AreaItemUseGate.NotUsable, null, $"not used: {name}'s use facts do not read here") { FactsRead = false };
        // HK16: a click on a slot has no turn test in the original (its key has one, HK8).
        var turnAsked = source != AreaItemUseSource.QuickSlot || !session.Rules.Interface.QuickSlotClickIgnoresTurn;
        var gate = AreaItemUse.Gate(source, facts, session.QueryEquipment().Worn.Any(entry => entry.Entity == item), live.InTurnBasedRound && turnAsked, session.QueryCombatRound() is { Actor.IsHero: true });
        switch (gate)
        {
            case AreaItemUseGate.Wearable: return new(gate, null, $"nothing: {name} is worn or has a wear location (a right click uses other items)");
            case AreaItemUseGate.NotUsable: return new(gate, null, $"not used: {name} cannot be used from the inventory");
            case AreaItemUseGate.NotHeroTurn: return new(gate, null, "not used: another critter has the turn");
            case AreaItemUseGate.Throw: return new(gate, null, $"not used: {name} is thrown (its use in a loot or steal window is NOT READY)");
        }
        if (NotReady(item, facts) is { } notReady) return new(gate, null, notReady);
        var world = new HeroUse(this, facts);
        var used = AiExecutorRules.UseItemNow(world, AiSchedulerRules.Pc, item, AreaItemUse.Target(source, shift));
        live.Log($"ARC-UI-025 use item={item} source={source} shift={shift} step={used.Step} charged={used.Charged} spent={used.Spent} aborted={world.Aborted} after={world.After?.ToString() ?? "-"}");
        return new(gate, used.Step, world.Message ?? StepText(used, name)) { After = world.After };
    }

    /// <summary>
    /// What the viewer cannot run of this use, checked before anything changes: the magic branch and the scroll test need the map's cast host; a healing kit whose use or destroy script the session's heal refuses (the use
    /// script would already have run and charged).
    /// </summary>
    public string? NotReady(string item, AreaItemUseFacts facts)
    {
        var spells = live.ItemSpells(item);
        var magic = facts.Magical || spells is { Magical: true } || spells is { Charges: not 0 };
        if ((magic || facts.Type == AreaItemUseFacts.ScrollType) && live.ItemTriggers is not SessionItemTriggers)
            return "not used: the item's magic needs the map's cast host";
        if (magic || !facts.HealingKit) return null;
        if (live.HealingItem(item) is not { } kit) return "not used: the healing kit's facts do not read here";
        return kit.ScriptPoints.Contains(SessionHealingItem.UseScript) || kit.ScriptPoints.Contains(SessionHealingItem.DestroyScript)
            ? "not used: the healing kit's scripts do not run with the heal here" : null;
    }

    public static string StepText(AiItemUseResult used, string name) => used.Step switch
    {
        AiItemUseStep.ScrollTooHard => $"not used: {name} needs more intelligence",
        AiItemUseStep.ScriptStopped => $"{name}: its use script stopped the use",
        AiItemUseStep.NotLockable => $"nothing: {name} needs a lock to pick",
        AiItemUseStep.Spent => $"used {name}" + (used.Spent ? " (used up)" : string.Empty),
        AiItemUseStep.Magic => $"used {name}'s magic" + (used.Spent ? " (used up)" : string.Empty),
        AiItemUseStep.Targeting => $"{name}: choose its target",
        AiItemUseStep.Nothing => $"nothing: {name} does nothing when used",
        _ => $"used {name}",
    };

    // ---- the item use goals 39 and 41 (the hero's table ports) ----

    // Only the hero's own item use run reads the cast host's objects as targets of the walk and the range test; every other goal keeps its own target kinds.
    private bool RunTargets(string target) => live.Runs?.ItemUseRun is { } run && run.Bottom.Target == target;

    /// <summary>An object of the cast host's map as the goals' target, for their range test and approach (a target picked by the item cursor is named by the cast host's id).</summary>
    public AiHeroTarget? ObjectTarget(string target) =>
        RunTargets(target) && live.Caster?.Facts(target) is { Location: var at, Type: var type } && at != SpellLocation.None ? new(new(checked((int)at.X), checked((int)at.Y)), Portal: type == PortalType) : null;

    private const int PortalType = 1;

    /// <summary>The cell the hero walks to so as to stand next to the cast host's object <paramref name="target"/> (goal 8 under goal 39).</summary>
    public CellCoord? Approach(string target, int range) =>
        live.Grid is { } grid && ObjectTarget(target) is { } at && live.ReachCell(grid, at.Tile.X, at.Tile.Y, range, at.Portal) is { } cell ? WorldTile(grid, cell) : null;

    /// <summary>The cell the hero walks to so as to stand next to a tile (goal 41's walk).</summary>
    public CellCoord? TileApproach(CellCoord tile, int range) =>
        live.Grid is { } grid && live.ApproachCell(grid, tile.X, tile.Y, range) is { } cell ? WorldTile(grid, cell) : null;

    private static CellCoord WorldTile(AreaGridSession grid, CellCoord chartTile)
    {
        var world = grid.Chart.ToWorld(chartTile);
        return new(checked((int)world.X), checked((int)world.Y));
    }

    /// <summary>The last node of goal 39 (0x428CD0): the use of the item on the object is asked for (made at the frame's next safe point: the cast it may start, the item it may destroy and the windows it may open change runs).</summary>
    public void AskUse(string item, string target) => _pending = (item, target, null);

    /// <summary>The last node of goal 41 (0x429040): the use of the item on the tile is asked for.</summary>
    public void AskUseOnTile(string item, CellCoord tile) => _pending = (item, null, tile);

    /// <summary>The frame's safe point of the item use goals: the use they asked for is made; the item must still be the hero's (node 3 of the goals: facts that do not read mean it left the hero's hands). Also run before a save.</summary>
    public void ProcessPending()
    {
        if (_pending is not { } asked) return;
        _pending = null;
        if (live.Session is null || !live.InventoryReady) return;
        var facts = live.UseFacts(asked.Item);
        if (facts is null) { Notice("not used: the item is no longer the hero's"); return; }
        Notice(Use(asked.Item, facts, asked.Target, asked.Tile is { } t ? new SpellLocation(checked((uint)t.X), checked((uint)t.Y)) : null));
    }

    /// <summary>The way to the target of an item use ended before it: with Shift no step is taken (ledger R6302), and in Original a window at the end of the way ends the order (R6352-3). The original says nothing.</summary>
    public void NotReached(bool behindWindow) => Notice(behindWindow ? "not used: the walk ended behind the window" : "not used: Shift: the target is not in reach from here");

    /// <summary>The same when a hold ended the hero's way to the target.</summary>
    public void NotReachedHeld() => Notice("not used: " + HeldLine);

    /// <summary>Why a way of the hero ended under a hold, for the status line.</summary>
    public const string HeldLine = "you cannot move";

    // ---- the healing kit (ARC-SKILLS-005, ARC-UI-1127) ----

    /// <summary>
    /// ARC-SKILLS-005: the hero uses a healing item on a critter: itself (the inventory use passes the user as the target) or, since ARC-UI-1127 (E8-g), another critter the item cursor picked. ARC-UI-025: the item use (0x462CC0)
    /// reaches it as the heal skill with the item and has the use's action points already, so the heal charges none (<paramref name="charged"/>). The answer is the HUD message.
    /// </summary>
    public void HealCritter(string item, string target, bool charged = false)
    {
        if (live.Session is not { } session) return;
        var healing = live.HealingItem(item);
        var life = target == AiSchedulerRules.Pc ? SessionLifeTarget.Hero : live.Caster?.LifeTarget(target);
        string message;
        Answers?.Note(new AreaUseAnswer(live.ItemName(item), AreaUseEnd.NotUsed));
        if (healing is null) message = "not used: not a healing item the hero holds";
        else if (life is null) message = "not used: the target has no life record here";
        else
        {
            live.ResumeLoadedRound();
            var result = session.HealWithItem(session.Version, life, healing, charged ? null : live.CombatWorld);
            LastHeal = (target, result);
            if (result.Disposition != GameSessionDisposition.Rejected && Answers?.Used is { } asked) Answers.Note(asked with { End = AreaUseEnd.Healing, Spent = result.ItemDestroyed, Heal = result, HealsAnother = !life.IsHero });
            message = result.Disposition == GameSessionDisposition.Rejected ? $"not used: {result.Failure}"
                : (result.Check!.Success ? $"healed {result.Heal!.Value.HitPoints} hit point(s){(result.Heal.Value.Cure ? " and cured an injury" : string.Empty)}" : "the heal failed")
                + (result.ItemDestroyed ? "; the item is used up" : $"; {result.UsesLeft} use(s) left") + (result.FateUsed ? " (fate point)" : string.Empty);
            live.Log($"ARC-SKILLS-005 heal target={target} disposition={result.Disposition} failure={result.Failure} success={result.Check?.Success} critical={result.Check?.Critical} " +
                $"healed={result.Heal?.HitPoints} cure={result.Heal?.Cure} uses-left={result.UsesLeft?.ToString() ?? "-"} destroyed={result.ItemDestroyed} " +
                $"hp-damage={session.QueryHeroLife()?.Record.State.HitPointDamage}");
            if (!life.IsHero && result.Disposition != GameSessionDisposition.Rejected) message = $"{target}: {message}";
        }
        _healMessage = message;
        live.HealShown(message);
    }

    // ---- trap devices ----

    /// <summary>
    /// ARC-WORLD-124 (E6-b; ledger IA13, TP2, TP3): a trap device use on the object <paramref name="target"/> (the object form, 0x4BC2E0; a wall target takes the tile form) or on <paramref name="tile"/> (0x4BC480). Returns the
    /// message, or null when the use is not this slice's, so the caller keeps its own NOT READY line.
    /// </summary>
    public string? PlaceTrapDeviceUse(string item, string? target, SpellLocation? tile)
    {
        if (live.Caster is not { } caster) return "not used: the trap device needs the map's cast host";
        SpellLocation at;
        bool onTile;
        if (tile is { } clicked) (at, onTile) = (clicked, true);
        else if (target is not null && caster.Facts(target) is { } facts && facts.Location != SpellLocation.None) (at, onTile) = (facts.Location, facts.Type == 0);
        else return "not used: the trap device has no target here";
        var used = caster.UseTrapDevice(item, at, onTile);
        LastTrapDeviceUse = used;
        live.Log($"ARC-WORLD-124 trap-device item={item} at={at.X},{at.Y} on-tile={onTile} outcome={used.Outcome} spell={used.Plan.Spell} marker={used.Marker?.Entity ?? "-"} failure={used.Failure}");
        switch (used.Outcome)
        {
            case SessionTrapDeviceOutcome.Placed:
                _end = AreaUseEnd.TrapSet;
                var alerted = used.Plan.Alarm ? live.TrapDeviceAlarm() : [];
                live.SyncInventory();
                return $"trap device placed: record {used.Plan.Spell} goes off in {TrapDeviceRules.FuseMs / 1000} s" +
                    (used.Marker is not null ? ", marker placed" : "") + (alerted.Count > 0 ? $", {alerted.Count} critters alerted" : "");
            case SessionTrapDeviceOutcome.Script: return PlaceScriptTrapUse(caster, item, target, at);
            case SessionTrapDeviceOutcome.Refused: return $"not used: the trap device stays ({used.Failure})";
            default: return $"not used: the trap device's slot 1 does not read ({used.Outcome})";
        }
    }

    // The device's own use slot (attachment point 1): the session's kept slot of an item it made, else the slot the host reads from the carried map item's data.
    private static ScrSlot? DeviceUseSlot(GameSessionOwner owner, AreaUseScriptHost host, string item)
    {
        if (owner.QueryItemScriptSlot(item, ScrPoint.Use) is { } kept) return new(kept.Script, kept.LocalFlags, kept.Counters);
        return owner.QueryPcInventory().FirstOrDefault(held => held.Entity == item) is { Entity: not null } held ? host.ItemUseSlot(held.Origin.RuntimeMap, item) : null;
    }

    /// <summary>
    /// ARC-WORLD-125 (E6-c; ledger IA13, TP2): the script trap device <paramref name="item"/> used on the object <paramref name="target"/> (the object form, 0x4BC2E0) or on the tile <paramref name="at"/> (0x4BC480).
    /// The host reads what the rules need: the device's script and its trap class, the target's type and the use script now in its slot, and whether the map data holds a trap object on the tile.
    /// </summary>
    private string PlaceScriptTrapUse(SessionSpellCaster caster, string item, string? target, SpellLocation at)
    {
        if (live.Session is not { } owner || live.MapRows is not { } rows || live.UseHost is not { } host || live.Traps is not { } traps || live.CastMap is not { } castMap)
            return "not used: the script trap device needs the map's use-script host";
        if (DeviceUseSlot(owner, host, item) is not { Script: not 0 } slot) return "not used: the script trap device carries no use script";
        SessionScriptTrapTarget? armed = null;
        if (target is not null && caster.Facts(target) is { } facts)
        {
            var row = rows.FirstOrDefault(candidate => castMap.Id(candidate) == target);
            // Only a portal or a container is armed, and both are rows of the map's data; the use script is the row's slot as the trap state reads it.
            if (row is null && facts.Type is TrapDeviceRules.ObjectTypePortal or TrapDeviceRules.ObjectTypeContainer) return "not used: the target is no object of the map's data";
            armed = new(row is null ? target : AreaUseScriptHost.EntityId(row), facts.Type, row is null ? 0 : host.UseScriptOf(row));
        }
        var cell = new CellCoord(checked((int)at.X), checked((int)at.Y));
        var kind = TrapRules.Classify(slot.Script, host.TrapHeaderFlags(slot.Script));
        var used = caster.UseScriptTrapDevice(item, new(slot.Script, slot.LocalFlags, slot.Counters), kind, at, armed, traps.TrapObjectsOn(cell).Count > 0);
        LastScriptTrapUse = used;
        live.Log($"ARC-WORLD-125 script-trap item={item} script={slot.Script} class={kind} at={at.X},{at.Y} target={armed?.Entity ?? "-"} type={armed?.Type.ToString() ?? "-"} outcome={used.Outcome} " +
            $"marker={used.Marker?.Entity ?? "-"} prototype={used.Marker?.Prototype.ToString() ?? "-"} refusal-line={used.Plan.RefusalLine} failure={used.Failure}");
        switch (used.Outcome)
        {
            case SessionScriptTrapOutcome.Armed:
                _end = AreaUseEnd.TrapSet;
                live.SyncInventory();
                return $"script trap armed: script {slot.Script} on " + (used.Target is not null ? $"{used.Target}" : $"a marker (prototype {used.Marker!.Prototype})");
            case SessionScriptTrapOutcome.TargetRefused: _end = AreaUseEnd.TrapUnfit; return $"not used: the target takes no script trap (mes\\trap.mes {used.Plan.RefusalLine}): the device stays";
            case SessionScriptTrapOutcome.TileRefused: _end = AreaUseEnd.TrapThere; return $"not used: a trap object stands on the tile (mes\\trap.mes {used.Plan.RefusalLine}): the device stays";
            case SessionScriptTrapOutcome.Refused: return $"not used: the trap device stays ({used.Failure})";
            default: return $"not used: the trap device's slot 1 does not read ({used.Outcome})";
        }
    }

    /// <summary>
    /// The hero's side of the item use (0x462CC0). Each member runs where the original calls it; a step that closes or re-renders the window waits in <see cref="After"/> until the use returns. A use script that cannot run
    /// here aborts the use: nothing more happens and no action points are charged (<see cref="Aborted"/>).
    /// </summary>
    public sealed class HeroUse(AreaItemAimHost host, AreaItemUseFacts facts) : IItemUseTileWorld
    {
        private IItemAimLive Live => host._live;
        public string? Message { get; private set; }
        public Action? After { get; private set; }
        public bool Aborted { get; private set; }

        public AiUsedItem UsedItem(string user, string item) =>
            AreaItemUse.Used(facts, Live.ItemSpells(item), facts.Type == AreaItemUseFacts.ScrollType && Live.Caster?.ScrollTooHard(item) == true);

        public bool RunUseScript(string user, string item, string? target)
        {
            if (!facts.UseScript) return true;
            host._scripted = true;
            // ARC-SCRIPT-2789: a written item's use (the use icon, a double click) is its reading, so a refused script lets it go on as the Read button does.
            if (Live.ItemUseScript(item, facts.Type == AreaItemUseFacts.WrittenType, target) is not { } stopped) return true;
            Message = stopped;
            // ARC-SCRIPT-1481: a use script that ate the item itself (the food script 30282 destroys it and heals) used it, though its answer stops the original's tail.
            if (Live.Session!.IsItemDestroyed(item)) (Message, host._end) = ("used: its use script used the item up", AreaUseEnd.Used);
            // Food that its script kept, as the healing potion at full health, did nothing.
            else if (facts.Type == AreaItemUseFacts.FoodType) host._scripted = false;
            // A script the viewer could not run did not stop the use: nothing more happens.
            if (stopped.StartsWith("not used", StringComparison.Ordinal)) (Aborted, host._end) = (true, AreaUseEnd.NotUsed);
            return false;
        }

        public void OpenTargeting(string user, string item)
        {
            // The targeting cursor (0x4EE060): lockpicks arm the viewer's lock pick (IA7); any other item opens the item cursor (ARC-DEV-365, IA3 to IA9).
            if (facts.Lockpick) After = () => Live.ArmLockpick(item);
            else After = () => host.Open(item, facts);
        }

        // ARC-WORLD-124 (E6-b): a device with a slot-1 spell is placed; ARC-WORLD-125 (E6-c): a script trap (slot 1 empty) is armed on a portal, a container or a marker.
        public void UseTrapDevice(string user, string item, string? target) =>
            Message = host.PlaceTrapDeviceUse(item, target, null) ?? "not used: the trap device's use is NOT READY (the device stays)";

        // ARC-DEV-365 (IA12, IA13): the tile forms. The trap device is placed or armed by the trap device use (ARC-WORLD-124, ARC-WORLD-125).
        public void UseTrapDeviceOnTile(string user, string item, SpellLocation tile) =>
            Message = host.PlaceTrapDeviceUse(item, null, tile) ?? "not used: the trap device's use on a tile is NOT READY (the device stays)";

        public void UseItemMagicOnTile(string user, string item, SpellLocation tile)
        {
            if (Live.ItemTileUse is not { } triggers) { Message = "not used: the item's magic needs the map's cast host"; (Aborted, host._end) = (true, AreaUseEnd.NotUsed); return; }
            var slotZero = SlotZero(item);
            var used = triggers.UseItemOnTile(item, tile);
            TellRefusal(used, slotZero);
            Live.Log($"ARC-DEV-365 use-magic-tile item={item} outcome={used.Outcome} cast={used.Cast} spent={used.Spent}");
            if (used.Outcome != SessionItemUseOutcome.Used) { Message = $"not used: {used.Outcome}"; Aborted = true; }
            host._end = used.Outcome != SessionItemUseOutcome.Used ? AreaUseEnd.NotUsed : Did(used) ? null : AreaUseEnd.Nothing;
        }

        // ARC-MAGIC-5564: the use plays its casting goals at once, outside the hero's casting goal, so their refusal is told here. The slot-0 spell is read before the use, which may spend the item.
        private int? SlotZero(string item) => Live.ItemSpells(item) is { Spells.Count: > 0 } spells ? spells.Spells[0] : null;

        private void TellRefusal(SessionItemUseResult used, int? slotZero)
        {
            if (AreaSpellCasting.ShortSpellOfUse(used, slotZero) is { } spell) Live.ShortOfActionPoints(spell);
        }

        public void ReadWritten(string user, string item) => After = () => Live.ReadItem(item, facts.UseScript);

        // Only the hero is a target here, and a critter has no lock.
        public bool Lockable(string target) => false;

        public void StartSkillWithItem(string user, string item, string target, int skill)
        {
            if (skill == AiPassChoice.HealSkill) After = () => host.HealCritter(item, target, charged: true);
            else (Message, host._end) = ($"not used: skill {skill} with an item is NOT READY here", AreaUseEnd.NotUsed);
        }

        public void UseItemMagic(string user, string item, string? target)
        {
            if (Live.ItemTriggers is not SessionItemTriggers triggers) { Message = "not used: the item's magic needs the map's cast host"; (Aborted, host._end) = (true, AreaUseEnd.NotUsed); return; }
            var slotZero = SlotZero(item);
            var used = triggers.UseItem(item, target);
            TellRefusal(used, slotZero);
            Live.Log($"ARC-UI-025 use-magic item={item} outcome={used.Outcome} cast={used.Cast} spent={used.Spent}");
            if (used.Outcome != SessionItemUseOutcome.Used) { Message = $"not used: {used.Outcome}"; Aborted = true; }
            host._end = used.Outcome != SessionItemUseOutcome.Used ? AreaUseEnd.NotUsed : Did(used) ? null : AreaUseEnd.Nothing;
        }

        // A cast that did not start, with no other spell of the thing started, did nothing.
        private static bool Did(SessionItemUseResult used) => used.ItemUsed?.Spells.Any(spell => spell.Run is not null) == true ||
            (used.Attempt is null ? used.Cast == SessionItemUseCast.NoSpell : used.Attempt.Outcome == SpellCastAttemptOutcome.Started);

        public void SpendItem(string item)
        {
            // The magic branch's cast host already spent a used food or scroll; a use that could not run spends nothing.
            var session = Live.Session!;
            if (Aborted || session.IsItemDestroyed(item)) return;
            // ARC-SCRIPT-2881: the spend's removal runs the item's remove-item script (28) through the shown map's item script host, and the lines it printed are posted as any script's.
            var spent = session.DestroyUsedItemWithLines(session.Version, item, Live.ItemScripts());
            if (spent.Disposition == GameSessionDisposition.Rejected) Message = $"not spent: {spent.Failure}";
            else { host.Answers?.Print(spent.Messages); Live.PostScriptLines(spent.Messages); }
        }

        public bool InRound => Live.InTurnBasedRound;
        public string? RoundActor => Live.Session!.QueryCombatRound() is { } round ? round.Actor.IsHero ? AiSchedulerRules.Pc : "npc" : null;

        public void Consume(string id, int cost)
        {
            if (!Aborted) Live.ChargeAction(cost, "use");
        }
    }

    private IItemAimLive _live => live;
}
