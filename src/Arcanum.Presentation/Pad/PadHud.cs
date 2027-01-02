using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Travel;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>A companion as the HUD of the pad shows them.</summary>
public sealed record PadHudCompanion(string Name, AreaLife Life);

/// <summary>What the HUD of the pad tells: the values of the original two strips, read from the running game.</summary>
/// <param name="Counter">The counter beside the weapon: its ammunition, its store of magick, else the gold.</param>
/// <param name="GameMs">The game time.</param>
public sealed record PadHudFacts(AreaLife Life, FateState Fate, BarCounter3 Counter, long GameMs)
{
    public bool Prowls { get; init; }
    /// <summary>The hero is in combat mode or a round runs.</summary>
    public bool Fights { get; init; }
    /// <summary>The points the hero has left on their own turn; null at any other time.</summary>
    public int? Points { get; init; }
    /// <summary>What the chosen step or blow takes of them, also where it is more than the hero has.</summary>
    public int Takes { get; init; }
    /// <summary>The step of the lights that run while another one acts (<see cref="PadTurnLamps.Cue"/>).</summary>
    public int Cue { get; init; }
    /// <summary>What of <see cref="Takes"/> is the way, and what the rest is for (<see cref="PadTurnLamps.Act"/>).</summary>
    public int Way { get; init; }
    public string? Act { get; init; }
    /// <summary>The points the hero began his turn with; 0: not known.</summary>
    public int Most { get; init; }
    /// <summary>Who has the turn when it is not the hero; empty for one the hero does not see and nobody stands for (<see cref="PadFightOrder"/>), null at any other time.</summary>
    public string? Acting { get; init; }
    /// <summary>The order of the turns as far as the hero sees them, from the one who acts; empty without a round and where the rules show none.</summary>
    public IReadOnlyList<PadFightTurn> Order { get; init; } = [];
    /// <summary>How many more there are in the order.</summary>
    public int OrderMore { get; init; }
    /// <summary>The first one of the order has the turn.</summary>
    public bool OrderActs { get; init; } = true;
    /// <summary>The spells that are kept up; null for a hero who knows none that can be.</summary>
    public PadActiveSpells? Active { get; init; }
    /// <summary>The D-pad held leads to them now.</summary>
    public bool LeadsToActive { get; init; }
    /// <summary>What the lit buttons of the original top strip say is new.</summary>
    public IReadOnlyList<string> News { get; init; } = [];
    public IReadOnlyList<PadHudCompanion> Companions { get; init; } = [];
    /// <summary>The way to the next level in thousandths; null without the data of the levels.</summary>
    public int? Progress { get; init; }
    /// <summary>What the strip tells of a gain for a while (<see cref="PadStripRun.Tells"/>).</summary>
    public IReadOnlyList<string> Tells { get; init; } = [];
    /// <summary>The date as the original's clock writes it.</summary>
    public string Date { get; init; } = string.Empty;

    internal PadOrderShown Turns => new(OrderActs, Order, OrderMore);
    internal PadTurnLamps Lamps => new(Points ?? 0, Points is null ? 0 : Takes, Points is null ? Cue : null) { Way = Way, Act = Act, Most = Most };

    /// <summary>Reads the running game; null without a hero.</summary>
    /// <param name="name">The name of somebody in the round.</param>
    /// <param name="order">The order of day, month and year on this machine.</param>
    /// <param name="sees">The player sees this one; null: everybody.</param>
    /// <param name="picture">The name of the picture of somebody in the round.</param>
    public static PadHudFacts? Read(GameSessionOwner session, BarCounter3 counter, AreaBarLights lights, IReadOnlyList<PadHudCompanion> companions,
        Func<SessionCombatant, string> name, AreaClockDateOrder order = AreaClockDateOrder.MonthDayYear,
        Func<SessionCombatant, bool>? sees = null, Func<SessionCombatant, string?>? picture = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(lights);
        ArgumentNullException.ThrowIfNull(name);
        if (session.QueryHeroLife() is not { } life) return null;
        var round = session.QueryCombatRound();
        var clock = session.QueryClockSnapshot();
        IReadOnlyList<SessionCombatant> all = round?.Participants ?? [];
        var hero = all.Select((who, at) => (who, at)).Where(one => one.who.IsHero).Select(one => one.at).DefaultIfEmpty(-1).First();
        var (places, acts) = PadFightOrder.Of(all.Count, round?.Current ?? -1, hero, at => sees?.Invoke(all[at]) != false);
        var hidden = session.Rules.Interface.TurnOrderListHidden;
        PadFightTurn Turn(SessionCombatant who) => new(name(who), who.IsHero, Picture: picture?.Invoke(who));
        return new(AreaLife.From(life), session.QueryHeroFate() ?? FateState.None, counter, clock.GameTimestampMs)
        {
            Prowls = session.IsConcealed(SessionCombatant.Hero),
            Fights = round is not null || session.QueryCombatMode(SessionCombatant.Hero),
            Points = round is { Actor.IsHero: true } ? round.ActionPoints : null,
            Acting = round is not { Actor.IsHero: false } ? null : acts ? name(all[places[0]]) : string.Empty,
            Order = hidden ? [] : [.. places.Take(PadOrderLook.Shown).Select(at => Turn(all[at]))], OrderMore = hidden ? 0 : Math.Max(0, places.Count - PadOrderLook.Shown), OrderActs = acts,
            News = NewsOf(lights),
            Companions = companions,
            Progress = session.QueryHeroExperience()?.Progress,
            Date = AreaClockText.Date(clock.GameTimestampMs, clock.ProfileBinding.StartYear, order),
        };
    }

    /// <summary>The lights of the four buttons as words.</summary>
    public static IReadOnlyList<string> NewsOf(AreaBarLights lights)
    {
        ArgumentNullException.ThrowIfNull(lights);
        var news = new List<string>();
        if (lights.IsLit(AreaLightSlot.Character)) news.Add("level up");
        if (lights.IsLit(AreaLightSlot.Logbook)) news.Add("logbook");
        if (lights.IsLit(AreaLightSlot.Inventory)) news.Add("bag");
        if (lights.IsLit(AreaLightSlot.WorldMap) || lights.IsLit(AreaLightSlot.TownMap)) news.Add("map");
        return news;
    }
}

/// <summary>
/// The messages of the log that stand over the world for some seconds. Only what the log stores is shown, never the explanation of a thing under the pointer; the
/// log keeps every message, also those that came while no room was left.
/// </summary>
public sealed class PadHudMessages
{
    /// <summary>The most messages that stand at once.</summary>
    public const int Most = 3;
    private const double LeastSeconds = 4, LettersASecond = 18;

    private readonly List<(string Text, double Until, bool Seen)> _shown = [];
    private readonly List<AreaMessageEntry> _told = [];
    // What came while the HUD did not stand and nothing else could tell it, the oldest first.
    private readonly List<string> _waiting = [];
    private AreaMessageEntry? _newest;
    private int _posts, _clears;
    private double _last;

    public IReadOnlyList<string> Shown { get; private set; } = [];

    /// <summary>How long a message stands: time to look up and to read it.</summary>
    public static double SecondsFor(string text) { ArgumentNullException.ThrowIfNull(text); return LeastSeconds + text.Length / LettersASecond; }

    /// <summary>A message the log shows for a moment and does not keep, such as a line of a script or the note of a save; it is taken at the next <see cref="Step"/>. One that is kept comes from the log.</summary>
    public void Tell(AreaMessageEntry entry) { ArgumentNullException.ThrowIfNull(entry); if (!entry.Stored) _told.Add(entry); }

    /// <summary>One frame: takes the new messages of the log and drops those whose time is over.</summary>
    /// <param name="seconds">A clock in real time.</param>
    /// <param name="notice">What stands beside the prompts now, such as why a page did not open: a message it tells is not told here again.</param>
    /// <param name="stands">The HUD stands, so what waits is told, as many at once as there is room for.</param>
    /// <param name="waits">Nothing on the screen can tell a message now, as in a talk: it waits for the HUD.</param>
    public void Step(AreaMessageLog log, double seconds, string? notice = null, bool stands = true, bool waits = false)
    {
        ArgumentNullException.ThrowIfNull(log);
        var changed = false;
        // Only a log that was emptied takes its messages along, also when the next game has posted since.
        if (_clears != log.Clears) { changed = _shown.Count > 0; _shown.Clear(); _waiting.Clear(); (_newest, _clears) = (null, log.Clears); }
        // What the HUD showed when it went, as at the end of a talk that a trade follows, keeps the time it has left.
        for (var i = 0; !stands && i < _shown.Count; i++) if (_shown[i].Seen) _shown[i] = _shown[i] with { Until = _shown[i].Until + seconds - _last };
        _last = seconds;
        changed |= _shown.RemoveAll(message => message.Until <= seconds) > 0;
        // Nor does what comes under a window take the place of what is kept for the HUD.
        void Take(AreaMessageEntry entry) { if (waits || _waiting.Count > 0 || !stands && _shown.Any(message => message.Seen)) Wait(entry); else Add(TextOf(entry), seconds); }
        if (log.Count == 0) (_newest, _posts) = (null, log.Posts);
        else if (log.Posts != _posts)
        {
            var (history, posts) = (log.History, log.Posts - _posts);
            _posts = log.Posts;
            var known = history.Count - 1;
            while (known >= 0 && !ReferenceEquals(history[known], _newest)) known--;
            // The newest again is not stored a second time; it stands anew.
            var from = known == history.Count - 1 ? known : Math.Max(known + 1, history.Count - posts);
            foreach (var entry in history.Skip(from)) Take(entry);
            (_newest, changed) = (history[^1], true);
        }
        foreach (var entry in _told) { Take(entry); changed = true; }
        _told.Clear();
        if (notice is { Length: > 0 })
        {
            changed |= _shown.RemoveAll(message => notice.Contains(message.Text, StringComparison.Ordinal)) > 0;
            _waiting.RemoveAll(text => notice.Contains(text, StringComparison.Ordinal));
        }
        for (; stands && _waiting.Count > 0 && _shown.Count < Most; _waiting.RemoveAt(0)) { Add(_waiting[0], seconds); changed = true; }
        if (_shown.Count > Most) _shown.RemoveRange(0, _shown.Count - Most);
        for (var i = 0; stands && i < _shown.Count; i++) _shown[i] = _shown[i] with { Seen = true };
        if (changed) Shown = [.. _shown.Select(message => message.Text)];
    }

    /// <summary>Nothing waits any more: the original's message window tells it now.</summary>
    public void Forget()
    {
        _waiting.Clear();
        for (var i = 0; i < _shown.Count; i++) _shown[i] = _shown[i] with { Seen = false };
    }

    private void Wait(AreaMessageEntry entry)
    {
        var text = TextOf(entry);
        _waiting.Remove(text);
        if (text.Length > 0) _waiting.Add(text);
    }

    private void Add(string text, double seconds)
    {
        _shown.RemoveAll(message => message.Text == text);
        if (text.Length > 0) _shown.Add((text, seconds + SecondsFor(text), false));
    }

    private static string TextOf(AreaMessageEntry entry) => string.Join(" ", new[] { entry.Title, entry.Line, entry.Detail }.Where(part => part.Length > 0));
}

/// <summary>
/// The HUD of the pad as elements: small plates at the edges, the middle stays free. At the left below the values of the hero, over them the companions; at the
/// right above the clock and what holds now; at the left above the messages. Whatever a colour tells stands there as a word or a number too.
/// The spells that are kept up have their row right over health (<see cref="PadActiveRow"/>), and what stands there else goes up by it.
/// Under all of it the way to the next level lies along the lower edge. At the right below stand the slots (<see cref="PadSlots"/>). The order of the turns stands in the middle above or as a board at the left, the points beside health and fatigue.
/// </summary>
public static class PadHud
{
    private const double Left = 96, Right = 1824, Top = 54, Text = 22, Plate = 40, Clock = 48, Gap = 6, Padding = 2 * PadPicture.Padding;
    internal const double Head = 24;
    private const double VitalWidth = 384, CompanionWidth = 100, CompanionStep = 106, MessageWidth = 470, BeforePrompts = 14;
    // The plate of a value: its text keeps 3 and more from the frame above it and from the bed of the bar, and the bed 3 from the frame below. The bar says where the middle of its bed is.
    private const double Vital = 48, VitalText = 6, VitalBar = 34, VitalGap = 6;
    // Ten lamps that stand apart, as far as in the prototype, and under them the thin line.
    private const double StripHeight = 30, LampEdge = 4, LampHigh = 12, LampGap = 33, LineHigh = 6;
    private const int InARow = 9, Lamps = 10;

    public static readonly PadColour Health = new(0xfe, 0x1a, 0x1a), Fatigue = new(0x21, 0x1d, 0xfe), Poison = new(0x86, 0xc4, 0x52), Lamp = new(0xff, 0x10, 0x10), LampLine = new(0xff, 0x6a, 0x06);

    /// <summary>Where the way to the next level lies, its lamps and the line under them: under the prompts, as far from the edge as the player wants.</summary>
    public static PadBox Strip(PadLook look) { ArgumentNullException.ThrowIfNull(look); return new(Left, PadPicture.Height - look.Edge - StripHeight, Right - Left, StripHeight); }

    /// <summary>What the counter beside the weapon counts, by its icon in the original strip.</summary>
    private static string Stock(BarCounter3 counter) => counter.Icon switch
    {
        BarCounterRules.GoldIcon => "Gold", BarCounterRules.ManaStoreIcon => "Mana", 250 => "Arrows", 251 => "Bullets", 252 => "Charges", 253 => "Fuel", _ => "Ammunition"
    };

    /// <summary>The time as the HUD tells it: hours and minutes, and day or night, which the original clock shows as sun and moon.</summary>
    public static string TimeOf(long gameMs)
    {
        var time = AreaClockText.Time(gameMs);
        return $"{(EncounterRules.IsNight(int.Parse(time.AsSpan(0, 2), System.Globalization.CultureInfo.InvariantCulture)) ? "Night" : "Day")}, {time[..5]}";
    }

    /// <summary>The companions stand there while one of them is hurt, poisoned or down, or a fight goes on.</summary>
    public static bool ShowsCompanions(PadHudFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.Companions.Count > 0 && (facts.Fights || facts.Companions.Any(companion => companion.Life.Health < companion.Life.MaxHealth || companion.Life.Poisoned || Down(companion.Life)));
    }

    private static bool Down(AreaLife life) => life.Health <= 0 || life.Fatigue <= 0;

    /// <summary>Where the place beside the values of the hero begins.</summary>
    public static double Beside(PadLook look) { ArgumentNullException.ThrowIfNull(look); return Left + VitalWidth + 8; }

    /// <summary>Where health and fatigue stand, one over the other.</summary>
    public static PadBox ValuesAt(PadLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        var add = Text * (look.Text - 1);
        var high = 2 * (Vital + add) + VitalGap;
        return new(Left, PadPicture.PromptLine.Bottom - high - look.Raise, VitalWidth, high);
    }

    /// <summary>The highest place a line of companions has over the values, the row of the spells and the counter: what stands over them there keeps its place whoever follows.</summary>
    internal static double CompanionsTop(PadLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return ValuesAt(look).Y - PadActiveRow.High(look) - Gap - Math.Max(Plate, Text * look.Text + 14) - Gap - (114 + 3 * Text * (look.Text - 1));
    }

    /// <summary>The panel of the turn with its words and the lamps of the points: to the right of health and fatigue, level with their top and bottom (owner, 2027-01-01).</summary>
    public static PadBox TurnAt(PadLook look, PadHudRound? round = null) => ValuesAt(look) with { X = Beside(look), Width = PadPointsLook.Wide(round ?? PadHudRound.Usual, look) };

    /// <summary>Where the line of prompts is free from: as far behind what the HUD has in that line as in the prototype. The strip lies under the line.</summary>
    public static double PromptsFrom(IEnumerable<PadElement> hud, PadLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        var (top, bottom) = (PadPicture.PromptLine.Y - look.Raise, PadPicture.PromptLine.Bottom - look.Raise);
        return hud.Where(element => element.Box.Bottom > top && element.Box.Y < bottom).Select(element => element.Box.Right + BeforePrompts).DefaultIfEmpty(0).Max();
    }

    /// <param name="measure">The widths of the look (<see cref="PadLook.Widths"/>).</param>
    /// <param name="round">The styles of the order and the points with their motion; null: the usual ones at rest.</param>
    public static IReadOnlyList<PadElement> Elements(PadHudFacts facts, IReadOnlyList<string> messages, PadMeasure measure, PadLook? look = null, PadHudRound? round = null, GlyphFamily family = GlyphFamily.Xbox)
    {
        look ??= PadLook.Usual;
        round ??= PadHudRound.Usual;
        var larger = look.Text;
        // What larger letters add to the height of a line, and the sizes that go with them.
        var add = Text * (larger - 1);
        var (plate, vital, column, step, message) = (Math.Max(Plate, Text * larger + 14), VitalWidth, CompanionWidth * larger, CompanionWidth * larger + CompanionStep - CompanionWidth, MessageWidth * larger);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(measure);
        var elements = new List<PadElement>();
        double Wide(string text, double size) => Math.Ceiling(measure(text, size, false)) + Padding + 2;
        PadElement Label(string id, string text, double x, double y, double size = Text, double height = 0) => new(id, PadElementKind.Label, new(x, y, Wide(text, size), height > 0 ? height : plate), text, size);

        var life = facts.Life;
        var lowest = PadPicture.PromptLine.Bottom - Vital - add - look.Raise;
        var low = lowest - Vital - VitalGap - add;
        Value("fatigue", "Fatigue", lowest, life.Fatigue, life.MaxFatigue, Fatigue, false);
        Value("health", "Health", low, life.Health, life.MaxHealth, life.Poisoned ? Poison : Health, true);
        var over = low;
        if (facts.Active is { } active)
        {
            if (active.Spells.Count > 0 && active.AMinute > 0) Cost(active);
            elements.AddRange(PadActiveRow.Elements(active, look, measure, family, facts.LeadsToActive));
            if (active.Stands) over -= PadActiveRow.High(look);
        }
        var counter = Label("stock", $"{Stock(facts.Counter)} {facts.Counter.Value}", Left, over - Gap - plate);
        elements.Add(counter);
        if (life.Poisoned) elements.Add(Label("poison", $"Poison {life.Poison}", counter.Box.Right + Gap, counter.Box.Y));
        if (facts.Tells.Count > 0)
        {
            // In the line over the bars; where that has no room beside the slots, the sum stands without its word.
            var beside = elements[^1].Box.Right + Gap;
            var tell = string.Join("  \u00b7  ", facts.Tells);
            if (beside + Wide(tell, Text) > PadSlots.X - Gap) tell = string.Join("  \u00b7  ", facts.Tells.Select(told => told[(told.IndexOf('+', StringComparison.Ordinal) is > 0 and var at ? at : 0)..]));
            elements.Add(Label("gain", tell, beside, counter.Box.Y));
        }
        if (ShowsCompanions(facts)) Companions(counter.Box.Y - Gap);

        var clock = TimeOf(facts.GameMs);
        var width = Wide(clock, Head) + (facts.Date.Length > 0 ? Math.Ceiling(measure(facts.Date, Head, false)) + PadPicture.DetailGap : 0);
        elements.Add(new("clock", PadElementKind.Label, new(Right - width, Top, width, Clock), clock, Head) { Detail = facts.Date });
        var armed = System.Numerics.BitOperations.PopCount((uint)facts.Fate.Armed);
        var fate = $"Fate {facts.Fate.Points}" + (armed > 0 ? $", {armed} armed" : "");
        var rightFrom = Right - width - Gap - Wide(fate, Head);
        elements.Add(Label("fate", fate, rightFrom, Top, Head, Clock));
        var y = Top + Clock + Gap;
        RightLine([.. facts.Fights ? ["Combat"] : Array.Empty<string>(), .. facts.Prowls ? ["Prowling"] : Array.Empty<string>()], "sign");
        if (facts.News.Count > 0) RightLine(["New: " + string.Join(", ", facts.News)], "news");

        if (facts.Points is not null || facts.Acting is not null) elements.AddRange(PadPointsLook.Elements(facts, round, TurnAt(look, round), measure, look));

        var top = Top;
        if (facts.Order.Count > 0)
        {
            // The line has the whole room before the clock, and the messages always begin below it, so that they stay where they are when the names change.
            var (order, bottom) = PadOrderLook.Elements(facts.Turns, round, (Left, rightFrom - Gap), Left, Top, measure, look);
            elements.AddRange(order);
            top = bottom + Gap;
        }
        for (var i = 0; i < messages.Count; i++)
        {
            var lines = PadPicture.Lines(messages[i], message - Padding, Head, false, int.MaxValue, measure).Count;
            var box = new PadBox(Left, top, message, (lines - 1) * Head * larger * PadPicture.LinePitch + Clock);
            elements.Add(new("message " + i, PadElementKind.Label, box, messages[i], Head));
            top = box.Bottom + Gap;
        }
        if (facts.Progress is { } progress) Way(progress);
        return elements;

        // As the strip of the mouse's bar counts: a lamp is an eleventh of the way, lit or dark, and the line under them tells how far the next one is. After the tenth lamp it runs once more, to the level.
        void Way(int progress)
        {
            var ((whole, rest), place) = (AreaExperienceStripLayout.Split(progress), Strip(look));
            var wide = (place.Width + LampGap) / Lamps;
            for (var i = 0; i < Lamps; i++)
                elements.Add(Gauge("experience lamp " + (i + 1), new(place.X + i * wide, place.Y + LampEdge, wide - LampGap, LampHigh), i < whole ? 1 : 0, 1, Lamp) with { Role = "strip.lamp" });
            elements.Add(Gauge("experience line", new(place.X, place.Bottom - LampEdge - LineHigh, place.Width, LineHigh), rest, 100, LampLine) with { Role = "strip.line" });
        }

        // What is kept up takes its cost from the fatigue, so that stands beside its number. In a round the panel of the points stands there, and the cost in the plate itself.
        void Cost(PadActiveSpells active)
        {
            var (ink, strength, cost) = (active.Low ? PadActiveRow.Warns : PadPicture.Dim, active.Low ? active.Pulse ?? 1 : 1, PadActiveSpells.CostOf(active.AMinute));
            if (facts.Points is null && facts.Acting is null) {
                var plate = Label("active cost", cost, Beside(look), lowest, height: Vital + add) with { Ink = ink, Centred = true };
                // The number pulses and its plate does not.
                if (strength < 1) { elements.Add(plate with { Id = "active cost plate", Text = " " }); plate = plate with { OnPlate = true, Strength = strength }; }
                elements.Add(plate);
                return;
            }
            var (from, to) = (Left + 24 + Math.Ceiling(measure("Fatigue", Text, true)), Left + VitalWidth - 24 - Math.Ceiling(measure($"{life.Fatigue} of {life.MaxFatigue}", Text, true)));
            if (measure(cost, Text, false) + 4 > to - from) cost = PadActiveSpells.CostOf(active.AMinute, brief: true);
            // Even at the smallest size the letters may have: the number alone.
            if (measure(cost, Text, false) / larger + 4 > to - from) cost = cost[..cost.IndexOf('/', StringComparison.Ordinal)];
            elements.Add(new("active cost", PadElementKind.Label, new(from, lowest + VitalText, to - from, 24 + add), cost, Text) { Ink = ink, Strength = strength, Centred = true });
        }

        // The number stands over its column, so the column is only its picture.
        void Value(string id, string word, double at, int now, int most, PadColour colour, bool warns)
        {
            elements.Add(new(id, PadElementKind.Panel, new(Left, at, vital, Vital + add)));
            elements.Add(new(id + " number", PadElementKind.Label, new(Left + 12, at + VitalText, vital - 24, 24 + add), warns && Low(life) ? word + ", low" : word, Text) { Detail = $"{now} of {most}", Role = "value" });
            elements.Add(Gauge(id + " column", new(Left + 12, at + VitalBar + add, vital - 24, 7), now, most, colour));
        }

        void Companions(double bottom)
        {
            var row = Math.Min(InARow, (int)((PadSlots.X - Left) / step));
            if (larger == 1) row = InARow;
            for (var i = 0; i < facts.Companions.Count; i++)
            {
                var (name, state) = (facts.Companions[i].Name, facts.Companions[i].Life);
                var height = state.Poisoned ? 114 + 3 * add : 88 + 2 * add;
                var (x, at) = (Left + i % row * step, bottom - i / row * (114 + 3 * add + Gap) - height);
                elements.Add(new("companion " + i, PadElementKind.Panel, new(x, at, column, height)));
                elements.Add(new($"companion {i} name", PadElementKind.Label, new(x + 6, at + 5, column - 12, 24 + add), name, Text) { Centred = true });
                var number = $"{state.Health}/{state.MaxHealth}";
                elements.Add(new($"companion {i} number", PadElementKind.Label, new(x + 6, at + 32 + add, column - 12, 24 + add), Down(state) ? "down" : Low(state) ? "! " + number : number, Text) { Centred = true });
                elements.Add(Gauge($"companion {i} health", new(x + 6, at + 61 + 2 * add, column - 12, 7), state.Health, state.MaxHealth, state.Poisoned ? Poison : Health));
                elements.Add(Gauge($"companion {i} fatigue", new(x + 6, at + 74 + 2 * add, column - 12, 7), state.Fatigue, state.MaxFatigue, Fatigue));
                if (state.Poisoned) elements.Add(new($"companion {i} poison", PadElementKind.Label, new(x + 6, at + 85 + 2 * add, column - 12, 24 + add), "poison", Text) { Centred = true });
            }
        }

        // One line of plates at the right edge, from the right.
        void RightLine(IReadOnlyList<string> texts, string id)
        {
            var x = Right;
            for (var i = texts.Count - 1; i >= 0; i--)
            {
                x -= Wide(texts[i], Text);
                elements.Add(Label(texts.Count == 1 && id != "sign" ? id : id + " " + texts[i], texts[i], x, y));
                x -= Gap;
            }
            if (texts.Count > 0) y += plate + Gap;
        }
    }

    private static bool Low(AreaLife life) => LifeBarRules.PortraitTinted(life.Health, life.MaxHealth);

    private static PadElement Gauge(string id, PadBox box, int now, int most, PadColour colour) =>
        new(id, PadElementKind.Gauge, box) { Part = most <= 0 ? 0 : Math.Clamp((double)now / most, 0, 1), Colour = colour };
}
