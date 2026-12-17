using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-302 (MT13, GT145–GT153, D8): the holds a spell's ObjFlag component writes. The rules are the shared AreaSpellHolds (ARC-DEV-4766); here are the viewer's hosts and the smoke's count.
public partial class TerrainViewerApp
{
    // The hold starts the smoke counts: the critter and how many runs it ended.
    private readonly List<(string Critter, int Ended)> _holdStartsForSelfTest = [];
    private readonly AreaSpellHolds _spellHolds = new();

    /// <summary>A cast host log entry of a hold's start: the critter's walk runs end (the hero's through the hero runs host, an NPC's through the AI host).</summary>
    private void TakeHoldEvent(SpellCastEvent entry)
    {
        if (_spellHolds.Take(entry, _areaSession, () => HeroRunsHost()?.InterruptForHold() ?? 0, npc => _aiHost?.InterruptForHold(npc) ?? 0) is not { } started) return;
        _holdStartsForSelfTest.Add(started);
        if (_holdStartsForSelfTest.Count > 16) _holdStartsForSelfTest.RemoveAt(0);
        GD.Print($"ARC-DEV-302 hold-start run={entry.Run} critter={started.Critter} flag=0x{entry.Value:X} ended={started.Ended}");
    }

    /// <summary>ARC-DEV-302: the hero's holds now.</summary>
    private protected (bool Entangled, bool Stoned, bool Paralysed) HeroHolds() => AreaSpellHolds.Hero(_areaSession);

    /// <summary>ARC-DEV-302 (GT148, D8): the hero's step start is refused.</summary>
    private protected bool HeroStepsHeld() => AreaSpellHolds.HeroStepsHeld(_areaSession);
}
