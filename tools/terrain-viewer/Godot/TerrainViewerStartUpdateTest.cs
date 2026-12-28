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
        var (asked, answered) = (0, 0); // the first is counted by the look's own thread
        var answer = new TaskCompletionSource<LauncherUpdateLook>();
        LauncherUpdateHost Host(int day) => new(new ViewerBuildInfo(Build(day).Commit, Build(day).Date) { Time = Build(day).Time }, place, directory, _ =>
        {
            Interlocked.Increment(ref asked);
            return answer.Task;
        });
        async Task Straight(string why)
        {
            await start(false);
            require(started() && _launcher is null, "the start goes straight to the game: " + why);
        }
        // The look asks on a thread of its own, which a loaded machine may start late: the call is awaited before it is counted. (ARC-DEV-6462)
        async Task Asked(string why)
        {
            await LauncherWaitForSelfTest(() => Volatile.Read(ref asked) > answered, "the look never asked: " + why, require);
            AskedOnce(answered + 1, why);
        }
        void AskedOnce(int looks, string why) => require(Volatile.Read(ref asked) == looks, $"one look at each start, {why}: asked {Volatile.Read(ref asked)} times, not {looks}");
        // Ends once the answer was used: behind the game that is the end of its task, on the launcher the update line, which the look's end always draws again.
        async Task Answer(LauncherUpdateLook look, string why)
        {
            await Asked(why);
            const string waiting = "the look is under way";
            var behind = _startUpdate!.Behind;
            require(behind is null == _launcher is not null, "the look belongs to the launcher or to the game: " + why);
            if (behind is null) _launcherPanel!._updateLine.Text = waiting;
            answer.SetResult(look);
            await LauncherWaitForSelfTest(() => behind?.IsCompleted ?? _launcherPanel!._updateLine.Text != waiting, "the look did not end after its answer: " + why, require);
            if (behind is not null) await behind;
            AskedOnce(++answered, why);
            answer = new();
        }

        // A source run, an automated run: nothing is asked, and a build remembered by a package opens nothing.
        Store(settings => settings with { ShowAtStart = false, LookForUpdates = true, FoundUpdate = new(Build(28), false) });
        await Straight("a run that is no player's package");
        require(_startUpdate!.Behind is null && Stored().FoundUpdate is not null, "a source run asks nothing and forgets nothing");
        Store(settings => settings with { FoundUpdate = null });
        DropPanel();
        _launcherUpdatesForSelfTest = Host(27);

        await Straight("before the answer came");
        await Asked("behind the game");
        require(_startUpdate!.Behind is { IsCompleted: false } && Stored().FoundUpdate is null, "the look runs behind the game and remembers nothing before its answer");
        await Answer(new(LauncherUpdateStatus.NoAnswer), "no answer");
        require(Stored().FoundUpdate is null, "no answer changes nothing");
        await Straight("still nothing found");
        await Answer(new(LauncherUpdateStatus.Done, Build(28)), "a newer build");
        require(Stored().FoundUpdate == new LauncherFoundUpdate(Build(28), false) && _launcher is null, "a newer build is remembered and the game goes on");

        await start(false);
        await Asked("on the launcher");
        require(!started() && _launcher is { Reason: LauncherShowReason.NewBuild, CanPlay: true } && _launcherPanel is { IsOpen: true, Update.State: LauncherUpdateState.Offered }
                && _launcherPanel._updateAction is { Visible: true, Text: "Download and install" }, "the next start opens the launcher with the offer before any answer");
        await Answer(new(LauncherUpdateStatus.NoAnswer), "no answer on the launcher");
        require(_launcherPanel!._updateAction.Visible && !Stored().FoundUpdate!.Answered, "without a network the offer stays; closing the window is no answer");
        await play();
        require(started() && Stored().FoundUpdate == new LauncherFoundUpdate(Build(28), true), "Play goes on to the game and answers the offer");
        await start(true);
        _launcherPanel.ResetForSelfTest();
        require(Stored().FoundUpdate is null, "Reset settings clears the memory");
        await play();
        require(started() && Stored().FoundUpdate == new LauncherFoundUpdate(Build(28), true), "Play after it answers the offer again");
        await Straight("the build was answered");
        await Answer(new(LauncherUpdateStatus.Done, Build(28)), "the same build");
        require(Stored().FoundUpdate!.Answered, "the same build found again stays answered");
        await Straight("still the same build");
        await Answer(new(LauncherUpdateStatus.Done, Build(29)), "a newer build than the answered one");
        require(Stored().FoundUpdate == new LauncherFoundUpdate(Build(29), false), "a newer one is not answered");

        DropPanel();
        await start(false);
        require(_launcher is { Reason: LauncherShowReason.NewBuild }, "a newer build opens the launcher again");
        var quits = 0;
        _quitForSelfTest = _ => quits++;
        ((Button)_launcherPanel!._contents.FindChild("Quit", owned: false)).EmitSignal(BaseButton.SignalName.Pressed);
        _quitForSelfTest = null;
        require(quits == 1 && Stored().FoundUpdate!.Answered, "Quit answers the offer too");
        await Answer(new(LauncherUpdateStatus.Done), "a withdrawn build");
        require(Stored().FoundUpdate is null && _launcher!.Settings.FoundUpdate is null && !_launcherPanel._updateAction.Visible, "a withdrawn build is forgotten");

        DropPanel(); // the stand-in for Quit left the screen open
        Store(settings => settings with { FoundUpdate = new(Build(29), false), LookForUpdates = false });
        await Straight("the option is off");
        require(_startUpdate!.Behind is null, "with the option off nothing is asked");
        AskedOnce(answered, "with the option off");
        Store(settings => settings with { LookForUpdates = true });
        _launcherUpdatesForSelfTest = Host(29);
        await Straight("the build is installed");
        require(Stored().FoundUpdate is null, "an installed build is forgotten");
        await Answer(new(LauncherUpdateStatus.Done, Build(29)), "the installed build");
        require(Stored().FoundUpdate is null, "and not found again");
        await Frames();
        AskedOnce(answered, "in the whole step");

        DropPanel();
        _launcherUpdatesForSelfTest = null;
    }
}
