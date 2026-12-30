using Arcanum.Presentation;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerInterfaceSounds.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-044 native smoke on the original installation: the logbook's book sounds and the level-up and quest
    /// sounds start; an effects volume change flattens a live effect to the new channel volume and moves the listener to the PC,
    /// recalculating a positional sound; the setting is then restored.</summary>
    private async Task RunAreaInterfaceSoundSmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-UI-044 interface sound smoke: FAIL " + why); throw new InvalidOperationException("ARC-UI-044 interface sound smoke: " + why); }
        Require(_audio is not null && AreaSoundCatalog() is not null && ActorCell() is { } && _worldActor.Session is AreaGridSession, "no backend, catalogue or actor");
        await FreeVoicesAsync(5);
        var played = _interfaceSoundsPlayed;
        var logbook = "none";
        if (LogbookActive && !LogbookOpen)
        {
            // The production hooks: open (3011, 3010, 3008), a tab press (3010), the player's close (3009).
            var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
            _worldFocusSimulationForSelfTest = true; _worldFocused = true;
            try
            {
                OpenLogbook();
                Require(LogbookOpen && _interfaceSoundsPlayed == played + 3, "the logbook opened with its three sounds: " + _cueNotice + BusyVoices());
                SelectLogbookTab(AreaLogbook.Next(_logbookTab));
                CloseLogbookByPlayer();
                Require(!LogbookOpen && _interfaceSoundsPlayed == played + 5, "a tab and the close played theirs: " + _cueNotice + BusyVoices());
                logbook = "open,tab,close";
            }
            finally { _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; }
            await FreeVoicesAsync(2);
            played = _interfaceSoundsPlayed;
        }
        foreach (var (id, what) in new[] { (LevelUpSound, "level up"), (QuestCompleteSound, "quest") }) PlayInterfaceSound(id, what);
        Require(_interfaceSoundsPlayed == played + 2, "the level and quest sounds started: " + _cueNotice + BusyVoices());
        var before = _audioVolumes;
        try
        {
            StopSceneSound();
            var (_, _, plain) = PlaySfx(BookOpenSound);
            var plainHandle = plain?.Handle ?? throw new InvalidOperationException("ARC-UI-044 interface sound smoke: no plain effect");
            var cell = ActorCell()!.Value;
            var far = PlayCueAt(new Arcanum.Simulation.Sound.SoundCue(2904), cell.X - 3, cell.Y, PositionalSize.Large, "smoke").Result?.Handle;
            Require(far is not null, "a positional effect three tiles from the PC");
            var setting = before.Effects == 3 ? 4 : 3;
            // Through the palette's own control when it exists, else the handler it calls.
            if (_worldPanel?.FindChildren("Effectsvolume", "SpinBox", true, false).OfType<SpinBox>().SingleOrDefault() is { } control) { _worldPanel.BindVolumes(_audioVolumes); control.Value = setting; }
            else PaletteVolumeChanged(AudioChannel.Effects, setting);
            var channel = AudioVolumeRules.ChannelVolume(_audioVolumes, AudioChannel.Effects);
            Require(_audioVolumes.Effects == setting, "the setting changed");
            Require(Math.Abs(_audio!.Volume(plainHandle)!.Value - channel) < 0.5, $"a plain effect takes the bare channel volume {channel}");
            Require(_soundListener == PositionalSoundRules.Point(cell.X, cell.Y), "the listener moved to the PC");
            var level = PositionalSoundRules.Level(PositionalSoundRules.Point(cell.X - 3, cell.Y), _soundListener!.Value,
                Positional(AreaSoundCatalog()!.Positional), PositionalSize.Large);
            Require(Math.Abs(_audio.Volume(far!.Value)!.Value - AudioVolumeRules.AdjustedVolume(level.Volume, channel)) < 0.5,
                $"the positional effect is recalculated from the PC ({_audio.Volume(far.Value)} vs {AudioVolumeRules.AdjustedVolume(level.Volume, channel)})");
            for (var frame = 0; frame < 2; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print($"ARC-UI-044 native-smoke interface PASS logbook={logbook} effects={setting} channel={channel} listener=pc recalculated={AudioVolumeRules.AdjustedVolume(level.Volume, channel)}");
        }
        finally
        {
            PaletteVolumeChanged(AudioChannel.Effects, before.Effects);
            StopSceneSound();
        }
    }
}
