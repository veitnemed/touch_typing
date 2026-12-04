using System;
using System.Buffers;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TouchTypingStudio;

internal sealed record ReleaseAsset(string Name, Uri Url, long Size, string Digest);
internal sealed record StableRelease(Version Version, ReleaseAsset Package, ReleaseAsset Checksums);

internal sealed class GithubRelease(HttpClient client)
{
    internal const string Repository = "veitnemed/touch_typing";
    private const string Api = "https://api.github.com/repos/" + Repository + "/releases";
    private const string Web = "https://github.com/" + Repository + "/releases";
    private const int MetadataLimit = 1024 * 1024, ChecksumLimit = 64 * 1024;
    private const int PackageLimit = 256 * 1024 * 1024;
    internal static bool IsHash(string text) => text?.Length == 64 && text.All(char.IsAsciiHexDigit);
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static UpdateProblem BadRelease() => new("GitHub вернул неполные или неподходящие сведения об официальном выпуске.");

    internal async Task<StableRelease> Latest(bool windows, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await Request(new Uri(Api + "/latest"), asset: false, limit.Token);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests ||
            (int)response.StatusCode is >= 500 and <= 599)
            return await ManifestRelease(windows, limit.Token);
        if (response.StatusCode != HttpStatusCode.OK) throw HttpProblem(response.StatusCode);
        using var body = new MemoryStream();
        await Copy(response, body, null, MetadataLimit, null, limit.Token);
        using var doc = JsonDocument.Parse(body.ToArray());
        var root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString();
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean() ||
            tag?.StartsWith("v", StringComparison.Ordinal) != true) throw BadRelease();
        Version version = AppUpdate.VersionNumber(tag[1..]);
        long id = root.GetProperty("id").GetInt64();
        if (id <= 0 || root.GetProperty("url").GetString() != Api + "/" + id ||
            root.GetProperty("html_url").GetString() != Web + "/tag/" + tag) throw BadRelease();
        string file = "touch-typing-" + tag + (windows ? "-windows-x64.zip" : "-linux-x64.tar.gz");
        ReleaseAsset Find(string name, long maxSize)
        {
            var matches = root.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("name").GetString() == name).ToArray();
            if (matches.Length != 1) throw BadRelease();
            var asset = matches[0];
            long size = asset.GetProperty("size").GetInt64(), assetId = asset.GetProperty("id").GetInt64();
            string url = asset.GetProperty("browser_download_url").GetString();
            if (assetId <= 0 || asset.GetProperty("url").GetString() != Api + "/assets/" + assetId ||
                asset.GetProperty("state").GetString() != "uploaded" || size <= 0 || size > maxSize ||
                url != Web + "/download/" + tag + "/" + name) throw BadRelease();
            string digest = asset.TryGetProperty("digest", out var value) ? value.GetString() : null;
            if (digest != null && (!digest.StartsWith("sha256:", StringComparison.Ordinal) || !IsHash(digest[7..]))) throw BadRelease();
            return new(name, new Uri(url), size, digest?[7..].ToLowerInvariant());
        }
        return new(version, Find(file, PackageLimit), Find("SHA256SUMS.txt", ChecksumLimit));
    }

    private static bool Redirect(HttpStatusCode code) => code is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or
        HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static UpdateProblem HttpProblem(HttpStatusCode status) => new(status is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests
        ? "GitHub временно ограничил запросы. Попробуйте позже."
        : "Не удалось получить официальный выпуск с GitHub (HTTP " + (int)status + ").");

    private async Task<HttpResponseMessage> Request(Uri url, bool asset, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Nabirashka-updater/1.0");
        request.Headers.CacheControl = new() { NoCache = true };
        request.Headers.Accept.ParseAdd(asset ? "application/octet-stream" : "application/vnd.github+json");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
    }

    private async Task<StableRelease> ManifestRelease(bool windows, CancellationToken token)
    {
        var latest = new Uri(Web + "/latest/download/update.json");
        using var redirect = await Request(latest, true, token);
        if (!Redirect(redirect.StatusCode)) throw HttpProblem(redirect.StatusCode);
        if (redirect.Headers.Location == null || !Uri.TryCreate(latest, redirect.Headers.Location, out var tagged)) throw BadRelease();
        const string prefix = Web + "/download/v", suffix = "/update.json";
        string address = tagged.AbsoluteUri;
        if (!address.StartsWith(prefix, StringComparison.Ordinal) || !address.EndsWith(suffix, StringComparison.Ordinal) ||
            address.Length <= prefix.Length + suffix.Length) throw BadRelease();
        Version version = AppUpdate.VersionNumber(address[prefix.Length..^suffix.Length]);
        using var manifest = await AssetResponse(tagged, token);
        using var body = new MemoryStream();
        await Copy(manifest, body, null, ChecksumLimit, null, token);
        using var doc = JsonDocument.Parse(body.ToArray());
        var root = doc.RootElement;
        if (root.GetProperty("repository").GetString() != Repository || root.GetProperty("version").GetString() != version.ToString()) throw BadRelease();
        var assets = root.GetProperty("assets");
        if (assets.GetArrayLength() != 3) throw BadRelease();
        string tag = "v" + version;
        ReleaseAsset Find(string name, int maximum)
        {
            var rows = assets.EnumerateArray().Where(a => a.GetProperty("name").GetString() == name).ToArray();
            if (rows.Length != 1) throw BadRelease();
            string sha = rows[0].GetProperty("sha256").GetString();
            long size = rows[0].GetProperty("size").GetInt64();
            if (!IsHash(sha) || size <= 0 || size > maximum) throw BadRelease();
            return new(name, new Uri(Web + "/download/" + tag + "/" + name), size, sha.ToLowerInvariant());
        }
        var winPackage = Find("touch-typing-" + tag + "-windows-x64.zip", PackageLimit);
        var linuxPackage = Find("touch-typing-" + tag + "-linux-x64.tar.gz", PackageLimit);
        return new(version, windows ? winPackage : linuxPackage, Find("SHA256SUMS.txt", ChecksumLimit));
    }

    private async Task<HttpResponseMessage> AssetResponse(Uri url, CancellationToken token)
    {
        for (int i = 0; i < 5; i++)
        {
            var response = await Request(url, true, token);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if (Redirect(response.StatusCode))
                {
                    if (response.Headers.Location is not { IsAbsoluteUri: true } next || next.Scheme != "https" ||
                        !next.IsDefaultPort || next.UserInfo.Length != 0 || next.Fragment.Length != 0 ||
                        next.IdnHost is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com"))
                        throw new UpdateProblem("Сервер перенаправил загрузку за пределы хранилища выпусков GitHub.");
                    url = next;
                    continue;
                }
                throw HttpProblem(response.StatusCode);
            }
        }
        throw new UpdateProblem("GitHub вернул слишком много перенаправлений.");
    }

    private static async Task Copy(HttpResponseMessage response, Stream output, long? expected, long maximum,
        Action<long> progress, CancellationToken token)
    {
        long? length = response.Content.Headers.ContentLength;
        if (length > maximum || expected.HasValue && length.HasValue && length != expected)
            throw new UpdateProblem("Размер ответа отличается от указанного в выпуске.");
        using var input = await response.Content.ReadAsStreamAsync(token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            long count = 0;
            while (true)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                int read = await input.ReadAsync(buffer.AsMemory(0, 65536), timeout.Token);
                if (read == 0) break;
                count += read;
                if (count > (expected ?? maximum)) throw BadRelease();
                await output.WriteAsync(buffer.AsMemory(0, read), token);
                progress?.Invoke(count);
            }
            if (expected.HasValue && expected != count || length.HasValue && length != count)
                throw new UpdateProblem("Загрузка прервалась. Получен неполный файл обновления.");
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    internal async Task<string> ExpectedHash(StableRelease release, CancellationToken token)
    {
        using var response = await AssetResponse(release.Checksums.Url, token);
        using var body = new MemoryStream();
        await Copy(response, body, release.Checksums.Size, ChecksumLimit, null, token);
        byte[] bytes = body.ToArray();
        if (release.Checksums.Digest != null && Hash(bytes) != release.Checksums.Digest) throw BadRelease();
        string[] hashes = Encoding.UTF8.GetString(bytes).Split('\n').Select(l => l.TrimEnd('\r'))
            .Where(l => l.Length > 66 && l[64] == ' ' && l[65] is ' ' or '*' && l[66..] == release.Package.Name)
            .Select(l => l[..64].ToLowerInvariant()).ToArray();
        if (hashes.Length != 1 || !IsHash(hashes[0]) || release.Package.Digest != null && release.Package.Digest != hashes[0])
            throw new UpdateProblem("Контрольные суммы выпуска не совпадают или отсутствуют.");
        return hashes[0];
    }

    internal async Task Download(ReleaseAsset asset, Stream output, Action<long> progress, CancellationToken token)
    {
        using var response = await AssetResponse(asset.Url, token);
        await Copy(response, output, asset.Size, PackageLimit, progress, token);
    }
}
