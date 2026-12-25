using Microsoft.CodeAnalysis;

namespace Arcanum.IlCompare.Tests;

/// <summary>A class that gives a part of itself to a new class, as a slice of the session or the client does, and what can go wrong on the way.</summary>
[TestClass]
public sealed class MoveTests
{
    private const string Shared = """
        using System; using System.Collections.Generic; using System.Linq;
        namespace Game;
        public sealed class Core { public int Revision; public void Revise() => Revision++; }
        public sealed class Timer { public event Action? Tick; public void Raise() => Tick?.Invoke(); public void Stop() { } public void Connect(string signal, Action to) { } }
        public sealed class Sound { public void Play(string name, int volume = 5) { } }

        """;

    private const string Before = Shared + """
        public partial class App
        {
            private readonly Core _core = new();
            private readonly Timer _timer = new();
            private readonly Sound _sound = new();
            private readonly List<string> _songs = new();
            private string? _playing;
            private int _count;
            protected int _mode;
            private string? _status;
            public int Volume { get; set; } = 3;
            public void Ready() { _status = "ready"; _timer.Tick += Advance; _timer.Tick += () => _count++; _timer.Connect("done", StopMusic); Frame(0.5); }
            public void Frame(double delta) { if (_mode == 0) return; Advance(); PlayNext(delta); foreach (var song in _songs) Note(song); try { Show(); } catch (InvalidOperationException) { StopMusic(); } }
            public void Reset() { _status = null; StopMusic(); ClearWindows(); _mode = 0; }
            private void ClearWindows() { _status = null; _count = 0; _songs.Clear(); }
            private void Advance() { _mode++; }
            private void Show() { _status = _playing; if (_mode > 3) Mode(_mode); }
            private void Mode(int mode) { _mode = mode; }
            private void Note(string text) { _status = text; }
            private void PlayNext(double delta) { if (_playing is null && _songs.Count > 0) { _playing = _songs.First(s => s != _playing); _sound.Play(_playing, Volume); _core.Revise(); Trim(2); } }
            private void Trim(int keep) { while (_songs.Count > keep) _songs.RemoveAt(0); _songs.RemoveAll(s => s.Length > keep && s != _playing); }
            internal void StopMusic() { _playing = null; _timer.Tick -= StopMusic; }
        }
        public class Tools : App { public int Read() => _mode + Volume; public void Force(int mode) { _mode = mode; _mode++; } }
        """;

    /// <summary>The music in a class of its own and the mode in a scene object; the old names stay as members that pass on.</summary>
    private const string After = Shared + """
        public sealed class Scene { public int Mode { get; set; } }
        public sealed class Music
        {
            private readonly Core _core; private readonly Timer _timer;
            private readonly Sound _sound = new();
            private readonly List<string> _songs = new();
            private string? _playing;
            public int Volume { get; set; } = 3;
            public Music(Core core, Timer timer) { _core = core; _timer = timer; }
            public string? Playing => _playing;
            public void Next(double delta) { if (_playing is null && _songs.Count > 0) { _playing = _songs.First(s => s != _playing); _sound.Play(_playing, Volume); _core.Revise(); Trim(2); } }
            private void Trim(int keep) { while (_songs.Count > keep) _songs.RemoveAt(0); _songs.RemoveAll(s => s.Length > keep && s != _playing); }
            public void Stop() { _playing = null; _timer.Tick -= Stop; }
            public List<string> Songs => _songs;
        }
        public partial class App
        {
            private readonly Scene _scene = new();
            private readonly Music _music;
            private readonly Core _core = new();
            private readonly Timer _timer = new();
            private int _count;
            protected int _mode { get => _scene.Mode; set => _scene.Mode = value; }
            private string? _status;
            public int Volume { get => _music.Volume; set => _music.Volume = value; }
            public App() { _music = new Music(_core, _timer); }
            public void Ready() { _status = "ready"; _timer.Tick += Advance; _timer.Tick += () => _count++; _timer.Connect("done", StopMusic); Frame(0.5); }
            public void Frame(double delta) { if (_mode == 0) return; Advance(); PlayNext(delta); foreach (var song in _music.Songs) Note(song); try { Show(); } catch (InvalidOperationException) { StopMusic(); } }
            public void Reset() { _status = null; StopMusic(); ClearWindows(); _mode = 0; }
            private void ClearWindows() { _status = null; _count = 0; _music.Songs.Clear(); }
            private void Advance() { _mode++; }
            private void Show() { _status = _music.Playing; if (_mode > 3) Mode(_mode); }
            private void Mode(int mode) { _mode = mode; }
            private void Note(string text) { _status = text; }
            private void PlayNext(double delta) => _music.Next(delta);
            internal void StopMusic() => _music.Stop();
        }
        public class Tools : App { public int Read() => _mode + Volume; public void Force(int mode) { _mode = mode; _mode++; } }
        """;

    private static readonly string[] Map =
    [
        "member\tGame.App._mode\tGame.Scene.Mode", "member\tGame.App._songs\tGame.Music._songs", "member\tGame.App._playing\tGame.Music._playing", "member\tGame.App._sound\tGame.Music._sound",
        "member\tGame.App.Volume\tGame.Music.Volume", "member\tGame.App.PlayNext\tGame.Music.Next", "member\tGame.App.Trim\tGame.Music.Trim", "member\tGame.App.StopMusic\tGame.Music.Stop",
        "same\tGame.App._core\tGame.Music._core", "same\tGame.App._timer\tGame.Music._timer",
    ];

    private static readonly PinRoots Roots = new(["Game.App.Ready", "Game.App.Frame", "Game.App.Reset"], ["Game.App.Reset"]);

    private static Report Compare(string before, string after, string[]? map = null, OptimizationLevel level = OptimizationLevel.Debug) =>
        Fixture.Compare([new("App.cs", before)], [new("App.cs", after)], level: level, map: new MoveMap(map ?? Map), roots: Roots);

    private static string With(string text, string old, string now)
    {
        Assert.HasCount(2, text.Split(old), $"'{old}' must stand there once");
        return text.Replace(old, now, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(OptimizationLevel.Debug)]
    [DataRow(OptimizationLevel.Release)]
    public void A_moved_body_is_matched_with_its_origin_and_only_what_is_new_is_named(OptimizationLevel level)
    {
        var report = Compare(Before, After, level: level);
        var text = string.Join('\n', report.Differences);
        // What a reviewer reads: the new members, the constructors and the three methods that reach the music in another way.
        string[] left = ["changed: Game.App..ctor", "changed: Game.App.ClearWindows", "changed: Game.App.Frame", "changed: Game.App.Show",
            "only in head: Game.App._music", "only in head: Game.App._scene", "only in head: Game.Music", "only in head: Game.Scene"];
        Assert.IsTrue(report.Differences.All(d => left.Any(l => d.StartsWith(l, StringComparison.Ordinal))), text);
        Assert.IsFalse(report.Differences.Any(d => d.StartsWith("order", StringComparison.Ordinal) || d.StartsWith("reset", StringComparison.Ordinal) || d.StartsWith("event", StringComparison.Ordinal)), text);
        Assert.Contains("moved from Game.App to Game.Music: ", string.Join('\n', report.Tolerated));
        Assert.Contains("forwarders from Game.App to Game.Music through this._music: 4 members", string.Join('\n', report.Tolerated));
        Assert.Contains("forwarders from Game.App to Game.Scene through this._scene: 2 members", string.Join('\n', report.Tolerated));
        Assert.EndsWith("equal", report.Pins);
    }

    /// <summary>Faults of the move itself: what is wrong in the head, and what the report must say.</summary>
    [TestMethod]
    [DataRow("_core.Revise(); Trim(2);", "Trim(2); _core.Revise();", "changed in its move: Game.App.PlayNext", DisplayName = "two calls swapped in a moved body")]
    [DataRow("s.Length > keep && s", "s.Length >= keep && s", "changed in its move: Game.App.Trim", DisplayName = "the lambda of a moved body")]
    [DataRow("_playing = null; _timer", "_timer", "changed in its move: Game.App.StopMusic", DisplayName = "a write lost in a moved body")]
    [DataRow("=> _music.Next(delta)", "=> _music.Next(delta * 2)", "does more than pass on: Game.App.PlayNext", DisplayName = "a forwarder that changes its argument")]
    [DataRow("=> _music.Stop();", "{ _count = 0; _music.Stop(); }", "does more than pass on: Game.App.StopMusic", DisplayName = "a forwarder that does more")]
    [DataRow("=> _music.Stop()", "=> _music.Next(0)", "does more than pass on: Game.App.StopMusic", DisplayName = "a forwarder to another method")]
    [DataRow("set => _scene.Mode = value;", "set { if (value > 0) _scene.Mode = value; }", "Game.App.set__mode", DisplayName = "a setter with a condition")]
    [DataRow("public int Mode { get; set; }", "private int _m; public int Mode { get => _m; set => _m = value + 1; }", "not to a plain property: Game.App._mode", DisplayName = "a field that became a computed property")]
    [DataRow("_songs = new();\n    private string", "_songs = new(4);\n    private string", "no longer has the initialiser", DisplayName = "an initialiser changed on the way")]
    [DataRow("Volume { get; set; } = 3", "Volume { get; set; } = 4", "no longer has the initialiser", DisplayName = "the value of a moved property")]
    [DataRow("private int _count;", "private int _count; private List<string> _songs = new();", "does more than pass on: Game.App._songs", DisplayName = "the state stays at the old place too")]
    [DataRow("public void Stop() { _playing", "public void Halt() { } public int Stop() { _playing", "moved, but not there: Game.App.StopMusic", DisplayName = "another signature")]
    public void A_fault_of_the_move_is_reported(string old, string now, string expected)
    {
        if (now.Contains("public int Stop", StringComparison.Ordinal)) (old, now) = ($"{old} = null; _timer.Tick -= Stop;", $"{now} = null; return 0;");
        var report = Compare(Before, With(After, old, now));
        Assert.Contains(expected, string.Join('\n', report.Differences));
    }

    /// <summary>Faults in what stayed: each must be named by the pin, whatever else the comparison says about the method.</summary>
    [TestMethod]
    [DataRow("Advance(); PlayNext(delta);", "PlayNext(delta); Advance();", "order Frame: moved: ", DisplayName = "two calls of the frame swapped, one of them a forwarder")]
    [DataRow("StopMusic(); ClearWindows();", "ClearWindows(); StopMusic();", "order Reset: moved: ", DisplayName = "two calls of a reset swapped")]
    [DataRow("Advance(); PlayNext(delta);", "Advance(); if (delta > 0) PlayNext(delta);", "order Frame: only in head: skip if", DisplayName = "a call under a condition")]
    [DataRow("return; Advance();", "return; ", "order Frame: only in base: this->App::Advance()", DisplayName = "a call lost")]
    [DataRow("try { Show(); }", "Show(); try { }", "order Frame: moved: ", DisplayName = "a call moved out of a try")]
    [DataRow("_status = \"ready\"; _timer.Tick += Advance;", "_timer.Tick += Advance; _status = \"ready\";", "order Ready: moved: ", DisplayName = "a write behind a subscription")]
    [DataRow("_status = null; _count = 0;", "_status = null;", "reset Reset: no longer writes App::_count", DisplayName = "a field that is written nowhere else")]
    [DataRow("ClearWindows() { _status = null;", "ClearWindows() {", "reset Reset: App::ClearWindows no longer does: this->App::_status = null", DisplayName = "a field that the reset still writes in another method")]
    [DataRow("_music.Songs.Clear();", "", "reset Reset: App::ClearWindows no longer does: this->Music::_songs->List`1", DisplayName = "a collection that is no longer emptied")]
    [DataRow("_count = 0;", "_count = 1;", "App::_count = 1", DisplayName = "a reset to another value")]
    [DataRow("_timer.Tick += Advance;", "", "event Timer::Tick in App::Ready: only in base: ", DisplayName = "a subscription lost")]
    [DataRow("_timer.Tick -= Stop;", "", "event Timer::Tick in Music::Stop: only in base: ", DisplayName = "an unsubscription lost in a moved body")]
    [DataRow("_timer.Tick += Advance; _timer.Tick += () => _count++;", "_timer.Tick += () => _count++; _timer.Tick += Advance;", "event Timer::Tick in App::Ready: moved: ", DisplayName = "two subscriptions of one event swapped")]
    [DataRow("_timer.Tick += Advance;", "_timer.Tick += StopMusic;", "event Timer::Tick in App::Ready: only in head: ", DisplayName = "another handler")]
    [DataRow("_timer.Connect(\"done\", StopMusic);", "", "event signal \"done\" in App::Ready: only in base: ", DisplayName = "a signal no longer connected")]
    [DataRow("() => _count++", "() => _count--", "event Timer::Tick in App::Ready: only in base: ", DisplayName = "a lambda that does something else")]
    public void A_fault_in_the_order_the_resets_or_the_subscriptions_is_named_by_its_pin(string old, string now, string expected)
    {
        var differences = Compare(Before, With(After, old, now)).Differences;
        Assert.Contains(expected, string.Join('\n', differences));
    }

    [TestMethod]
    public void A_handler_that_is_added_under_its_old_name_and_removed_under_its_new_one_is_reported()
    {
        // Both delegates run the same code, but they are not equal: the new class would never leave the event.
        const string line = "_timer.Connect(\"done\", StopMusic);";
        Assert.EndsWith("equal", Compare(Before, After).Pins);
        var report = Compare(With(Before, line, $"{line} _timer.Tick += StopMusic;"), With(After, line, $"{line} _timer.Tick += StopMusic;"));
        Assert.Contains("event Timer::Tick: Music::Stop() : Void is added as App::StopMusic but removed as Music::Stop, which is another delegate", string.Join('\n', report.Differences));
        report = Compare(With(Before, line, $"{line} _timer.Tick += StopMusic;"), With(After, line, $"{line} _timer.Tick += _music.Stop;"));
        Assert.EndsWith("equal", report.Pins, string.Join('\n', report.Differences));
    }

    /// <summary>The new class was given an object once, and the old one sets its field to another later: every moved body is equal, and the class works on the old object.</summary>
    [TestMethod]
    public void A_new_class_that_keeps_an_old_reference_is_reported()
    {
        const string sound = "private readonly Sound _sound = new();", reset = "public void Reset() { _status = null;";
        var before = With(With(Before, sound, "private Sound _sound = new();"), reset, $"{reset} _sound = new();");
        var after = With(With(With(After, $"private readonly Timer _timer;\n    {sound}", "private readonly Timer _timer;\n    private readonly Sound _sound;"), reset, $"{reset} _sound = new();"), "private int _count;", "private int _count; private Sound _sound = new();");
        after = With(With(after, "Music(Core core, Timer timer) {", "Music(Core core, Timer timer, Sound sound) { _sound = sound;"), "new Music(_core, _timer)", "new Music(_core, _timer, _sound)");
        string[] map = [.. Map.Where(l => !l.Contains("._sound", StringComparison.Ordinal))];
        Assert.Contains("not always the same: Game.Music._sound stands for Game.App._sound", string.Join('\n', Compare(before, after, [.. map, "same\tGame.App._sound\tGame.Music._sound"]).Differences));
        Assert.Contains("changed in its move: Game.App.PlayNext", string.Join('\n', Compare(before, after, map).Differences), "without the line of the map the body itself differs");
    }

    [TestMethod]
    public void A_field_that_stands_for_another_must_be_readonly_on_both_sides()
    {
        foreach (var (old, now) in new[] { ("private readonly Core _core; private", "private Core _core; private"), ("private readonly Core _core = new();", "private Core _core = new();") })
            Assert.Contains("not always the same: Game.Music._core stands for Game.App._core", string.Join('\n', Compare(old.Contains("new()", StringComparison.Ordinal) ? With(Before, old, now) : Before, With(After, old, now)).Differences));
    }

    [TestMethod]
    [DataRow("public void Reset() { _status = null; StopMusic(); ClearWindows(); _mode = 0; }", "public void Reset() { _status = null; Rest(); _mode = 0; } private void Rest() { StopMusic(); ClearWindows(); }", DisplayName = "two lines became a method")]
    [DataRow("private void ClearWindows() { _status = null; _count = 0; ", "private void Blank() { _status = null; _count = 0; } private void ClearWindows() { Blank(); ", DisplayName = "a part of a method that the reset calls")]
    [DataRow("_timer.Connect(\"done\", StopMusic);", "_timer.Connect(\"done\", _music.Stop);", DisplayName = "a handler named at its new place")]
    [DataRow("Advance(); PlayNext(delta);", "Advance(); _music.Next(delta);", DisplayName = "a call of the new place without the forwarder")]
    public void The_pins_are_equal_when_the_same_things_happen_in_other_methods(string old, string now)
    {
        var report = Compare(Before, With(After, old, now));
        Assert.EndsWith("equal", report.Pins, string.Join('\n', report.Differences));
    }

    [TestMethod]
    public void A_call_through_a_port_of_the_old_class_is_the_call_itself()
    {
        const string port = "public interface IMusicPort { void Changed(); } public sealed class Player(IMusicPort port) { public void Stop() { port.Changed(); } }";
        var before = Shared + "public class App { private int _n; public void Ready() { Stop(); } private void Stop() { Changed(); } private void Changed() { _n++; } public void Frame() { } public void Reset() { } }";
        var after = Shared + port + "public class App : IMusicPort { private int _n; private readonly Player _player; public App() { _player = new(this); } public void Ready() { Stop(); } private void Stop() => _player.Stop(); void IMusicPort.Changed() => Changed(); private void Changed() { _n++; } public void Frame() { } public void Reset() { } }";
        Assert.EndsWith("equal", Compare(before, after, ["member\tGame.App.Stop\tGame.Player.Stop"]).Pins);
        var twice = With(after, "port.Changed(); }", "port.Changed(); port.Changed(); }");
        Assert.Contains("changed in its move: Game.App.Stop", string.Join('\n', Compare(before, twice, ["member\tGame.App.Stop\tGame.Player.Stop"]).Differences));
    }

    /// <summary>A property copies a struct where a field does not. Only a use that cannot tell the difference is the same code.</summary>
    [TestMethod]
    [DataRow("readonly", "_at.X() + _at.X() + _at.Raw", true, DisplayName = "methods without arguments of a readonly struct, and a field of it")]
    [DataRow("", "_at.Raw", true, DisplayName = "a field of a struct that can change")]
    [DataRow("", "_at.X()", false, DisplayName = "a method of a struct that can change: on a property it changes a copy")]
    [DataRow("readonly", "_at.Add(Move())", false, DisplayName = "an argument that may set the field after its address was taken")]
    public void A_struct_that_moved_is_the_same_only_where_a_copy_makes_no_difference(string kind, string use, bool same)
    {
        var place = $"namespace Game; public {kind} struct Place {{ public Place(int raw) {{ Raw = raw; }} public readonly int Raw; public int X() => Raw; public int Add(int n) => Raw + n; }} ";
        var before = place + $"public class App {{ private Place _at; private int _n; private int Move() {{ _at = new Place(2); return 1; }} public int Sum() {{ var sum = {use}; _n++; return sum; }} }}";
        var after = place + $"public class Core {{ public Place At {{ get; set; }} public int N {{ get; set; }} }} public class App {{ private readonly Core _core = new(); private Place _at {{ get => _core.At; set => _core.At = value; }} private int _n {{ get => _core.N; set => _core.N = value; }} private int Move() {{ _at = new Place(2); return 1; }} public int Sum() {{ var sum = {use}; _n++; return sum; }} }}";
        foreach (var level in new[] { OptimizationLevel.Debug, OptimizationLevel.Release })
        {
            var report = Fixture.Compare([new("A.cs", before)], [new("A.cs", after)], level: level, map: new MoveMap(["member\tGame.App._at\tGame.Core.At", "member\tGame.App._n\tGame.Core.N"]));
            Assert.AreEqual(same, !report.Differences.Any(d => d.Contains("App.Sum", StringComparison.Ordinal)), $"{level}: {string.Join('\n', report.Differences)}");
        }
    }

    [TestMethod]
    public void A_type_with_a_new_name_is_the_same_type_everywhere()
    {
        const string before = "namespace Game; public class Old { public int A() => new Row(2).N; public record Row(int N); } public class App { public object Make() => new Old.Row(3); }";
        var after = before.Replace("Old", "New", StringComparison.Ordinal);
        var report = Fixture.Compare([new("A.cs", before)], [new("A.cs", after)], map: new MoveMap(["type\tGame.Old\tGame.New"]));
        Assert.IsEmpty(report.Differences, string.Join('\n', report.Differences));
        Assert.HasCount(2, Fixture.Compare([new("A.cs", before)], [new("A.cs", after.Replace("Row(2)", "Row(4)", StringComparison.Ordinal).Replace("Row(3)", "Row(5)", StringComparison.Ordinal))], map: new MoveMap(["type\tGame.Old\tGame.New"])).Differences);
    }

    [TestMethod]
    public void One_overload_can_move_without_the_other()
    {
        const string text = "public int F(string s) => s.Length;", stays = "public int F(int n) => n;";
        static KeyValuePair<string, string>[] Files(string first, string second) => [new("A.cs", $"namespace Game; public class App {{ {first} }} public class Text {{ {second} }}")];
        var map = new MoveMap(["member\tGame.App.F(String)\tGame.Text.F"]);
        Assert.IsEmpty(Fixture.Compare(Files(stays + text, ""), Files(stays, text), map: map).Differences);
        Assert.Contains("changed: Game.App.F(Int32)", Fixture.Compare(Files(stays + text, ""), Files(stays.Replace("=> n", "=> -n", StringComparison.Ordinal), text), map: map).Differences.Single());
    }

    [TestMethod]
    [DataRow("member\tGame.App.Gone\tGame.Music.Gone", "is not in the base", DisplayName = "an old name that is not there")]
    [DataRow("same\tGame.App._core\tGame.Music._heart", "is not in the head", DisplayName = "a field of the new class that is not there")]
    [DataRow("member\tGame.App.Show\tGame.App.Note", "is already in the base", DisplayName = "a new name that was there before")]
    [DataRow("member\tGame.App.Mode(String)\tGame.Music.Mode", "is not in the base", DisplayName = "an overload that is not there")]
    [DataRow("Game.App.Show\tGame.Music.Show", "a line is not", DisplayName = "a line without its kind")]
    public void A_map_that_does_not_fit_is_an_error(string line, string expected) =>
        Assert.Contains(expected, Assert.ThrowsExactly<InvalidDataException>(() => Compare(Before, After, [line])).Message);
}
