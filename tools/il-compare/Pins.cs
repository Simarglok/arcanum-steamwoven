namespace Arcanum.IlCompare;

/// <summary>Methods whose order of steps, or whose written fields, a change must keep, each as Namespace.Type.Name.</summary>
internal sealed record PinRoots(IReadOnlyList<string> Order, IReadOnlyList<string> Resets)
{
    public static readonly PinRoots None = new([], []);
}

/// <summary>What the changed code still does in the same order: the frame, the resets, the subscriptions. One line for each thing that differs.</summary>
internal static class Pins
{
    public static (IReadOnlyList<string> Differences, string Summary) Compare(AssemblyCode before, AssemblyCode after, PinRoots roots)
    {
        (before.OtherSide, after.OtherSide) = (after.PlacedNames(), before.PlacedNames());
        var differences = new List<string>();
        var (steps, fields) = (0, 0);
        foreach (var root in roots.Order.Where(r => Find(before, r).Length > 0))
        {
            var (was, now) = (Texts(before, root), Texts(after, root));
            steps += was.Count;
            if (now.Count == 0 && Find(after, root).Length == 0) differences.Add($"order {Last(root)}: the method is gone");
            else differences.AddRange(Changes(was, now).Select(line => $"order {Last(root)}: {line}"));
        }
        var resets = new List<(string Root, string Line)>();
        foreach (var root in roots.Resets.Where(r => Find(before, r).Length > 0))
        {
            var (was, now) = (Reached(before, root), Reached(after, root));
            var (lost, gained) = (Fields(was).Except(Fields(now)).ToArray(), Fields(now).Except(Fields(was)).ToArray());
            fields += Fields(was).Count;
            resets.AddRange(lost.Select(f => (Last(root), $"no longer writes {f}")));
            resets.AddRange(gained.Select(f => (Last(root), $"now writes {f}")));
            // A field that is written elsewhere too: the one place that lost it is named.
            foreach (var (name, one) in was.OrderBy(p => p.Key, StringComparer.Ordinal))
                if (now.TryGetValue(name, out var other))
                {
                    // With the conditions: a write that a new `if` leaves out is no longer the same reset.
                    static List<string> Work(Steps s) => [.. s.All.Select(x => x.Text).Where(t => t is not ("skip" or "loop" or "repeat") && !t.StartsWith("end of ", StringComparison.Ordinal))];
                    var (a, b) = (Work(one), Work(other));
                    foreach (var text in a.ToArray()) if (b.Remove(text)) a.Remove(text);
                    resets.AddRange(a.Select(t => (Last(root), $"{name.Split('(')[0]} no longer does: {t}")));
                    resets.AddRange(b.Select(t => (Last(root), $"{name.Split('(')[0]} now does: {t}")));
                }
        }
        // Most methods run from several resets: one line names them all.
        differences.AddRange(resets.GroupBy(r => r.Line).Select(g => $"reset {string.Join(", ", g.Select(r => r.Root).Distinct())}: {g.Key}{(g.Count() > g.Select(r => r.Root).Distinct().Count() ? " (more than once)" : "")}"));
        var (left, right) = (Subscriptions(before, after), Subscriptions(after, before));
        foreach (var key in left.Keys.Union(right.Keys).OrderBy(k => k.Event, StringComparer.Ordinal).ThenBy(k => k.Method, StringComparer.Ordinal))
            differences.AddRange(Changes([.. left.GetValueOrDefault(key, []).Select(s => s.Text)], [.. right.GetValueOrDefault(key, []).Select(s => s.Text)]).Select(line => $"event {key.Event} in {key.Method.Split('(')[0]}: {line}"));
        differences.AddRange(Mixed(right).Except(Mixed(left)));
        var none = steps + fields + left.Count + right.Count == 0;
        return ([.. differences.Select(AssemblyCode.Readable)], none ? "" :
            $"pins: {steps} steps in the order of {roots.Order.Count(r => Find(before, r).Length > 0)} methods, {fields} fields written from {roots.Resets.Count(r => Find(before, r).Length > 0)} resets, {left.Values.Sum(v => v.Count)} subscriptions of {left.Keys.Select(k => k.Event).Distinct().Count()} events: {(differences.Count == 0 ? "equal" : $"{differences.Count} differences")}");
    }

    public static bool Has(AssemblyCode code, string root) => Find(code, root).Length > 0;

    private static string Last(string root) => root[(root.LastIndexOf('.') + 1)..];

    private static Member[] Find(AssemblyCode code, string root) => [.. code.Members.Where(m => !m.Method.IsNil && $"{m.Type}.{m.Name}" == root)];

    /// <summary>The method to read for a root: where it went when only a forwarder is left at its place.</summary>
    private static IEnumerable<System.Reflection.Metadata.MethodDefinitionHandle> Read(AssemblyCode code, string root) => Find(code, root).Select(m => code.IsForwarder(m.Method) ? code.Target(m.Method) : m.Method);

    private static List<string> Texts(AssemblyCode code, string root) => [.. Read(code, root).SelectMany(m => code.StepsOf(m).All).Select(s => s.Text)];

    /// <summary>Every method of the assembly that may run from the root. One that is read inside its caller is not counted again.</summary>
    private static Dictionary<string, Steps> Reached(AssemblyCode code, string root)
    {
        var (seen, todo) = (new Dictionary<System.Reflection.Metadata.MethodDefinitionHandle, Steps>(), new Stack<System.Reflection.Metadata.MethodDefinitionHandle>(Read(code, root)));
        while (todo.TryPop(out var method))
            if (!seen.ContainsKey(method)) foreach (var next in (seen[method] = code.StepsOf(method)).Calls) todo.Push(next);
        return seen.Where(p => !code.ReadInCallers.Contains(p.Key)).GroupBy(p => code.PlacedName(p.Key)).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);
    }

    private static HashSet<string> Fields(Dictionary<string, Steps> reached) => [.. reached.Values.SelectMany(s => s.All).Select(s => s.Field).OfType<string>()];

    private static Dictionary<(string Event, string Method), List<Step>> Subscriptions(AssemblyCode code, AssemblyCode other)
    {
        // Equal texts subscribe alike; what differs or stands on one side only may have taken a subscription over from another method.
        var texts = other.Members.Where(m => !m.Method.IsNil).Select(m => m.Text).ToHashSet(StringComparer.Ordinal);
        var all = code.Members.Where(m => !m.Method.IsNil && (!texts.Contains(m.Text) || m.Text.Contains("::add_", StringComparison.Ordinal) || m.Text.Contains("::remove_", StringComparison.Ordinal) || m.Text.Contains("onnect(", StringComparison.Ordinal)))
            .Select(m => (m.Method, Steps: code.StepsOf(m.Method))).ToArray();
        return all.Where(m => !code.ReadInCallers.Contains(m.Method) && !code.IsForwarder(m.Method)).SelectMany(m => m.Steps.Subscriptions.Select(s => (Key: (s.Event!, code.PlacedName(m.Method)), Step: s)))
            .GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Select(p => p.Step).ToList());
    }

    /// <summary>
    /// Handlers that are added under one name and removed under another. Both run the same code, but `-=` finds only the delegate that was added:
    /// `Tick += StopMusic` of the old class and `Tick -= Stop` of the new one leave the handler subscribed.
    /// </summary>
    private static IEnumerable<string> Mixed(Dictionary<(string Event, string Method), List<Step>> all) => all.SelectMany(p => p.Value.Select(s => (p.Key.Event, Step: s))).Where(s => s.Step.Handler is not null)
        .GroupBy(s => (s.Event, s.Step.Handler!.Value.Runs))
        .Select(g => (g.Key, Added: Names(g, " += ", "::Connect("), Removed: Names(g, " -= ", "::Disconnect("))).Where(g => g.Added.Length > 0 && g.Removed.Length > 0 && !g.Added.SequenceEqual(g.Removed))
        .Select(g => $"event {g.Key.Event}: {g.Key.Runs} is added as {string.Join(", ", g.Added)} but removed as {string.Join(", ", g.Removed)}, which is another delegate");

    private static string[] Names(IEnumerable<(string Event, Step Step)> steps, params string[] signs) => [.. steps.Where(s => signs.Any(sign => s.Step.Text.Contains(sign, StringComparison.Ordinal))).Select(s => s.Step.Handler!.Value.Named).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>The steps that are only on one side, and those that stand at another place, one line each.</summary>
    private static IEnumerable<string> Changes(List<string> was, List<string> now)
    {
        var length = new int[was.Count + 1, now.Count + 1];
        for (var i = was.Count - 1; i >= 0; i--)
            for (var j = now.Count - 1; j >= 0; j--) length[i, j] = was[i] == now[j] ? length[i + 1, j + 1] + 1 : Math.Max(length[i + 1, j], length[i, j + 1]);
        var (gone, come) = (new List<(int At, string Text)>(), new List<(int At, string Text)>());
        for (int i = 0, j = 0; i < was.Count || j < now.Count;)
            if (i < was.Count && j < now.Count && was[i] == now[j]) { i++; j++; }
            else if (j == now.Count || (i < was.Count && length[i + 1, j] >= length[i, j + 1])) gone.Add((i, was[i++]));
            else come.Add((j, now[j++]));
        static string After(List<string> steps, int at) => at == 0 ? "first" : $"after {steps[at - 1]}";
        foreach (var (at, text) in gone)
            if (come.FindIndex(c => c.Text == text) is var other and >= 0) { yield return $"moved: {text}\n    base: {After(was, at)}\n    head: {After(now, come[other].At)}"; come.RemoveAt(other); }
            else yield return $"only in base: {text}\n    {After(was, at)}";
        foreach (var (at, text) in come) yield return $"only in head: {text}\n    {After(now, at)}";
    }
}
