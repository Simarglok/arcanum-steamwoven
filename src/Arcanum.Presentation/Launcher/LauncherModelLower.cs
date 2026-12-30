using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.World;

namespace Arcanum.Presentation.Launcher;

// The pages below HD and Game: the effects and the fonts of the HD, the steps for Steam and the list of folders.
public static partial class LauncherModel
{
    private const string PageDefaults = "Puts this page back to its defaults and leaves every other page alone.";

    private static List<LauncherLine> EffectLines(LauncherState state)
    {
        var (effects, hd) = (state.Game.HdEffects, state.Game.HdInterface ? "" : NeedsHd);
        var glow = hd.Length > 0 ? hd : effects.Glow ? "" : "Needs the glow On.";
        var alive = glow.Length > 0 ? glow : effects.Animation ? "" : "Needs the animation On.";
        LauncherChoice[] powers = [.. StripMotionRules.Powers.Select(power => new LauncherChoice(power == 0 ? "Off" : power + " %"))];
        LauncherLine Power(LauncherLineId id, string name, int power, string help) => Values(id, name, powers, Math.Max(StripMotionRules.Powers.ToList().IndexOf(power), 0), help, alive);
        LauncherChoice[] looks = [new("A: near original"), new("B: softer"), new("C: brighter")];
        return
        [
            Switch(LauncherLineId.Glow, "Glow of the strip", effects.Glow, "Lamps and columns of the bottom strip glow.", refused: hd),
            Values(LauncherLineId.GlowStrength, "Strength", [.. Enum.GetNames<StripGlowStrength>().Select(name => new LauncherChoice(name))], (int)effects.Strength, "How strong the glow is.", glow),
            Switch(LauncherLineId.GlowLamps, "Experience lamps", effects.Lamps, "The lamps of experience glow.", refused: glow),
            Switch(LauncherLineId.GlowHealth, "Health column", effects.HealthColumn, "The red column glows.", refused: glow),
            Switch(LauncherLineId.GlowFatigue, "Fatigue column", effects.FatigueColumn, "The blue column glows.", refused: glow),
            Switch(LauncherLineId.SmoothLevels, "Smooth levels", effects.SmoothLevels, "The columns rise and fall smoothly instead of in steps.", refused: glow),
            Switch(LauncherLineId.Animation, "Animation", effects.Animation, "The liquid, the lamps and the line of experience move.", refused: glow),
            Power(LauncherLineId.Liquid, "Liquid", effects.Liquid, "How strong the slow currents and small bubbles in the columns are."),
            Power(LauncherLineId.Boiling, "Boiling", effects.Boiling, "How hard a column boils as it runs out: from a half down, the most at a tenth."),
            Power(LauncherLineId.LampFlicker, "Lamp flicker", effects.LampFlicker, "How much the burning lamps flicker and a new one blinks before it burns."),
            Power(LauncherLineId.Current, "Line current", effects.Current, "How bright the light running along the orange line is, and its sparks when you gain experience."),
            Values(LauncherLineId.GroundLight, "Light: ground", looks, (int)effects.GroundLight, "The light of the world on ground and floors.", hd),
            Values(LauncherLineId.ObjectLight, "Light: things", looks, (int)effects.ObjectLight, "The light of the world on walls, things and roofs.", hd),
            Values(LauncherLineId.PeopleLight, "Light: people", looks, (int)effects.PeopleLight, "The light of the world on people and light sources.", hd),
            Does(LauncherLineId.EffectsDefaults, "Defaults", "this page only", PageDefaults, new LauncherAction("Back to defaults", new(LauncherAsk.EffectsDefaults))) with { Refused = hd },
        ];
    }

    /// <summary>The effects with the choice <paramref name="at"/> of a line of their page.</summary>
    public static HdEffects WithEffect(HdEffects effects, LauncherLineId line, int at)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return line switch
        {
            LauncherLineId.Glow => effects with { Glow = at == 1 },
            LauncherLineId.GlowStrength => effects with { Strength = (StripGlowStrength)at },
            LauncherLineId.GlowLamps => effects with { Lamps = at == 1 },
            LauncherLineId.GlowHealth => effects with { HealthColumn = at == 1 },
            LauncherLineId.GlowFatigue => effects with { FatigueColumn = at == 1 },
            LauncherLineId.SmoothLevels => effects with { SmoothLevels = at == 1 },
            LauncherLineId.Animation => effects with { Animation = at == 1 },
            LauncherLineId.Liquid => effects with { Liquid = StripMotionRules.Powers[at] },
            LauncherLineId.Boiling => effects with { Boiling = StripMotionRules.Powers[at] },
            LauncherLineId.LampFlicker => effects with { LampFlicker = StripMotionRules.Powers[at] },
            LauncherLineId.Current => effects with { Current = StripMotionRules.Powers[at] },
            LauncherLineId.GroundLight => effects with { GroundLight = (RelitLook)at },
            LauncherLineId.ObjectLight => effects with { ObjectLight = (RelitLook)at },
            LauncherLineId.PeopleLight => effects with { PeopleLight = (RelitLook)at },
            _ => throw new ArgumentOutOfRangeException(nameof(line)),
        };
    }

    private static List<LauncherLine> FontLines(LauncherState state)
    {
        var hd = state.Game.HdInterface ? "" : NeedsHd;
        return
        [
            .. state.Fonts.Select((font, at) => Values(LauncherLineId.Font, font.Name, [.. font.Offered.Select(name => new LauncherChoice(name))], font.Chosen,
                (font.Missing.Length > 0 ? $"{font.Missing} belongs here, but it is not on this device, so another font stands in. " : "") + "The font of this place while HD is On. Only fonts whose files are here are offered.", hd, at)
                with { StandsIn = font.Missing.Length > 0 }),
            Does(LauncherLineId.FontsDefaults, "Defaults", "this page only", PageDefaults, new LauncherAction("Back to defaults", new(LauncherAsk.FontsDefaults))) with { Refused = hd },
        ];
    }

    private static List<LauncherLine> SteamLines(LauncherState state)
    {
        var screen = state.Screen;
        var lines = new List<LauncherLine>
        {
            Does(LauncherLineId.SteamConsole, "1. Open console", "Steam runs, signed in", "Steam has to run, signed in to the account that owns Arcanum. If no console shows, quit Steam and start it with the -console option.", new LauncherAction("Open", new(LauncherAsk.OpenSteamConsole))),
            Does(LauncherLineId.SteamCommand, "2. Copy command", SteamDepot.ConsoleCommand, "Paste it into the Steam console and press Enter. Steam downloads about 1.2 GB.", new LauncherAction("Copy", new(LauncherAsk.CopySteamCommand))),
            new(new(LauncherLineId.SteamWait), "3. Wait here", screen.SteamStage.ToString())
                { Status = screen.SteamStatus, Steps = Enum.GetNames<SteamInstallStage>(), StepAt = (int)screen.SteamStage, Problem = screen.SteamFailed, Help = "Keep this page open: it notices the finished download and copies it." },
        };
        // Afterwards the status names the folder.
        if (screen.SteamStage != SteamInstallStage.Done)
            lines.Add(Does(LauncherLineId.SteamTarget, "4. Copy into", screen.SteamTarget is { } target ? Short(target) : "choose a new or empty folder", "A new or empty folder. The game is copied there by itself when the download is whole.",
                new LauncherAction("Change…", new(LauncherAsk.ChooseSteamTarget))) with { Whole = screen.SteamTarget ?? "" });
        lines.Add(Does(LauncherLineId.SteamByHand, "If nothing happens", "use what is there", "Imports the finished download now, or lets you pick the folder the console names.",
            new LauncherAction("Import now", new(LauncherAsk.ImportSteamDownload)), new LauncherAction("It is elsewhere…", new(LauncherAsk.ChooseSteamDownload))));
        return lines;
    }

    private static List<LauncherLine> FolderLines(LauncherState state) =>
    [
        .. (state.Folders?.Rows ?? []).Select((row, at) => new LauncherLine(new(LauncherLineId.FolderRow, at), row.Text, "")
        {
            Actions = [new(row.Kind switch { LauncherFolderRowKind.Up => "Up", LauncherFolderRowKind.Folder => "Open", _ => "Use it" }, new(LauncherAsk.FolderRow, at))],
            Leads = row.Kind is LauncherFolderRowKind.Up or LauncherFolderRowKind.Folder, Whole = row.Path ?? "",
        }),
    ];
}
