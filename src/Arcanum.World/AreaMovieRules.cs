namespace Arcanum.World;

/// <summary>ARC-RENDER-1170: when movies play.</summary>
public static class AreaMovieRules
{
    public const string NotGameBuildRefusal = "movies play in the game build only";

    /// <summary>Movies play only in the game build (a packaged build, not an automated run) and where a check turns them on: they last seconds
    /// to minutes, wait for a key, and the source viewer and the smokes start games for other checks (owner 2026-11-12, ARC-RENDER-1242).</summary>
    public static bool Enabled(bool turnedOnByCheck, bool automatedRun, bool packaged) => turnedOnByCheck || (!automatedRun && packaged);

    /// <summary>Why movies cannot play (null: they can): not the game build, no decoder program, or no movie table in the shown module.
    /// The decoder and the table are asked only when reached (the table loads on its first question).</summary>
    public static string? Refusal(bool enabled, Func<bool> decoderMissing, string decoderVariable, Func<AreaMovieTable> table)
    {
        ArgumentNullException.ThrowIfNull(decoderMissing);
        ArgumentNullException.ThrowIfNull(table);
        if (!enabled) return NotGameBuildRefusal;
        if (decoderMissing()) return $"movies need ffmpeg (unpack or copy the game again, install it or set {decoderVariable})";
        var read = table();
        return read.Loaded ? null : "the movie table is not read: " + read.Detail;
    }

    /// <summary>Whether a queue is not started (the caller goes on at once). ARC-UI-3501: a queue of loading pictures alone needs no decoder and no movie table.</summary>
    public static bool Refuses(bool alreadyPlaying, bool enabled, bool anyFilm, Func<string?> refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        return alreadyPlaying || !enabled || (anyFilm && refusal() is not null);
    }
}
