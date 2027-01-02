using Arcanum.Data.Messages;
using Arcanum.Data.Written;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC_PAD_WRITINGS_CAPTURE=PREFIX: the stage "pad" saves each kind of writing in invented words, six moments of a page that turns, and the logbook, in both themes, on both screens and in the largest letters, and measures the turn; nothing else of it runs.
    private async Task PadWritingsCapturesAsync(string prefix, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Action<double> pass)
    {
        static MesFile Mes(string text) => MesFile.Parse(System.Text.Encoding.Latin1.GetBytes(text)).File!;
        var texts = WrittenTexts.Create(Mes(PadWritingSamples.Book), Mes(PadWritingSamples.Note), Mes(PadWritingSamples.Newspaper), Mes(PadWritingSamples.Telegram), Mes(PadWritingSamples.Plaque));
        var (panel, settings, suspended, window) = (_gameBarPanel!, _gameSettings, SteamwovenHud.Suspended, GetWindow());
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        for (long until = 0; (_readingData is null || AdoptReadingArt() is null) && SmokeWaiting(ref until);) { AdoptReadingData(); await frames(1); }
        // The news after the headline come from the same invented file, and nothing of the test stands behind the sheets.
        var (read, hud) = (_readingData, _hud?.Visible ?? false);
        _readingData = new(AreaReadingDataStatus.Ready, new(texts, _readingData!.Data!.Prototypes), "invented");
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var (size, text) in new[] { (new Vector2I(1920, 1080), PadTextSize.Normal), (new(1280, 800), PadTextSize.Normal), (new(1280, 800), PadTextSize.Largest) })
                foreach (var theme in new[] { PadTheme.Wood, PadTheme.Glass })
                {
                    _gameSettings = settings with { PadPreferences = settings.PadPreferences with { Theme = theme, TextSize = text } }; ConfigureControllers();
                    await HdScreenAsync(panel, frames, require, size, HdScreen.Full);
                    var name = $"{theme}-{size.X}x{size.Y}-{(text == PadTextSize.Normal ? 100 : 150)}".ToLowerInvariant();
                    async Task Save(string part)
                    {
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        require(image.SavePng(System.IO.Path.GetFullPath($"{prefix}-{name}-{part}.png")) == Error.Ok, $"saved {name}-{part}");
                    }
                    foreach (var (kind, line, old, part) in new[] { (WrittenSubtype.Book, 100, false, "book"), (WrittenSubtype.Note, 100, false, "note"), (WrittenSubtype.Newspaper, 5000, false, "newspaper"), (WrittenSubtype.Newspaper, 5100, true, "old"),
                        (WrittenSubtype.Telegram, 400, false, "telegram"), (WrittenSubtype.Plaque, 100, false, "plaque") })
                    {
                        OpenReading(texts.Read((int)kind, line, old, null), "The Memoirs of a Smuggler"); await frames(3);
                        await press(JoyButton.LeftStick); await frames(4);
                        require(ReadingOpen && PadSheetShown() is not null, $"{name}: {part} is open: {StackText()}");
                        await Save(part);
                        // A page of a book; and a loose sheet where larger letters make the newspaper two of them.
                        if (part == (text == PadTextSize.Normal ? "book" : "newspaper")) await PadTurnCaptureAsync(name + " " + part, size.X == 1920 || part == "newspaper", frames, pass, moment => Save($"{part}-turn{moment}"));
                        await press(JoyButton.B);
                    }
                    // The picture itself is the game's: it stays in the archive of the owner.
                    OpenReading(texts.Read((int)WrittenSubtype.Picture, UnsheetedPictureArt, false, null), "picture"); await frames(3);
                    await press(JoyButton.LeftStick); await frames(2); await Save("picture"); await press(JoyButton.B);
                    await PadLogbookCapturesAsync(require, frames, press, mouse, part => part is "logbook" or "logbook-large" ? Save(part) : Task.CompletedTask);
                }
            GD.Print("ARC-GPAD-6639 native-smoke pad PASS writings captured");
        }
        finally { _readingData = read; if (_hud is not null) _hud.Visible = hud; await RestoreHdScreenAsync(panel, frames, settings, suspended, mode, aspect, content, factor); }
    }

    // Six moments of one turn, then a whole one at 60 pictures a second with its time: our own part, and that of the whole picture beside it at rest.
    private async Task PadTurnCaptureAsync(string name, bool moments, Func<int, Task> frames, Action<double> pass, Func<int, Task> save)
    {
        var screen = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(screen, true);
        async Task<(double Own, double Cpu, double Gpu)> Most(int count, double seconds)
        {
            var (own, cpu, gpu) = (0d, 0d, 0d);
            for (var i = 0; i < count; i++)
            {
                pass(seconds); await frames(1);
                (own, cpu, gpu) = (Math.Max(own, _pad.Canvas!.Sheets.Milliseconds), Math.Max(cpu, RenderingServer.ViewportGetMeasuredRenderTimeCpu(screen)), Math.Max(gpu, RenderingServer.ViewportGetMeasuredRenderTimeGpu(screen)));
            }
            return (own, cpu, gpu);
        }
        var rest = await Most(36, 0);
        await PadTriggerAsync(JoyAxis.TriggerRight, frames);
        if (moments) for (var i = 1; i <= 6; i++) { pass(.085); await frames(2); await save(i); }
        pass(1); await frames(2);
        await PadTriggerAsync(JoyAxis.TriggerLeft, frames);
        var turn = await Most(36, 1 / 60d);
        GD.Print($"ARC-GPAD-7122 turn {name} own={turn.Own:0.00} ms cpu={turn.Cpu:0.00} gpu={turn.Gpu:0.00} at rest own={rest.Own:0.00} cpu={rest.Cpu:0.00} gpu={rest.Gpu:0.00}");
        RenderingServer.ViewportSetMeasureRenderTime(screen, false);
        pass(1); await frames(2);
    }
}
