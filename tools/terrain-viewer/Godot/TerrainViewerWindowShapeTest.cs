using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.World;
using Arcanum.World.Tests;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>The list of windows of the common shape in the production app over the synthetic area: each event of the scene reaches every window once and in the written order,
    /// a closing reaches the open ones only, and the Fate window answers as it did when the app held its code.</summary>
    private static async Task AssertWindowShapeAsync(Node host)
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var read = typeof(TerrainLoadCoordinator).Assembly.GetType("Arcanum.World.AreaLoadOperation")!
            .GetMethod("ReadArea", BindingFlags.NonPublic | BindingFlags.Static)!;
        var area = (AreaLoadResult)read.Invoke(null, [7L, source.Owner, CancellationToken.None, null])!;
        var steps = AreaOwnerFixture.Steps(area.Snapshot, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        source.Owner.Dispose();
        var result = SyntheticActorFixture.Create(area: true).Result with { Generation = 7, Area = area, AreaStepSnapshot = steps };
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", "synthetic-module",
            "--resource", "synthetic-terrain", "--actor-resource", "synthetic-actor", "--prototypes", "synthetic-prototypes",
            "--area-mobile", "synthetic-mobile", "--area-effects", "synthetic-effects", "--area-patch", "synthetic-patch", "--source-id", "synthetic"]);
        var viewport = new SubViewport { Size = new(800, 600), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var app = new ViewerToolsApp { SelfTestBootstrap = true };
        viewport.AddChild(app); host.AddChild(viewport);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        app.SetProcess(false); app.SetProcessInput(false);
        try
        {
            app.PublishSyntheticForSelfTest(arguments, result);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            app.WindowShapeForSelfTest();
        }
        finally
        {
            app.ClearSyntheticForSelfTest();
            viewport.Free();
        }
        GD.Print("window shape self-test PASS the events reach every window in order; the Fate window keeps its answers");
    }
}

public partial class ViewerToolsApp
{
    /// <summary>A window that writes down what it is told.</summary>
    private sealed class ToldWindow(string name, List<string> told, bool open) : IViewerWindow
    {
        public bool IsOpen { get; } = open;
        public void Close(WindowCloseReason reason) => told.Add($"{name} {reason}");
        public void SceneClosed() => told.Add(name + " scene");
        public void SessionReplaced() => told.Add(name + " session");
        public void MapWindowMoved() => told.Add(name + " map window");
    }

    internal void WindowShapeForSelfTest()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("window shape: " + why); }
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var told = new List<string>();
        var list = typeof(TerrainViewerApp).GetField("_windows", Hidden)!.GetValue(this)!;
        var written = typeof(ViewerWindows).GetField("_windows", Hidden)!;
        var real = (IViewerWindow[])written.GetValue(list)!;
        Require(real is [FateWindow only] && ReferenceEquals(only, _fate), "the app's list holds its Fate window");
        void Told(string step, params string[] expected)
        {
            Require(told.SequenceEqual(expected), $"{step} told [{string.Join(", ", told)}]");
            told.Clear();
        }

        _saveLibraryForSelfTest = new(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "window-shape-" + Guid.NewGuid().ToString("N"))); // read only, never made
        // The synthetic run reads no art, so the window's view is put in as an opening would leave it.
        var view = new AreaFateView();
        AddChild(view);
        typeof(FateWindow).GetProperty(nameof(FateWindow.View), Hidden)!.SetValue(_fate, view);
        void Open()
        {
            view.Visible = true; _fate.OnTop = true;
            typeof(FateWindow).GetField("_session", Hidden)!.SetValue(_fate, ObjectMark.Of(_areaSession));
        }
        try
        {
            written.SetValue(list, (IViewerWindow[])[.. real, new ToldWindow("first", told, open: true), new ToldWindow("shut", told, open: false), new ToldWindow("last", told, open: true)]);

            Open();
            CloseOtherInterfaceWindows();
            Told("another window", "first OtherWindowOpens", "last OtherWindowOpens");
            Require(FateOpen, "the Fate window stays when another window opens");

            Require(!LoadGame(SaveLibrary.Slot("no-such-save"), "self-test ", messages: AreaLoadMessageRoute.NotesOnly) && FateOpen, "F8 without a save closes no window");
            Told("F8 without a save");
            Require(!LoadGame(SaveLibrary.Slot("no-such-save"), "self-test "), "a save that is not there does not load");
            Told("a load", "first GameLoads", "last GameLoads");
            Require(!FateOpen, "a load closes the Fate window, a failed one too");

            Open();
            Require(!_fate.HandleKey(new InputEventKey { Keycode = Key.Escape, Pressed = true }) && FateOpen, "Escape is not the Fate window's");
            _fate.OnTop = false;
            Require(!_fate.HandleKey(new InputEventKey { Keycode = Key.Space, Pressed = true }) && FateOpen, "Space belongs to the window above");
            _fate.OnTop = true;
            Require(_fate.HandleKey(new InputEventKey { Keycode = Key.Space, Pressed = true }) && !FateOpen, "Space closes the topmost Fate window");

            // Another game on the same map, as a quick load adopts it: the window stays for the rest of the frame and closes with the next.
            Open();
            var actor = _areaSession!.QueryActor();
            var created = AreaTransitionCoordinator.CreateSession(_areaSession.QueryClockSnapshot().ProfileBinding, Guid.NewGuid(), Guid.NewGuid(), new(actor.Cell.X, actor.Cell.Y), actor.Map.RuntimeMap, null);
            var owner = created.Owner ?? throw new InvalidOperationException("window shape: session " + created.Failure);
            typeof(TerrainViewerApp).GetMethod("AdoptLoadedSession", Hidden)!.Invoke(this, [owner, AreaRuntimes(), _conversationHost?.Rebind(owner), "self-test"]);
            Told("another game", "first session", "shut session", "last session");
            Require(ReferenceEquals(_areaSession, owner) && FateOpen, "the Fate window stands until the next frame");
            _fate.Sync();
            Require(!FateOpen, "the next frame closes the Fate window over another game");

            Open();
            ClearPublishedScene(windowMove: true);
            Told("a move of the map window", "first map window", "shut map window", "last map window");
            Require(FateOpen, "a move of the map window leaves the Fate window open");
            ClearPublishedScene();
            Told("the end of the scene", "first scene", "shut scene", "last scene");
            Require(FateOpen, "the end of the scene leaves the Fate window open");
            _fate.Sync();
            Require(!FateOpen, "without a game the next frame closes it");
        }
        finally { written.SetValue(list, real); _saveLibraryForSelfTest = null; }
    }
}
