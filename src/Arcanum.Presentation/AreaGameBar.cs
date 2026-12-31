using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>The two strips of the original's in-game interface (ledger GB1): the top strip window (0,0,800,41) and the bottom strip
/// window (0,441,800,159) of the 800×600 screen.</summary>
public enum AreaBarStrip { Top, Bottom }

/// <summary>The original's interface-bar buttons, in the order its interface init creates them (ledger GB2).</summary>
public enum AreaBarButton { Skills, Spells, Combat, Schematics, Logbook, Character, Inventory, Map, FatePoints, Sleep, Clock }

/// <summary>A push button acts on its release over it; a toggle stays down until pressed again (the original's button flag 2,
/// ledger GB3).</summary>
public enum AreaBarButtonKind { Push, Toggle }

/// <summary>What a button shows (the original's button states, ledger GB4): idle, held down (or a toggle that is on) and under the
/// pointer.</summary>
public enum AreaBarButtonLook { Idle, Down, Hovered }

/// <param name="X">The left edge on the original's 800×600 screen (the strip's own origin is subtracted when it is drawn).</param>
/// <param name="Art">The interface art number (<c>art\interface\interface.mes</c>).</param>
/// <param name="HoverMessage">The <c>mes\intgame.mes</c> message the original shows while the pointer is over the button (GB5); negative
/// for none (the clock's hit area has no hover name: the pointer entering it writes the time, GB11).</param>
/// <param name="Silent">True for a button made with no press and release sound (the clock's hit area, GB11; GB6 for the others).</param>
public sealed record AreaBarButtonSpec(AreaBarButton Button, AreaBarStrip Strip, int X, int Y, int Art, AreaBarButtonKind Kind, int HoverMessage, bool Silent = false);

/// <summary>
/// ARC-UI-018: the layout of the original's in-game interface bars, as the 1.0.7.4 executable builds it (ledger GB1–GB7): the two
/// strip windows with their art, the ten buttons with their screen position, art number, kind and hover message, and the button
/// sounds. Godot-free.
/// </summary>
public static class AreaGameBarLayout
{
    public const int ScreenWidth = 800, ScreenHeight = 600;
    public const int TopArt = 185, BottomArt = 184;
    public const int TopHeight = 41, BottomTop = 441, BottomHeight = 159;
    /// <summary>The bar buttons' sounds (GB6): the press plays 3000 and the release over the button 3001; the pointer entering or
    /// leaving plays nothing.</summary>
    public const int PressSound = 3000, ReleaseSound = 3001;
    /// <summary>The menu windows' text-only buttons (GB7): the pointer entering one plays 3026, a press 3027, a release nothing.</summary>
    public const int MenuHoverSound = 3026, MenuPressSound = 3027;
    /// <summary>ARC-UI-024: the PC's gauges' vial art (PA1): the fill art of health (18), health while poisoned (17) and fatigue
    /// (19), each 28 × 96, and the empty vial (20); the gauges draw frame 0 of each.</summary>
    public const int HealthVialArt = 18, PoisonedVialArt = 17, FatigueVialArt = 19, EmptyVialArt = 20;
    /// <summary>ARC-UI-024: the gauges' rectangles on the screen (0x5C63D8, CH7).</summary>
    public static readonly (int X, int Y, int Width, int Height) HealthGauge = (14, 472, 28, 88), FatigueGauge = (754, 473, 28, 88);
    /// <summary>ARC-UI-024: the hovered critter's image in the message window (PA6): its top left on the screen and, for a
    /// portrait, the portrait's own 64 × 64 size; the name goes in the panel's first line rectangle (0x5C70C8, the message window's
    /// object window, ARC-UI-057).</summary>
    public static readonly (int X, int Y) HoverImage = (217, 510);
    public const int HoverPortraitSize = 64;

    public static (int X, int Y, int Width, int Height) StripRect(AreaBarStrip strip) =>
        strip == AreaBarStrip.Top ? (0, 0, ScreenWidth, TopHeight) : (0, BottomTop, ScreenWidth, BottomHeight);

    public static int StripArt(AreaBarStrip strip) => strip == AreaBarStrip.Top ? TopArt : BottomArt;

    /// <summary>The buttons (GB2): bottom strip Skills, Spells, Combat, Schematics; top strip Logbook, Character, Inventory, Map, Fate
    /// Points and Sleep. The art here is the one each button is made with; the Character, Logbook, Inventory and Map buttons' art follows
    /// the game's light callbacks (<see cref="AreaBarLights"/>, ARC-UI-1364: the Map button starts with the town map art 193 and takes
    /// the world map art 194 while the hero's sector has no town map).</summary>
    public static readonly IReadOnlyList<AreaBarButtonSpec> Buttons =
    [
        new(AreaBarButton.Skills, AreaBarStrip.Bottom, 693, 456, 472, AreaBarButtonKind.Toggle, 1001),
        new(AreaBarButton.Spells, AreaBarStrip.Bottom, 649, 494, 473, AreaBarButtonKind.Toggle, 1000),
        new(AreaBarButton.Combat, AreaBarStrip.Bottom, 86, 457, 470, AreaBarButtonKind.Push, 1002),
        new(AreaBarButton.Schematics, AreaBarStrip.Bottom, 693, 539, 471, AreaBarButtonKind.Push, 1003),
        new(AreaBarButton.Logbook, AreaBarStrip.Top, 41, 2, 187, AreaBarButtonKind.Push, 1004),
        new(AreaBarButton.Character, AreaBarStrip.Top, 4, 2, 169, AreaBarButtonKind.Push, 1005),
        new(AreaBarButton.Inventory, AreaBarStrip.Top, 115, 2, 186, AreaBarButtonKind.Push, 1006),
        new(AreaBarButton.Map, AreaBarStrip.Top, 78, 2, 193, AreaBarButtonKind.Push, 1007),
        new(AreaBarButton.FatePoints, AreaBarStrip.Top, 157, 9, 137, AreaBarButtonKind.Push, 1008),
        new(AreaBarButton.Sleep, AreaBarStrip.Top, 605, 9, 137, AreaBarButtonKind.Push, 1009),
    ];

    /// <summary>ARC-UI-1111 (GB11): the invisible push button over the clock window (0x54ABD0 from the interface init: art -1, the window's
    /// 128 × 30 rectangle, all four sounds -1). It is not one of the ten art buttons of <see cref="Buttons"/>.</summary>
    public static readonly AreaBarButtonSpec ClockSpec =
        new(AreaBarButton.Clock, AreaBarStrip.Top, AreaClockLayout.WindowX, AreaClockLayout.WindowY, -1, AreaBarButtonKind.Push, -1, Silent: true);

    public static AreaBarButtonSpec Spec(AreaBarButton button) => button == AreaBarButton.Clock ? ClockSpec : Buttons.First(spec => spec.Button == button);

    /// <summary>Every interface art number the bars draw (the clock's, ARC-UI-1111, and the lights' idle and lit arts, ARC-UI-1364, and a hovered critter's bars among them).</summary>
    public static IReadOnlyList<int> ArtNumbers { get; } =
        [.. new[] { TopArt, BottomArt }.Concat(Buttons.Select(spec => spec.Art)).Concat([HealthVialArt, PoisonedVialArt, FatigueVialArt, EmptyVialArt])
            .Concat(AreaBarLights.ArtNumbers).Concat(AreaClockLayout.ArtNumbers).Concat(AreaExperienceStripLayout.ArtNumbers)
            .Concat(Steamwoven.KitGauges.HoverBars).Distinct()];

    /// <summary>The frame a button draws (GB4): idle frame 0; down advances one frame and hovered two, each step wrapping to frame 0
    /// past the art's last frame (so a two-frame art shows frame 0 when hovered, a one-frame art always frame 0).</summary>
    public static int Frame(AreaBarButtonLook look, int frames)
    {
        if (frames <= 0) throw new ArgumentOutOfRangeException(nameof(frames));
        var steps = look switch { AreaBarButtonLook.Down => 1, AreaBarButtonLook.Hovered => 2, _ => 0 };
        var frame = 0;
        for (var i = 0; i < steps; i++) frame = frame + 1 >= frames ? 0 : frame + 1;
        return frame;
    }
}

/// <summary>What one pointer event on the bars did: the sounds to play in order, the button whose function runs (a push button's
/// release over it, either change of a toggle), and whether the pointer's leave clears the hover text (<see cref="HoverCleared"/>). <see cref="LetGo"/> is the other toggle of the Spells/Skills pair that a toggle turning on let go silently (the host
/// sets it on again when it refuses the press). <see cref="WritesClock"/>: the pointer entered the clock, which writes its time and date once
/// (GB11).</summary>
public sealed record AreaBarEffect(IReadOnlyList<int> Sounds, AreaBarButton? Act, bool HoverCleared, AreaBarButton? LetGo = null,
    bool WritesClock = false)
{
    public static AreaBarEffect None { get; } = new([], null, false);
}

/// <summary>
/// ARC-UI-018: the pointer state of the original's interface-bar buttons, Godot-free (ledger GB3–GB6, the original's button library
/// at 0x537B50–0x5385C0 and the in-game filter 0x54B5D0/0x54DC80). A push button goes down on a press (sound 3000) and acts on the
/// release over it (sound 3001); a release elsewhere only lets it go. A toggle flips on each press: on plays 3000, off 3001, and the
/// host acts on both. Spells and Skills are one choice: turning one on lets the other go silently. The pointer entering a button shows
/// its hover frame (not while it is down) and keeps its hover message, which the host writes when the pointer rests (R6445-5); leaving clears both. A held push button shows down while the
/// pointer is over it and idle away from it, and no other button takes the pointer until the release. Caller-serialized.
/// </summary>
public sealed class AreaGameBar
{
    private readonly HashSet<AreaBarButton> _on = [];

    /// <summary>ARC-UI-1364: the lit state of the Character, Logbook, Map and Inventory buttons and the Map button's face (GB15); kept by
    /// the host, which applies the game's events to it. <see cref="Reset"/> leaves it alone: it forgets the pointer only.</summary>
    public AreaBarLights Lights { get; } = new();

    /// <summary>Whether the bar's filter passes no button event now: another participant has the turn in a round (0x54B5D0, 0x54C8E0; GB12).
    /// The button library runs before it, so the frames and the sounds stay, and so does the leave (0x54DC80).</summary>
    public Func<bool>? Refuses { get; set; }

    /// <summary>The button the pointer is over; null none.</summary>
    public AreaBarButton? Hovered { get; private set; }
    /// <summary>The push button held down by the pointer; null none.</summary>
    public AreaBarButton? Held { get; private set; }
    /// <summary>The message of the button under the pointer, which each rest of the pointer writes (GB5, 0x64C674); null none.</summary>
    public int? HoverMessage { get; private set; }

    // The button the pointer came onto while another was held: it takes the pointer with the first move after the release.
    private AreaBarButton? _passed;

    public bool IsOn(AreaBarButton button) => _on.Contains(button);

    public AreaBarButtonLook Look(AreaBarButton button) =>
        _on.Contains(button) || (Held == button && Hovered == button) ? AreaBarButtonLook.Down
        : Held is null && Hovered == button ? AreaBarButtonLook.Hovered : AreaBarButtonLook.Idle;

    /// <summary>The pointer entered <paramref name="button"/>. While a push button is held only that button takes the pointer (it
    /// shows down again over it, idle away from it).</summary>
    public AreaBarEffect Enter(AreaBarButton button)
    {
        if (Held is { } held && held != button) { _passed = button; return AreaBarEffect.None; }
        _passed = null;
        Hovered = button;
        HoverMessage = null;
        // An entry refused is not made up for when the turn comes back: the pointer has to enter again.
        if (Refuses?.Invoke() == true) return AreaBarEffect.None;
        if (button == AreaBarButton.Clock) return AreaBarEffect.None with { WritesClock = true };
        var message = AreaGameBarLayout.Spec(button).HoverMessage;
        HoverMessage = message >= 0 ? message : null;
        return AreaBarEffect.None;
    }

    /// <summary>The pointer moved: a button it came onto while another was held takes it now, when that one was let go (the original posts
    /// the enter with the first move after the release, 0x538220).</summary>
    public AreaBarEffect Moved() => Held is null && _passed is { } passed ? Enter(passed) : AreaBarEffect.None;

    /// <summary>The pointer left <paramref name="button"/>: its hover message is cleared (0x54DC80).</summary>
    public AreaBarEffect Exit(AreaBarButton button)
    {
        if (_passed == button) _passed = null;
        if (Hovered != button) return AreaBarEffect.None;
        Hovered = null; HoverMessage = null;
        return new([], null, true);
    }

    /// <summary>A left press on <paramref name="button"/>.</summary>
    public AreaBarEffect Press(AreaBarButton button)
    {
        var spec = AreaGameBarLayout.Spec(button);
        if (spec.Kind == AreaBarButtonKind.Push)
        {
            Held = button;
            return spec.Silent ? AreaBarEffect.None : new([AreaGameBarLayout.PressSound], null, false);
        }
        // Refused, the pair stays as it is: the original's toggle flips its drawing without its pane (GB12, a display slip fixed in both rule modes).
        if (Refuses?.Invoke() == true) return new([IsOn(button) ? AreaGameBarLayout.ReleaseSound : AreaGameBarLayout.PressSound], null, false);
        if (_on.Remove(button)) return new([AreaGameBarLayout.ReleaseSound], button, false);
        _on.Add(button);
        // The other of the Spells/Skills pair goes up without a sound (the filter sets its state, GB3).
        var other = button == AreaBarButton.Spells ? AreaBarButton.Skills : AreaBarButton.Spells;
        var letGo = _on.Remove(other) ? other : (AreaBarButton?)null;
        return new([AreaGameBarLayout.PressSound], button, false, letGo);
    }

    /// <summary>The left button was released; <paramref name="over"/> is the button under the pointer then (null none).</summary>
    public AreaBarEffect Release(AreaBarButton? over)
    {
        if (Held is not { } held) return AreaBarEffect.None;
        Held = null;
        // The filter tests the clock only when the pointer enters it: a click on it does nothing (GB11).
        if (over != held || held == AreaBarButton.Clock) return AreaBarEffect.None;
        return new(AreaGameBarLayout.Spec(held).Silent ? [] : [AreaGameBarLayout.ReleaseSound], Refuses?.Invoke() == true ? null : held, false);
    }

    /// <summary>Forgets the pointer (hover, held button and hover message) and keeps the toggles: the bars were hidden, so no
    /// leave or release reaches them.</summary>
    public void Reset()
    {
        Hovered = null; Held = null; HoverMessage = null; _passed = null;
    }

    /// <summary>Sets a toggle without a sound or an action, for the host to follow its own state (a pane closed by its key).</summary>
    public void SetOn(AreaBarButton button, bool on)
    {
        if (AreaGameBarLayout.Spec(button).Kind != AreaBarButtonKind.Toggle) throw new ArgumentOutOfRangeException(nameof(button));
        if (on) _on.Add(button); else _on.Remove(button);
    }
}

/// <summary>The hover names of the bar buttons: the installed <c>mes\intgame.mes</c> 1000–1009 when it reads, otherwise the project's
/// English text with the reason in <see cref="Detail"/>. ARC-UI-035: also a spell hint's labels (intgame.mes 59 the cost, 73 the
/// minimum willpower, 74 and 75 the maintenance's "second" and "seconds", HK20) and the skill-bar buttons' names (<c>mes\skill_ui.mes</c>
/// 100–103, 0x57A700, which a hover in a pane mode writes). Godot-free.</summary>
public sealed class AreaGameBarTexts
{
    public const string IntgamePath = "mes/intgame.mes", SkillUiPath = "mes/skill_ui.mes";
    /// <summary>The spell hint's labels in <c>intgame.mes</c>.</summary>
    public const int CostLabel = 59, WillpowerLabel = 73, SecondLabel = 74, SecondsLabel = 75;
    /// <summary>ARC-COMBAT-1943 (0x54ED30): line 25 of <c>intgame.mes</c>, the message bar's line (text kind 6) of a click that would attack while the hero is in Body of Air.</summary>
    public const int BodyOfAirMessage = 25;
    /// <summary>Line 24 of <c>intgame.mes</c>: the hero cannot leave combat mode while somebody fights him (0x54EBF0, ledger VC59).</summary>
    public const int UnderAttackMessage = 24;
    /// <summary>ARC-UI-4260 (ledger BU1, 0x57CB10 through 0x557670): line 2000 of <c>intgame.mes</c>, printed in place of the loot window of a dead NPC that holds no item.</summary>
    public const int EmptyBodyMessage = 2000;
    /// <summary>ARC-INPUT-2563 (0x4445A0 → hook 0x4606C0 → 0x557730, argument 0): line 3000 of <c>intgame.mes</c>, the message bar's line (kind 6) of an Alt click on an object more than one tile away; printed only when the file holds it.</summary>
    public const int FarPullMessage = 3000;
    /// <summary>Line 4000 of <c>intgame.mes</c> (0x57E8D0): the message bar's line (kind 6) of an item that goes back because a hotkey entry already holds one of its prototype.</summary>
    public const int SameKindOnBarMessage = 4000;
    /// <summary>The first skill-bar button name in <c>skill_ui.mes</c> (the skill bar init 0x579ED5..0x579F1C: 100 + button).</summary>
    public const int FirstSkillButtonName = 100;
    private const int MaxText = 64;
    private static readonly IReadOnlyDictionary<int, string> ProjectText = new Dictionary<int, string>
    {
        [1000] = "Spells", [1001] = "Skills", [1002] = "Combat Toggle", [1003] = "Schematics", [1004] = "Log Book", [SameKindOnBarMessage] = "The hotkey bar already holds an item of this kind.",
        [1005] = "Character Editor", [1006] = "Inventory", [1007] = "Maps", [1008] = "Fate Points", [1009] = "Sleep",
        // ARC-UI-1111 (GB11): the labels of the clock's time and date line.
        [AreaClockLayout.TimeMessage] = "Time", [AreaClockLayout.DateMessage] = "Date",
        [EmptyBodyMessage] = "There is nothing on the body", // the project's words until the game's file reads
        [FarPullMessage] = "That is too far away", // the project's words until the game's file reads
        [UnderAttackMessage] = "You cannot put the weapon away while you are under attack", // the project's words until the game's file reads
        [BodyOfAirMessage] = "You cannot attack in this form", // the project's words until the game's file reads
        [CostLabel] = "Fatigue cost", [WillpowerLabel] = "Minimum willpower", [SecondLabel] = "second", [SecondsLabel] = "seconds",
        // ARC-UI-107: the lock line of a hovered portal or container (the project's words until the game's file reads).
        [AreaHoverWindow.LockedMessage] = "Locked", [AreaHoverWindow.UnlockedMessage] = "Unlocked", [AreaHoverWindow.JammedMessage] = "Jammed",
        [AreaHoverWindow.HeldMessage] = "Magically held",
        // ARC-UI-109: the second line of a hovered critter's window (the project's words until the game's file reads): the level and reaction
        // labels, the dead line, the alignment and sneak labels and the five sneak states from "seen" (42) to "hidden" (38).
        [AreaHoverWindow.LevelMessage] = "Level", [AreaHoverWindow.ReactionMessage] = "Reaction", [AreaHoverWindow.DeadMessage] = "Dead",
        [AreaHoverWindow.AlignmentMessage] = "Alignment", [AreaHoverWindow.SneakMessage] = "Sneak",
        [AreaHoverWindow.SneakSeenMessage] = "Noticed", [AreaHoverWindow.SneakSeenMessage - 1] = "Nearly noticed",
        [AreaHoverWindow.SneakSeenMessage - 2] = "Close", [AreaHoverWindow.SneakSeenMessage - 3] = "Far", [AreaHoverWindow.SneakHiddenMessage] = "Hidden",
        // ARC-UI-1924 (IW46): the weapon and armour stat lines' labels (the project's words until the game's file reads; 59, the fatigue damage line's label, is the spell hint's cost label too).
        [AreaStatLines.WeaponTitleMessage] = "Damage", [AreaStatLines.WeaponNormalMessage] = "Normal", [AreaStatLines.WeaponElectricalMessage] = "Electrical",
        [AreaStatLines.WeaponFireMessage] = "Fire", [AreaStatLines.WeaponPoisonMessage] = "Poison", [AreaStatLines.SkillMessage] = "Skill", [AreaStatLines.ArmourTitleMessage] = "Armor",
        [AreaStatLines.ArmourNormalMessage] = "Normal", [AreaStatLines.ArmourMagicMessage] = "Magic", [AreaStatLines.ArmourElectricalMessage] = "Electrical",
        [AreaStatLines.ArmourFireMessage] = "Fire", [AreaStatLines.ArmourPoisonMessage] = "Poison", [AreaStatLines.ArmourClassMessage] = "Armor class",
        // ARC-UI-124: the combat panel's label above the hit chance when no term made the check harder.
        [AreaCombatPanelLayout.ToHitMessage] = "To Hit:",
        // ARC-UI-108: the item window's labels (0x554F10, 0x555910, 0x555B50): the project's words until the game's file reads.
        [AreaItemWindowLines.PowerMessage] = "Magick power", [AreaItemWindowLines.TechMessage] = "Tech failure adj.", [AreaItemWindowLines.WeightMessage] = "Weight",
        [AreaItemWindowLines.StoneMessage] = "stone", [AreaItemWindowLines.QuantityMessage] = "Quantity", [AreaItemWindowLines.KeysMessage] = "Keys",
        [AreaItemWindowLines.SpeedMessage] = "Speed", [AreaItemWindowLines.UsesMessage] = "Uses", [AreaItemWindowLines.DamageMessage] = "D",
        [AreaItemWindowLines.FatigueDamageMessage] = "FT", [AreaItemWindowLines.ToHitMessage] = "TH", [AreaItemWindowLines.RangeMessage] = "RNG",
        [AreaItemWindowLines.PoisonDamageMessage] = "PD", [AreaItemWindowLines.FireDamageMessage] = "FD", [AreaItemWindowLines.ElectricalDamageMessage] = "ED",
        [AreaItemWindowLines.ArmorClassMessage] = "AC", [AreaItemWindowLines.DamageResistanceMessage] = "DR", [AreaItemWindowLines.PoisonResistanceMessage] = "PR",
        [AreaItemWindowLines.FireResistanceMessage] = "FR", [AreaItemWindowLines.ElectricalResistanceMessage] = "ER",
        [AreaItemWindowLines.MagicResistanceMessage] = "MR", [AreaItemWindowLines.NoisePenaltyMessage] = "NP",
        [AreaItemWindowLines.LockpickBonusMessage] = "Bonus to Pick Locks skill", [AreaItemWindowLines.HealBonusMessage] = "Bonus to Heal skill",
    };
    /// <summary>ARC-UI-109 (OH11): the reaction categories' names, entries 0..6 of <c>mes\reaction.mes</c> (0x4C1010; love first, hatred last).</summary>
    public const string ReactionPath = "mes/reaction.mes";
    private static readonly IReadOnlyList<string> ProjectReactionNames = ["Love", "Amiable", "Courteous", "Neutral", "Suspicious", "Dislike", "Hatred"];
    private readonly IReadOnlyDictionary<int, string> _reactionNames = new Dictionary<int, string>();
    private static readonly IReadOnlyList<string> ProjectSkillButtonNames = ["Prowling", "Pick Pocket", "Disarm Traps", "Repair"];
    private readonly IReadOnlyDictionary<int, string> _game;
    private readonly IReadOnlyDictionary<int, string> _skillButtons;
    // The lines that tell how a skill's work ended, and of a target that cannot be robbed (skill_ui.mes).
    private static readonly IReadOnlyDictionary<int, string> ProjectSkillLines = new Dictionary<int, string>
    {
        [Arcanum.Simulation.Skills.SkillResultLines.Success] = "Success",
        [Arcanum.Simulation.Skills.SkillResultLines.Failure] = "Failure",
        [Arcanum.Simulation.Skills.SkillResultLines.NothingToRepair] = "Nothing to repair",
        [Arcanum.Simulation.Skills.SkillResultLines.LockSuccess] = "The lock yields",
        [Arcanum.Simulation.Skills.SkillResultLines.LockFailure] = "The lock holds",
        [Arcanum.Simulation.Skills.SkillResultLines.TrapSuccess] = "The trap is disarmed",
        [Arcanum.Simulation.Skills.SkillResultLines.TrapFailure] = "No trap was disarmed",
        [Arcanum.Simulation.Skills.PickPocketRules.NotAllowedLine] = "That pocket cannot be picked",
    };
    private readonly IReadOnlyDictionary<int, string> _skillLines;

    private AreaGameBarTexts(IReadOnlyDictionary<int, string> game, bool fromGame, string detail, IReadOnlyDictionary<int, string>? skillButtons = null,
        IReadOnlyDictionary<int, string>? skillLines = null, IReadOnlyDictionary<int, string>? reactionNames = null)
    {
        _game = game; FromGame = fromGame; Detail = detail; _skillButtons = skillButtons ?? new Dictionary<int, string>();
        _skillLines = skillLines ?? new Dictionary<int, string>(); _reactionNames = reactionNames ?? new Dictionary<int, string>();
    }

    /// <summary>True when the file read and gave at least one name; <see cref="GameCount"/> says how many.</summary>
    public bool FromGame { get; }
    public string Detail { get; }
    /// <summary>The names the game's file gave (of <see cref="Count"/>).</summary>
    public int GameCount => _game.Count;
    public static int Count => ProjectText.Count;

    public static AreaGameBarTexts Project(string reason) => new(new Dictionary<int, string>(), false, reason ?? throw new ArgumentNullException(nameof(reason)));

    /// <summary>ARC-UI-3231: the texts alone, read from the game folder of <paramref name="modulePath"/> without the bars' art (the menu's editor writes the spell hint
    /// before any game bar exists); a folder that did not read gives the project's text.</summary>
    public static AreaGameBarTexts LoadModule(string modulePath)
    {
        ArgumentNullException.ThrowIfNull(modulePath);
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready) return Project($"not read ({found.Status} {found.Detail})");
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return Project($"not read (content stack {opened.Status})");
        using var stack = opened.Stack!;
        return Load(stack);
    }

    /// <summary>Reads <c>mes\intgame.mes</c> as the original's interface init does (game start); any failure gives the project's text.</summary>
    public static AreaGameBarTexts Load(ContentStack stack)
    {
        ArgumentNullException.ThrowIfNull(stack);
        if (AreaStartingHero.Table(stack, IntgamePath, ContentLoadPhase.GameStart, required: true, out var detail) is not { } table)
            return Project($"{IntgamePath} not read ({detail})");
        var kept = new Dictionary<int, string>();
        foreach (var number in ProjectText.Keys)
            if (Decoded(table, number) is { } text) kept[number] = text;
        // skill_ui.mes is the skill bar's own file (read at its init, 0x579ED5): a failure keeps the project's names.
        var buttons = new Dictionary<int, string>();
        var lines = new Dictionary<int, string>();
        var skillDetail = "";
        if (AreaStartingHero.Table(stack, SkillUiPath, ContentLoadPhase.GameStart, required: true, out var skillRead) is { } skillUi)
        {
            for (var button = 0; button < ProjectSkillButtonNames.Count; button++)
                if (Decoded(skillUi, FirstSkillButtonName + button) is { } name) buttons[button] = name;
            foreach (var number in ProjectSkillLines.Keys)
                if (Decoded(skillUi, number) is { } line) lines[number] = line;
            skillDetail = $"; {SkillUiPath}: {buttons.Count} of {ProjectSkillButtonNames.Count} names, {lines.Count} of {ProjectSkillLines.Count} lines";
        }
        else skillDetail = $"; {SkillUiPath} not read ({skillRead})";
        // reaction.mes (0x4C0BD0) holds the category names; a failure keeps the project's.
        var names = new Dictionary<int, string>();
        if (AreaStartingHero.Table(stack, ReactionPath, ContentLoadPhase.GameStart, required: true, out var reactionRead) is { } reactions)
        {
            for (var category = 0; category < ProjectReactionNames.Count; category++)
                if (Decoded(reactions, category) is { } name) names[category] = name;
            skillDetail += $"; {ReactionPath}: {names.Count} of {ProjectReactionNames.Count} names";
        }
        else skillDetail += $"; {ReactionPath} not read ({reactionRead})";
        return new(kept, kept.Count > 0, $"{IntgamePath}: {kept.Count} of {ProjectText.Count} texts{skillDetail}", buttons, lines, names);
    }

    private static string? Decoded(MesFile table, int number) =>
        table.Find(number) is { } message && MesText.Decode(message, AreaHoverIndex.TextProfile) is { Status: MesDecodeStatus.Decoded, Text: { Length: > 0 and <= MaxText } text }
            ? text : null;

    /// <summary>ARC-INPUT-2563: the line the callback 0x557730 prints for the far Alt pull (entry 3000 + 0 of intgame.mes; the original prints nothing when the file lacks it, here the project's words stand in).</summary>
    [OriginalFunction(0x557730, OriginalFunctionScope.Partial)]
    public string FarPullLine() => Text(FarPullMessage);

    public string Text(int message) => _game.GetValueOrDefault(message) ?? ProjectText.GetValueOrDefault(message, $"[{message}]");

    /// <summary>ARC-UI-035: a skill-bar button's name (<c>skill_ui.mes</c> 100 + button, 0x57A700), else the project's.</summary>
    public string SkillButtonName(int button) =>
        _skillButtons.GetValueOrDefault(button) ?? (button is >= 0 and < 4 ? ProjectSkillButtonNames[button] : $"[skill button {button}]");

    /// <summary>ARC-SKILLS-010: a pick-pocket line of the skill bar (<c>skill_ui.mes</c> 500, 501, 525), else the project's.</summary>
    public string SkillLine(int number) => _skillLines.GetValueOrDefault(number) ?? ProjectSkillLines.GetValueOrDefault(number, $"[{number}]");

    /// <summary>ARC-UI-109 (OH11): the name of reaction category 0 (love) .. 6 (hatred), <c>mes\reaction.mes</c> or the project's.</summary>
    public string ReactionName(int category) =>
        _reactionNames.GetValueOrDefault(category) ?? (category is >= 0 and < 7 ? ProjectReactionNames[category] : $"[reaction {category}]");

    /// <summary>How many of the pick-pocket lines the game's file gave.</summary>
    public int GameSkillLineCount => _skillLines.Count;

    /// <summary>How many skill-bar button names the game's file gave.</summary>
    public int GameSkillButtonCount => _skillButtons.Count;
}

public enum AreaInterfaceArtStatus { Ready, Unnamed, MissingFile, Unreadable, LimitExceeded }

/// <param name="Name">The file name <c>interface.mes</c> gives the number; null when it names none.</param>
/// <param name="FramesPerSecond">The art header's frame rate (ARC-UI-056: an animated cursor's).</param>
/// <param name="Identity">ARC-DEV-242: the HD pack key of the file (hash and length of the whole file, name hash); null unless read.</param>
public sealed record AreaInterfaceArtLoad(int Number, AreaInterfaceArtStatus Status, string? Name, IReadOnlyList<AreaInterfaceFrame> Frames, string Detail,
    int FramesPerSecond = 0, Arcanum.Data.Hd.HdInterfaceArtIdentity? Identity = null);

/// <summary>Explicit limits of the interface art one load reads: one file's size, frames per file and the pixels of all files.</summary>
public sealed record AreaInterfaceArtLimits(int MaxFileBytes = 4 * 1048576, int MaxFrames = 32, long MaxRgbaBytes = 16L * 1048576);

/// <summary>
/// ARC-UI-018: interface art by its number, as the original names it (ledger GB1): the art library's init reads
/// <c>art\interface\interface.mes</c> (at game start), and an interface art id's file is <c>art\interface\</c> + the message of its
/// number; the frames are drawn with palette slot 0. Each file is read from the content stack's winner. Godot-free.
/// </summary>
public static class AreaInterfaceArt
{
    public const string IndexPath = "art/interface/interface.mes";
    public const string Folder = "art/interface/";

    /// <summary>Reads the interface art of <paramref name="numbers"/>; each number gets its own outcome.</summary>
    public static IReadOnlyDictionary<int, AreaInterfaceArtLoad> Load(ContentStack stack, IEnumerable<int> numbers, AreaInterfaceArtLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(numbers);
        limits ??= new();
        if (limits.MaxFileBytes <= 0 || limits.MaxFrames <= 0 || limits.MaxRgbaBytes <= 0) throw new ArgumentOutOfRangeException(nameof(limits));
        var index = AreaStartingHero.Table(stack, IndexPath, ContentLoadPhase.GameStart, required: true, out var indexDetail);
        var loads = new Dictionary<int, AreaInterfaceArtLoad>();
        long rgbaBytes = 0;
        foreach (var number in numbers.Distinct())
        {
            if (index is null) { loads[number] = new(number, AreaInterfaceArtStatus.Unnamed, null, [], indexDetail ?? IndexPath); continue; }
            var load = Read(stack, index, number, limits, limits.MaxRgbaBytes - rgbaBytes);
            rgbaBytes += load.Frames.Sum(frame => (long)frame.Rgba.Length);
            loads[number] = load;
        }
        return loads;
    }

    /// <summary>The file name of an interface art number: its <c>interface.mes</c> message, trimmed; null when it has none.</summary>
    public static string? Name(MesFile index, int number)
    {
        ArgumentNullException.ThrowIfNull(index);
        return index.Find(number) is { } message && MesText.Decode(message, AreaHoverIndex.TextProfile) is { Status: MesDecodeStatus.Decoded, Text: { } text }
            && text.Trim() is { Length: > 0 } name ? name : null;
    }

    /// <summary>ARC-DEV-242: one interface ART file by its file name (<c>IntBotom.ART</c>), not through <c>interface.mes</c>; number 0 in the result.
    /// ARC-UI-3503: a name that is a path under <c>art/</c> (the default font <c>art/morph15font.art</c>) is read from that path.</summary>
    public static AreaInterfaceArtLoad LoadNamed(ContentStack stack, string fileName, AreaInterfaceArtLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stack); ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        limits ??= new();
        return ReadFile(stack, 0, fileName.Trim(), limits, limits.MaxRgbaBytes);
    }

    private static AreaInterfaceArtLoad Read(ContentStack stack, MesFile index, int number, AreaInterfaceArtLimits limits, long rgbaLeft)
    {
        if (Name(index, number) is not { } name) return new(number, AreaInterfaceArtStatus.Unnamed, null, [], $"{IndexPath} has no message {number}");
        return ReadFile(stack, number, name, limits, rgbaLeft);
    }

    private static AreaInterfaceArtLoad ReadFile(ContentStack stack, int number, string name, AreaInterfaceArtLimits limits, long rgbaLeft)
    {
        var path = name.StartsWith(Arcanum.Data.Hd.HdInterfaceKey.ArtRoot, StringComparison.OrdinalIgnoreCase) ? name : Folder + name;
        if (stack.Resolve(path).Winner is not { } winner) return new(number, AreaInterfaceArtStatus.MissingFile, name, [], path);
        if (winner.Length > limits.MaxFileBytes) return new(number, AreaInterfaceArtStatus.LimitExceeded, name, [], $"{path} {winner.Length} bytes");
        var read = stack.Read(winner);
        if (read.Status != ContentReadStatus.Read || read.Bytes is not { } bytes) return new(number, AreaInterfaceArtStatus.Unreadable, name, [], $"{path} {read.Status}");
        try
        {
            var options = new ArtDecoderOptions { AllowTrailingBytes = true };
            var metadata = ArtDecoder.Inspect(bytes, options);
            var count = metadata.Header.FramesPerGroup;
            if (count <= 0 || count > limits.MaxFrames) return new(number, AreaInterfaceArtStatus.LimitExceeded, name, [], $"{path} {count} frames");
            var frames = new List<AreaInterfaceFrame>(count);
            var identity = Arcanum.Data.Hd.HdInterfaceKey.Identity(name, bytes);
            // ARC-UI-5252 (SWI-RUN-3): an art whose pack frame adds shapes the original does not show asks the pack nothing and draws its original frame.
            var original = HdOriginalFrameArts.Contains(name);
            long total = 0;
            for (var i = 0; i < count; i++)
            {
                var frame = ArtDecoder.Decode(bytes, new ArtFrameSelection(0, i, 0), options);
                total += frame.Rgba.Count;
                if (total > rgbaLeft) return new(number, AreaInterfaceArtStatus.LimitExceeded, name, [], $"{path}: more than {limits.MaxRgbaBytes} bytes of pixels");
                var rgba = frame.Rgba.ToArray();
                frames.Add(UiSourceArtNames.Note(new(frame.Width, frame.Height, rgba, frame.Frame.HotX, frame.Frame.HotY,
                    original ? null : Arcanum.Data.Hd.HdInterfaceKey.Query(identity, i, frame.Width, frame.Height, rgba)), UiSourceArtNames.ArtLabel(number, name, i)));
            }
            // ARC-UI-4283: the text font (art 229) is the one the HD text font replaces while the HD interface is on.
            if (AreaHdText.IsTargetArt(number, name)) AreaHdText.Mark(frames);
            AreaHdFontPlaces.Mark(frames, number, name);
            return new(number, AreaInterfaceArtStatus.Ready, name, frames, $"{path} {count} frames", metadata.Header.FramesPerSecond,
                identity);
        }
        catch (ArtException error)
        {
            return new(number, AreaInterfaceArtStatus.Unreadable, name, [], $"{path} {error.Message}");
        }
    }
}

/// <summary>ARC-UI-018: what the bars draw from the game folder: their interface art and their hover names. Godot-free.</summary>
public sealed record AreaGameBarContent(IReadOnlyDictionary<int, AreaInterfaceArtLoad> Art, AreaGameBarTexts Texts, string Detail)
{
    /// <summary>Every interface art number read for the bars: theirs (<see cref="AreaGameBarLayout.ArtNumbers"/>), the message
    /// window's (<see cref="AreaMessageLayout.ArtNumbers"/>, ARC-UI-023) and the maintain bar's slots
    /// (<see cref="AreaMaintainBarLayout.ArtNumbers"/>, ARC-MAGIC-026) the combat lamp panel's (<see cref="AreaCombatLampLayout.ArtNumbers"/>, ARC-UI-1888). ARC-UI-3143: the window arts whose wood the generated backdrops took their tone from are no longer read here.</summary>
    public static IReadOnlyList<int> ArtNumbers { get; } =
        [.. AreaGameBarLayout.ArtNumbers.Concat(AreaMessageLayout.ArtNumbers).Concat(AreaMaintainBarLayout.ArtNumbers).Concat(AreaCombatLampLayout.ArtNumbers).Distinct()];

    /// <summary>True when every art number of <see cref="ArtNumbers"/> read.</summary>
    public bool ArtReady => ArtNumbers.All(number => Art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready);

    /// <summary>No game folder (the self-test): no art, the project's texts.</summary>
    public static AreaGameBarContent Empty(string reason) => new(new Dictionary<int, AreaInterfaceArtLoad>(), AreaGameBarTexts.Project(reason), reason);

    /// <summary>Reads the bars' art and texts from the game folder of <paramref name="modulePath"/>; failures are reported, never thrown.</summary>
    public static AreaGameBarContent Load(string modulePath)
    {
        ArgumentNullException.ThrowIfNull(modulePath);
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready) return Empty($"not read ({found.Status} {found.Detail})");
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return Empty($"not read (content stack {opened.Status})");
        using var stack = opened.Stack!;
        var art = AreaInterfaceArt.Load(stack, ArtNumbers);
        var texts = AreaGameBarTexts.Load(stack);
        var failed = art.Values.Where(load => load.Status != AreaInterfaceArtStatus.Ready).Select(load => $"{load.Number} {load.Status} {load.Detail}").ToArray();
        return new(art, texts, $"art {art.Count - failed.Length}/{art.Count} read{(failed.Length == 0 ? "" : " (" + string.Join("; ", failed) + ")")}; {texts.Detail}");
    }
}
