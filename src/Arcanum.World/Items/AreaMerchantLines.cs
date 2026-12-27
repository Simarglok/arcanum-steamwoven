namespace Arcanum.World;

/// <summary>What the barter window asks of its merchant's voice: a line of the merchant's generated files, read at each call and never stored.</summary>
/// <param name="Range">A random plain NPC line of a range (first, last) with its <c>%d</c>s as they are, the merchant's own override line first; null when none can be read.</param>
/// <param name="Class">A line of a group by the merchant's social class (0x418480); null when none can be read.</param>
/// <param name="CanSpeak">The can-speak test 0x4AD800 toward the hero: a merchant that fails it says nothing.</param>
public sealed record AreaMerchantLines(Func<int, int, string?> Range, Func<int, string?> Class, Func<bool> CanSpeak);
