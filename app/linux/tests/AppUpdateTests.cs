using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TouchTypingStudio;

// A transport fixture can only be injected by code in this assembly. The
// production CLI has no host, URL, checksum or verification overrides.
internal static class AppUpdateTests
{
    private static readonly CancellationToken Token = CancellationToken.None;
    private static readonly Func<string, Version, CancellationToken, Task> GoodProbe = (_, _, _) => Task.CompletedTask;
    private static void Check(bool value, string name)
    { if (!value) throw new Exception(name); Console.WriteLine("PASS " + name); }

    private static async Task Rejected(Func<Task> operation, string description)
    {
        try { await operation(); }
        catch (Exception ex) when (ex is UpdateProblem or InvalidDataException or IOException or JsonException)
        { Console.WriteLine("PASS " + description); return; }
        throw new Exception(description);
    }

    private static byte[] Package(bool windows, string version, string extra = null, bool link = false)
    {
        var items = new[] { windows ? $"Nabirashka-{version}.exe" : "touch_typing.py",
            windows ? "engine/TouchTyping.Engine.exe" : "engine/TouchTyping.Engine", "fonts/Roboto.ttf" }.ToList();
        if (extra != null) items.Add(extra);
        using var buffer = new MemoryStream();
        if (windows)
        {
            using var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true);
            foreach (string path in items)
            {
                var entry = zip.CreateEntry(path);
                if (link && path == extra) entry.ExternalAttributes = unchecked((int)0xa1ff0000);
                using var output = entry.Open();
                output.Write(Encoding.ASCII.GetBytes("release-" + version));
            }
        }
        else
        {
            using var gzip = new GZipStream(buffer, CompressionLevel.Fastest, true);
            using var tar = new TarWriter(gzip);
            foreach (var path in items)
            {
                string name = "touch-typing-linux-x64/" + path;
                if (link && path == extra) { tar.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, name) { LinkName = "another" }); continue; }
                using var data = new MemoryStream(Encoding.ASCII.GetBytes("release-" + version));
                var entry = new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = data,
                    Mode = path.Contains("Roboto") ? UnixFileMode.UserRead : UnixFileMode.UserRead | UnixFileMode.UserExecute };
                tar.WriteEntry(entry);
            }
        }
        return buffer.ToArray();
    }

    private sealed class Remote(bool windows, string version) : HttpMessageHandler
    {
        internal readonly string Name = "touch-typing-v" + version + (windows ? "-windows-x64.zip" : "-linux-x64.tar.gz");
        internal byte[] Payload = Package(windows, version);
        internal string DigestOverride, ChecksumOverride, ManifestOverride, ManifestLocation, RedirectHost = "release-assets.githubusercontent.com";
        internal HttpStatusCode ApiStatus = HttpStatusCode.OK;
        internal bool Short, WrongRepository, Prerelease, OmitDigest, InvalidChecksumList;
        private const string Api = "https://api.github.com/repos/" + GithubRelease.Repository + "/releases";
        private const string Web = "https://github.com/" + GithubRelease.Repository + "/releases";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            byte[] sums = Encoding.UTF8.GetBytes((ChecksumOverride ?? GithubRelease.Hash(Payload)) + "  " + Name + "\n" +
                (InvalidChecksumList ? GithubRelease.Hash(Payload) + "  " + Name + "\n" : ""));
            object Asset(string name, byte[] bytes, int id, string overrideHash = null) => new {
                name, id, url = Api + "/assets/" + id, state = "uploaded", size = bytes.Length,
                digest = OmitDigest ? null : "sha256:" + (overrideHash ?? GithubRelease.Hash(bytes)),
                browser_download_url = Web + "/download/v" + version + "/" + name
            };
            HttpResponseMessage Result()
            {
                var uri = req.RequestUri;
                if (uri.AbsoluteUri == Api + "/latest" && ApiStatus != HttpStatusCode.OK)
                    return new(ApiStatus);
                if (uri.AbsoluteUri == Api + "/latest")
                    return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new {
                        id = 4, url = Api + "/4", html_url = (WrongRepository ? Web + "-other" : Web) + "/tag/v" + version,
                        tag_name = "v" + version, draft = false, prerelease = Prerelease,
                        assets = new[] { Asset(Name, Payload, 71, DigestOverride), Asset("SHA256SUMS.txt", sums, 72) }
                    })) };
                if (uri.AbsoluteUri == Web + "/latest/download/update.json")
                    return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri(ManifestLocation ?? Web + "/download/v" + version + "/update.json") }};
                if (uri.Host == "github.com")
                    return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://" + RedirectHost + uri.AbsolutePath) } };
                if (uri.Host == "release-assets.githubusercontent.com" && uri.AbsolutePath.EndsWith("/update.json"))
                {
                    object Row(string name, byte[] bytes) => new { name, size = bytes.Length, sha256 = GithubRelease.Hash(bytes) };
                    string other = "touch-typing-v" + version + (windows ? "-linux-x64.tar.gz" : "-windows-x64.zip");
                    return new(HttpStatusCode.OK) { Content = new StringContent(ManifestOverride ?? JsonSerializer.Serialize(new {
                        repository = GithubRelease.Repository, version, assets = new[] { Row(Name, Payload), Row(other, [1]), Row("SHA256SUMS.txt", sums) }
                    })) };
                }
                if (uri.Host == "release-assets.githubusercontent.com")
                    return new(HttpStatusCode.OK) { Content = new ByteArrayContent(uri.AbsolutePath.EndsWith(Name)
                        ? Short ? Payload[..^1] : Payload : sums) };
                throw new Exception("Request to unexpected origin " + uri.Host);
            }
            return Task.FromResult(Result());
        }
    }

    private static async Task CheckPlatform(string root, bool windows)
    {
        string platform = windows ? "Windows" : "Linux";
        string destination = Path.Combine(root, platform, "updates");
        var remote = new Remote(windows, "2.7.0");
        using var transport = new HttpClient(remote);
        var source = new GithubRelease(transport);
        var updater = new UpdateInstallation(destination, windows, source);
        var current = new Version(2, 6, 0);
        void Discard(object _) { }
        await AppUpdate.Execute(["resolve", "2.6.0"], updater, value =>
            Check(JsonSerializer.Serialize(value).Contains("current") && !Directory.Exists(destination), platform + " first run is offline"), Token);
        await AppUpdate.Execute(["check", "2.6.0"], updater, value =>
            Check(JsonSerializer.Serialize(value).Contains("available"), platform + " discovers newer stable release"), Token);
        await Rejected(() => AppUpdate.Execute(["download", "2.7.0", "2.6.0"], updater, Discard, Token), "reject downgrade");
        await Rejected(() => AppUpdate.Execute(["download", "2.6.0", "2.8.0"], updater, Discard, Token), "reject target changed since check");
        remote.Prerelease = true; await Rejected(() => updater.Latest(Token), "reject prerelease"); remote.Prerelease = false;
        remote.WrongRepository = true; await Rejected(() => updater.Latest(Token), "reject foreign release"); remote.WrongRepository = false;
        remote.RedirectHost = "example.invalid";
        await Rejected(async () => await source.ExpectedHash(await updater.Latest(Token), Token), "reject foreign asset redirect");
        remote.RedirectHost = "release-assets.githubusercontent.com";
        remote.DigestOverride = new string('b', 64);
        await Rejected(async () => await source.ExpectedHash(await updater.Latest(Token), Token), "reject conflicting published hashes");
        remote.DigestOverride = null; remote.OmitDigest = true;
        remote.InvalidChecksumList = true;
        await Rejected(async () => await source.ExpectedHash(await updater.Latest(Token), Token), "reject ambiguous checksum");
        remote.InvalidChecksumList = false;
        foreach (var unavailable in new[] { HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable })
        {
            remote.ApiStatus = unavailable;
            Check((await updater.Latest(Token)).Version == new Version(2, 7, 0), "official manifest handles HTTP " + (int)unavailable);
        }
        remote.ApiStatus = HttpStatusCode.Forbidden;
        remote.ManifestLocation = "https://github.com/example/other/releases/download/v2.7.0/update.json";
        await Rejected(() => updater.Latest(Token), "latest pointer cannot redirect to another repository");
        remote.ManifestLocation = "https://release-assets.githubusercontent.com/update.json";
        await Rejected(() => updater.Latest(Token), "cannot bypass the versioned official tag");
        remote.ManifestLocation = null; remote.ManifestOverride = "{";
        await Rejected(() => updater.Latest(Token), "corrupted fallback manifest");
        remote.ManifestOverride = JsonSerializer.Serialize(new { repository = "other/repo", version = "2.7.0", assets = Array.Empty<object>() });
        await Rejected(() => updater.Latest(Token), "reject foreign fallback identity");
        remote.ManifestOverride = JsonSerializer.Serialize(new { repository = GithubRelease.Repository, version = "2.8.0", assets = Array.Empty<object>() });
        await Rejected(() => updater.Latest(Token), "manifest version must match latest tag redirect");
        remote.ManifestOverride = null;
        var latest = await updater.Latest(Token);
        var seen = new List<string>();
        var ready = await updater.Install(latest, value => seen.Add(JsonSerializer.SerializeToElement(value).GetProperty("state").GetString()), Token, GoodProbe);
        Check(seen.Distinct().SequenceEqual(new[] { "downloading", "verifying", "installing" }) &&
            File.Exists(ready.Entry) && Path.IsPathFullyQualified(ready.Entry), platform + " installs checksum-verified bundle through the HTTP 403 fallback");
        Check(updater.Resolve(current) == ready && updater.Resolve(latest.Version) == null, "strictly newer offline entry");
        var reuse = await updater.Install(latest, Discard, Token, (_, _, _) => throw new Exception("unexpected reinstallation"));
        Check(reuse == ready && Directory.GetDirectories(Path.Combine(destination, "versions")).Length == 1, "same verified install is reused");

        string payload = Path.GetDirectoryName(ready.Entry);
        string font = Path.Combine(payload, "fonts", "Roboto.ttf");
        File.WriteAllText(font, "bad file");
        await Rejected(() => Task.FromResult(updater.Resolve(current)), "offline rejects corrupted non-entry file");
        var repaired = await updater.Install(latest, Discard, Token, GoodProbe);
        Check(repaired != ready && File.Exists(ready.Entry) && updater.Resolve(current) == repaired, "repair preserves previously running files");
        File.Delete(Path.Combine(Path.GetDirectoryName(repaired.Entry), "fonts", "Roboto.ttf"));
        await Rejected(() => Task.FromResult(updater.Resolve(current)), "offline rejects incomplete install");
        repaired = await updater.Install(latest, Discard, Token, GoodProbe);
        var nextRemote = new Remote(windows, "2.8.0");
        using var nextHttp = new HttpClient(nextRemote);
        var next = new UpdateInstallation(destination, windows, new GithubRelease(nextHttp));
        async Task TryInstall() => await next.Install(await next.Latest(Token), Discard, Token, GoodProbe);
        nextRemote.Short = true; await Rejected(TryInstall, "interrupted download"); nextRemote.Short = false;
        nextRemote.OmitDigest = true; nextRemote.ChecksumOverride = new string('c', 64);
        await Rejected(TryInstall, "reject bytes that disagree with checksum"); nextRemote.ChecksumOverride = null;
        nextRemote.Payload = Package(windows, "2.8.0", "../not-an-installed-file");
        await Rejected(TryInstall, "reject archive traversal");
        nextRemote.Payload = Package(windows, "2.8.0", "test-link", true);
        await Rejected(TryInstall, "reject archived links");
        nextRemote.Payload = Package(windows, "2.8.0");
        var newer = await next.Latest(Token);
        await Rejected(() => next.Install(newer, Discard, Token, (_, _, _) => throw new UpdateProblem("Проба не пройдена.")),
            "reject failed executable probe");
        Check(next.Resolve(current) == repaired, "failed updates preserve old pointer");

        string Stage(bool expired)
        {
            string dir = Directory.CreateDirectory(Path.Combine(destination, ".stage-" + Guid.NewGuid().ToString("N"))).FullName;
            File.WriteAllText(Path.Combine(dir, ".nabirashka-stage"), "");
            if (expired) Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddDays(-2));
            return dir;
        }
        string orphan = Stage(true), fresh = Stage(false), active = Stage(true);
        using var liveLease = new FileStream(Path.Combine(active, ".nabirashka-stage"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int probes = 0;
        Task ConcurrentProbe(string _, Version v, CancellationToken ct)
        {
            if (Interlocked.Increment(ref probes) == 2) both.TrySetResult();
            return both.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        }
        var winners = await Task.WhenAll(next.Install(newer, Discard, Token, ConcurrentProbe), next.Install(newer, Discard, Token, ConcurrentProbe));
        Check(winners[0] == winners[1] && next.Resolve(current) == winners[0] &&
            Directory.GetDirectories(Path.Combine(destination, "versions")).Length == 4, "concurrent clients publish one version");
        Check(!Directory.Exists(orphan) && Directory.Exists(fresh) && Directory.Exists(active), "cleanup distinguishes abandoned and active stages");
        await Rejected(() => updater.Install(latest, Discard, Token, GoodProbe), "stored version prevents downgrade");

        string pointerFile = Path.Combine(destination, "current.json");
        File.WriteAllText(pointerFile, "{");
        await Rejected(() => Task.FromResult(next.Resolve(current)), "offline refuses a broken pointer");
        nextRemote.Short = true;
        await Rejected(TryInstall, "interrupted repair preserves broken pointer and previous files");
        Check(File.ReadAllText(pointerFile) == "{" && File.Exists(winners[0].Entry), "failed repair never publishes an unchecked target");
        nextRemote.Short = false;
        await TryInstall();
        Check(next.Resolve(current).Version == newer.Version && File.Exists(winners[0].Entry), "download repairs the ordinary malformed pointer");
        File.WriteAllText(pointerFile, JsonSerializer.Serialize(new { version = "9.0.0", build = "invalid", integrity = "invalid" }));
        await Rejected(TryInstall, "a known newer version in a damaged pointer prevents downgrade");
        File.Delete(pointerFile);
        var outside = Path.Combine(root, "unrelated-" + platform);
        File.WriteAllText(outside, "{");
        try { File.CreateSymbolicLink(pointerFile, outside); }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows()) { return; }
        catch (IOException) when (OperatingSystem.IsWindows()) { return; }
        await Rejected(TryInstall, "never repair a symlinked pointer");
        Check(File.ReadAllText(outside) == "{", "unrelated symlink target is left intact");
    }

    private static async Task VerifyBaselineEngine(string archive, string version, string entry, string target,
                                                   string sandbox, bool windows)
    {
        string folder = Directory.CreateDirectory(Path.Combine(sandbox, "baseline-" + version)).FullName;
        UpdateArchive.Extract(archive, folder, windows, Token);
        string executable = Path.Combine(folder, "engine", windows ? "TouchTyping.Engine.exe" : "TouchTyping.Engine");
        var start = new ProcessStartInfo(executable) {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (string arg in new[] { "--app-update", "resolve", version })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var error = process.StandardError.ReadToEndAsync(deadline.Token);
        try { await process.WaitForExitAsync(deadline.Token); }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                await process.WaitForExitAsync();
            }
        }
        if (process.ExitCode != 0) throw new Exception("Released engine " + version + " failed: " + await error + await output);
        using var response = JsonDocument.Parse(await output);
        var result = response.RootElement;
        Check(result.GetProperty("state").GetString() == "ready" &&
              result.GetProperty("version").GetString() == target && result.GetProperty("entry").GetString() == entry,
            "released " + version + " executable resolves the new installed archive");
        // Release each ~100 MB extraction before unpacking the next baseline.
        // On any failure Main removes the entire isolated sandbox in finally.
        Directory.Delete(folder, true);
    }

    private static string[] UpdateHistory(Version target)
    {
        // 2.7.2 did not ship with its own notes. Keep the compatibility check.
        string history = typeof(AppUpdateTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "UpdateHistory").Value;
        return history.Split(',').Append("v2.7.2")
            .Where(item => item.StartsWith('v') && AppUpdate.TryVersionNumber(item[1..], out var prior) &&
                prior >= new Version(2, 6, 0) && prior < target)
            .Select(item => item[1..]).Distinct().OrderBy(AppUpdate.VersionNumber).ToArray();
    }

    private static async Task VerifyPackage(string archive, string number, string sandbox, string[] baselines)
    {
        Version version = AppUpdate.VersionNumber(number);
        string[] installedVersions = UpdateHistory(version);
        Check(installedVersions.Length > 0 && installedVersions[0] == "2.6.0", "previous releases start at 2.6.0");
        string previous = installedVersions[0];
        bool windows = OperatingSystem.IsWindows();
        var remote = new Remote(windows, number) { Payload = File.ReadAllBytes(archive) };
        if (Path.GetFileName(archive) != remote.Name)
            throw new Exception("Ожидался файл текущей платформы " + remote.Name);
        using var client = new HttpClient(remote);
        string data = Directory.CreateDirectory(Path.Combine(sandbox, "user-data")).FullName;
        string originalLocal = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string originalProfile = Path.Combine(originalLocal, "TouchTypingStudio", "progress.xml");
        DateTime? LastWrite(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null;
        var before = LastWrite(originalProfile);
        Environment.SetEnvironmentVariable(windows ? "LOCALAPPDATA" : "XDG_DATA_HOME", data);
        if (!windows)
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(sandbox, "user-config"));
            Environment.SetEnvironmentVariable("XDG_CACHE_HOME", Path.Combine(sandbox, "user-cache"));
        }
        string profile = Path.Combine(Directory.CreateDirectory(Path.Combine(data, "TouchTypingStudio")).FullName, "progress.xml");
        File.WriteAllText(profile, "<StudioProfile />");
        var updater = new UpdateInstallation(Path.Combine(data, windows ? "Nabirashka" : "nabirashka", "updates"), windows, new GithubRelease(client));
        var events = new List<JsonElement>();
        void Record(object value) => events.Add(JsonSerializer.SerializeToElement(value));
        string State(JsonElement e) => e.GetProperty("state").GetString();
        foreach (string installed in installedVersions)
        {
            await AppUpdate.Execute(["check", installed], updater, Record, Token);
            Check(State(events.Single()) == "available" && events[0].GetProperty("version").GetString() == number,
                "packaged release is discoverable from " + installed);
            events.Clear();
        }
        await AppUpdate.Execute(["download", previous, number], updater, Record, Token);
        Check(events.Select(State).Distinct().SequenceEqual(new[] { "downloading", "verifying", "installing", "ready" }),
            "actual packaged update reaches ready after both native probes");
        var finalBytes = events.Last(e => State(e) == "downloading");
        Check(finalBytes.GetProperty("received").GetInt64() == new FileInfo(archive).Length &&
              finalBytes.GetProperty("total").GetInt64() == new FileInfo(archive).Length, "entire published package was received");
        string entry = events[^1].GetProperty("entry").GetString();
        Check(File.Exists(entry) && Path.GetRelativePath(data, entry).Split(Path.DirectorySeparatorChar)[0] != "..",
            "installed native entry belongs to the isolated user");
        foreach (string installed in installedVersions)
        {
            await AppUpdate.Execute(["resolve", installed], updater, Record, Token);
            Check(State(events[^1]) == "ready" && events[^1].GetProperty("entry").GetString() == entry &&
                events[^1].GetProperty("version").GetString() == number, "offline restart from " + installed + " resolves the verified entry");
        }
        string suffix = windows ? "-windows-x64.zip" : "-linux-x64.tar.gz";
        foreach (string baseline in baselines)
        {
            string prior = installedVersions.SingleOrDefault(item => Path.GetFileName(baseline) == "touch-typing-v" + item + suffix);
            if (prior == null) throw new ArgumentException("Expected an archive for a supported older release: " + baseline);
            await VerifyBaselineEngine(baseline, prior, entry, number, sandbox, windows);
        }
        await AppUpdate.Execute(["resolve", number], updater, Record, Token);
        Check(State(events[^1]) == "current", "updated executable cannot redirect to itself");
        Check(File.ReadAllText(profile) == "<StudioProfile />" && LastWrite(originalProfile) == before,
            "update and headless probes preserve the training profile");
    }

    // Used only by isolated desktop installation tests. The release bytes and
    // their checks go through the normal updater. The network is a fixture.
    private static async Task StageUpgrade(string archive, string previous, string number, string root)
    {
        bool windows = OperatingSystem.IsWindows();
        if (!Path.IsPathFullyQualified(root) || Path.Exists(root) ||
            AppUpdate.VersionNumber(previous) >= AppUpdate.VersionNumber(number))
            throw new ArgumentException("Expected a fresh test directory and a newer release.");
        var remote = new Remote(windows, number) { Payload = File.ReadAllBytes(archive) };
        Check(Path.GetFileName(archive) == remote.Name, "upgrade fixture uses the selected package");
        using var client = new HttpClient(remote);
        var updater = new UpdateInstallation(root, windows, new GithubRelease(client));
        JsonElement last = default;
        await AppUpdate.Execute(["download", previous, number], updater,
            value => last = JsonSerializer.SerializeToElement(value), Token);
        Check(last.GetProperty("state").GetString() == "ready", "native test upgrade reached ready");
        Console.WriteLine(last.GetProperty("entry").GetString());
    }

    private static async Task Main(string[] args)
    {
        var sandbox = Directory.CreateTempSubdirectory("nabirashka-update-test-");
        try
        {
            if (args is ["--verify-package", var archive, var version, .. var baselines])
                await VerifyPackage(archive, version, sandbox.FullName, baselines);
            else if (args is ["--stage-linux-upgrade" or "--stage-native-upgrade", var package, var previous, var number, var root])
                await StageUpgrade(package, previous, number, root);
            else if (args.Length == 0)
            {
                var history = UpdateHistory(new Version(2, 8, 14));
                Check(history.Length == 34 && history[0] == "2.6.0" && history[^1] == "2.8.13" &&
                    history.Contains("2.7.2") && !history.Contains("2.8.14"), "history covers stable versions only, before the target, in numeric order");
                Check(UpdateHistory(new Version(2, 6, 0)).Length == 0, "history excludes versions before in-app updates");
                foreach (bool windows in new[] { false, true }) await CheckPlatform(sandbox.FullName, windows);
            }
            else throw new ArgumentException("Ожидалось --verify-package АРХИВ ВЕРСИЯ [АРХИВЫ ПРЕДЫДУЩИХ ВЕРСИЙ].");
        }
        finally { sandbox.Delete(true); }
    }
}
