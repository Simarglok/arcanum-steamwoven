using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Traps;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// A part of the stage "script-eye-candy" (ledger TT8, 0x4BCB70): each installed native trap whose entry has a picture goes off on the hero through the cast host, with counters 0, so it hurts nobody. Its entry plays on the hero once,
    /// with the entry's sound, and the victim's entry beside it where the installed list has one; the draw places their parts.
    /// </summary>
    private async Task TrapEyeCandySmokeAsync(GameSessionOwner session, Func<int, Task> frames, Func<string, Task> shot, Action<bool, string> require)
    {
        int[] Playing() => session.QueryGoals().RunsOf(SessionSpellCaster.Hero).Where(r => !r.Done && r.Top.EyeCandy is not null).Select(r => r.Top.EyeCandy!.Entry).Order().ToArray();
        var fired = new List<string>();
        for (var script = TrapRules.FirstNativeScript; script <= TrapRules.LastNativeScript; script++)
        {
            if (TrapRules.NativeRun(script, TrapRules.NonmagicalFlag) is not { Effect: NativeTrapEffect.Attack } run) continue;
            var own = EyeCandyEntryRef.Make(EyeCandyList.Trap, run.TriggererEyeCandy)!.Value;
            if (_spellData?.TrapEyeCandy?.At(run.TriggererEyeCandy) is not { Art: not null } entry) continue;
            _eyeCandyHost?.LoseAll();
            await frames(2);
            _eyeCandyDrawnForSelfTest.Clear();
            var sounds = _eyeCandySoundsForSelfTest.Count;
            await shot($"trap-{script}-before");
            SpellCasterNow()!.ApplyTrapEffect(new("smoke:trap", SessionSpellCaster.Hero, run, 0, 0));
            var victim = EyeCandyEntryRef.Make(EyeCandyList.Trap, run.VictimEyeCandy)!.Value;
            int[] expected = _spellData.TrapEyeCandy.At(run.VictimEyeCandy) is { Art: not null } ? [own, victim] : [own];
            var playing = Playing();
            // frames: some animation frames in, so the picture holds a grown effect
            await frames(10);
            await shot($"trap-{script}");
            require(playing.SequenceEqual(expected), $"trap {script} plays its entries on the hero, each once: {string.Join(",", playing)} against {string.Join(",", expected)}");
            require(expected.All(_eyeCandyDrawnForSelfTest.Contains), $"the draw placed the parts of trap {script}: {string.Join(",", _eyeCandyDrawnForSelfTest)}");
            require(_eyeCandySoundsForSelfTest.Count == sounds + (entry.Sound >= 0 ? 1 : 0), $"the sound {entry.Sound} of trap {script} was asked for once: {_eyeCandySoundsForSelfTest.Count - sounds}");
            fired.Add($"{script}:{expected.Length}");
        }
        require(fired.Count > 0, "the installed list holds a trap with a picture");
        _eyeCandyHost?.LoseAll();
        GD.Print($"{ScriptEyeCandyCode} script-eye-candy traps PASS {string.Join(' ', fired)}");
    }
}
