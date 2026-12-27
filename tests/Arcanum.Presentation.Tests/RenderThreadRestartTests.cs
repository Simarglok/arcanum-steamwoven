using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-RENDER-3420: the one restart into the engine's separate rendering thread.</summary>
[TestClass]
public sealed class RenderThreadRestartTests
{
    [TestMethod]
    public void Only_a_first_interactive_start_with_the_setting_on_restarts()
    {
        Assert.IsTrue(RenderThreadRestart.Needed(wanted: true, restarted: false, automated: false, ignored: false));
        Assert.IsFalse(RenderThreadRestart.Needed(wanted: false, restarted: false, automated: false, ignored: false), "off by default: no restart");
        Assert.IsFalse(RenderThreadRestart.Needed(wanted: true, restarted: true, automated: false, ignored: false), "the restarted process never restarts again");
        Assert.IsFalse(RenderThreadRestart.Needed(wanted: true, restarted: false, automated: true, ignored: false), "an automated run keeps its process");
        Assert.IsFalse(RenderThreadRestart.Needed(wanted: true, restarted: false, automated: false, ignored: true), "ARC-DEV-4696: an ignored setting never restarts");
    }

    [TestMethod]
    public void The_setting_is_ignored_on_macOS_with_Metal_only()
    {
        Assert.IsTrue(RenderThreadRestart.Ignored(macOS: true, "metal"));
        Assert.IsFalse(RenderThreadRestart.Ignored(macOS: true, "vulkan"), "another driver keeps the setting");
        Assert.IsFalse(RenderThreadRestart.Ignored(macOS: false, "d3d12"));
        Assert.IsFalse(RenderThreadRestart.Ignored(macOS: false, "vulkan"));
        Assert.IsFalse(RenderThreadRestart.Ignored(macOS: true, null));
        StringAssert.Contains(RenderThreadRestart.Label(ignored: true), "not applied on macOS Metal");
        StringAssert.Contains(RenderThreadRestart.Label(ignored: false), "restarts once");
    }

    [TestMethod]
    public void The_exported_game_restarts_with_the_engine_option_and_the_mark()
        => CollectionAssert.AreEqual(new[] { "--render-thread", "separate", "--", RenderThreadRestart.Flag },
            RenderThreadRestart.Arguments([], [], projectPath: null));

    [TestMethod]
    public void The_restart_keeps_other_arguments_and_drops_the_launcher_request()
        => CollectionAssert.AreEqual(
            new[] { "--render-thread", "separate", "--path", "/p", "--scene", "Main.tscn", "--", "--debug-mode", RenderThreadRestart.Flag },
            RenderThreadRestart.Arguments(["--scene", "Main.tscn", "--"], ["--launcher", "--debug-mode", RenderThreadRestart.Flag], "/p"));

    [TestMethod]
    public void On_macOS_the_child_keeps_an_overridden_driver_and_Metal_has_no_child()
    {
        // The engine consumed --rendering-method and --rendering-driver: they are not among its arguments.
        CollectionAssert.AreEqual(
            new[] { "--render-thread", "separate", "--rendering-method", "gl_compatibility", "--rendering-driver", "opengl3", "--", RenderThreadRestart.Flag },
            RenderThreadRestart.Child(true, false, false, macOS: true, "gl_compatibility", "opengl3", [], [], projectPath: null));
        Assert.IsNull(RenderThreadRestart.Child(true, false, false, macOS: true, "mobile", "metal", [], [], projectPath: null), "plain Metal");
        CollectionAssert.AreEqual(new[] { "--render-thread", "separate", "--", RenderThreadRestart.Flag },
            RenderThreadRestart.Child(true, false, false, macOS: false, "forward_plus", "d3d12", [], [], projectPath: null), "other platforms as before");
    }

    [TestMethod]
    public void The_restart_carries_the_engine_options_the_engine_consumed()
    {
        var real = new[] { "--headless", "--remote-debug", "tcp://127.0.0.1:6007", "--print-fps", "--log-file", "/l.txt", "--audio-driver", "Dummy", "--", "--remote-debug", "x" };
        var consumed = RenderThreadRestart.Consumed(real, ["--scene", "Main.tscn"]);
        CollectionAssert.AreEqual(
            new[] { "--remote-debug", "tcp://127.0.0.1:6007", "--print-fps", "--log-file", "/l.txt", "--audio-driver", "Dummy" }, consumed);
        CollectionAssert.AreEqual(
            new[] { "--render-thread", "separate", "--remote-debug", "tcp://127.0.0.1:6007", "--print-fps", "--log-file", "/l.txt", "--audio-driver", "Dummy", "--", RenderThreadRestart.Flag },
            RenderThreadRestart.Arguments(consumed, [], projectPath: null));
        CollectionAssert.AreEqual(new[] { "--log-file", "/l.txt", "--audio-driver", "Dummy" },
            RenderThreadRestart.Consumed(real, ["--print-fps", "--remote-debug"]), "reported ones are not doubled");
        CollectionAssert.AreEqual(new[] { "--disable-vsync", "--max-fps", "30" }, RenderThreadRestart.Consumed(["--disable-vsync", "--max-fps", "30", "++", "--print-fps"], []), "stops at the user separators");
        Assert.AreEqual(0, RenderThreadRestart.Consumed(["--log-file"], []).Length, "a value option without a value is dropped");
    }

    [TestMethod]
    public void The_macOS_process_argument_buffer_is_read_without_the_program_name()
    {
        static byte[] Buffer(int argc, params string[] parts)
            => BitConverter.GetBytes(argc).Concat(parts.SelectMany(part => System.Text.Encoding.UTF8.GetBytes(part).Append((byte)0))).ToArray();
        // argc, executable path, padding NULs, arguments, environment.
        var buffer = Buffer(3, "/App/Godot", "\0\0", "/App/Godot", "--remote-debug", "tcp://h:1", "HOME=/x");
        CollectionAssert.AreEqual(new[] { "--remote-debug", "tcp://h:1" }, RenderThreadRestart.ParseProcArgs(buffer));
        Assert.AreEqual(0, RenderThreadRestart.ParseProcArgs(Buffer(5, "/App/Godot", "a")).Length, "fewer arguments than argc");
        Assert.AreEqual(0, RenderThreadRestart.ParseProcArgs([1, 0]).Length);
    }

    [TestMethod]
    public void The_mark_is_taken_from_the_arguments()
    {
        var args = new List<string> { RenderThreadRestart.Flag };
        Assert.IsTrue(RenderThreadRestart.Take(args));
        Assert.AreEqual(0, args.Count);
        Assert.IsFalse(RenderThreadRestart.Take(args));
    }

    [TestMethod]
    public void The_restarted_start_goes_past_show_at_every_start_and_a_new_build_only()
    {
        foreach (var reason in Enum.GetValues<LauncherShowReason>())
        {
            Assert.AreEqual(reason, RenderThreadRestart.Reason(reason, restarted: false));
            Assert.AreEqual(reason is LauncherShowReason.ShowAtStart or LauncherShowReason.NewBuild ? LauncherShowReason.None : reason, RenderThreadRestart.Reason(reason, restarted: true));
        }
    }
}
