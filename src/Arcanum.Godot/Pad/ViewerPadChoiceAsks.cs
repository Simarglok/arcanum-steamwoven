using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What a target is chosen for.</summary>
internal enum PadChoiceFor { Spell, Item, Lock, Pocket, Trap, Throw, Attack, Walk }

/// <summary>The choice the game has open now.</summary>
/// <param name="Token">What stands for this one choice: with another token it is a new one, which begins anew.</param>
/// <param name="Title">The spell, the thing, the skill or the follower it is for.</param>
internal sealed record ViewerPadChoiceOpen(PadChoiceFor For, object Token, string Title)
{
    /// <summary>The spell that is cast, or that the used thing casts.</summary>
    public int? Spell { get; init; }
    public string? Item { get; init; }
    /// <summary>What the cursor of a spell or an item takes now (<see cref="SpellUiRules"/>).</summary>
    public ulong Mask { get; init; }
}

/// <summary>Where a press goes that no pointer makes: an object of the map, or a cell of the drawn chart.</summary>
internal readonly record struct ViewerPressAim(AreaObjectKey? Key, CellCoord? Cell);

/// <summary>What <see cref="ViewerPadChoiceAsks"/> asks of the client, by the names it has there.</summary>
internal interface IViewerPadChoicePort : IViewerPadWorldPort
{
    /// <summary>The press itself, by the mouse's own way through the world, at an aim instead of a point of the screen.</summary>
    void PressAim(ViewerPressAim aim);
    void CancelTargetModes(string why);
    bool AnyWindowOpen { get; }
    /// <summary>The hero casts, or a missile of a spell flies.</summary>
    bool CastPlays { get; }
    /// <summary>What a press of the mouse without Alt sees through; null: nothing.</summary>
    Func<AreaObjectKey, bool>? PressSpares();
    /// <summary>What the pointer names is asked anew.</summary>
    void HoverAnew();

    SpellTargeting? Spell { get; }
    AreaItemAimHost ItemAim { get; }
    string? ArmedLockpicks { get; }
    /// <summary>The order that waits for its target; without an entity it is for everyone.</summary>
    (string? Entity, CompanionOrderType Type)? PendingOrder { get; }
    (bool PickPocket, bool Disarm) ArmedSkill { get; }

    SessionSpellCaster? Caster { get; }
    AreaSpellCastMap? CastMap { get; }
    SessionSpellRecord[]? SpellRecords { get; }
    string SpellName(int spell);

    /// <summary>The lock of a door, a window or a container, as the pick names it; null for anything else.</summary>
    string? LockOf(AreaObjectKey key);
    SessionPickLockTarget? LockTarget(string target);
    /// <summary>The follower who picks this lock instead of the hero.</summary>
    SessionNpcSkillUser? LockpickFollower(string target);
    SessionLockpick? Lockpick(string item);
    AreaTraps? Traps { get; }
    /// <summary>The known trap on a pressed object.</summary>
    AreaObjectRecord? TrapOf(AreaObjectKey key);
    SessionNpcSkillUser? DisarmFollower(AreaObjectRecord trap);

    AreaAiHost? Ai { get; }
    AreaCombatHost? Combat { get; }
    string? CritterOf(AreaObjectKey key);
    bool OrderTakes(AreaObjectKey key);
    string NameOf(string follower);
}

/// <summary>
/// What the game has open for a choice of a target, and what the press of the mouse would find at an object or on a cell: the same functions answer, so the pad has no rule of its own about what fits, what is spared, how likely it
/// is or what would refuse it. A new kind of choice gets its line in each of these methods.
/// </summary>
internal sealed class ViewerPadChoiceAsks(ViewerScene scene, IViewerPadChoicePort client, ViewerCursorItem cursorItem, ViewerHeroThrow heroThrow)
{
    internal IViewerPadChoicePort Client => client;

    /// <summary>The thing on the cursor that waits for its place; not one whose throw has begun already.</summary>
    internal ViewerCursorItem.GameCursorItem? ThingInHand => cursorItem._gameCursorItem is { } held && !cursorItem.GameCursorThrowPending && cursorItem._defaultThrow.Item != held.Item ? held : null;

    /// <summary>The choice that is open over the world; null when none is, and while a window lies there whose things can be chosen.</summary>
    public ViewerPadChoiceOpen? Open()
    {
        if (scene.Session is null || client.AnyWindowOpen) return null;
        if (ThingInHand is { } held) return new(PadChoiceFor.Throw, held.Item, held.Name) { Item = held.Item };
        if (client.Spell is { } cast) return new(PadChoiceFor.Spell, cast, client.SpellName(cast.Spell)) { Spell = cast.Spell, Item = cast.Item, Mask = cast.Mask };
        if (client.ItemAim.Current is { } aim) return new(PadChoiceFor.Item, aim, client.ItemAim.NameOf(aim.Item)) { Spell = aim.Spell, Item = aim.Item, Mask = aim.Mask };
        if (client.ArmedLockpicks is { } picks) return new(PadChoiceFor.Lock, picks, client.ItemAim.NameOf(picks)) { Item = picks };
        if (client.PendingOrder is { } order) return new(order.Type == CompanionOrderType.Attack ? PadChoiceFor.Attack : PadChoiceFor.Walk, order, order.Entity is { } one ? client.NameOf(one) : PadCompanionsPage.Everyone);
        return client.ArmedSkill switch { { PickPocket: true } => new(PadChoiceFor.Pocket, PadChoiceFor.Pocket, "Pick pocket"), { Disarm: true } => new(PadChoiceFor.Trap, PadChoiceFor.Trap, "Disarm traps"), _ => null };
    }

    /// <summary>Drops the choice, as the right button does.</summary>
    public void Leave()
    {
        client.CancelTargetModes("the pad went back");
        cursorItem.PutBackGameCursorItem("the pad went back");
    }

    public void Press(ViewerPressAim aim) => client.PressAim(aim);

    /// <summary>What the press does.</summary>
    public static string Word(PadChoiceFor what) => what switch
    {
        PadChoiceFor.Spell => "Cast", PadChoiceFor.Item => "Use", PadChoiceFor.Lock => "Pick the lock", PadChoiceFor.Pocket => "Pick the pocket", PadChoiceFor.Trap => "Disarm", PadChoiceFor.Throw => "Throw",
        PadChoiceFor.Attack => "Attack", _ => "Go there",
    };

    /// <summary>A press on bare ground does something there: a spell or a thing that takes a tile, a throw, a walk.</summary>
    public static bool TakesGround(ViewerPadChoiceOpen open) => open.For is PadChoiceFor.Throw or PadChoiceFor.Walk || Picks(open) && (open.Mask & SpellUiRules.TileBit) != 0;

    private static bool Picks(ViewerPadChoiceOpen open) => open.For is PadChoiceFor.Spell or PadChoiceFor.Item;

    /// <summary>What a spell's or an item's cursor would take at the object, or else at the cell (ledger SU15 to SU19); null when it takes nothing.</summary>
    public SpellPick? Pick(ViewerPadChoiceOpen open, AreaObjectKey? key, (long X, long Y)? cell)
    {
        if (client.Caster is not { } caster || client.CastMap is not { } map || key is { } named && map.IdOf(named) is null) return null;
        var (at, tile) = (key is { } on ? map.IdOf(on) : null, cell is { } there ? Location(there) : (SpellLocation?)null);
        var pick = open.For == PadChoiceFor.Spell && open.Spell is { } spell ? caster.PickTarget(SessionSpellCaster.Hero, spell, open.Mask, at, tile) : client.ItemAim.Current is { } aim ? client.ItemAim.PickAt(aim, at, tile) : null;
        return pick is { Test.Passes: true } ? pick : null;
    }

    /// <summary>The map objects the pick sees through; null: none.</summary>
    public Func<AreaObjectKey, bool>? Spares(ViewerPadChoiceOpen open)
    {
        if (open.For == PadChoiceFor.Throw) return client.PressSpares();
        if (!Picks(open) || client.Caster is not { } caster || client.CastMap is not { } map) return null;
        var spared = caster.PickSpared(SessionSpellCaster.Hero, open.Mask);
        return key => map.IdOf(key) is { } id && spared(id);
    }

    /// <summary>The followers are spared by the aggressive spell; null for another choice.</summary>
    public bool? SparesParty(ViewerPadChoiceOpen open) => open.For == PadChoiceFor.Spell && Record(open)?.Resist.Aggressive == true ? (open.Mask & SpellUiRules.NonPartyBit) != 0 : null;

    /// <summary>Spares the followers or strikes them too, as the Alt keys do while the cursor is open.</summary>
    public void SpareParty(bool on)
    {
        if (client.Spell is not { } targeting) return;
        targeting.Mask = on ? SpellUiRules.AltReleased(targeting.Mask, targeting.Record.Resist.Aggressive) : SpellUiRules.AltPressed(targeting.Mask, targeting.Record.Resist.Aggressive);
        client.HoverAnew();
    }

    /// <summary>The press on the object does what the choice is for.</summary>
    public bool Fits(ViewerPadChoiceOpen open, AreaObjectKey key) => open.For switch
    {
        PadChoiceFor.Spell or PadChoiceFor.Item => Pick(open, key, null) is { Object: not null },
        PadChoiceFor.Throw => heroThrow.WouldThrow(key, default) is { } ask && heroThrow.Flights.ThrowStartRefusal(ask.Item, ask.Tile, ask.Pressed) == AreaHeroThrowRefusal.None,
        PadChoiceFor.Lock => client.LockOf(key) is not null,
        PadChoiceFor.Trap => client.TrapOf(key) is not null,
        PadChoiceFor.Pocket => PocketOf(key) is { } start && AreaPickPocket.Opens(scene.Session!, start),
        PadChoiceFor.Attack => client.OrderTakes(key),
        _ => false,
    };

    /// <summary>The hero himself may be meant.</summary>
    public bool FitsHero(ViewerPadChoiceOpen open, (long X, long Y) hero) => Picks(open) && Pick(open, null, hero) is { Object.Id: SessionSpellCaster.Hero };

    /// <summary>The press on the ground of the cell does what the choice is for.</summary>
    public bool FitsCell(ViewerPadChoiceOpen open, (long X, long Y) cell) => TakesGround(open) && (!Picks(open) || Pick(open, null, cell) is not null);

    /// <summary>The traps the party knows of; many have no picture of their own.</summary>
    public IEnumerable<AreaObjectRecord> KnownTraps(ViewerPadChoiceOpen open) => open.For == PadChoiceFor.Trap ? client.Traps?.KnownTrapObjects() ?? [] : [];

    /// <summary>Whom the choice is for before the others: foes for what harms, friends for what helps.</summary>
    public PadChoiceSide Wanted(ViewerPadChoiceOpen open) => open.For switch
    {
        PadChoiceFor.Throw or PadChoiceFor.Attack => PadChoiceSide.Foe,
        PadChoiceFor.Spell or PadChoiceFor.Item when Record(open) is { } record => record.Resist.Aggressive ? PadChoiceSide.Foe : Helps(record, open.Mask) ? PadChoiceSide.Friend : PadChoiceSide.Other,
        PadChoiceFor.Item when client.ItemAim.Current is { } aim && client.ItemAim.Heals(aim) => PadChoiceSide.Friend,
        _ => PadChoiceSide.Other,
    };

    /// <summary>The act is a spell on the one creature or the hero himself, and whether it helps; null for anything else. What a thing casts is one too, and a bandage helps.</summary>
    public bool? HelpsOne(ViewerPadChoiceOpen open, AreaObjectKey? key, (long X, long Y) hero, (long X, long Y) cell)
    {
        if (!Picks(open) || key is { } other && !client.IsSomebody(other) || Reach(open, hero, cell) is { Radius: > 0 } or { Wall: not null }) return null;
        return Record(open) is { } record ? !record.Resist.Aggressive : client.ItemAim.Current is { } aim && client.ItemAim.Heals(aim) ? true : null;
    }

    // By the record's own word; one without a word, such as a shape or a light, when it may be cast at the hero himself.
    private static bool Helps(SessionSpellRecord record, ulong mask) => record.Data.Info == Arcanum.Data.Magic.SpellInfo.Friendly || (mask & (SpellUiRules.CritterBit | SpellUiRules.NoSelfBit)) == SpellUiRules.CritterBit;

    public bool IsFoe(AreaObjectKey key) => client.IsFoe(key);
    /// <summary>With another value people may have turned into foes, or stopped being some.</summary>
    public (bool, bool) FoesFor => (client.CastPlays, client.Pick.HeroInCombatMode);
    public bool AnotherHasTheTurn => client.AnotherHasTheTurn;

    /// <summary>The ground the act reaches around the meant cell, from the spell's own record; a thrown thing's is the area of the spell it casts where it lands.</summary>
    public SpellAreaForm Reach(ViewerPadChoiceOpen open, (long X, long Y) hero, (long X, long Y) cell)
    {
        var record = open.For != PadChoiceFor.Throw ? Record(open)
            : client.ItemAim.SpellsOf(open.Item!).Select(RecordOf).FirstOrDefault(cast => cast is not null && (cast.Data.ItemTriggers & ItemSpellTriggerRules.ParentAttacksLocation) != 0);
        return record is { Areas: [var begin, ..] } ? SpellTargetRules.Form(begin, client.CastMap?.Direction(Location(hero), Location(cell)) ?? 0) : default;
    }

    /// <summary>What the act takes of the hero's turn, the walk to it included; no plan for what takes nothing of his. A throw has its own (<see cref="ViewerPadTurn.Throw"/>).</summary>
    /// <param name="objects">Knows the name a body is searched by.</param>
    public PadTurnPlan? Plan(ViewerPadChoiceOpen open, PadTurn turn, AreaObjectPress objects, AreaObjectKey? key, (long X, long Y) cell)
    {
        switch (open.For)
        {
            case PadChoiceFor.Spell when Pick(open, key, key is null ? cell : null) is not null: return turn.Here(TurnBasedRules.CastSpellCost);
            case PadChoiceFor.Item when Pick(open, key, key is null ? cell : null) is { } pick && client.ItemAim.Current is { } aim && client.ItemAim.Forecast(aim, pick.Object?.Id, pick.Tile) is { } use:
                return turn.UseItem(use);
            // A follower does not pick it in the hero's turn.
            case PadChoiceFor.Lock when key is { } door && client.LockOf(door) is { } target && client.LockpickFollower(target) is null: return turn.UseSkill(target);
            // Whoever disarms it, the hero pays.
            case PadChoiceFor.Trap when key is { } trapped && client.TrapOf(trapped) is not null: return turn.Here(TurnBasedRules.UseSkillCost);
            // To look into a pocket takes nothing: told is one theft, as in the menu of a target. A body is searched, for nothing where nobody walks to it.
            case PadChoiceFor.Pocket when key is { } victim: return PocketOf(victim)?.Open == PickPocketOpen.Loot ? scene.Session?.Rules.Items.PickPocketCursorOpensBodyFromAfar == true ? null : objects.NameOf(victim, ObjectPressBranch.Inventory) is { } body ? turn.Use(body, HeroClickGoal.UseContainer) : null : turn.Steal(victim);
            default: return null;
        }
    }

    /// <summary>The points of the open spell or item with a thing of the bag as its target; null where nothing waits for one. The thing is with the hero, so no way leads to it.</summary>
    public int? CostOfThing(string item) => client.ItemAim.Current is { } aim ? client.ItemAim.Forecast(aim, item, SpellLocation.None)?.Cost : client.Spell is null ? null : TurnBasedRules.CastSpellCost;

    private AreaPickPocketStart? PocketOf(AreaObjectKey key) =>
        client.CritterOf(key) is { } npc && scene.Session is { } session && client.Ai is { } ai ? AreaPickPocket.Start(session, ai, client.Combat?.Fields(npc), npc) : null;

    /// <summary>The chance at the object or on the cell, and what the act would be refused for, as lines of the plate. Under the Original rules each of the functions that are asked tells nothing.</summary>
    public IEnumerable<(string Text, string Detail)> Told(ViewerPadChoiceOpen open, AreaObjectKey? key, (long X, long Y) cell, (long X, long Y) hero)
    {
        if (scene.Session is not { } session) yield break;
        switch (open.For)
        {
            case PadChoiceFor.Spell or PadChoiceFor.Item when client.Caster is { } caster && Pick(open, key, key is null ? cell : null) is { } pick:
                if (open.Spell is { } spell)
                {
                    if (pick.Object?.Id is { } target && caster.LifeTarget(target) is not null
                        && PadChoicePage.ResistLine(caster.ResistChance(spell, target, open.Item is not null), Record(open)?.Resist.Aggressive == true) is { } resisted) yield return resisted;
                    // The hero walks to what a thing is used on; a spell goes from where he stands.
                    if (open.For == PadChoiceFor.Spell && caster.ForecastCast(spell, pick.Object?.Id, pick.Tile, open.Item) is { } forecast && PadChoicePage.Warning(forecast) is { } warning) yield return (string.Empty, warning);
                }
                else if (pick.Object?.Id is { } healed) foreach (var line in Attempt(client.ItemAim.HealChance(open.Item!, healed), null)) yield return line;
                break;
            case PadChoiceFor.Lock when key is { } door && client.LockOf(door) is { } target && client.LockTarget(target) is { } aim:
                var picker = client.LockpickFollower(target);
                if (picker is not null && session.QueryCombatRound() is not null) yield return (string.Empty, client.NameOf(picker.Loaded.Entity) + ViewerPadTargetMenu.NotInYourTurn);
                foreach (var line in Attempt(session.Chances.PickLock(picker, aim, picker is null ? client.Lockpick(open.Item!) : LockpickOf(session, picker.Loaded.Entity)), picker)) yield return line;
                break;
            case PadChoiceFor.Trap when key is { } trapped && client.TrapOf(trapped) is { } trap && client.Traps?.DisarmScoreInputs(trap) is { } inputs:
                var disarmer = client.DisarmFollower(trap);
                foreach (var line in Attempt(session.Chances.DisarmTrap(disarmer, inputs.Trapped, inputs.Baseline, inputs.Difficulty, inputs.Light), disarmer)) yield return line;
                break;
            case PadChoiceFor.Throw when heroThrow.WouldThrow(key, new(checked((int)cell.X), checked((int)cell.Y))) is { } ask:
                foreach (var line in Attempt(heroThrow.Flights.ThrowChance(ask), null)) yield return line;
                if (!session.Rules.Interface.ActionChancesHidden && session.QueryHeroThrowRange(ask.Item, ask.Count) is { } range && Math.Max(Math.Abs(ask.Tile.X - hero.X), Math.Abs(ask.Tile.Y - hero.Y)) > range)
                    yield return (string.Empty, PadChoicePage.TooFar);
                break;
        }
    }

    // A follower picks with the first lockpicks he holds.
    private SessionLockpick? LockpickOf(GameSessionOwner session, string follower) =>
        client.Ai?.FirstLockpicks(follower) is { } held && client.Combat?.HeldItemFields(session, follower, held) is { } fields ? AreaLockpicks.From(held, fields) : null;

    private IEnumerable<(string, string)> Attempt(SessionActionChance? chance, SessionNpcSkillUser? follower)
    {
        if (chance is null) yield break;
        if (follower is not null) yield return ("Done by", client.NameOf(follower.Loaded.Entity));
        if (chance.Cannot != GameSessionFailure.None) yield return (string.Empty, PadChoicePage.Refused(chance.Cannot));
        else if (PadChoicePage.ChanceLine(chance.Chance) is { } line) yield return line;
    }

    private SessionSpellRecord? Record(ViewerPadChoiceOpen open) => open.Spell is { } spell ? RecordOf(spell) : null;
    private SessionSpellRecord? RecordOf(int spell) => client.SpellRecords is { } records && spell >= 0 && spell < records.Length ? records[spell] : null;

    private static SpellLocation Location((long X, long Y) cell) => cell is { X: >= 0 and <= uint.MaxValue, Y: >= 0 and <= uint.MaxValue } ? new((uint)cell.X, (uint)cell.Y) : SpellLocation.None;
}
