using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace Arcanum.Session.Launcher;

/// <summary>How a request for the published builds or for a package ended.</summary>
public enum LauncherUpdateStatus
{
    Done, Cancelled,
    /// <summary>No network, no answer in time, or an answer that is an error.</summary>
    NoAnswer,
    /// <summary>The answer led to an address that is not one of the project's releases.</summary>
    ForeignAddress,
    /// <summary>The list, the <c>build.json</c> or the package is not of its form, size or check sum.</summary>
    Broken,
    NoSpace, CannotWrite,
}

/// <param name="Build">The newest published build; null when there is none or <paramref name="Status"/> is a failure.</param>
/// <param name="Detail">What went wrong, for the log.</param>
public sealed record LauncherUpdateLook(LauncherUpdateStatus Status, LauncherUpdateManifest? Build = null, string? Detail = null);

/// <summary>Where the published builds are asked for. <see cref="GitHub"/> is the only place the game uses; the tests have a local server.</summary>
internal sealed record LauncherUpdateAddresses(Uri Releases, string Downloads, Func<Uri, bool> Allowed)
{
    private const string Repository = "/Simarglok/arcanum-steamwoven";

    public static LauncherUpdateAddresses GitHub { get; } = new(new Uri("https://api.github.com/repos" + Repository + "/releases?per_page=20"),
        "https://github.com" + Repository + "/releases/download/", IsGitHub);

    /// <summary>The list of this repository's releases, a file of one, and the two hosts GitHub hands a release file out from; HTTPS only.</summary>
    internal static bool IsGitHub(Uri address)
        => address is { IsAbsoluteUri: true, IsDefaultPort: true, UserInfo.Length: 0 } && address.Scheme == Uri.UriSchemeHttps && address.Host switch
        {
            "api.github.com" => address.AbsolutePath == "/repos" + Repository + "/releases",
            "github.com" => address.AbsolutePath.StartsWith(Repository + "/releases/download/", StringComparison.Ordinal),
            "release-assets.githubusercontent.com" or "objects.githubusercontent.com" => true,
            _ => false,
        };
}

/// <summary>
/// Asks GitHub for the project's published builds and fetches a package. The requests carry a generic client name and nothing about the player,
/// the device or the running build; no cookies and no login. Every address, each step of a redirect included, must pass
/// <see cref="LauncherUpdateAddresses.Allowed"/>. Failures are typed results, not exceptions. The check sum comes from the same release as the
/// package: it finds a broken download, not a taken account. (ARC-DEV-6399)
/// </summary>
public sealed class LauncherUpdateSource : IDisposable
{
    /// <summary>The page a player opens to fetch a build by hand.</summary>
    public const string Page = "https://github.com/Simarglok/arcanum-steamwoven/releases";
    internal const string ClientName = "launcher";
    private const int MaxListBytes = 4 * 1024 * 1024, MaxRedirects = 5, BufferBytes = 128 * 1024;

    private readonly LauncherUpdateAddresses _addresses;
    private readonly HttpClient _client;
    private readonly TimeSpan _lookLimit, _silence;

    public LauncherUpdateSource() : this(LauncherUpdateAddresses.GitHub) { }

    /// <param name="lookLimit">The whole look may take this long.</param>
    /// <param name="silence">A download that brings nothing for this long is given up.</param>
    internal LauncherUpdateSource(LauncherUpdateAddresses addresses, TimeSpan? lookLimit = null, TimeSpan? silence = null)
    {
        _addresses = addresses;
        _lookLimit = lookLimit ?? TimeSpan.FromSeconds(20);
        _silence = silence ?? TimeSpan.FromSeconds(30);
        // Redirects are followed by hand, so that no foreign address is ever asked.
        _client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(15) })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(ClientName);
    }

    public void Dispose() => _client.Dispose();

    /// <summary>The newest published build: the latest release that carries a <c>build.json</c> (one still being uploaded has none yet).</summary>
    public async Task<LauncherUpdateLook> LookAsync(CancellationToken cancel = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(_lookLimit);
        try
        {
            var list = await ReadAsync(_addresses.Releases, MaxListBytes, limit.Token).ConfigureAwait(false);
            if (NewestTag(list) is not { } tag) return new(LauncherUpdateStatus.Done);
            var text = await ReadAsync(Download(tag, LauncherUpdateManifest.FileName), LauncherUpdateManifest.MaxBytes, limit.Token).ConfigureAwait(false);
            return LauncherUpdateManifest.Parse(text) is { } build && build.Tag == tag
                ? new(LauncherUpdateStatus.Done, build)
                : new(LauncherUpdateStatus.Broken, Detail: "build.json of " + tag);
        }
        catch (Exception error) when (Failure(error, cancel) is { } status) { return new(status, Detail: error.Message); }
    }

    /// <summary>The tag of the latest published release with a <c>build.json</c>; null without one. A list of another form throws <see cref="JsonException"/>.</summary>
    private static string? NewestTag(byte[] list)
    {
        using var document = JsonDocument.Parse(list, new JsonDocumentOptions { MaxDepth = 16 });
        if (document.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("the list of releases is not a list");
        string? newest = null;
        var at = DateTimeOffset.MinValue;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object || release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True
                || !release.TryGetProperty("tag_name", out var name) || name.ValueKind != JsonValueKind.String || !LauncherUpdateManifest.IsTag(name.GetString())
                || !release.TryGetProperty("published_at", out var time) || time.ValueKind != JsonValueKind.String || !time.TryGetDateTimeOffset(out var published)
                || published <= at || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) continue;
            if (!assets.EnumerateArray().Any(asset => asset.ValueKind == JsonValueKind.Object && asset.TryGetProperty("name", out var file)
                    && file.ValueKind == JsonValueKind.String && file.GetString() == LauncherUpdateManifest.FileName)) continue;
            (newest, at) = (name.GetString(), published);
        }
        return newest;
    }

    /// <summary>Fetches <paramref name="package"/> of <paramref name="build"/> to <paramref name="target"/>, which appears only when its size and SHA-256
    /// are right. A right file that is there already is used again. <paramref name="progress"/> gets the bytes so far, from the reading thread.</summary>
    public async Task<(LauncherUpdateStatus Status, string? Detail)> DownloadAsync(LauncherUpdateManifest build, LauncherUpdatePackageInfo package, string target,
        Action<long>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrEmpty(target);
        var part = target + ".part";
        var writing = false;
        try
        {
            if (File.Exists(target))
            {
                if (Matches(target, package, cancel)) return (LauncherUpdateStatus.Done, null);
                File.Delete(target);
            }
            using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            silence.CancelAfter(_silence);
            using var answer = await OpenAsync(Download(build.Tag, package.File), silence.Token).ConfigureAwait(false);
            if (answer.Content.Headers.ContentLength is { } length && length != package.Bytes) return (LauncherUpdateStatus.Broken, $"size {length}, expected {package.Bytes}");
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var source = await answer.Content.ReadAsStreamAsync(silence.Token).ConfigureAwait(false);
            writing = true;
            long done = 0;
            await using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                writing = false;
                var buffer = new byte[BufferBytes];
                while (true)
                {
                    silence.CancelAfter(_silence);
                    var read = await source.ReadAsync(buffer, silence.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    done += read;
                    if (done > package.Bytes) return (LauncherUpdateStatus.Broken, $"more than {package.Bytes} bytes");
                    sum.AppendData(buffer, 0, read);
                    writing = true;
                    await file.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    writing = false;
                    progress?.Invoke(done);
                }
                writing = true;
            }
            if (done != package.Bytes) return (LauncherUpdateStatus.Broken, $"size {done}, expected {package.Bytes}");
            if (Convert.ToHexStringLower(sum.GetHashAndReset()) != package.Sha256) return (LauncherUpdateStatus.Broken, "SHA-256");
            File.Move(part, target);
            return (LauncherUpdateStatus.Done, null);
        }
        catch (Exception error) when (writing && error is IOException) { return (LauncherUpdateStatus.CannotWrite, error.Message); }
        catch (Exception error) when (Failure(error, cancel) is { } status) { return (status, error.Message); }
        finally
        {
            try { File.Delete(part); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Whether the file has the package's size and SHA-256.</summary>
    internal static bool Matches(string path, LauncherUpdatePackageInfo package, CancellationToken cancel = default)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Matches(file, package, cancel);
    }

    /// <summary>The same for an open file, which then stands at its start again.</summary>
    internal static bool Matches(FileStream file, LauncherUpdatePackageInfo package, CancellationToken cancel = default)
    {
        if (file.Length != package.Bytes) return false;
        using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferBytes];
        for (int read; (read = file.Read(buffer)) > 0;)
        {
            cancel.ThrowIfCancellationRequested();
            sum.AppendData(buffer, 0, read);
        }
        file.Position = 0;
        return Convert.ToHexStringLower(sum.GetHashAndReset()) == package.Sha256;
    }

    private Uri Download(string tag, string file) => new(_addresses.Downloads + tag + "/" + file);

    private async Task<byte[]> ReadAsync(Uri address, int most, CancellationToken cancel)
    {
        using var answer = await OpenAsync(address, cancel).ConfigureAwait(false);
        await using var source = await answer.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        using var text = new MemoryStream();
        var buffer = new byte[16 * 1024];
        for (int read; (read = await source.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0;)
        {
            if (text.Length + read > most) throw new JsonException($"an answer of more than {most} bytes");
            text.Write(buffer, 0, read);
        }
        return text.ToArray();
    }

    /// <summary>The successful answer of <paramref name="address"/>, its redirects followed one by one through the allowed addresses only.</summary>
    private async Task<HttpResponseMessage> OpenAsync(Uri address, CancellationToken cancel)
    {
        for (var step = 0; step <= MaxRedirects; step++)
        {
            if (!_addresses.Allowed(address)) throw new ForeignAddressException(address);
            var answer = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (answer.StatusCode == HttpStatusCode.OK) return answer;
            using (answer)
            {
                if ((int)answer.StatusCode is not (301 or 302 or 303 or 307 or 308) || answer.Headers.Location is not { } next)
                    throw new HttpRequestException($"answer {(int)answer.StatusCode} from {address.Host}");
                address = next.IsAbsoluteUri ? next : new Uri(address, next);
            }
        }
        throw new HttpRequestException("too many redirects");
    }

    private sealed class ForeignAddressException(Uri address) : Exception("address refused: " + address.Scheme + "://" + address.Host);

    /// <summary>The status of a failure this class answers for; null for one that is a fault of the program.</summary>
    private static LauncherUpdateStatus? Failure(Exception error, CancellationToken cancel) => error switch
    {
        OperationCanceledException => cancel.IsCancellationRequested ? LauncherUpdateStatus.Cancelled : LauncherUpdateStatus.NoAnswer,
        ForeignAddressException => LauncherUpdateStatus.ForeignAddress,
        JsonException or UriFormatException => LauncherUpdateStatus.Broken,
        UnauthorizedAccessException => LauncherUpdateStatus.CannotWrite,
        HttpRequestException or IOException => LauncherUpdateStatus.NoAnswer,
        _ => null,
    };
}
