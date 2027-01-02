using Arcanum.Data.Hd;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session.Launcher;
using Arcanum.Session.Settings;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the launcher's HD lines ask of the client.</summary>
/// <param name="Settings">The game settings as they are now.</param>
/// <param name="Save">Takes and saves other settings; the HD value itself goes through <paramref name="ChooseHd"/>.</param>
/// <param name="NotSaved">The last save did not reach the file.</param>
/// <param name="PackText">What the next start reads for the pack.</param>
/// <param name="Pack">The pack the next start would draw from.</param>
/// <param name="LauncherFile">The file that holds the launcher's own settings, the HD fonts among them; null when this run keeps none.</param>
/// <param name="Module">The module archive of the chosen game folder, null without a ready one.</param>
/// <param name="WorldScale">The scale that caps the world zoom.</param>
/// <param name="Closed">The screen is gone or busy with a start.</param>
/// <param name="Change">Changes the settings the screen holds, which Play writes.</param>
public sealed record LauncherHdPort(Func<AreaGameSettings> Settings, Action<AreaGameSettings> Save, Action<bool> ChooseHd, Func<bool> NotSaved, Func<string> PackText, Func<HdPack?> Pack, Func<string?> LauncherFile, Func<string?> Module, Func<double> WorldScale, Func<bool> Closed, Action<Action<LauncherScreen>> Change, bool Automated);

/// <summary>
/// The HD lines and pages of the launcher screen (HD, HD pack, world zoom, effects, fonts): a change is saved at once in the settings file, and the game that Play starts reads it like any start (the pack source from the next
/// one). HD is one value: On is the Steamwoven interface with the HD art and fonts and the relit lighting, Off the Original look; this screen is the only place that saves it.
/// (ARC-UI-143, ARC-UI-2174, ARC-UI-3142, ARC-UI-6534)
/// </summary>
public sealed class LauncherHdSettings
{
    /// <summary>What HD Off means, said under the lines instead of the pack.</summary>
    internal const string OffNote = "HD Off: the game shows the pure Original look. Nothing of HD is loaded, and nothing in the game switches it on.";

    private readonly LauncherPanel _panel;
    private readonly LauncherHdPort _port;
    // What the next start reads for the pack (and the environment overrides of this run), and why a choice was not saved; the screen shows both.
    private string _packNote = "", _problem = "";
    // The pack of the sample, and the source it was opened from.
    private (HdPackSourceMode Source, string? Path, HdPack? Pack)? _pack;
    private HdArchiveFolderPort? _archiveFolder;
    private string? _archives;

    public LauncherHdSettings(LauncherPanel panel, LauncherHdPort port)
    {
        (_panel, _port) = (panel, port);
        panel.HdRequested += ChooseHd;
        panel.HdWorldZoomRequested += ChooseWorldZoom;
        panel.HdScreenRequested += ChooseScreen;
        panel.ThemeRequested += ChooseTheme;
        panel.EffectsRequested += ChooseEffects;
        panel._fonts.Asked += _ => SaveFonts(); // the screen has taken the choice: it listens first
        panel.PageTurned += Apply;
        panel.HdPackRequested += ChoosePack;
        panel.Rendered += () => { if (panel.Shows(LauncherPage.HdFonts) || panel.Shows(LauncherPage.HdEffects) && panel._view._aside.Strip?._module != _port.Module()) Apply(); }; // another font or game folder, or one that is ready now
        panel.Closed += () => { panel._view._aside.DropStrip(); panel._fonts.DropLetters(); _pack = null; }; // the game opens its own pack
        _archives = port.LauncherFile() is { } file ? LauncherSettingsFile.Load(file).Settings.HdArchiveFolder : null;
        if (!port.Automated) Archive = new(panel, InstalledHd.Installer, InstalledHd.Repaired, LetGo, ArchiveInstalled, ArchiveFolder);
    }

    /// <summary>The folder of the archives in the launcher's settings; what the file did not take holds for this run. (ARC-DEV-6659)</summary>
    internal HdArchiveFolderPort ArchiveFolder => _archiveFolder ??= new(() => _archives, folder =>
    {
        if (folder == _archives) return;
        if (folder is not null && !LauncherSettingsCodec.SafePath(folder)) { Problem("that folder cannot be used"); return; }
        _archives = folder;
        _port.Change(screen => screen.SetHdArchiveFolder(folder));
        var saved = _port.LauncherFile() is { } path ? LauncherSettingsFile.Save(path, LauncherSettingsFile.Load(path).Settings with { HdArchiveFolder = folder }) : (LauncherSettingsSaveStatus?)null;
        GD.Print($"ARC-DEV-6659 folder of the HD archives {(folder is null ? "forgotten" : "chosen")} save={saved?.ToString() ?? "skipped (automated run)"}");
        if (saved is not (null or LauncherSettingsSaveStatus.Saved)) Problem("the folder of the HD archives could not be saved");
    });

    /// <summary>The install from an archive; none in an automated run but the self-test's own.</summary>
    internal LauncherHdArchive? Archive { get; set; }

    /// <summary>Lets go of the pack and of every picture and font of it: on Windows a folder with an open file cannot be moved.</summary>
    internal void LetGo()
    {
        _panel._view._aside.DropStrip();
        _panel._fonts.DropLetters();
        _pack = null;
        InterfaceHd.Configure(null, false);
        SteamwovenKitStore.Reset();
    }

    /// <summary>The installed HD is in force from this start on: HD On, the pack source Auto. Tells where the game reads another copy than the installed one.</summary>
    internal IReadOnlyList<string> ArchiveInstalled(HdArchiveDescription archive)
    {
        SteamwovenKitStore.Rescan();
        _port.ChooseHd(true);
        _port.Save(_port.Settings() with { HdPackSource = HdPackSourceMode.Auto });
        _packNote = _port.PackText();
        Saved();
        if (_port.Automated) return [];
        var notes = new List<string>();
        // The text of the choice, not the choice again: that looks at every file of the pack.
        if (!HdPackSourceChoice.Names(_packNote, HdPackSourceResolver.GameLabel, archive.PackId))
            notes.Add(_packNote.Contains($": {HdPackSourceResolver.GameLabel}, ", StringComparison.Ordinal)
                ? "Another HD pack lies in the game's own folder and is read before it (see below): move that one away."
                : "With HD pack Auto the game reads another copy first (see below); choose Game to use the installed one.");
        if (SteamwovenKitStore.Root is not { } kit || !Under(kit, InstalledHd.KitFolder)) notes.Add("The parts of the windows come from another folder in this run.");
        return notes;
    }

    private static bool Under(string path, string folder) => (System.IO.Path.GetFullPath(path) + System.IO.Path.DirectorySeparatorChar)
        .StartsWith(System.IO.Path.GetFullPath(folder) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Shows the settings with the note on the pack.</summary>
    public void Open()
    {
        _packNote = _port.PackText();
        if (!string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("ARC_VISUAL_PROFILE")) && !_port.Automated) _packNote += " (this run's ARC_VISUAL_PROFILE overrides HD)";
        Problem("");
    }

    private void Show()
    {
        var settings = _port.Settings();
        var note = settings.HdInterface ? _packNote : OffNote;
        _panel.Look = PadLook.Of(settings.PadPreferences);
        _panel.Hd = new LauncherHdLines(settings.HdInterface, settings.HdPackSource,
            settings.WorldZoomStep, SteamwovenWorldZoom.Cap(_port.WorldScale()), settings.HdEffects, settings.HdScreen, note, _problem, settings.PadPreferences.Theme);
        Apply();
    }

    private void Problem(string problem)
    {
        _problem = problem;
        Show();
    }

    private void Saved() => Problem(_port.NotSaved() ? "the HD settings could not be saved" : "");

    private void ChooseHd(bool on)
    {
        _port.ChooseHd(on);
        GD.Print($"ARC-UI-2174 launcher HD={(on ? "On" : "Off")}");
        Saved();
    }

    /// <summary>The world zoom of the Steamwoven look (0 = automatic, else a step the window offers). (ARC-UI-3059)</summary>
    private void ChooseWorldZoom(int step)
    {
        var settings = _port.Settings();
        if (step is < 0 or > SteamwovenWorldZoom.MaxStep || step != settings.WorldZoomStep && !SteamwovenWorldZoom.Offered(step, _port.WorldScale())) return;
        _port.Save(settings with { WorldZoomStep = step });
        GD.Print($"ARC-UI-3059 launcher world zoom={(step == 0 ? "auto" : step + "x")}");
        Saved();
    }

    private void ChooseScreen(HdScreen screen)
    {
        if (!Enum.IsDefined(screen)) return;
        _port.Save(_port.Settings() with { HdScreen = screen });
        GD.Print($"ARC-UI-6535 launcher screen={screen}");
        Saved();
    }

    /// <summary>The theme of the game's options, for the launcher as well; the next frame follows it. (ARC-UI-7054)</summary>
    private void ChooseTheme(PadTheme theme)
    {
        if (!Enum.IsDefined(theme)) return;
        var settings = _port.Settings();
        _port.Save(settings with { PadPreferences = settings.PadPreferences with { Theme = theme } });
        GD.Print($"ARC-UI-7054 launcher theme={theme}");
        Problem(_port.NotSaved() ? "the theme could not be saved" : "");
    }

    private void ChooseEffects(HdEffects effects)
    {
        _port.Save(_port.Settings() with { HdEffects = effects });
        GD.Print($"ARC-UI-6538 launcher {effects}");
        Saved();
    }

    /// <summary>The fonts the screen shows now go to the launcher's settings; the file is read again, so nothing else in it changes. (ARC-UI-6532)</summary>
    private void SaveFonts()
    {
        if (_port.LauncherFile() is not { } path) return;
        var stored = LauncherSettingsFile.Load(path).Settings;
        var wanted = stored with { HdTextFont = _panel._shown.HdTextFont, HdPlaceFonts = _panel._shown.HdPlaceFonts };
        if (wanted == stored) { Problem(""); return; }
        var saved = LauncherSettingsFile.Save(path, wanted);
        GD.Print($"ARC-UI-6532 launcher HD fonts text={HdTextFontChoices.Name(wanted.HdTextFont)} places={wanted.HdPlaceFonts} save={saved}");
        Problem(saved == LauncherSettingsSaveStatus.Saved ? "" : "the HD fonts could not be saved");
    }

    /// <summary>A page below HD is on the screen: its samples follow the settings, with the same art, fonts and pack as the game. Nothing of HD is read before.</summary>
    private void Apply()
    {
        var settings = _port.Settings();
        if (!settings.HdInterface)
        {
            InterfaceHd.Configure(null, false);
            StripGlow.Configure(settings.HdEffects, false);
            _pack = null;
            return;
        }
        var effects = _panel.Shows(LauncherPage.HdEffects);
        if (!effects && !_panel.Shows(LauncherPage.HdFonts)) return;
        if (_pack is not { } known || known.Source != settings.HdPackSource || known.Path != settings.HdPackPath) _pack = known = (settings.HdPackSource, settings.HdPackPath, _port.Pack());
        InterfaceHd.Configure(known.Pack, true);
        if (effects)
        {
            StripGlow.Configure(settings.HdEffects, settings.HdInterface);
            _panel._view._aside.ShowStrip(_port.Module());
            return;
        }
        AreaHdFontsInForce.Apply(_panel._shown.HdTextFont, _panel._shown.HdPlaceFonts);
        _panel._fonts.Fill(_panel._shown);
        _panel._fonts.ReadLetters(_port.Module());
    }

    private void ChoosePack(HdPackSourceMode mode)
    {
        if (!Enum.IsDefined(mode)) return;
        _port.Save(_port.Settings() with { HdPackSource = mode });
        _packNote = _port.PackText();
        GD.Print($"ARC-UI-143 launcher HD pack={HdPackSourceResolver.ModeName(mode)}; " + _packNote);
        Saved();
        if (mode == HdPackSourceMode.Custom) AskPackFolder();
    }

    /// <summary>The system folder dialog for the Custom source (a pack folder, or a folder of packs), with the gamepad the launcher's own list; where there is none the note names the setting.</summary>
    private void AskPackFolder()
    {
        var start = _port.Settings().HdPackPath is { } saved && System.IO.Directory.Exists(saved) ? saved
            : System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        const string title = "HD pack: a pack folder or a folder of packs";
        if (!_port.Automated && _panel.ListPicks) { _panel.PickFromList(new(title, Fits: HoldsPack), start, path => PackFolderChosen(path ?? "")); return; }
        if (_port.Automated || DisplayServer.GetName() == "headless" || !DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile))
        {
            _packNote += " | no folder dialog here: the folder is the hdPackPath of the game settings file";
            Show();
            return;
        }
        var failure = DisplayServer.FileDialogShow(title, start, "", false, DisplayServer.FileDialogMode.OpenDir, [],
            Callable.From<bool, string[], int>((ok, paths, _) =>
            {
                var folder = ok && paths.Length > 0 ? paths[0] : "";
                Callable.From(() => PackFolderChosen(folder)).CallDeferred();
            }));
        _panel.DialogOpen = failure == Error.Ok;
        if (failure != Error.Ok) Problem("the folder dialog did not open (" + failure + ")");
    }

    /// <summary>A pack folder, or a folder with one directly in it.</summary>
    private static bool HoldsPack(string folder) => System.IO.Directory.EnumerateDirectories(folder).Prepend(folder).Any(at => System.IO.File.Exists(System.IO.Path.Combine(at, HdPack.ManifestFile)));

    /// <summary>The folder the dialog returned, empty when it was cancelled. While Play is under way or after the screen closed the setting stays as it is.</summary>
    internal void PackFolderChosen(string folder)
    {
        _panel.DialogOpen = false;
        if (folder.Length == 0 || _port.Closed()) return;
        if (folder.Length > AreaGameSettingsCodec.MaxPath || !ArcanumConfig.ValidValue(folder) || !System.IO.Directory.Exists(folder)) { Problem("that folder cannot be used"); return; }
        _port.Save(_port.Settings() with { HdPackSource = HdPackSourceMode.Custom, HdPackPath = folder });
        _packNote = _port.PackText();
        Saved();
    }
}
