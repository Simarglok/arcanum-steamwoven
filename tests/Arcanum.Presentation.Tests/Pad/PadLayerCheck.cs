using Arcanum.Input;
using Arcanum.Presentation.Pad;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>Measures a page by docs/ui/console-interface/rules.md: the sizes of text and of what a finger presses, the edge, every element reached by single
/// steps, and a way back.</summary>
internal static class PadLayerCheck
{
    private const double Width = 1920, Height = 1080, Edge = 32, Touch = 48;

    private static double SmallestText(PadElementKind kind) => kind switch
    {
        PadElementKind.Title => 34, PadElementKind.Reading => 24, PadElementKind.Label or PadElementKind.Entry or PadElementKind.Spot => 22, _ => 18
    };

    /// <summary>What is wrong with the page as it is shown now; empty when nothing is.</summary>
    public static IReadOnlyList<string> Faults(IPadPage page)
    {
        var (id, elements, faults) = (page.Layer.Id, page.Elements(), new List<string>());
        void Bad(string what) => faults.Add($"{id}: {what}");
        foreach (var twice in elements.GroupBy(element => element.Id).Where(group => group.Count() > 1)) Bad($"two elements '{twice.Key}'");
        foreach (var element in elements)
        {
            var box = element.Box;
            if (element.Text.Length > 0 && element.TextSize < SmallestText(element.Kind)) Bad($"'{element.Id}' has text of {element.TextSize}, at least {SmallestText(element.Kind)}");
            if (element.TakesFocus && (box.Width < Touch || box.Height < Touch)) Bad($"'{element.Id}' is {box.Width} x {box.Height}, at least {Touch}");
            if (!element.Hidden && (element.TakesFocus || element.Text.Length > 0) && (box.X < Edge || box.Y < Edge || box.Right > Width - Edge || box.Bottom > Height - Edge)) Bad($"'{element.Id}' stands over the edge");
        }
        foreach (var lost in elements.Where(element => element.TakesFocus).Select(element => element.Id).Except(Reached(page))) Bad($"'{lost}' is never reached");
        var prompts = elements.Where(element => element.TakesFocus).Select(element => (string?)element.Id).DefaultIfEmpty(null).Max(focus => PadStack.Acting(page, focus, PadHoldMode.Hold).Count(entry => !entry.Row.Quiet && !entry.Row.Leads && !page.Layer.Unnamed.Contains(entry.Row.Id)));
        if (prompts > PadStack.MostPrompts) Bad($"{prompts} prompts, at most {PadStack.MostPrompts}");
        if (id != PadLayer.World && page.Layer.Rows.Entries.All(row => row.Id != PadLayer.Back || row.Button != ControllerButtons.B)) Bad("B does not lead back");
        return faults;
    }

    /// <summary>The part of the screen that lies under the boxes, 0 to 1; what lies under two of them counts once.</summary>
    public static double Covered(IReadOnlyList<PadBox> boxes)
    {
        double[] edges = [.. boxes.SelectMany(box => new[] { box.X, box.Right }).Select(x => Math.Clamp(x, 0, Width)).Distinct().Order()];
        var area = 0d;
        for (var i = 1; i < edges.Length; i++)
        {
            var end = 0d;
            foreach (var box in boxes.Where(box => box.X <= edges[i - 1] && box.Right >= edges[i]).OrderBy(box => box.Y))
            {
                var (top, bottom) = (Math.Max(end, box.Y), Math.Min(Height, box.Bottom));
                if (bottom <= top) continue;
                area += (bottom - top) * (edges[i] - edges[i - 1]);
                end = bottom;
            }
        }
        return area / (Width * Height);
    }

    private static HashSet<string> Reached(IPadPage page)
    {
        var focus = new PadFocus(page.Layer.FirstFocus);
        focus.Show(page.Elements());
        var (reached, open) = (new HashSet<string>(), new Queue<string>());
        if (focus.Current is { } first && reached.Add(first)) open.Enqueue(first);
        while (open.TryDequeue(out var from))
            foreach (var direction in new[] { PadDirection.Up, PadDirection.Down, PadDirection.Left, PadDirection.Right })
            {
                focus.Set(from); focus.Show(page.Elements());
                if (focus.Move(direction) && reached.Add(focus.Current!)) open.Enqueue(focus.Current!);
            }
        return reached;
    }
}
