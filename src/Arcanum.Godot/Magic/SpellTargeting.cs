using Arcanum.Session;

namespace Arcanum.TerrainViewer;

/// <summary>The open targeting cursor of a spell: the spell, its record and the cursor's mask (the Alt keys change it), and the item that is the cast's source (null for the hero's own spell).</summary>
internal sealed class SpellTargeting(int spell, SessionSpellRecord record, ulong mask, string? item = null)
{
    public int Spell { get; } = spell;
    public SessionSpellRecord Record { get; } = record;
    public ulong Mask { get; set; } = mask;
    public string? Item { get; } = item;
}
