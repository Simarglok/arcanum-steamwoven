using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The clock window draws the kit's day and night: the frame is read back near both ends of each piece it shows and compared with the kit's own picture at that place of the sky. With <paramref name="seams"/> the game's time jumps on to noon, to 21:30
    /// and to 03:30, when a seam of the two stands under the needle, and both sides of each seam are read; else the check takes the time it finds. (ARC-UI-5885)
    /// </summary>
    private async Task CheckKitClockSkyAsync(string tag, AreaGameBarPanel panel, bool seams, Func<int, Task> frames, Action<bool, string> require)
    {
        var set = SteamwovenKitStore.SetFor(panel._plan!.Layout.Step);
        require(set is not null && panel._kitStrips[AreaBarStrip.Top] is not null, $"[{tag}] the kit draws the top strip");
        var read = 0;
        foreach (var minutes in seams ? new int?[] { 12 * 60, 21 * 60 + 30, 3 * 60 + 30 } : [null])
        {
            if (minutes is { } wantedTime) await JumpToAsync(_areaSession!, wantedTime / 60, wantedTime % 60, AreaClockLayout.FirstMoonArt + 4, frames);
            await frames(3);
            var face = panel._clock._face!.Value;
            var parts = SteamwovenKitComposer.ClockSky(set!, face.MoonArt);
            require(parts is not null, $"[{tag}] the set holds the nine pieces of the sky");
            using var day = SteamwovenKitStore.Texture(set!, parts!.Value.Day.Id)!.GetImage();
            using var night = SteamwovenKitStore.Texture(set!, parts.Value.Night.Id)!.GetImage();
            require(panel._clock._sky is { } shown && shown.Day.DiffuseTexture == SteamwovenKitStore.Texture(set!, parts.Value.Day.Id), $"[{tag}] the clock's sky is the kit's");
            using var shot = GetViewport().GetTexture().GetImage();
            var toShot = panel._clock.GetGlobalTransformWithCanvas();
            var slices = panel._clock.SlicesForSelfTest;
            require(!seams || slices.Count == (minutes == 12 * 60 ? 1 : 2), $"[{tag}] the clock at minute {minutes} shows {slices.Count} pieces");
            foreach (var slice in slices)
            {
                var (left, picture) = (slice.DestX - AreaClockLayout.WindowX, slice.Piece == AreaClockPiece.Strip ? day : night);
                var width = slice.Piece == AreaClockPiece.Strip ? AreaClockLayout.StripWidth : AreaClockLayout.MoonWidth;
                // Three units beside each end of the piece, clear of the needle (60 to 65 units of the window).
                foreach (var at in new[] { left + 1, left + slice.Width - 4 }.Select(x => x is > 56 and < 66 ? x < 61 ? 56 : 66 : x))
                {
                    var source = slice.SourceX + at - left;
                    var (sx, sy) = (picture.GetWidth() / (float)width, picture.GetHeight() / 29f);
                    var wanted = Mean(picture, new Rect2(source * sx, 12 * sy, 3 * sx, 6 * sy));
                    var got = Mean(shot, toShot * new Rect2(at, 12, 3, 6));
                    require(Math.Abs(got.R - wanted.R) < 0.05f && Math.Abs(got.G - wanted.G) < 0.05f && Math.Abs(got.B - wanted.B) < 0.05f, $"[{tag}] at {AreaClockText.Time(face.RefreshedAtMs)} the sky at {at} units is the kit's {slice.Piece} at {source}: {got}, wanted {wanted}");
                }
            }
            read += slices.Count - 1;
        }
        require(!seams || read == 2, $"[{tag}] both seams of day and night were read");
        await frames(2);
        GD.Print($"ARC-UI-5885 clock-sky PASS {tag} seams={read}");
    }

    private static Color Mean(Image image, Rect2 rect)
    {
        var (x0, y0, sum, count) = ((int)Math.Round(rect.Position.X), (int)Math.Round(rect.Position.Y), new Vector3(), 0);
        for (var y = y0; y < Math.Max(y0 + 1, (int)Math.Round(rect.End.Y)); y++)
            for (var x = x0; x < Math.Max(x0 + 1, (int)Math.Round(rect.End.X)); x++, count++)
            {
                var pixel = image.GetPixel(x, y);
                sum += new Vector3(pixel.R, pixel.G, pixel.B);
            }
        return new(sum.X / count, sum.Y / count, sum.Z / count);
    }
}
