using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-5805: the lit sections and the remainder the pictures show, as thousandths of the hero's progress: none, a remainder alone, one, two and five sections with one, ten with one.</summary>
    private static readonly (string Name, int Progress)[] ExperienceStates = [("0", 0), ("0r", 41), ("1", 132), ("2", 223), ("5", 500), ("10", 950)];

    /// <summary>ARC-UI-5805: the most a line of pixels along a section's edge may turn lighter in green (of 255, the mean of the line) when the section is lit. The red light raises red alone; a grey or brass line laid
    /// over the track raises green with it, so it is what an outline shows by.</summary>
    private const double ExperienceOutlineLimit = 8;

    /// <summary>ARC-UI-5805: the most the red light may fall (of 255, the mean over the section's height) at the joint of two lit sections against the columns beside it: more is a dark notch between them.</summary>
    private const double ExperienceNotchLimit = 15;

    /// <summary>
    /// ARC-UI-5805: the variant "experience" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): the experience strip with every state of <see cref="ExperienceStates"/> at each size of ARC_STEAMWOVEN_SIZES, over the kit the
    /// run was given (looks <c>kit</c>), without one (<c>own</c>: the HD pack's or the original's frames) and with the HD option off (<c>original</c>, not judged). No edge of a lit section may show a light outline against
    /// the same pixels of the unlit track, and without the kit no joint of two lit sections a dark notch. With ARC_AREA_BAR_CAPTURE=PREFIX the whole picture of each is saved: PREFIX-hud-steamwoven-experience-WxH-LOOK-STATE.png.
    /// </summary>
    private async Task CheckExperienceLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var (hudWasShown, savedHd, realShown) = (_hud?.Visible ?? false, _gameSettings.HdInterface, panel.ExperienceShownForSelfTest());
        if (_hud is not null) _hud.Visible = false;
        // The host gives the bar's own view the hero's progress on every refresh, so the states are shown by a second view in its place.
        var view = new AreaExperienceStripView();
        panel._experience.GetParent().AddChild(view);
        panel._experience.GetParent().MoveChild(view, panel._experience.GetIndex());
        panel.SetExperienceShownForSelfTest(false);
        var art = AreaExperienceStripLayout.ArtNumbers.Where(number => panel.ArtFrames(number) is not null).ToDictionary(number => number, number => panel.ArtFrames(number)!);
        var outlines = new List<string>();
        try
        {
            foreach (var look in new[] { "kit", "own", "original" })
            {
                if (look == "kit" && SteamwovenKitStore.Root is null) { GD.Print("ARC-UI-5805 experience: no kit in this run, the look kit is left out"); continue; }
                if (look == "own") SteamwovenKitStore.UseRoot(null);
                _gameSettings = _gameSettings with { HdInterface = look != "original" };
                SyncInterfaceHd();
                foreach (var size in SteamwovenSizes())
                {
                    window.ContentScaleSize = size;
                    await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                    for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                    panel.Relayout();
                    view.Kit = panel._experience.Kit;
                    require(view.Kit is not null == (look == "kit"), $"the lit sections are the kit's over the kit's strip alone (look {look}, {size})");
                    var tag = $"experience-{size.X}x{size.Y}-{look}";
                    Image? unlit = null;
                    try
                    {
                        foreach (var (name, progress) in ExperienceStates)
                        {
                            view.Set(progress, art);
                            await frames(3);
                            await WaitFramesResampledAsync(frames);
                            var expected = AreaExperienceStripLayout.Pieces(progress);
                            require(view.DrawnForSelfTest.Select(drawn => drawn.Piece).SequenceEqual(expected), $"[{tag}] progress {progress} draws {string.Join(",", expected)}, drew {string.Join(",", view.DrawnForSelfTest.Select(drawn => drawn.Piece))}");
                            await CaptureHudAsync($"steamwoven-{tag}-{name}", frames);
                            var shot = GetViewport().GetTexture().GetImage();
                            require(shot is not null, "the viewport can be read back");
                            if (unlit is null) { unlit = shot!; continue; }
                            using (shot)
                            {
                                var edges = ExperienceEdges(panel, unlit, shot!, expected);
                                if (edges.Count == 0) continue;
                                var worst = edges.MaxBy(edge => edge.Lighter);
                                GD.Print($"ARC-UI-5805 experience {tag}-{name} edges={edges.Count} lightest: art {worst.Art} {worst.Edge} +{worst.Lighter:F1} of 255 (limit {ExperienceOutlineLimit})");
                                var notches = ExperienceNotches(panel, unlit, shot!, expected);
                                if (notches.Count > 0) GD.Print($"ARC-UI-5805 experience {tag}-{name} joints={notches.Count} deepest notch: right of art {notches.MaxBy(notch => notch.Drop).Art} {notches.Max(notch => notch.Drop):F1} of 255 (limit {ExperienceNotchLimit})");
                                // Judged where the frames lose their edges (no kit): the notch of such a joint was 26 to 31. The kit's light fades smoothly to nothing at every joint, a slope and not a notch (test_gauge_kit.py checks its edges).
                                if (look == "own") outlines.AddRange(notches.Where(notch => notch.Drop > ExperienceNotchLimit).Select(notch => $"{tag}-{name} notch right of art {notch.Art} {notch.Drop:F1}"));
                                if (look != "original") outlines.AddRange(edges.Where(edge => edge.Lighter > ExperienceOutlineLimit).Select(edge => $"{tag}-{name} art {edge.Art} {edge.Edge} +{edge.Lighter:F1}"));
                            }
                        }
                    }
                    finally { unlit?.Dispose(); }
                }
            }
        }
        finally
        {
            view.QueueFree();
            SteamwovenKitStore.ClearOverride();
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            panel.SetExperienceShownForSelfTest(realShown);
            if (_hud is not null) _hud.Visible = hudWasShown;
            panel.Relayout();
            await frames(3);
        }
        require(outlines.Count == 0, $"no lit experience section has a light outline on the track or a dark notch at a joint: {outlines.Count} places are over the limit, {string.Join("; ", outlines.Take(12))}");
        GD.Print("ARC-UI-5805 native-smoke experience PASS");
    }

    /// <summary>For each two whole pieces side by side, how much less the red light adds where the frames are left out at their joint (<see cref="AreaExperienceStripLayout.PackRightEdge"/> on its left, <see cref="AreaExperienceStripLayout.PackEdge"/> on its right) than in the columns next to that, the mean of the two sides.</summary>
    private static List<(int Art, double Drop)> ExperienceNotches(AreaGameBarPanel panel, Image unlit, Image lit, IReadOnlyList<AreaExperiencePiece> pieces)
    {
        var strip = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
        var scale = panel.StripScale;
        var whole = pieces.Where(piece => piece.WidthPercent >= 100 && panel.ArtFrame(piece.Art) is not null).ToList();
        var notches = new List<(int, double)>();
        for (var i = 0; i + 1 < whole.Count; i++)
        {
            var joint = (int)MathF.Round(strip.Position.X + whole[i + 1].X * scale);
            int Left(float units) => (int)MathF.Ceiling(units * scale - 0.001f);
            var (before, after) = (Left(AreaExperienceStripLayout.PackRightEdge(whole[i].Art)), Left(AreaExperienceStripLayout.PackEdge));
            var (top, bottom) = ((int)MathF.Round(strip.Position.Y + whole[i].Y * scale), (int)MathF.Round(strip.Position.Y + (whole[i].Y + panel.ArtFrame(whole[i].Art)!.GetHeight()) * scale));
            double Red(int x) => Enumerable.Range(top, bottom - top).Average(y => (double)(lit.GetPixel(x, y).R - unlit.GetPixel(x, y).R)) * 255;
            notches.Add((whole[i].Art, (Red(joint - before - 1) + Red(joint + after)) / 2 - Enumerable.Range(joint - before, before + after).Min(Red)));
        }
        return notches;
    }

    /// <summary>For each whole piece, the lines of device pixels along its four edges (the two inside the edge and the one outside; none outside the lower edge, where the remainder's line lies): how much lighter in green the line is with the section lit.</summary>
    private static List<(int Art, string Edge, double Lighter)> ExperienceEdges(AreaGameBarPanel panel, Image unlit, Image lit, IReadOnlyList<AreaExperiencePiece> pieces)
    {
        var strip = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
        var scale = panel.StripScale;
        var edges = new List<(int, string, double)>();
        foreach (var piece in pieces.Where(piece => piece.WidthPercent >= 100 && panel.ArtFrame(piece.Art) is not null))
        {
            var size = panel.ArtFrame(piece.Art)!.GetSize();
            var (left, top) = ((int)MathF.Round(strip.Position.X + piece.X * scale), (int)MathF.Round(strip.Position.Y + piece.Y * scale));
            var (right, bottom) = ((int)MathF.Round(strip.Position.X + (piece.X + size.X) * scale), (int)MathF.Round(strip.Position.Y + (piece.Y + size.Y) * scale));
            double Lighter(int x0, int y0, int x1, int y1)
            {
                double sum = 0; var count = 0;
                for (var y = y0; y < y1; y++) for (var x = x0; x < x1; x++) { sum += lit.GetPixel(x, y).G - unlit.GetPixel(x, y).G; count++; }
                return sum / count * 255;
            }
            for (var line = -1; line < 2; line++)
            {
                edges.Add((piece.Art, $"top{line:+0;-0;+0}", Lighter(left, top + line, right, top + line + 1)));
                edges.Add((piece.Art, $"left{line:+0;-0;+0}", Lighter(left + line, top, left + line + 1, bottom)));
                edges.Add((piece.Art, $"right{line:+0;-0;+0}", Lighter(right - line - 1, top, right - line, bottom)));
                if (line >= 0) edges.Add((piece.Art, $"bottom{line:+0;-0;+0}", Lighter(left, bottom - line - 1, right, bottom - line)));
            }
        }
        return edges;
    }
}
