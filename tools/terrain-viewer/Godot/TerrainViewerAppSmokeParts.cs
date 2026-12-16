using Godot;
using Arcanum.Data.Terrain;
using Arcanum.TerrainViewer.Core;
using Arcanum.Presentation.Animation;
using Arcanum.World;
using System.Globalization;

namespace Arcanum.TerrainViewer;

using Input = global::Godot.Input;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerApp.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal void ConfigureSelfTestTextureCache(Func<Image, ImageTexture> createTexture, Action<ImageTexture> disposeTexture)
    {
        if (!SelfTestBootstrap || IsInsideTree())
            throw new InvalidOperationException("Texture-cache injection is limited to an unready self-test bootstrap.");
        ArgumentNullException.ThrowIfNull(createTexture);
        ArgumentNullException.ThrowIfNull(disposeTexture);
        _cache.Dispose();
        _cache = new TerrainTextureCache(createTexture, disposeTexture);
    }

    internal void PublishSyntheticForSelfTest(TerrainViewerArguments arguments, TerrainLoadResult result)
    {
        if (!SelfTestBootstrap) throw new InvalidOperationException("Synthetic publication is limited to the internal self-test bootstrap.");
        ClearPublishedScene();
        try { PublishReadyResult(arguments, result); }
        catch (TerrainViewerException exception) { PublishFailure(arguments.Mode, exception.Error); throw; }
        catch
        {
            var error = new TerrainViewerError(TerrainViewerErrorCode.RenderFailure, Stage: TerrainViewerFailureStage.Upload,
                Progress: ProgressFromResult(result));
            PublishFailure(arguments.Mode, error);
            throw;
        }
    }

    /// <summary>Self-test calls the production clear route used by reload and failure.</summary>
    internal void ClearSyntheticForSelfTest()
    {
        if (!SelfTestBootstrap) throw new InvalidOperationException("Synthetic clearing is limited to the internal self-test bootstrap.");
        ClearPublishedScene();
    }

    internal void PublishSyntheticFailureForSelfTest(TerrainViewerMode mode, TerrainViewerError error)
    {
        if (!SelfTestBootstrap) throw new InvalidOperationException("Synthetic failure is limited to the internal self-test bootstrap.");
        PublishFailure(mode, error);
    }

    internal TerrainViewerSelfTestSnapshot GetSelfTestSnapshot()
        => new(_readyActor, _readyActorInput, _cache.Count, _cache.CreatedCount, _cache.DisposedCount, _hud?.Text ?? string.Empty,
            _hud?.GlobalPosition ?? Vector2.Zero, _camera?.State.X ?? 0, _camera?.State.Y ?? 0, _camera?.State.Zoom ?? 0,
            _canvas?.GetGlobalTransformWithCanvas() ?? Transform2D.Identity);

    private async Task AssertRepresentativeProductionCanvasAsync(TerrainLoadResult result)
    {
        var expected = new[]
        {
            (392, 4587, 0, new TerrainRect(-79, 280, 78, 40), new TerrainRect(0, 0, 78, 40), new TerrainRect(-79, 280, 78, 40), false),
            (573, 4587, 0, new TerrainRect(-2119, 1380, 78, 40), new TerrainRect(0, 0, 78, 40), new TerrainRect(-2119, 1380, 78, 40), true),
            (821, 4577, 0, new TerrainRect(-1639, 1300, 78, 40), new TerrainRect(0, 0, 78, 40), new TerrainRect(-1639, 1300, 78, 40), true),
            (18, 4490, 0, new TerrainRect(-719, 360, 78, 40), new TerrainRect(0, 0, 78, 40), new TerrainRect(-719, 360, 78, 40), false),
            (2075, 90, 0, new TerrainRect(201, 1180, 80, 40), new TerrainRect(0, 0, 78, 40), new TerrainRect(201, 1180, 78, 40), false),
            (2011, 90, 1, new TerrainRect(161, 1160, 80, 40), new TerrainRect(0, 0, 78, 40), new TerrainRect(161, 1160, 78, 40), false),
            (1947, 90, 2, new TerrainRect(121, 1140, 80, 40), new TerrainRect(0, 0, 78, 40), new TerrainRect(121, 1140, 78, 40), false),
        };
        foreach (var literal in expected)
        {
            var command = result.Plan.Commands.SingleOrDefault(candidate => candidate.Ordinal == literal.Item1);
            if (command is null || command.TextureKey.DatOrdinal != literal.Item2 || command.TextureKey.FrameIndex != literal.Item3
                || command.Footprint != literal.Item4 || command.Source != literal.Item5 || command.Destination != literal.Item6 || command.FlipX != literal.Item7
                || !result.Textures.TryGetValue(command.TextureKey, out var decoded) || !TryFindOpaqueDecodedPixel(decoded, command.Source, out var sourcePixel))
                throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.RenderFailure));
            var viewport = new SubViewport { Size = new Vector2I(command.Destination.Width + 2, command.Destination.Height + 2), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            var isolated = new TerrainCanvas { Position = new Vector2(1 - command.Destination.X, 1 - command.Destination.Y) };
            viewport.AddChild(isolated);
            AddChild(viewport);
            isolated.Publish(result.Plan.Isolate(command.Ordinal), _cache);
            await NextFrameAsync();
            using var image = viewport.GetTexture().GetImage();
            var offsetX = sourcePixel.X - command.Source.X;
            if (command.FlipX) offsetX = command.Source.Width - 1 - offsetX;
            var actual = image.GetPixel(1 + offsetX, 1 + sourcePixel.Y - command.Source.Y);
            viewport.QueueFree();
            if (Math.Round(actual.R * 255) != sourcePixel.R || Math.Round(actual.G * 255) != sourcePixel.G
                || Math.Round(actual.B * 255) != sourcePixel.B || Math.Round(actual.A * 255) != sourcePixel.A
                || Math.Round(image.GetPixel(0, 0).A * 255) != 0)
                throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.RenderFailure));
            GD.Print($"ARC-RENDER-004 representative ordinal={literal.Item1} status=PASS");
        }
    }

    private async Task AssertSelectedStaticProductionCanvasAsync(TerrainLoadResult result)
    {
        var command = result.StaticPlan?.Commands.LastOrDefault();
        if (command is null || !result.StaticTextures.TryGetValue(command.TextureKey, out var decoded)
            || !TryFindOpaqueDecodedPixel(decoded, new TerrainRect(0, 0, decoded.Width, decoded.Height), out var sourcePixel))
            throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.StaticDecode));
        var viewport = new SubViewport { Size = new Vector2I(command.Destination.Width + 2, command.Destination.Height + 2), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var isolated = new TerrainCanvas { Position = new Vector2(1 - command.Destination.X, 1 - command.Destination.Y) };
        viewport.AddChild(isolated);
        AddChild(viewport);
        isolated.Publish(DiagnosticScenePlan.Create(result.Plan.Isolate(result.Plan.Commands[0].Ordinal), result.StaticPlan!.Isolate(command.SourceIndex)), _cache);
        await NextFrameAsync();
        using var image = viewport.GetTexture().GetImage();
        var offsetX = command.FlipX ? command.Destination.Width - 1 - sourcePixel.X : sourcePixel.X;
        var actual = image.GetPixel(1 + offsetX, 1 + sourcePixel.Y);
        viewport.QueueFree();
        if (Math.Round(actual.R * 255) != sourcePixel.R || Math.Round(actual.G * 255) != sourcePixel.G
            || Math.Round(actual.B * 255) != sourcePixel.B || Math.Round(actual.A * 255) != sourcePixel.A)
            throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.StaticDecode));
        GD.Print($"ARC-RENDER-004 static production-canvas source-index={command.SourceIndex} status=PASS");
    }

    /// <summary>Reads the published actor command back from the production canvas: an opaque decoded pixel and the guides.</summary>
    private async Task AssertActorRasterAsync(TerrainLoadResult result, ActorDiagnosticDrawCommand actor)
    {
        if (!result.ActorTextures.TryGetValue(actor.TextureKey, out var decoded)
            || !TryFindActorRasterPixel(decoded, actor, out var sourcePixel))
            throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.ActorDecode));
        var viewport = new SubViewport { Size = new Vector2I(actor.Destination.Width + 12, actor.Destination.Height + 12), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var canvas = new TerrainCanvas { Position = new Vector2(6 - actor.Destination.X, 6 - actor.Destination.Y), ShowActorGuides = true };
        viewport.AddChild(canvas); AddChild(viewport);
        canvas.Publish(DiagnosticScenePlan.Create(result.Plan.Isolate(result.Plan.Commands[0].Ordinal), null, _readyActorPlan!), _cache);
        await NextFrameAsync();
        await NextFrameAsync();
        using var image = viewport.GetTexture().GetImage();
        var sourceX = actor.FlipX ? actor.Destination.Width - 1 - sourcePixel.X : sourcePixel.X;
        var rgba = image.GetPixel(6 + sourceX, 6 + sourcePixel.Y);
        var anchor = new Vector2I(6 + (int)(actor.AnchorX - actor.Destination.X), 6 + (int)(actor.AnchorY - actor.Destination.Y));
        viewport.QueueFree();
        var spriteMatches = Math.Abs(Math.Round(rgba.R * 255) - sourcePixel.R) <= 1 && Math.Abs(Math.Round(rgba.G * 255) - sourcePixel.G) <= 1
            && Math.Abs(Math.Round(rgba.B * 255) - sourcePixel.B) <= 1;
        var yellowGuide = HasGuideColor(image, anchor, true);
        var magentaOutline = HasGuideColor(image, new Vector2I(6, 6), false);
        if (!spriteMatches || !yellowGuide || !magentaOutline)
        {
            GD.Print($"ARC-RENDER-005 actor native raster requested={actor.RequestedFacing} sprite={spriteMatches} guide={yellowGuide} outline={magentaOutline}");
            throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.RenderFailure));
        }
    }

    private static bool HasGuideColor(Image image, Vector2I center, bool yellow)
    {
        for (var y = center.Y - 5; y <= center.Y + 5; y++)
        {
            for (var x = center.X - 5; x <= center.X + 5; x++)
            {
                if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight()) continue;
                var pixel = image.GetPixel(x, y);
                if (yellow ? pixel.R > .9f && pixel.G > .9f && pixel.B < .2f : pixel.R > .9f && pixel.G < .2f && pixel.B > .9f)
                    return true;
            }
        }
        return false;
    }

    private static bool TryFindOpaqueDecodedPixel(DecodedTerrainTexture texture, TerrainRect source, out TerrainTexturePixel pixel)
        => TryFindOpaqueDecodedPixel(texture.Width, texture.Height, texture.Rgba, source, out pixel);

    private static bool TryFindOpaqueDecodedPixel(DecodedStaticTexture texture, TerrainRect source, out TerrainTexturePixel pixel)
        => TryFindOpaqueDecodedPixel(texture.Width, texture.Height, texture.Rgba, source, out pixel);

    /// <summary>
    /// Original-data native smoke derives one opaque actor texel only after
    /// excluding the diagnostic rectangle and anchor-cross pixels that paint
    /// later than the sprite. This preserves an actual sprite/reflection
    /// readback for each path instead of accidentally sampling a guide.
    /// </summary>
    private static bool TryFindActorRasterPixel(DecodedActorTexture texture, ActorDiagnosticDrawCommand actor, out TerrainTexturePixel pixel)
    {
        for (var y = 0; y < texture.Height; y++)
        {
            for (var x = 0; x < texture.Width; x++)
            {
                var offset = ((y * texture.Width) + x) * 4;
                if (texture.Rgba[offset + 3] == 0) continue;
                var destinationX = actor.FlipX ? actor.Destination.Width - 1 - x : x;
                var worldX = actor.Destination.X + destinationX;
                var worldY = actor.Destination.Y + y;
                var onOutline = worldX == actor.Destination.X || worldX == actor.Destination.X + actor.Destination.Width - 1
                    || worldY == actor.Destination.Y || worldY == actor.Destination.Y + actor.Destination.Height - 1;
                var onAnchorCross = (worldX == actor.AnchorX && Math.Abs(worldY - actor.AnchorY) <= 4)
                    || (worldY == actor.AnchorY && Math.Abs(worldX - actor.AnchorX) <= 4);
                if (onOutline || onAnchorCross) continue;
                pixel = new TerrainTexturePixel(x, y, texture.Rgba[offset], texture.Rgba[offset + 1], texture.Rgba[offset + 2], texture.Rgba[offset + 3]);
                return true;
            }
        }
        pixel = default;
        return false;
    }

    private static bool TryFindOpaqueDecodedPixel(int width, int height, byte[] rgba, TerrainRect source, out TerrainTexturePixel pixel)
    {
        pixel = default;
        for (var y = source.Y; y < source.Y + source.Height; y++)
        {
            for (var x = source.X; x < source.X + source.Width; x++)
            {
                if (x < 0 || y < 0 || x >= width || y >= height) continue;
                var offset = ((y * width) + x) * 4;
                if (rgba[offset + 3] == 0) continue;
                pixel = new TerrainTexturePixel(x, y, rgba[offset], rgba[offset + 1], rgba[offset + 2], rgba[offset + 3]);
                return true;
            }
        }
        return false;
    }

    private async Task NextFrameAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task<bool> CaptureAndValidateSmokeFrameAsync(Vector2I expectedSize, int commandCount, int textureCount)
    {
        await NextFrameAsync();
        using var screenshot = GetViewport().GetTexture().GetImage();
        var actualSize = new Vector2I(screenshot.GetWidth(), screenshot.GetHeight());
        if (_nativeSmokeScreenshot is not null)
        {
            var requested = Path.GetFullPath(_nativeSmokeScreenshot);
            var directory = Path.GetDirectoryName(requested);
            if (string.IsNullOrWhiteSpace(directory)) throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.RenderFailure));
            Directory.CreateDirectory(directory);
            var stem = Path.GetFileNameWithoutExtension(requested);
            var extension = Path.GetExtension(requested);
            var output = Path.Combine(directory, $"{stem}-requested-{expectedSize.X}x{expectedSize.Y}-actual-{actualSize.X}x{actualSize.Y}{extension}");
            if (screenshot.SavePng(output) != Error.Ok) throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.RenderFailure));
        }
        if (actualSize != expectedSize)
        {
            GD.Print($"ARC-RENDER-004 native-smoke result status=NOT_VERIFIED requested={expectedSize.X}x{expectedSize.Y} actual={actualSize.X}x{actualSize.Y} reason=display-clamp");
            return false;
        }
        var stableCounts = _canvas!.CommandCount == commandCount && _cache.Count == textureCount;
        var hudReadable = !string.IsNullOrWhiteSpace(_hud?.Text) && _hud.GlobalPosition == new Vector2(16, 16) && HasReadyHudContent(textureCount);
        // At fitted zoom a particular edge texel can be downsampled away.
        // WORLD requires an opaque decoded texel surviving the actual window,
        // just as the static oracle does; never infer pixels from dimensions.
        var terrainLandmarkFound = _canvas.TryGetOpaqueLandmark(candidate => TryAssertLandmark(screenshot, candidate), out var terrainLandmark);
        var terrainLandmarkMatches = terrainLandmarkFound && TryAssertLandmark(screenshot, terrainLandmark);
        TerrainCanvasLandmark staticLandmark = default;
        // Camera Fit can downsample an arbitrary source texel away. Choose an
        // opaque pixel of the final static command that survives the actual
        // exact-size production screenshot, then assert its decoded RGBA.
        var staticLandmarkFound = _canvas.TryGetOpaqueStaticLandmark(candidate => TryAssertLandmark(screenshot, candidate), out staticLandmark);
        // The exact-size production frame itself must carry both semantic
        // landmarks. The pass-difference check below is only a supplementary
        // control, not a substitute for the selected static pixel oracle.
        var staticLandmarkMatches = staticLandmarkFound && TryAssertLandmark(screenshot, staticLandmark);
        // Difference is an independent control only.  It is deliberately not
        // used as a proxy for the selected RGBA landmark assertion above.
        var staticPassDiffers = staticLandmarkMatches && await HasStaticDifferenceInFullSceneAsync(screenshot, staticLandmark);
        GD.Print($"ARC-RENDER-004 native-smoke readback stable={stableCounts} hud={hudReadable} terrain={terrainLandmarkMatches} static={staticLandmarkMatches} static-landmark={staticLandmarkFound} static-index={staticLandmark.Ordinal} static-difference={staticPassDiffers}");
        if (!stableCounts || !hudReadable || !terrainLandmarkMatches || !staticLandmarkMatches)
            throw new TerrainViewerException(new TerrainViewerError(TerrainViewerErrorCode.RenderFailure));
        return true;
    }

    private async Task<bool> HasStaticDifferenceInFullSceneAsync(Image combined, TerrainCanvasLandmark? selectedLandmark = null)
    {
        // Keep the exact-size production combined frame above as the terrain
        // preservation evidence, then render the same canvas/camera/viewport
        // without only its static pass. A differing pixel proves that an
        // admitted static object is present in that full production viewport,
        // without treating an isolated subviewport as the scene oracle.
        _canvas!.SetStaticVisibilityForReadback(false);
        try
        {
            await NextFrameAsync();
            using var withoutStatics = GetViewport().GetTexture().GetImage();
            if (withoutStatics.GetWidth() != combined.GetWidth() || withoutStatics.GetHeight() != combined.GetHeight()) return false;
            var point = selectedLandmark is TerrainCanvasLandmark landmark
                ? _canvas.GetGlobalTransformWithCanvas() * new Vector2(landmark.WorldX, landmark.WorldY)
                : Vector2.Zero;
            var left = selectedLandmark is null ? 0 : Math.Max(0, (int)Math.Round(point.X) - 2);
            var top = selectedLandmark is null ? 0 : Math.Max(0, (int)Math.Round(point.Y) - 2);
            var right = selectedLandmark is null ? combined.GetWidth() : Math.Min(combined.GetWidth(), (int)Math.Round(point.X) + 3);
            var bottom = selectedLandmark is null ? combined.GetHeight() : Math.Min(combined.GetHeight(), (int)Math.Round(point.Y) + 3);
            for (var y = top; y < bottom; y++)
            {
                for (var x = left; x < right; x++)
                {
                    if (combined.GetPixel(x, y) != withoutStatics.GetPixel(x, y)) return true;
                }
            }
            return false;
        }
        finally
        {
            _canvas.SetStaticVisibilityForReadback(true);
            await NextFrameAsync();
        }
    }

    private bool TryAssertLandmark(Image screenshot, TerrainCanvasLandmark landmark)
    {
        // Read TerrainCanvas's actual canvas transform rather than duplicating
        // Camera2D zoom/centering arithmetic in the smoke oracle.
        var point = _canvas!.GetGlobalTransformWithCanvas() * new Vector2(landmark.WorldX, landmark.WorldY);
        var x = (int)Math.Round(point.X);
        var y = (int)Math.Round(point.Y);
        for (var sampleY = y - 2; sampleY <= y + 2; sampleY++)
        {
            for (var sampleX = x - 2; sampleX <= x + 2; sampleX++)
            {
                if (sampleX < 0 || sampleY < 0 || sampleX >= screenshot.GetWidth() || sampleY >= screenshot.GetHeight()) continue;
                var actual = screenshot.GetPixel(sampleX, sampleY);
                // The full-window renderer can round sRGB upload/readback by
                // one channel step; require the same opaque decoded landmark
                // while allowing that documented transport quantization only.
                if (Math.Abs(Math.Round(actual.R * 255) - landmark.R) <= 1 && Math.Abs(Math.Round(actual.G * 255) - landmark.G) <= 1
                    && Math.Abs(Math.Round(actual.B * 255) - landmark.B) <= 1 && Math.Abs(Math.Round(actual.A * 255) - landmark.A) <= 1) return true;
            }
        }
        return false;
    }

    private bool HasReadyHudContent(int textureCount)
        => _hud?.Text.Contains($"zoom {FormatZoom(_camera!.State.Zoom)}", StringComparison.Ordinal) == true
            && _hud.Text.Contains($"cache {textureCount}", StringComparison.Ordinal);
}

/// <summary>Scalar-only harness observation; it deliberately contains no load result or decoded RGBA.</summary>
internal readonly record struct TerrainViewerSelfTestSnapshot(ActorDiagnosticDrawCommand? Actor,
    ActorDiagnosticPlacementInput? Input, int CacheCount, int CreatedTextures, int DisposedTextures, string Hud, Vector2 HudPosition,
    double CameraX, double CameraY, double CameraZoom, Transform2D CanvasTransform);
