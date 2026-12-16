using System.Globalization;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4278 opt-in census (DAT_ROOT = the game folder): every reachable context (<see cref="InstalledScriptRoots"/>: attachments, tiles, sectors, dialog return lines and call chains) of a script with a teleport
/// action, by the teleport's object focus, destination map and the points that reach it. <c>ARC_FOLLOWER_TELEPORT_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class FollowerTeleportCensusRealDataTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_teleports_by_object_focus_and_point()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var contexts = census.Walk().ToArray();
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var rows = new SortedDictionary<(string Focus, int Script, int Line, int Map), SortedSet<string>>();
        foreach (var context in contexts)
        {
            if (content.Script(context.Script) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
            {
                var line = program.Lines[number];
                foreach (var action in line.Condition.Type == ScrCatalogue.Condition.True ? [line.OnTrue] : new[] { line.OnTrue, line.OnFalse })
                {
                    if (action.Type is not (ScrCatalogue.Action.Teleport or ScrCatalogue.Action.FadeAndTeleport)) continue;
                    var at = action.Type == ScrCatalogue.Action.Teleport ? 0 : 3;
                    var focus = ((ScrFocusKind)action.Kind(at)).ToString();
                    if (focus == nameof(ScrFocusKind.LocalObject)) focus += action.Value(at).ToString(CultureInfo.InvariantCulture);
                    var key = (focus, context.Script, number, action.Value(at + 1));
                    if (!rows.TryGetValue(key, out var kinds)) rows[key] = kinds = new(StringComparer.Ordinal);
                    kinds.Add(context.Kind);
                }
            }
        }
        var report = rows.Select(r => $"{r.Key.Focus} script {r.Key.Script} line {r.Key.Line} map {r.Key.Map}: {string.Join(", ", r.Value)}").ToList();
        report.Add("by focus: " + string.Join(", ", rows.Keys.GroupBy(k => k.Focus).Select(g => $"{g.Key}={g.Select(k => k.Script).Distinct().Count()} scripts")));
        if (Environment.GetEnvironmentVariable("ARC_FOLLOWER_TELEPORT_REPORT") is { Length: > 0 } file) File.WriteAllLines(file, report);
        Assert.IsTrue(rows.Count > 0);
    }
}
