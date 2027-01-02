namespace Arcanum.Presentation.Pad;

/// <summary>
/// The elements of the pad's layers in the look of a kit: which kind and state of the style an element is, as marks of its parts. Each answers false when the kit has not all of its parts; <see cref="PadPicture"/> then draws that element plainly.
/// </summary>
internal static class PadDress
{
    private static readonly PadColour White = PadPicture.White;

    /// <summary>The roles whose element only adorns: without a part nothing stands there.</summary>
    private static bool Adorns(string? role) => role is "divider" or "rule" or "strip" or "lamp.rod" or "portrait" || PadRowSign.Adorns(role) || role?.StartsWith("lamp.", StringComparison.Ordinal) == true && (role.EndsWith(".light", StringComparison.Ordinal)
        || role is "lamp.large.rod" or "lamp.large.start" or "lamp.large.end" or "lamp.large.joint" or "lamp.large.cross");

    /// <summary>The kinds things lie on: their ground is that of the original's bag in both themes.</summary>
    private static readonly HashSet<string> Lies = ["cell", "thing"];

    /// <summary>Lays the parts of a kind and state over a box.</summary>
    /// <param name="seen">Only what lies in here shows.</param>
    public static bool Lay(List<PadMark> marks, PadKit? kit, string kind, string state, PadBox box, PadColour? tint = null, PadBox? seen = null, double strength = 1)
    {
        if (kit?.For(kind, state) is not { } laid) return false;
        foreach (var (part, inset) in laid) marks.Add(new(PadMarkKind.Part, new(box.X + inset, box.Y + inset, box.Width - 2 * inset, box.Height - 2 * inset), tint ?? White, Text: part.Name) { Part = part, Seen = seen, Strength = strength, Ground = Lies.Contains(kind) && part.Name is "cell" or "thing" ? PadPicture.Well : null });
        return true;
    }

    /// <summary>The part of a box and of what reaches out of it that lies left of a place.</summary>
    private static PadBox Until(PadBox box, double x) => new(box.X - 24, box.Y - 24, x - box.X + 24, box.Height + 48);

    /// <summary>The ground of a page that covers the world.</summary>
    public static void Page(List<PadMark> marks, PadKit? kit) => Lay(marks, kit, "page", "", default);

    public static bool Scroll(List<PadMark> marks, PadKit? kit, PadElement element) => kit?.For("scroll.thumb") is not null && Lay(marks, kit, "scroll", "", element.Box) && Lay(marks, kit, "scroll.thumb", "", element.Thumb);

    /// <summary>A bar with its bed, a standing lamp for a point, or a lamp of a strip.</summary>
    public static bool Gauge(List<PadMark> marks, PadKit? kit, PadElement element)
    {
        if (kit is null) return false;
        var (box, part) = (element.Box, element.Part);
        var lamp = element.Role ?? (box.Height > box.Width ? "lamp" : null);
        if (lamp is not null)
        {
            // One that has no dark state is the whole picture of its own state.
            if (kit.Names(lamp) && !kit.Names(lamp + ".off")) return Lay(marks, kit, lamp, "", box);
            if (!kit.Names(lamp) || !kit.Names(lamp + ".off") || kit.For(lamp) is null || !Lay(marks, kit, lamp, ".off", box)) return false;
            if (part <= 0) return true;
            // A standing one burns from below, a lying one from the left, between its two ends, which the smallest gain is not to vanish under.
            var ends = Math.Min(box.Height / 2, 6);
            var at = box.Y + box.Height * (.94 - .88 * part);
            Lay(marks, kit, lamp, "", box, seen: part >= 1 ? null : box.Height > box.Width ? new(box.X - 24, at, box.Width + 48, box.Bottom + 24 - at) : Until(box, box.X + ends + (box.Width - 2 * ends) * part));
            return true;
        }
        if (kit.For("fill") is null || !Lay(marks, kit, "trough", "", new(box.X - 1.5, box.CentreY - 4.5, box.Width + 3, 9))) return false;
        // The empty part is a dark shade of the same colour, so how much is missing is seen too.
        if (kit.Names("fill.off")) Lay(marks, kit, "fill", ".off", new(box.X, box.CentreY - 3, box.Width, 6), kit.Of(element.Colour));
        return part <= 0 || Lay(marks, kit, "fill", "", new(box.X, box.CentreY - 3, box.Width * part, 6), kit.Of(element.Colour));
    }

    /// <summary>The empty cells: each is drawn by itself, so those of a grid that is scrolled keep their places, and only what lies in the box shows.</summary>
    public static bool Grid(List<PadMark> marks, PadKit? kit, PadElement element)
    {
        if (kit?.For("cell") is null || kit.For("cells") is null) return false;
        var (box, whole, (columns, rows)) = (element.Box, element.WholeGrid ?? element.Box, element.Cells);
        var (wide, high) = (whole.Width / columns, whole.Height / rows);
        // The cells around the body have weaker lines and no frame.
        var body = element.Role == PadBagPage.OfBody;
        if (body) marks.Add(new(PadMarkKind.Fill, box, PadPicture.Well));
        for (var row = 0; row < rows; row++)
        {
            var y = whole.Y + row * high;
            if (y + high <= box.Y || y >= box.Bottom) continue;
            for (var column = 0; column < columns; column++) Lay(marks, kit, "cell", "", new(whole.X + column * wide, y, wide, high), seen: element.WholeGrid is null ? null : box, strength: body ? .6 : 1);
        }
        return body || Lay(marks, kit, "cells", "", box);
    }

    /// <summary>The ground of an element with its frame: a panel, a plate over the world, a row, a tab, or what its role says. True too when the element has none and stands on what lies under it.</summary>
    /// <param name="free">It stands over the world without a panel.</param>
    /// <param name="bare">Nothing at all is to be drawn for it.</param>
    public static bool Plate(List<PadMark> marks, PadKit? kit, PadElement element, bool focus, bool on, bool plated, bool free, out bool bare)
    {
        bare = kit is null && Adorns(element.Role);
        if (kit is null) return false;
        var box = element.Box;
        var grey = element.Grey ? ".grey" : "";
        if (element.Role is { } role)
        {
            // A heading has no parts at all, only an ink.
            if (kit.Names(role)) { if (!Lay(marks, kit, role, (on ? ".focus" : focus && kit.Names(role + ".held") ? ".held" : "") + grey, box)) { bare = Adorns(role); return false; } }
            else if (element.Kind == PadElementKind.Panel || plated) { bare = Adorns(role); return false; }
            bare = element.Kind == PadElementKind.Panel;
            return true;
        }
        if (element.Kind == PadElementKind.Panel) return Lay(marks, kit, Math.Min(box.Width, box.Height) < kit.PanelFrom ? "panel.slot" : "panel", grey, box);
        if (!plated) return true;
        var kind = element.Strip is not null ? "tab" : element.Kind == PadElementKind.Entry ? "row" : "plate";
        var state = on ? ".focus" + grey : focus ? ".held" : element.Marked ? ".marked" : grey;
        if (free && kit.Names(kind + ".free" + state)) kind += ".free";
        if (!Lay(marks, kit, kind, state, box)) return false;
        if (element.Part > 0) Lay(marks, kit, "held", "", box with { Width = box.Width * element.Part });
        return true;
    }

    /// <summary>The ink of the text of an element and of its second text.</summary>
    public static (PadColour Ink, PadColour Second) Inks(PadKit kit, PadElement element, bool on)
    {
        var (grey, own) = (element.Grey, element.Ink is { } chosen ? kit.Of(chosen) : (PadColour?)null);
        if (element.Role == PadThingPanel.Figure) return (kit.Ink("dim"), own ?? kit.Ink("text"));
        if (element.Role == PadThingPanel.Field && grey) return (kit.Ink("off"), kit.Ink("off"));
        if (element.Role is { } role) { var told = kit.Ink(role + (on ? ".focus" : "") + (grey ? ".grey" : "")); return (told, on || grey || element.ValueInk is not { } worth ? Second(kit, role, grey) ?? told : Of(kit, worth)); }
        if (element.Strip is not null && !grey) { var name = kit.Ink(element.Marked ? "tab.marked" : "tab"); return (name, name); }
        // The open one of two sides, which the triggers change, is a tab as well.
        if (element is { Kind: PadElementKind.Entry, Marked: true, TakesFocus: false }) { var side = kit.Ink("tab.marked"); return (side, side); }
        if (on) { var held = kit.Ink(grey ? "focus.off" : "focus"); return (held, held); }
        if (grey) return (kit.Ink("off"), kit.Ink("off"));
        if (element.ValueInk is { } value) return (own ?? kit.Ink("text"), Of(kit, value));
        var ink = element.Kind == PadElementKind.Title && own is null ? kit.Ink("title") : element.Marked ? kit.Ink("marked") : own ?? kit.Ink("text");
        return (ink, own is null ? kit.Ink("dim") : ink);
    }

    // A role whose second text only adds something has an ink for it, the same in focus and in all its states.
    private static PadColour? Second(PadKit kit, string role, bool grey) => role.Split('.')[0] + ".detail" is var name && kit.Inks.Contains(name) ? kit.Ink(name + (grey ? ".grey" : "")) : null;
    // The light of the page is the ink of its texts.
    private static PadColour Of(PadKit kit, PadColour colour) => colour == PadPicture.Light ? kit.Ink("text") : kit.Of(colour);

    /// <summary>A thing in its cells or in its place on the body.</summary>
    public static bool Thing(List<PadMark> marks, PadKit? kit, PadElement element, bool focus, bool on) =>
        Lay(marks, kit, "thing", on ? element.Grey ? ".focus.grey" : ".focus" : element.Grey || element.Faint ? ".grey" : focus || element.Marked ? ".marked" : "", element.Box);

    /// <summary>The plate under the sign of a button; the sign itself is the mark that follows.</summary>
    public static PadMark Sign(List<PadMark> marks, PadKit? kit, PadMark sign, bool grey)
    {
        var (cross, state) = (PadSigns.Cross(PadSigns.Of(sign.Text)), grey ? ".grey" : "");
        return Lay(marks, kit, cross ?? "sign", state, sign.Box) ? sign with { Colour = kit!.Ink("sign" + state), Bare = true } : sign;
    }

    /// <summary>A prompt, filled from the left as far as its button was held.</summary>
    public static bool Prompt(List<PadMark> marks, PadKit? kit, PadBox pill, double held)
    {
        if (kit?.For("prompt.held") is null || !Lay(marks, kit, "prompt", "", pill)) return false;
        return held <= 0 || Lay(marks, kit, "prompt", ".held", pill, seen: Until(pill, pill.X + pill.Width * Math.Min(1, held)));
    }
}
