using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerScriptSounds.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-SCRIPT-040 native smoke (any map with dialog scripts loaded): the viewer's player for script sounds plays a
    /// play sound effect without a position and a play sound on the PC on its tile (under the view-centre listener). It does not
    /// run a script: no dialog run the viewer makes reaches a sound action yet.</summary>
    private async Task RunAreaScriptSoundSmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-SCRIPT-040 script sound smoke: FAIL " + why); throw new InvalidOperationException("ARC-SCRIPT-040 script sound smoke: " + why); }
        if (_conversationHost?.Scripts is not { } scripts) { GD.Print("ARC-SCRIPT-040 native-smoke script sounds NONE (no script host)"); return; }
        Require(_audio is not null && ActorCell() is not null, "no backend or actor");
        await FreeVoicesAsync(2);
        var played = _scriptSoundsPlayed;
        PlayScriptSound(new(ScrSoundKind.Effect, InterfaceSoundIds[0]), target => PositionInDialog(scripts, target));
        Require(_scriptSoundsPlayed == played + 1, "play sound: " + _cueNotice);
        PlayScriptSound(new(ScrSoundKind.OnObject, 2904, 0, scripts.Pc), target => PositionInDialog(scripts, target));
        Require(_scriptSoundsPlayed == played + 2 && _soundListener is not null, "play sound on the PC: " + _cueNotice);
        // ARC-UI-045: the level the positional rules give the PC's tile from the sound listener (the last view-centre tile,
        // which need not be the PC's: a camera held at a map edge puts it elsewhere). With the listener on the PC it is the
        // full level of its size, centred.
        var pc = ActorCell()!.Value;
        var at = PositionalSoundRules.Point(pc.X, pc.Y);
        var profile = Positional(AreaSoundCatalog()!.Positional);
        var level = PositionalSoundRules.Level(at, _soundListener!.Value, profile, PositionalSize.Large);
        Require(_soundListener != at || (level.Volume == profile.Large.VolumePercent * 127 / 100 && level.Balance == 64), $"the PC under the listener at full level: {level.Volume}/{level.Balance}");
        Require(_cueNotice!.EndsWith($"volume {level.Volume} balance {level.Balance}", StringComparison.Ordinal),
            $"play sound on the PC at its level {level.Volume}/{level.Balance}: " + _cueNotice);
        GD.Print($"ARC-SCRIPT-040 native-smoke script sounds PASS effect={InterfaceSoundIds[0]} onPc=2904 ({_cueNotice})");
    }
}
