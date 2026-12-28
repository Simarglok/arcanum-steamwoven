using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Arcanum.Session.Launcher;

/// <summary>
/// The player's HD font for the places of the interface: the number of the original's font to the stored name of a variant (<c>AreaHdFontPlaces</c> of the presentation knows both).
/// Only choices are held, so a place that is not named here follows its default, also when a later build has another one. A name this build does not know is kept and draws the default. (ARC-UI-6554)
/// </summary>
public sealed class LauncherPlaceFonts : IEquatable<LauncherPlaceFonts>
{
    public const int MaxPlaces = 32, MaxNameLength = 40, MaxArt = 9999;

    /// <summary>No choice: every place is drawn by its default.</summary>
    public static LauncherPlaceFonts Standard { get; } = new(ImmutableSortedDictionary<int, string>.Empty);

    private readonly ImmutableSortedDictionary<int, string> _chosen;

    private LauncherPlaceFonts(ImmutableSortedDictionary<int, string> chosen) => _chosen = chosen;

    public bool IsStandard => _chosen.IsEmpty;

    public IReadOnlyDictionary<int, string> Chosen => _chosen;

    /// <summary>These choices with <paramref name="variant"/> for one place, or with its default (null). A number or a name that cannot be stored throws.</summary>
    public LauncherPlaceFonts With(int art, string? variant)
    {
        if (variant is null) return new(_chosen.Remove(art));
        if (!Storable(art, variant)) throw new ArgumentException("The font choice cannot be stored.", nameof(variant));
        var next = _chosen.SetItem(art, variant);
        return next.Count <= MaxPlaces ? new(next) : throw new ArgumentException("Too many font choices.", nameof(art));
    }

    private static bool Storable(int art, string variant) =>
        art is > 0 and <= MaxArt && variant.Length is > 0 and <= MaxNameLength && variant.All(letter => char.IsAsciiLetterLower(letter) || char.IsAsciiDigit(letter) || letter == '-');

    /// <summary>The choices of a stored object (<c>{"27":"codex"}</c>) and whether all of it could be read; what could not is left out.</summary>
    internal static (LauncherPlaceFonts Fonts, bool Whole) Read(JsonNode? node)
    {
        if (node is not JsonObject stored) return (Standard, false);
        var (chosen, whole) = (ImmutableSortedDictionary.CreateBuilder<int, string>(), true);
        foreach (var (key, value) in stored)
        {
            if (chosen.Count < MaxPlaces && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var art) && value is JsonValue text && text.GetValueKind() == JsonValueKind.String
                && text.GetValue<string>() is var variant && Storable(art, variant) && chosen.TryAdd(art, variant)) continue;
            whole = false;
        }
        return (chosen.Count == 0 ? Standard : new(chosen.ToImmutable()), whole);
    }

    internal JsonObject ToJson() => new(_chosen.Select(pair => KeyValuePair.Create(pair.Key.ToString(CultureInfo.InvariantCulture), (JsonNode?)pair.Value)));

    public bool Equals(LauncherPlaceFonts? other) => other is not null && _chosen.SequenceEqual(other._chosen);
    public override bool Equals(object? obj) => Equals(obj as LauncherPlaceFonts);
    public override int GetHashCode() => _chosen.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value));

    /// <summary>The choices (<c>27 codex, 171 halant-semibold</c>), or <c>standard</c>.</summary>
    public override string ToString() => IsStandard ? "standard" : string.Join(", ", _chosen.Select(pair => $"{pair.Key} {pair.Value}"));
}
