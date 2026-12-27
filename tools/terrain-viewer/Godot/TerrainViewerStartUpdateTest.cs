using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The look for a newer build at every start, over a made-up package and made-up answers: a start that goes straight on asks once behind the game, the
// next one opens the launcher with the offer, and Play or Quit there answers it. No request is sent. (ARC-DEV-6423)
public partial class ViewerToolsApp
{
    private async Task StartUpdateForSelfTest(string directory, string settingsPath, Action<bool, string> require, Func<bool, Task> start, Func<Task> play, Func<bool> started)
    {
        LauncherUpdateManifest Build(int day) => new($"nightly-2026-12-{day}", new string((char)('a' + day % 6), 40), $"2026-12-{day}", new(2026, 12, day, 1, 2, 3, TimeSpan.Zero),
            [new(LauncherUpdateSystem.WindowsX64, "a.zip", 114_000_000, new string('0', 64))]);
        LauncherSettings Stored() => LauncherSettingsFile.Load(settingsPath).Settings;
        void Store(Func<LauncherSettings, LauncherSettings> change) => require(LauncherSettingsFile.Save(settingsPath, change(Stored())) == LauncherSettingsSaveStatus.Saved, "the settings are written");
        async Task Frames() { for (var frame = 0; frame < 5; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        void DropPanel() { _launcherPanel?.QueueFree(); (_launcherPanel, _launcher) = (null, null); } // the next screen gets an updater of its own
        var place = new LauncherUpdatePlace(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, System.IO.Directory.CreateDirectory(System.IO.Path.Combine(directory, "package")).FullName,
            LauncherUpdateExchange.Product + ".exe");
        var asked = 0;
        var answer = new TaskCompletionSource<LauncherUpdateLook>();
        LauncherUpdateHost Host(int day) => new(new ViewerBuildInfo(Build(day).Commit, Build(day).Date) { Time = Build(day).Time }, place, directory, _ =>
        {
            Interlocked.Increment(ref asked);
            return answer.Task;
        });
        async Task Straight(string why)
        {
            _startLook = null;
            await start(false);
            require(started() && _launcher is null, "the start goes straight to the game: " + why);
        }
        async Task Answer(LauncherUpdateLook look)
        {
            answer.SetResult(look);
            if (_startLook is { } behind) await behind;
            await Frames();
            answer = new();
        }

        // A source run, an automated run: nothing is asked, and a build remembered by a package opens nothing.
        Store(settings => settings with { ShowAtStart = false, LookForUpdates = true, FoundUpdate = new(Build(28), false) });
        await Straight("a run that is no player's package");
        require(_startLook is null && Stored().FoundUpdate is not null, "a source run asks nothing and forgets nothing");
        Store(settings => settings with { FoundUpdate = null });
        DropPanel();
        _launcherUpdatesForSelfTest = Host(27);

        await Straight("before the answer came");
        await Frames();
        require(asked == 1 && _startLook is { IsCompleted: false } && Stored().FoundUpdate is null, $"the look runs behind the game, once: {asked}");
        await Answer(new(LauncherUpdateStatus.NoAnswer));
        require(asked == 1 && Stored().FoundUpdate is null, "no answer changes nothing");
        await Straight("still nothing found");
        await Answer(new(LauncherUpdateStatus.Done, Build(28)));
        require(asked == 2 && Stored().FoundUpdate == new LauncherFoundUpdate(Build(28), false) && _launcher is null, "a newer build is remembered and the game goes on");

        await start(false);
        await Frames();
        require(!started() && _launcher is { Reason: LauncherShowReason.NewBuild, CanPlay: true } && _launcherPanel is { IsOpen: true, Update.State: LauncherUpdateState.Offered }
                && _launcherPanel._updateAction is { Visible: true, Text: "Download and install" } && asked == 3, "the next start opens the launcher with the offer before any answer");
        await Answer(new(LauncherUpdateStatus.NoAnswer));
        require(_launcherPanel!._updateAction.Visible && !Stored().FoundUpdate!.Answered, "without a network the offer stays; closing the window is no answer");
        await play();
        require(started() && Stored().FoundUpdate == new LauncherFoundUpdate(Build(28), true), "Play goes on to the game and answers the offer");
        await start(true);
        _launcherPanel.ResetForSelfTest();
        require(Stored().FoundUpdate is null, "Reset settings clears the memory");
        await play();
        require(started() && Stored().FoundUpdate == new LauncherFoundUpdate(Build(28), true), "Play after it answers the offer again");
        await Straight("the build was answered");
        await Answer(new(LauncherUpdateStatus.Done, Build(28)));
        require(Stored().FoundUpdate!.Answered, "the same build found again stays answered");
        await Straight("still the same build");
        await Answer(new(LauncherUpdateStatus.Done, Build(29)));
        require(Stored().FoundUpdate == new LauncherFoundUpdate(Build(29), false), "a newer one is not answered");

        DropPanel();
        await start(false);
        require(_launcher is { Reason: LauncherShowReason.NewBuild }, "a newer build opens the launcher again");
        var quits = 0;
        _quitForSelfTest = _ => quits++;
        ((Button)_launcherPanel!._contents.FindChild("Quit", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        _quitForSelfTest = null;
        require(quits == 1 && Stored().FoundUpdate!.Answered, "Quit answers the offer too");
        await Answer(new(LauncherUpdateStatus.Done));
        require(Stored().FoundUpdate is null && _launcher!.Settings.FoundUpdate is null && !_launcherPanel._updateAction.Visible, "a withdrawn build is forgotten");

        DropPanel(); // the stand-in for Quit left the screen open
        Store(settings => settings with { FoundUpdate = new(Build(29), false), LookForUpdates = false });
        asked = 0;
        await Straight("the option is off");
        require(asked == 0 && _startLook is null, "with the option off nothing is asked");
        Store(settings => settings with { LookForUpdates = true });
        _launcherUpdatesForSelfTest = Host(29);
        await Straight("the build is installed");
        require(Stored().FoundUpdate is null, "an installed build is forgotten");
        await Answer(new(LauncherUpdateStatus.Done, Build(29)));
        require(Stored().FoundUpdate is null, "and not found again");

        DropPanel();
        _launcherUpdatesForSelfTest = null;
        _startLook = null;
    }
}
