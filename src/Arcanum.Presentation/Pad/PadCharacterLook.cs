using Arcanum.Input;
using Arcanum.Simulation.Character;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// How the parts Attributes and Skills of the page Character are laid out (docs/ui/console-interface/pad-prototype.md, round 9): at the left the points and who the hero is, in the middle the lines, at the right what the line in
/// focus tells. The two columns at the left have room for every size of the text and keep their places; only the panel at the right grows and scrolls (<see cref="PadElement.Settled"/>).
/// </summary>
/// <param name="held">The line that has the focus.</param>
internal sealed class PadCharacterLook(IPadCharacterPort game, PadCharacterSheet sheet, string? held)
{
    // The three columns, and in the middle one two of lines. They all begin and end level.
    private const double Left = 96, LeftWidth = 384, Middle = 504, MiddleWidth = 724, Between = 20, Line = (MiddleWidth - Between) / 2, PointsHeight = 88, Top = PadPageFrame.Top, Bottom = PadPageFrame.Bottom, Inside = 30;
    // Room: the free space a box of several lines has above and below them, a little more than they need.
    private const double Text = 22, Reading = 24, Title = 34, Room = 10;
    internal static readonly PadBox Panel = new(1248, Top, 576, Bottom - Top);
    // As the original writes them, its N with a long leg.
    private static readonly string[] TwoLetters = ["ST", "C\u014a", "DX", "BE", "I\u014a", "WP", "PE", "CH"];
    private static readonly string[] SkillSigns = ["bow", "dodge", "melee", "throwing", "backstab", "pickpocket", "prowling", "spottraps", "gambling", "haggling", "healing", "persuasion", "repair", "firearms", "picklocks", "disarmtraps"], GroupSigns = ["fight", "thief", "social", "tech"];

    private readonly double _text = game.Look.Text;

    // The free space beside the words of a small line: its numbers end under those of the plates. A larger text needs all of the line.
    private double Edge => _text > 1 ? 2 : PadPicture.Padding;

    /// <summary>What lies under a line that the attribute in focus moves: a grey that is lighter than the page and takes the light grain out of it, so that the orange on it can be read.</summary>
    internal static readonly PadColour Lit = new(0x48, 0x48, 0x48, 111);

    /// <summary>The line the panel tells of: the one in focus, else the first one of the part.</summary>
    public PadSheetLine? Shown(int part) => LinesOf(part).FirstOrDefault(line => line.Id == held) ?? LinesOf(part).FirstOrDefault();

    private IEnumerable<PadSheetLine> LinesOf(int part) => sheet.Groups.Where(group => group.Part == part).SelectMany(group => group.Lines);

    // ---- the points

    private const double LampSize = 26, LampPitch = 34, LampSide = 20;

    /// <summary>The lamps of the points: as many as the field is wide. Those that are free are green from the left, those that are spent and not kept orange behind them, and one stays green while a point is free.</summary>
    /// <returns>How many of each, and whether there are more free points than green lamps: the last of them blinks then.</returns>
    public static (int Left, int Spent, bool More) Lamps(int free, int spent)
    {
        var all = (int)Math.Floor((LeftWidth - 2 * LampSide + LampPitch - LampSize) / LampPitch);
        var plan = Math.Min(spent, all - (free > 0 ? 1 : 0));
        var left = Math.Min(free, all - plan);
        return (left, plan, free > left);
    }

    /// <param name="blink">How bright the last lamp is while there are more points than lamps.</param>
    public IEnumerable<PadElement> Points(double blink)
    {
        var (free, spent) = (sheet.View.UnspentPoints, sheet.Spent);
        yield return new("points field", PadElementKind.Panel, new(Left, Top, LeftWidth, PointsHeight)) { Settled = true };
        var words = game.Person is not null ? $"{game.Texts.Line(0)}: {free}" : free == 0 ? "No points to spend" : $"{free} point{(free == 1 ? "" : "s")} to spend";
        yield return new("points", PadElementKind.Label, new(Left + LampSide, game.Person is null ? Top + 6 : Top + (PointsHeight - 44) / 2, LeftWidth - 2 * LampSide, 44), words, Text) { Settled = true, Strong = true, Detail = spent > 0 ? $"{spent} not kept" : string.Empty, ValueInk = PadPicture.Taken };
        if (game.Person is not null) yield break;
        var (left, plan, more) = Lamps(free, spent);
        for (var i = 0; i < left + plan; i++)
        {
            var (box, last, kind) = (new PadBox(Left + LampSide + i * LampPitch, Top + 52, LampSize, LampSize), more && i == left - 1, i < left ? "lamp.large" : "lamp.large.cost");
            if (last) yield return new("point dark", PadElementKind.Gauge, box) { Settled = true, Role = kind, Colour = PadTurnLamps.Green };
            if (i < left) yield return new($"point light {i + 1}", PadElementKind.Panel, new(box.X - box.Width / 2, box.Y - box.Height / 2, 2 * box.Width, 2 * box.Height)) { Settled = true, Role = "lamp.large.light", Strength = .5 * (last ? blink : 1) };
            yield return new($"point {i + 1}", PadElementKind.Gauge, box) { Settled = true, Role = kind, Part = 1, Colour = i < left ? PadTurnLamps.Green : PadTurnLamps.Orange, Strength = last ? blink : 1 };
        }
    }

    // ---- who it is

    /// <param name="reached">His lines can take the focus, and the panel tells of them.</param>
    public IEnumerable<PadElement> Who(bool reached)
    {
        var view = sheet.View;
        var (x, width, top) = (Left + Inside, LeftWidth - 2 * Inside, Top + PointsHeight + 8);
        yield return new("hero", PadElementKind.Panel, new(Left, top, LeftWidth, Bottom - top)) { Settled = true };
        var y = top + 20;
        const double face = 124;
        var beside = game.Portrait is null ? 0 : face + 16;
        if (game.Portrait is { } portrait)
        {
            yield return new("portrait frame", PadElementKind.Panel, new(x, y, face, face)) { Settled = true, Role = "portrait" };
            yield return new("portrait", PadElementKind.Art, new(x + 5, y + 5, face - 10, face - 10)) { Settled = true, Picture = PadFaces.Sized(portrait, (int)face - 10) };
        }
        string?[] about = [$"Level {view.Level}", view.ShowRaceGender ? $"{game.Texts.RaceName(view.Race)}, {game.Texts.GenderName(view.Gender)}" : null, view.Age is { } age ? $"{game.Texts.Line(6)} {age}" : null];
        foreach (var (words, i) in about.OfType<string>().Select((words, i) => (words, i)))
            yield return new(i == 0 ? "level" : $"about {i}", PadElementKind.Label, new(x + beside, y + i * 41, width - beside, 41), words, Text) { Settled = true, Strong = i == 0, Ink = i == 0 ? null : PadPicture.Dim };
        y += face + 4;
        yield return new("who", PadElementKind.Label, new(x, y, width, 48), view.Name, 28) { Settled = true, Strong = true };
        y += 54;
        PadElement Line(string id, double high, double lift = 0)
        {
            var line = sheet.Lines.First(line => line.Id == id);
            var box = new PadBox(x - 6, y, width + 12, high);
            return new(id, reached ? PadElementKind.Entry : PadElementKind.Label, reached ? box : box with { X = x, Width = width }, line.Name, Text, reached ? "about" : null)
                { Settled = true, Role = "line", Detail = line.Value, ValueInk = PadPicture.Light, Lift = lift, Inset = reached ? 6 : null };
        }
        yield return Line("experience", 58, 7);
        if (sheet.Progress is { } progress) yield return new("experience bar", PadElementKind.Gauge, new(x, y + 42, width, 9)) { Settled = true, On = "experience", Part = Math.Clamp(progress / 1000d, 0, 1), Colour = PadPicture.Light };
        y += 62;
        yield return Line("alignment", 48);
        y += 50;
        foreach (var element in PadInstruments.Dial(new(x + (width - 190) / 2, y, 190, 190), view.Alignment)) yield return element;
        y += 194;
        yield return Line("aptitude", 48);
        y += 50;
        foreach (var element in PadInstruments.Scale(x, y, width, view.MagickAptitude > 0 ? view.MagickAptitude : -Math.Abs(view.TechAptitude))) yield return element;
    }

    // ---- the attributes

    public IEnumerable<PadElement> Attributes()
    {
        const double row = 48;
        // All of it stands on one page at every size of the text, and the room that is left is shared between the groups. In a larger text the resistances have no room beside each other: they become lines too, and the plates
        // above give them the height.
        var larger = _text > 1;
        var (high, pitch, life, head, cells) = larger ? (48, 52, 60, 42, 3 * row) : (62, 68, 64, 36, 88d);
        var gap = (Bottom - Top - 3 * pitch - high - life - 2 * head - 4 * row - cells) / 3;
        var stat = held is not null && held.StartsWith("stat ", StringComparison.Ordinal) && held is not ("stat 0" or "stat 1") ? held : null;
        double X(int column) => Middle + column * (Line + Between);
        var lines = sheet.Lines.ToDictionary(line => line.Id);
        for (var i = 0; i < 8; i++)
        {
            var box = new PadBox(X(i / 4), Top + i % 4 * pitch, Line, high);
            foreach (var element in Row(lines[$"stat {i + 2}"], box, PadRowSign.Letters(TwoLetters[i]), "attributes")) yield return element;
        }
        var y = Top + 3 * pitch + high + gap;
        yield return new("life rule", PadElementKind.Label, new(Middle, y - gap / 2 - 3, MiddleWidth, 6)) { Settled = true, Role = "rule" };
        for (var i = 0; i < 2; i++)
        {
            var (line, then) = (lines[$"stat {i}"], stat is null ? null : PadAttributeWords.Then(sheet, stat, $"stat {i}"));
            var box = new PadBox(X(i), y, Line, life);
            PadElement[] parts = [.. Row(line, box, PadRowSign.Kit(i == 0 ? "heart" : "cross"), "life", larger ? 9 : 8, then)];
            foreach (var element in parts) yield return element;
            // The bar begins under the name.
            var sign = PadRowSign.Width(parts[0]) ?? 0;
            yield return new($"stat {i} bar", PadElementKind.Gauge, new(box.X + sign, box.Bottom - (larger ? 15 : 20), Line - sign - PadPicture.Padding, 9))
                { Settled = true, On = line.Id, Part = line.Filled.Most <= 0 ? 0 : Math.Clamp((double)line.Filled.Now / line.Filled.Most, 0, 1), Colour = i == 0 ? PadHud.Health : PadHud.Fatigue };
        }
        y += life + gap;
        foreach (var element in Ruled("derived head", sheet.Groups.First(group => group.Part == 0 && group.Column == 2).Heading, new(Middle, y, MiddleWidth, head))) yield return element;
        y += head;
        for (var i = 0; i < 8; i++)
        {
            var (line, box) = (lines[$"derived {i}"], new PadBox(X(i / 4), y + i % 4 * row, Line, row));
            var (lit, then) = (stat is not null && PadAttributeWords.Follows(sheet, stat, line.Id), stat is null ? null : PadAttributeWords.Then(sheet, stat, line.Id));
            if (lit) yield return new(line.Id + " light", PadElementKind.Block, larger ? new(box.X - 6, box.Y + 2, Line + 12, row - 4) : box with { Y = box.Y + 2, Height = row - 4 }) { Settled = true, Colour = Lit };
            // Where both values have no room beside the name only the new one stands there behind its arrow, and where that has none either, in its colour alone.
            double Wide(params double[] parts) => game.Measure(line.Name, Text, true) + parts.Sum() + 2 * Edge;
            var (old, next) = (game.Measure(line.Value, Text, true) + PadPicture.DetailGap, then is null ? 0 : game.Measure(then, Text, true));
            var (both, arrow) = (then is null || Wide(old, next, PadPicture.ThenGap) <= Line, then is not null && Wide(next, PadPicture.ThenGap) <= Line);
            yield return new(line.Id, PadElementKind.Entry, box, line.Name, Text, "derived")
            {
                Settled = true, Strong = lit, Role = lit ? "line.lit" : "line", Inset = Edge,
                Detail = both ? line.Value : arrow ? string.Empty : then!, ValueInk = both ? PadPicture.Light : PadPicture.Taken, Then = both || arrow ? then : null,
            };
            if (i % 4 < 3) yield return new(line.Id + " rule", PadElementKind.Panel, new(box.X, box.Bottom - 3, Line, 6)) { Settled = true, Role = "rule" };
        }
        y += 4 * row + gap;
        foreach (var element in Ruled("resistance head", sheet.Groups.First(group => group.Part == 0 && group.Column == 3).Heading, new(Middle, y, MiddleWidth, head))) yield return element;
        y += head;
        const double apart = 12;
        var cell = (MiddleWidth - 4 * apart) / 5;
        for (var i = 0; i < 5; i++)
        {
            var line = lines[$"resistance {i}"];
            var ink = line.Value == "0 %" ? PadPicture.Off : PadPicture.Light;
            yield return larger
                ? new(line.Id, PadElementKind.Entry, new(X(i / 3), y + i % 3 * row, Line, row), line.Name, Text, "resistances") { Settled = true, Role = "line", Detail = line.Value, ValueInk = ink, Inset = Edge }
                : new(line.Id, PadElementKind.Entry, new(Middle + i * (cell + apart), y, cell, cells), line.Name, Text, "resistances")
                    { Settled = true, Centred = true, Detail = line.Value, DetailBelow = true, ValueInk = ink, Ink = PadPicture.Dim, Inset = 5 };
        }
    }

    // The frame of the focus goes so far over the line under a heading, and the heading stands so high that it is not cut.
    private const double Frame = 10;
    private PadElement Heading(string id, string text, PadBox box) => new(id, PadElementKind.Label, box, text, Text) { Settled = true, Role = "heading.quiet", Lift = Math.Max(0, Frame - (box.Height - Text * _text) / 2) };

    // A heading over both columns, and a line from its end to the edge.
    private IEnumerable<PadElement> Ruled(string id, string text, PadBox box)
    {
        var heading = Heading(id, text, box);
        yield return heading;
        var from = box.X + game.Measure(text, Text, false) + 14;
        if (from < box.Right - 20) yield return new(id + " rule", PadElementKind.Panel, new(from, box.CentreY - heading.Lift - 3, box.Right - from, 6)) { Settled = true, Role = "rule" };
    }

    // One line on a plate: its sign, its name, what was given to it and is not kept, and its value.
    private IEnumerable<PadElement> Row(PadSheetLine line, PadBox box, string sign, string list, double lift = 0, string? then = null)
    {
        var bought = line.Bought > 0;
        // A larger text has no room for the second number, of which the panel or the bar tells: the own value of an attribute an effect has changed, and how much is left of the health that grows.
        var (value, next) = _text > 1 ? (then is null ? line.Value.Split(" (")[0] : line.Value.Split('/')[^1], then?.Split('/')[^1]) : (line.Value, then);
        var row = new PadElement(line.Id, PadElementKind.Entry, box, line.Name, Text, list)
            { Settled = true, Picture = sign, Detail = value, Then = next, Marked = bought, Lift = lift, ValueInk = bought ? PadPicture.Taken : line.Ink ?? PadPicture.Light };
        yield return row;
        if (!bought || then is not null || list == "skills") yield break;
        // Beside the name where there is room for it; the panel tells it too.
        var (more, size, right) = ($"+{line.Bought}", Text, box.Right - PadPicture.Padding - game.Measure(line.Value, Text, true) - PadPicture.DetailGap);
        var wide = game.Measure(more, size, true);
        if (box.X + (PadRowSign.Width(row) ?? 0) + game.Measure(line.Name, size, true) + PadPicture.DetailGap + wide <= right)
            yield return new(line.Id + " bought", PadElementKind.Label, new(right - wide - 2, box.Y, wide + 2, box.Height), more, size) { Settled = true, On = line.Id, Strong = true, Ink = PadPicture.Taken, Lift = lift, Inset = 0 };
    }

    // ---- the skills

    /// <param name="fresh">How far the step that was bought last has filled, and the line it is on.</param>
    /// <param name="place">The slot a skill lies on; null when on none.</param>
    public IEnumerable<PadElement> Skills((string? Line, double Part) fresh, Func<PadSheetLine, int?> place)
    {
        const double head = 46, high = 74, pitch = 79, next = Bottom - Top - head - 3 * pitch - high;
        var groups = sheet.Groups.Where(group => group.Part == 1).ToArray();
        for (var n = 0; n < groups.Length; n++)
        {
            var (x, y) = (Middle + n % 2 * (Line + Between), Top + n / 2 * next);
            yield return new($"group {n}", PadElementKind.Panel, new(x + 2, y + 1, 42, 42)) { Settled = true, Role = "group." + GroupSigns[n] };
            yield return Heading($"heading {n}", groups[n].Heading, new(x + 52, y, Line - 52, head));
            for (var k = 0; k < groups[n].Lines.Count; k++)
            {
                var line = groups[n].Lines[k];
                var box = new PadBox(x, y + head + k * pitch, Line, high);
                foreach (var element in Row(line, box, PadRowSign.Kit("skill." + SkillSigns[4 * n + k]), "skills", 13)) yield return element;
                var words = 10 + 54 + 12;
                foreach (var element in PadInstruments.Tube(line.Id, new(x + words, box.Y + 44, Line - words - 14, 20), line.Filled.Most, line.Filled.Now - line.Bought, line.Bought, fresh.Line == line.Id ? fresh.Part : 1)) yield return element;
                if (place(line) is { } at) foreach (var element in Button(line, box, at)) yield return element;
            }
        }
    }

    // The sign of the button a skill lies on, between its name and its value.
    private IEnumerable<PadElement> Button(PadSheetLine line, PadBox box, int place)
    {
        var (thumb, signs) = (PadSlots.ThumbOf(place), new List<(ControllerButtons Button, PromptTrigger Trigger, double Wide)>());
        double Wide(ControllerButtons button, PromptTrigger trigger) => PadPicture.SignWidth(button, trigger, GlyphFamily.Xbox, game.Measure);
        if (place >= PadSlots.Near) signs.Add((ControllerButtons.None, PromptTrigger.Left, Wide(ControllerButtons.None, PromptTrigger.Left)));
        signs.Add((thumb.Button, thumb.Trigger, Wide(thumb.Button, thumb.Trigger)));
        var at = box.Right - PadPicture.Padding - game.Measure(line.Value, Text, true) - PadPicture.DetailGap - signs.Sum(sign => sign.Wide + 4);
        if (at < box.X + 76 + game.Measure(line.Name, Text, true) + PadPicture.DetailGap) yield break;
        foreach (var ((button, trigger, wide), i) in signs.Select((sign, i) => (sign, i)))
        {
            yield return new($"{line.Id} button {i}", PadElementKind.Label, new(at, box.Y + 4, wide, 40)) { Settled = true, On = line.Id, Button = button, Trigger = trigger, Inset = 0, Tap = new(Element: line.Id) };
            at += wide + 4;
        }
    }

    // ---- what the line in focus tells

    public IEnumerable<PadElement> Tells(PadSheetLine line, PadBox panel)
    {
        yield return new("panel", PadElementKind.Panel, panel);
        var (x, y, width) = (panel.X + Inside, panel.Y + 32, panel.Width - 2 * Inside);
        var (index, sign) = (line.Points is var (page, row) ? page == AreaSheetPage.Stat ? row - 2 : row : -1, line.Id.Split(' ')[0]);
        var emblem = (sign, index) switch { ("skill", _) => "skill." + SkillSigns[index], ("stat", -2) => "heart", ("stat", -1) => "cross", _ => null };
        var two = sign == "stat" && index >= 0 ? TwoLetters[index] : null;
        var aside = emblem is null && two is null ? 0 : 76;
        if (emblem is not null) yield return new("sign", PadElementKind.Label, new(x - 10, y - 10, 82, 82)) { Picture = PadRowSign.Kit(emblem) };
        if (two is not null) yield return new("sign", PadElementKind.Label, new(x - 6, y, 74, 62)) { Picture = PadRowSign.Letters(two, large: true) };
        var high = PadPicture.TextHeight(line.Title, width - aside, Title, true, game.Measure) + Room;
        yield return new("title", PadElementKind.Title, new(x + aside, y, width - aside, high), line.Title, Title);
        var under = y + high;
        if (line.Under.Length > 0)
        {
            var wide = PadPicture.TextHeight(line.Under, width - aside, Text, false, game.Measure) + Room;
            yield return new("under", PadElementKind.Label, new(x + aside, under, width - aside, wide), line.Under, Text) { Ink = PadPicture.Dim };
            under += wide;
        }
        y = Math.Max(under, aside > 0 ? y + 62 : 0) + 12;
        if (line.Text.Length > 0)
        {
            high = PadPicture.TextHeight(line.Text, width, Reading, false, game.Measure) + Room;
            yield return new("text", PadElementKind.Reading, new(x, y, width, high), line.Text, Reading);
            y += high + 10;
        }
        var moves = PadAttributeWords.Of(sheet, line, game.College);
        IReadOnlyList<PadSheetNote> notes = [.. moves, .. line.Facts];
        for (var i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            // What begins with a strong line is a group of its own, and so is what a point does, after what the attribute moves.
            if ((note.Strong || i == moves.Count) && i > 0) y += Room;
            if (note.Detail.Length > 0)
            {
                yield return new($"fact {i}", PadElementKind.Label, new(x, y, width, 34), note.Text, Text) { Detail = note.Detail, Then = note.Then, Ink = PadPicture.Dim, ValueInk = PadPicture.Light };
                yield return new($"fact {i} rule", PadElementKind.Label, new(x, y + 34, width, 6)) { Role = "rule" };
                y += 44;
                continue;
            }
            high = PadPicture.TextHeight(note.Text, width, Text, note.Strong, game.Measure) + Room;
            yield return new($"fact {i}", PadElementKind.Label, new(x, y, width, high), note.Text, Text) { Strong = note.Strong, Ink = note.Ink };
            y += high;
        }
    }
}
