using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4419: what a scenario needs to play the hero's death headless: the hero's death over the world's session. <see cref="DeathHost"/> is the <see cref="IAreaDeathHost"/> the viewer's
/// own host answers (<c>TerrainViewerApp.DeathHost</c>), without the drawing, the sound and the scene flow: the slide table of the installed rules and the picture's bytes are read from the
/// content stack as the viewer reads them, the rule setting is the session's, the save the box offers is <see cref="AreaSaveList.DeadHeroSave"/> (the one decision both share), and a Yes loads
/// the save through the real quick load (<see cref="LoadSlot"/>, which moves the world to the loaded session as the viewer's load moves its hosts). What the stage shows (the fall animation of
/// the hero, the picture drawn, the box and its buttons, the music and the voice heard, the cover's frozen frame) stays in the windowed stub of the stage <c>death</c>.
/// </summary>
public sealed partial class QuestWorld
{
    /// <summary>The largest slide picture the viewer reads (8 MiB).</summary>
    public const int MaxSlidePictureBytes = 8 << 20;

    /// <summary>The slide table of the installed rules (<c>rules\slide.mes</c>), read from the world's content stack.</summary>
    public AreaSlideTable DeathSlides() => AreaSlideTable.Load(_stack);

    /// <summary>Writes the game into <paramref name="library"/> as a new numbered save (the viewer's save list), the hero standing where the world has it; the save's name, or null when it failed.</summary>
    public string? SaveInto(GameSaveLibrary library, Func<GameSessionOwner, GameSaveSummary>? summary = null)
    {
        var cell = HeroCell;
        var placement = new ActorPlacement(new(MapNumber), new(cell.X, cell.Y), Hero.StandingDirection);
        AreaHeroOffset.Record(Session, Hero, ShownKnockbacks);
        var saved = AreaQuickSave.Save(Session, placement, library, null, summary ?? (session => AreaSaveList.Summary(session, "scenario", "")));
        return saved.Saved ? saved.Library?.Name : null;
    }

    /// <summary>Loads the save in <paramref name="slot"/> as the quick load does and moves the world to it; null when it began and finished, else why nothing changed.</summary>
    public string? LoadSlot(GameSessionSaveSlot slot)
    {
        var loaded = AreaQuickSave.Load(slot, Session, _ => null);
        if (loaded.Owner is not { } owner) return loaded.Status;
        var actor = owner.QueryActor();
        AdoptLoaded(owner, new(checked((int)actor.Cell.X), checked((int)actor.Cell.Y)));
        Note(new("loaded", "session", $"map {owner.QueryActor().Map.RuntimeMap}"));
        return null;
    }

    /// <summary>The death's host over this world; <paramref name="library"/> holds the saves the box offers.</summary>
    public QuestDeathHost DeathHost(GameSaveLibrary library) => new(this, library);
}

/// <summary>The hero's death as a scenario meets it: every call the death makes is noted in <see cref="Calls"/>, in order.</summary>
public sealed class QuestDeathHost(QuestWorld world, GameSaveLibrary library) : IAreaDeathHost
{
    public List<string> Calls { get; } = [];
    /// <summary>The size of the last picture shown (the BMP header's), 0 × 0 when none showed or it did not read.</summary>
    public (int Width, int Height) Picture { get; private set; }
    public int Loads { get; private set; }
    public int Resets { get; private set; }

    public bool HeroDead => world.Session.QueryHeroLife()?.Status is { IsDead: true, DeadOnlyHere: false };
    public bool MenuOpen { get; set; }
    public AreaSlideTable Slides => world.DeathSlides();
    public IReadOnlyList<int> SlideQueue(AreaSlideKind kind) => AreaSlideScripts.Run(kind, world.Content, world.Session).Slides;
    public void CloseWindows() => Calls.Add("windows");
    public void CloseMenu() { Calls.Add("menu"); MenuOpen = false; }
    public void Fade(bool toBlack, int milliseconds) => Calls.Add($"fade {(toBlack ? "out" : "in")} {milliseconds}");
    public void BeginSlides() => Calls.Add("music");

    public bool ShowSlide(AreaSlidePair slide)
    {
        var bytes = AreaSlideTable.ReadFile(world.Stack, slide.Image, QuestWorld.MaxSlidePictureBytes, out _);
        Picture = bytes is { Length: >= 26 } && bytes[0] == (byte)'B' && bytes[1] == (byte)'M' ? (BitConverter.ToInt32(bytes, 18), Math.Abs(BitConverter.ToInt32(bytes, 22))) : default;
        Calls.Add("show " + slide.Id);
        return Picture != default;
    }

    public bool StartVoice(AreaSlidePair slide)
    {
        VoicePlaying = AreaSlideTable.ReadFile(world.Stack, slide.Voice, QuestWorld.MaxSlidePictureBytes, out _) is not null;
        Calls.Add("voice " + slide.Id);
        return VoicePlaying;
    }

    public bool VoicePlaying { get; private set; }
    public void EndSlide() { Calls.Add("end slide"); VoicePlaying = false; }
    public void EndSlides() => Calls.Add("end slides");

    public string? Reset(out bool lasting) { Calls.Add("reset"); Resets++; lasting = false; return null; }
    public LifecycleRuleProfile Rules => world.Session.Rules.Lifecycle;
    public string? HeroSave => AreaSaveList.DeadHeroSave(world.Session, library, out _, out _, out _)?.Name;
    public void Ask(string save, string? notice) => Calls.Add("ask " + save);
    public void EndAsk() => Calls.Add("end ask");

    public string? LoadLastSave(string save)
    {
        Loads++; Calls.Add("load " + save);
        return world.LoadSlot(library.Slot(save));
    }

    public bool LoadSettled => true;
}
