using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>
/// The session's one helper for a host error it goes on from (<see cref="SessionHostErrors"/>): what it takes, what it tells, and that no catch of the
/// session takes such an error without it. That each hook's error is told and leaves the answer as it was is in the tests of the hooks (<see cref="HostErrorWatch"/>).
/// </summary>
[TestClass]
public sealed class SessionHostErrorTests
{
    // The answer of a catch written as the session writes it: null when the error went past it.
    private static string? Answer(Exception thrown, bool any = false)
    {
        try
        {
            try { throw thrown; }
            catch (Exception error) when (any ? SessionHostErrors.CaughtAny(error, "Hook") : SessionHostErrors.Caught(error, "Hook")) { return "went on"; }
        }
        catch (Exception error) when (ReferenceEquals(error, thrown)) { return null; }
    }

    [TestMethod]
    public void The_helper_takes_the_three_kinds_of_a_plain_bug_and_the_other_form_takes_everything()
    {
        using var watch = new HostErrorWatch();
        foreach (var error in new Exception[] { new InvalidOperationException(), new ObjectDisposedException("host"), new ArgumentException(), new ArgumentOutOfRangeException(), new OverflowException() })
            Assert.AreEqual("went on", Answer(error), error.GetType().Name);
        Assert.AreEqual(5, watch.Told.Count);
        foreach (var error in new Exception[] { new KeyNotFoundException(), new NullReferenceException(), new DivideByZeroException(), new IOException() })
        {
            Assert.IsNull(Answer(error), error.GetType().Name);
            Assert.AreEqual(5, watch.Told.Count, "an error that goes on up is not told as caught");
            Assert.AreEqual("went on", Answer(error, any: true), error.GetType().Name);
            Assert.AreSame(error, watch.Told[^1].Error);
            watch.Told.RemoveAt(5);
        }
    }

    [TestMethod]
    public void The_report_names_the_hook_the_caller_and_the_method_that_threw_on_one_line()
    {
        using var watch = new HostErrorWatch();
        Answer(new InvalidOperationException("first\nsecond"));
        try { ArgumentNullException.ThrowIfNull((object?)null, "host"); }
        catch (Exception error) when (SessionHostErrors.Caught(error, "Other")) { }
        Assert.AreEqual($"ARC-DEV-5903 host-error hook=Hook in={nameof(Answer)} error=InvalidOperationException at=SessionHostErrorTests.{nameof(Answer)} message=first second", watch.Told[0].LogLine);
        Assert.AreEqual($"SessionHostErrorTests.{nameof(The_report_names_the_hook_the_caller_and_the_method_that_threw_on_one_line)}", watch.Told[1].At, "the program's own method, not the library's check");
    }

    [TestMethod]
    public void A_report_that_throws_and_no_report_change_no_answer()
    {
        using var watch = new HostErrorWatch();
        SessionHostErrors.Report = _ => throw new KeyNotFoundException("the report's own fault");
        Assert.AreEqual("went on", Answer(new InvalidOperationException()));
        Assert.AreEqual("went on", Answer(new IOException(), any: true));
        SessionHostErrors.Report = null;
        Assert.AreEqual("went on", Answer(new InvalidOperationException()));
        Assert.IsNull(Answer(new IOException()));
    }

    // The wide catches that do not stand around a host's call: the session's own checks and arithmetic, whose failure is the answer. File, what is caught, how many.
    // A new row needs a try block that calls no host; a catch around a host's call uses SessionHostErrors.
    private static readonly string[] NoHostCalled =
    [
        "ActionChances.cs|ArgumentException|1",
        "GameSaveLibrary.cs|Exception e when e is JsonException or InvalidOperationException or FormatException or ArgumentException|1",
        "GameSessionAttack.cs|ArgumentException|3",
        "EffectDomain.cs|InvalidOperationException|1",
        "GameSessionEffects.cs|InvalidOperationException|1",
        "GameSessionEquipment.cs|Exception e when e is InvalidOperationException or OverflowException or ArgumentOutOfRangeException|1",
        "GameSessionHeroThrow.cs|ArgumentException|1",
        "GameSessionHeroThrowScripts.cs|ArgumentException|1",
        "GameSessionNpcAttack.cs|ArgumentException|4",
        "GameSessionNpcCarry.cs|ArgumentOutOfRangeException|1",
        "GameSessionNpcObjectStrike.cs|ArgumentException|2",
        "GameSessionNpcThrowLocation.cs|ArgumentException|2",
        "GameSessionNpcThrowScripts.cs|ArgumentException|3",
        "GameSessionObjects.cs|ArgumentException|1",
        "NpcShotSupply.cs|ArgumentException|1",
    ];

    [TestMethod]
    public void No_catch_of_the_session_takes_a_hosts_error_without_telling_it()
    {
        var found = Sources().SelectMany(file => SilentCatches(File.ReadAllText(file)).Select(caught => $"{Path.GetFileName(file)}|{caught}"))
            .GroupBy(row => row).Select(rows => $"{rows.Key}|{rows.Count()}").Order(StringComparer.Ordinal).ToArray();
        Assert.AreEqual(string.Join('\n', NoHostCalled.Order(StringComparer.Ordinal)), string.Join('\n', found),
            "A catch of src/Arcanum.Session that can take a host's plain bug and does not tell it. Around a host's call write `catch (Exception error) when (SessionHostErrors.Caught(error, nameof(Hook)))`; "
            + "only a try block that calls no host gets a row in NoHostCalled.");
    }

    [TestMethod]
    public void The_check_of_the_catches_sees_every_way_to_write_a_silent_one()
    {
        foreach (var silent in new[]
        {
            "try { host(); } catch { }", "try { host(); }\n catch\n {\n answer = null;\n }", "try { host(); } catch (Exception) { }", "try { host(); } catch (System.Exception error) { return null; }",
            "try { host(); } catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { }", "try { host(); } catch (Exception error) when (error is not IOException) { }",
            "try { host(); } catch (InvalidOperationException) { return; }", "try { host(); } catch (ArgumentException e) { var kept = e; }", "try { host(); } catch (OverflowException) { }", "try { host(); } catch (Exception) { /* throw; */ }",
            "try { host(); } catch (Exception e) { if (strict) throw; return null; }", "try { host(); } catch { if (strict) throw; }", "try { host(); } catch { if (!strict) { return; } throw; }",
            "try { host(); } catch { if (kept) Keep(); else throw; }", "try { host(); } catch (Exception error) { if (first) failed = ExceptionDispatchInfo.Capture(error); }",
            "try { host(); } catch (Exception error) when (failed is null) { }", "try { host(); } catch (Exception error) when (error is Exception) { }", "try { host(); } catch (Exception error) when (error is SystemException) { }",
            "try { host(); } catch (SystemException) { }", "try { host(); } catch (ArithmeticException) { }", "try { host(); } catch (Exception error) when (error is IOException || quiet) { }",
            "try { host(); } catch (Exception error) when (quiet || SessionHostErrors.Caught(error, nameof(Hook))) { }",
        })
            Assert.AreEqual(1, SilentCatches(silent).Count(), silent);
        foreach (var told in new[]
        {
            "try { host(); } catch (Exception error) when (SessionHostErrors.Caught(error, nameof(Hook))) { }", "try { host(); } catch (Exception error) when (SessionHostErrors.CaughtAny(error, nameof(Hook))) { return; }",
            "try { host(); } catch { if (had) { PutBack(); } throw; }", "try { host(); } catch (Exception error) { failed ??= ExceptionDispatchInfo.Capture(error); }", "try { roll(); } catch (SessionDropRolls.ExhaustedException) { }",
            "try { read(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }", "// catch (Exception) { }",
        })
            Assert.AreEqual(0, SilentCatches(told).Count(), told);
    }

    // The session's sources without the launcher, the settings file and the save codec, which call no host: they read files and text.
    private static IEnumerable<string> Sources()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Arcanum.Steamwoven.sln"))) directory = directory.Parent;
        var root = Path.Combine(directory?.FullName ?? throw new AssertFailedException("repository root not found"), "src", "Arcanum.Session");
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj" or "Launcher" or "Settings"))
            .Where(file => Path.GetFileName(file) is var name && name != "SessionHostErrors.cs" && !name.StartsWith("GameSessionSnapshot", StringComparison.Ordinal)).ToArray();
        Assert.IsTrue(files.Length > 100, "the session's sources were found");
        return files;
    }

    // Whether a catch always lets the error (or another) go on: its last statement throws whatever came before and nothing leaves it earlier, or it only keeps the error to throw it after a loop.
    private static bool GoesOn(string body) =>
        Regex.IsMatch(body, @"(^|[;}])\s*throw\b[^;]*;\s*$") && !Regex.IsMatch(body, @"\b(return|break|continue|goto)\b")
        || Regex.IsMatch(body, @"^\s*\w+ \?\?= [\w.]*\bExceptionDispatchInfo\.Capture\(\w+\);\s*$");

    // What each catch takes that can take a host's plain bug (everything, or one of the three kinds and what derives from them), throws nothing on, and is not the helper's.
    private static IEnumerable<string> SilentCatches(string source)
    {
        var text = Regex.Replace(source, @"/\*.*?\*/|//[^\n]*", "", RegexOptions.Singleline);
        foreach (Match match in Regex.Matches(text, @"\bcatch\b\s*(\((?<type>[^()]*)\))?\s*(when\s*(?<filter>\((?>[^()]+|(?<open>\()|(?<-open>\)))*(?(open)(?!))\)))?\s*(?<body>\{(?>[^{}]+|(?<deep>\{)|(?<-deep>\}))*(?(deep)(?!))\})"))
        {
            var type = match.Groups["type"].Value.Trim();
            var filter = match.Groups["filter"].Value;
            // Only a filter that is nothing but a list of named kinds narrows the catch; any other condition leaves it as wide as its type.
            var narrow = Regex.IsMatch(filter, @"^\(\s*\w+ is [\w.]+Exception( or [\w.]+Exception)*\s*\)$");
            // The three kinds of the helper, what derives from them, and what they derive from.
            var wide = Regex.IsMatch(narrow ? filter : type.Length == 0 ? "Exception" : type, @"\b(System|Arithmetic|InvalidOperation|Argument\w*|Overflow|ObjectDisposed)?Exception\b");
            if (!wide || Regex.IsMatch(filter, @"^\(SessionHostErrors\.Caught(Any)?\(\w+, (nameof\([\w.]+\)|\w+)(, \w+)?\)\)$") || GoesOn(match.Groups["body"].Value[1..^1])) continue;
            yield return Regex.Replace(type.Length == 0 ? "everything" : type + (filter.Length > 0 ? " when " + filter[1..^1] : ""), @"\s+", " ");
        }
    }
}
