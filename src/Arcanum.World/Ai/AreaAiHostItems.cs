// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

// An NPC's items: its inventory, using, wielding and spending them.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// ARC-AI-1139 (0x4A8570 steps CHECK_WIELD and CHECK_WEAPON): the gate's re-wield of the NPC's best items, every slot (0x4654F0) or the weapon slot alone
    /// (0x465170 with 1004), over its list and ammunition stacks (<see cref="GameSessionOwner.RewieldNpc"/>), so a companion whose bow ran dry takes it off
    /// and fights with the best weapon it can use, fists when none. The session's answer is traced; a refusal (no wielder for the NPC, no restock world) leaves the NPC as it was.
    /// ARC-WORLD-4179: the gate clears the re-wield flag after this call as the original does (0x4A8570, where the wield cannot fail), so a refusal is reported once, here, to <see cref="Log"/>.
    /// </summary>
    public void ReWield(string npc, bool allSlots)
    {
        var result = _session.RewieldNpc(_session.Version, npc, allSlots, _events as ISessionRestockWorld);
        if (result.Failure != GameSessionFailure.None) Log($"ARC-WORLD-4179 rewield refused npc={npc} slots={(allSlots ? "all" : "weapon")} failure={result.Failure}");
        Trace(npc).Item = $"rewield {(allSlots ? "all" : "weapon")} {result.Disposition} {result.Failure} " + string.Join(", ", result.Steps.Select(step => $"{step.Slot} off={step.TakenOff ?? "-"} on={step.Wielded ?? "-"}"));
        // ARC-RENDER-1485: a changed worn item changes the weapon part and shield bit the NPC's body shows (0x465020, ShownWeapon); the viewer draws its body again.
        // ARC-MAGIC-1684: the lines the moved items' scripts printed go to the message window with the notice.
        if (result.Disposition == GameSessionDisposition.Changed || result.Messages.Count > 0 || result.EyeCandies.Count > 0) _notices.Add(new(AreaAiNoticeKind.Rewield, npc, null) { Messages = result.Messages, EyeCandies = result.EyeCandies });
    }

    /// <summary>
    /// ARC-WORLD-108: the chooser's use of an AI-action item at once (0x4ABF10 → 0x462CC0, <see cref="AiChooserOutcome.ItemUsedAtOnce"/>):
    /// the item use with the NPC as user and the entry's target, unchecked, before the pass goes on; the pass record keeps no choice.
    /// The use's trace is appended to the NPC's item line, so a caller starts that line for its own path first (ARC-AI-3663).
    /// </summary>
    private void UseItemAtOnce(string npc, AiChooserResult chosen)
    {
        if (chosen.Entry?.Item is not { } item) return;
        var used = AiExecutorRules.UseItemNow(this, npc, item, chosen.Target);
        Trace(npc).Item += $" used at once {used.Step} spent={used.Spent}";
    }
    /// <summary>
    /// ARC-AI-1139: the pipeline's item search (0x4A8E70, <see cref="AiGroundRules.SearchItems"/>): each look-for bit the NPC holds is cleared just before its search
    /// (the setters are the ranged attack without ammunition, 0x4ADFF0, and an item drop, 0x461AB0). ARC-AI-1309: the ground is the shown map's loose items and junk piles
    /// (<see cref="LooseItems"/>, <see cref="JunkPiles"/>, <see cref="FirstInPile"/>), the pickup starts goal 15 (<see cref="StartPickup"/>) and its end moves the item into the NPC's list
    /// (<see cref="PickUp"/>). A pass whose search starts a pickup answers true and skips the danger update; any other answers false.
    /// </summary>
    public bool SearchItems(string npc)
    {
        using var ground = HoldGround(npc);
        var result = AiGroundRules.SearchItems(this, npc);
        if (result.Cleared != DangerFlags.None) Trace(npc).Item = $"item search {result.Stop} cleared {result.Cleared}";
        return result.Stop == AiItemSearchStop.PickupStarted;
    }

    /// <summary>ARC-WORLD-108: the NPC that holds the item now (0x4612A0; ARC-DEV-075: of any map the host holds, a visiting companion's holder entry is its home map's), or null (the hero's items are not the AI's).</summary>
    public string? ItemHolder(string item) => _scene.Combat.NpcHolder(_session, item);

    // ---- ARC-WORLD-108: an NPC's item use (0x462CC0: goal 39's last node and the chooser's use at once) ----

    // ARC-AI-3822: the use appends to the item line, so goal 39's use starts that line (as UseItemAtOnce's callers and StartPickLocks do).
    public void ItemUseGoalUses(string owner, string item) => Trace(owner).Item = $"goal item {item}";

    /// <summary>The item use's facts of an NPC's item: its fields' type and flags (<see cref="AreaItemUseFacts"/>), its spell charges and
    /// magical flag as the cast host's item lookup gives them, and the scroll test (a scroll and the user's intelligence below 5,
    /// 0x4B1750). An item the NPCs do not hold reads as an empty use.</summary>
    public AiUsedItem UsedItem(string user, string item)
    {
        if (UseFacts(item) is not { } facts) return new();
        var tooHard = facts.Type == AreaItemUseFacts.ScrollType && (Find(user)?.Intelligence ?? 0) < SpellBookRules.MinimumIntelligence;
        return AreaItemUse.Used(facts, _scene.Spells()?.Item(item), tooHard);
    }

    /// <summary>The use script (0x441980) of an item the NPC holds (ARC-SCRIPT-1590): run through the scene's script runner with the NPC as the user and the use's target as the extra object (<see cref="AreaAiScene.ItemUseScript"/>); false when the script skipped the default,
    /// which ends the use (its action points are still charged; the food script 30282 destroys the food itself). For a run it could not apply (refused, effects rejected, an item made or kit without a row) that applied nothing at its line, an item with a script goes on as if the script let it (ARC-SCRIPT-4372: one that applied lines goes on only with its own run default, <see cref="AreaUseScriptHost.NpcItemUseGoesOn"/>),
    /// which the trace notes.</summary>
    public bool RunUseScript(string user, string item, string? target)
    {
        if (UseFacts(item) is not { UseScript: true }) return true;
        var goesOn = _scene.ItemUseScript(user, item, target);
        NoteUsedItem(user, item);
        Trace(user).Item += $" use-script {item} {(goesOn ? "default" : "skipped")}";
        return goesOn;
    }

    // The targeting cursor (0x4EE060) is the player's: an NPC's use always has a target (the starter's and the chooser's), so it never opens.
    public void OpenTargeting(string user, string item) => Trace(user).Item += $" targeting {item} not ready";
    // NOT READY for an NPC: a trap device's use, reading a written item and the heal skill with an item (goal 40, 0x4352C0; its pick-locks use is built, ARC-COMBAT-1878).
    public void UseTrapDevice(string user, string item, string? target) => Trace(user).Item += $" trap-device {item} not ready";
    public void ReadWritten(string user, string item) => Trace(user).Item += $" read {item} not ready";
    // ARC-COMBAT-1878 (0x441CF0): a lock the scene names (a door's or a container's) is lockable; any other target is not.
    public bool Lockable(string target) => _scene.PickLockTarget(target) is not null;

    /// <summary>
    /// ARC-COMBAT-1878 (the starter 0x4352C0, goal 40): the pick-locks skill with the lockpicks <paramref name="item"/> (null: none) on <paramref name="target"/>; the run replaces the user's current one as the other starters' do. NOT READY: the heal skill with a healing kit starts nothing; no installed item of an NPC reaches it (ledger R5767-5, #6328).
    /// </summary>
    public void StartSkillWithItem(string user, string? item, string target, int skill)
    {
        if (skill != AiExecutorRules.PickLocksSkill) { Trace(user).Item += $" skill {skill} with {item} not ready"; return; }
        var current = RunOf(user);
        Started(user, current, AiExecutorRules.StartUseItemWithSkill(this, user, target, skill, item, current));
    }

    /// <summary>Spends a used food or scroll the magic branch did not already spend (<see cref="SessionSpellCaster.SpendUsedItem"/>: the
    /// deletion out of the NPC's list, then the runs' sources cleared).</summary>
    public void SpendItem(string item)
    {
        if (_session.IsItemDestroyed(item) || _scene.Spells() is not { } caster) return;
        if (ItemHolder(item) is { } holder) NoteUsedItem(holder, item);
        caster.SpendUsedItem(item);
    }

    // An item the NPC used or cast from, whose cached list slot the next list request checks.
    private void NoteUsedItem(string npc, string item)
    {
        if (!_usedItems.TryGetValue(npc, out var items)) _usedItems[npc] = items = new HashSet<string>(StringComparer.Ordinal);
        items.Add(item);
    }

    // The item use's facts of an item an NPC holds, or null.
    private AreaItemUseFacts? UseFacts(string item) => ItemFields(item) is { } fields ? AreaItemUseFacts.From(item, fields) : null;

    /// <summary>ARC-WORLD-113: the attack starter's removal (0x466E00, read by this task: 0x4612A0 then 0x467860, the item leaves its
    /// holder's inventory entirely, ledger TA1). The original then loses the weapon whenever the throw goal never reaches its throw (a
    /// refused start, an interrupted or replaced run); a lost object, so both rule modes keep it in the NPC's hand until the throw,
    /// which removes it (<see cref="GameSessionOwner.ThrowByNpc"/>). Nothing changes here.</summary>
    public void Unwield(string npc, string item) => Trace(npc).Throw = $"unwield {item} (kept until the throw)";

    /// <summary>ARC-WORLD-108: the NPC's items, listed or worn, in its list's order as the session shows them (the combat host's
    /// <see cref="AreaCombatHost.NpcItems"/>); none for the hero.</summary>
    public IReadOnlyList<string> Inventory(string critter) =>
        critter == Pc ? [] : [.. _scene.Combat.NpcItems(_session, critter).Select(item => item.Entity)];

    /// <summary>
    /// ARC-WORLD-108: an item as the list build and the chooser read it: the spell charges (field 0x69, as the cast host's item lookup
    /// gives them with the session's spent charges), identified (item flag 0x1, or identified in the session), exempt as food or a
    /// scroll, the five slots (10000 none → −1), the valid-AI-action flag (0x200000) and the AI action (field 0x6A). An item the NPCs
    /// do not hold reads as empty.
    /// </summary>
    public AiListItem Item(string item)
    {
        if (ItemFields(item) is not { Item: { } fields } all) return new();
        var spells = _scene.Spells()?.Item(item);
        return new AiListItem
        {
            ManaStore = spells?.Charges ?? fields.SpellManaStore,
            Identified = (fields.Flags & IdentifiedItem) != 0 || _session.QueryItemIdentified(item),
            IdentificationExempt = all.Object.Type is SessionItemSpells.FoodType or SessionItemSpells.ScrollType,
            Spells = [.. Enumerable.Range(0, ItemSpellTriggerRules.Slots).Select(slot => slot < fields.Spells.Count && fields.Spells[slot] != ItemSpellTriggerRules.NoSpell ? fields.Spells[slot] : -1)],
            ValidAiAction = (fields.Flags & ValidAiActionItem) != 0,
            AiAction = fields.AiAction,
        };
    }

    public bool CanUseItem(string critter, string item) => _scene.Spells()?.AiCanUseItem(critter, item) ?? false;
    public int ItemFailChance(string critter, string item, string target, int spell) =>
        _scene.Spells()?.AiItemFailChance(critter, item, target, spell) ?? 0;

    /// <summary>
    /// The heal skill's tool (0x4C91F0 with skill 10 → 0x462760 with flag 0x8, ledger HI1, R5767-2): the first item of the NPC's list (fields 0xED/0xEE, listed or worn, <see cref="AreaCombatHost.NpcItems"/>)
    /// that is a generic item (type 14) with the healing flag (generic flags 0x8); without one the first such item of its substitute container (0x45F650, <see cref="AreaCombatHost.SubstituteItems"/>): a
    /// shopkeeper's goods. None for the hero.
    /// </summary>
    public string? HealingItem(string npc) =>
        npc == Pc ? null : FirstHealingTool(_scene.Combat.NpcItems(_session, npc)) ?? FirstHealingTool(_scene.Combat.SubstituteItems(_session, _scene.RuntimeMap, npc));

    private static string? FirstHealingTool(IReadOnlyList<(string Entity, CombatFields Fields)> items) =>
        items.Where(item => HealingTool(item.Fields)).Select(item => item.Entity).FirstOrDefault();
}
