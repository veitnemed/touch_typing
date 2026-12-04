using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TouchTypingStudio;

internal sealed record InstalledUpdate(Version Version, string Entry);
internal sealed record UpdatePointer(string Version, string Build, string Integrity);

internal sealed class UpdateInstallation(string root, bool windows, GithubRelease github)
{
    internal Task<StableRelease> Latest(CancellationToken token) => github.Latest(windows, token);
    private string PointerFile => Path.Combine(root, "current.json");
    private string Versions => Path.Combine(root, "versions");
    private string EntryName(Version version) => windows ? "Nabirashka-" + version + ".exe" : "touch_typing.py";
    private string EngineName => windows ? "engine/TouchTyping.Engine.exe" : "engine/TouchTyping.Engine";
    private static UpdateProblem Damaged() => new("Сохранённое обновление повреждено. Повторите загрузку из запущенной версии.");
    private static void Plain(string path)
    {
        if (new FileInfo(path).LinkTarget != null || Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw Damaged();
    }
    private void CheckRoots()
    {
        Plain(Path.GetDirectoryName(root));
        Plain(root);
        Plain(Versions);
        Plain(PointerFile);
    }

    private static byte[] ReadSmall(string file, int maximum)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length is 0 || stream.Length > maximum) throw Damaged();
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    // Only the two callers holding the publication lock can request repair.
    // Reading or probing a broken pointer never deletes or rewrites it.
    private UpdatePointer Pointer(Version repairTarget = null)
    {
        CheckRoots();
        if (!File.Exists(PointerFile)) return null;
        byte[] bytes;
        try { bytes = ReadSmall(PointerFile, 2048); }
        catch (UpdateProblem) when (repairTarget != null) { return null; }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(bytes); }
        catch (JsonException) when (repairTarget != null) { return null; }
        using (doc)
        {
            string Field(string name) => doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;
            string number = Field("version"), build = Field("build"), hash = Field("integrity");
            bool known = AppUpdate.TryVersionNumber(number, out var saved);
            if (repairTarget != null && known && saved > repairTarget)
                throw new UpdateProblem("Уже установлена более новая версия программы.");
            if (!known || !Guid.TryParseExact(build, "N", out _) || !GithubRelease.IsHash(hash))
                return repairTarget != null ? null : throw Damaged();
            return new(number, build, hash);
        }
    }

    internal InstalledUpdate Resolve(Version current)
    {
        var pointer = Pointer();
        if (pointer == null || AppUpdate.VersionNumber(pointer.Version) <= current) return null;
        return Verify(pointer, Path.Combine(Versions, pointer.Build));
    }

    private InstalledUpdate Verify(UpdatePointer pointer, string location)
    {
        var version = AppUpdate.VersionNumber(pointer.Version);
        string manifest = Path.Combine(location, "files.json"), bundle = Path.Combine(location, "app");
        Plain(location); Plain(manifest); Plain(bundle);
        byte[] manifestBytes = ReadSmall(manifest, 4 * 1024 * 1024);
        if (GithubRelease.Hash(manifestBytes) != pointer.Integrity) throw Damaged();
        var files = JsonSerializer.Deserialize<List<InstalledFile>>(manifestBytes, AppUpdate.Json);
        if (files == null || files.Count is 0 or > UpdateArchive.FileLimit) throw Damaged();
        var pending = new Dictionary<string, InstalledFile>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            UpdateArchive.ValidateName(file.Path);
            if (!GithubRelease.IsHash(file.Digest) || !pending.TryAdd(file.Path, file)) throw Damaged();
        }
        foreach (string required in new[] { EntryName(version), EngineName })
            if (!pending.TryGetValue(required, out var item) || item.Size <= 0 || !windows && !item.Executable) throw Damaged();
        var dirs = new Stack<string>();
        dirs.Push(bundle);
        while (dirs.TryPop(out string dir))
        {
            foreach (string actual in Directory.EnumerateFileSystemEntries(dir))
            {
                Plain(actual);
                if (Directory.Exists(actual)) { dirs.Push(actual); continue; }
                string rel = Path.GetRelativePath(bundle, actual).Replace(Path.DirectorySeparatorChar, '/');
                if (!pending.Remove(rel, out var file)) throw Damaged();
                using var input = File.OpenRead(actual);
                if (input.Length != file.Size || Convert.ToHexStringLower(SHA256.HashData(input)) != file.Digest) throw Damaged();
                if (!windows && !OperatingSystem.IsWindows() &&
                    File.GetUnixFileMode(actual).HasFlag(UnixFileMode.UserExecute) != file.Executable) throw Damaged();
            }
        }
        if (pending.Count != 0) throw Damaged();
        return new(version, Path.GetFullPath(Path.Combine(bundle, EntryName(version))));
    }

    private static async Task<string> ProbeProcess(string path, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(18));
        var info = new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        info.ArgumentList.Add("--app-update-probe");
        info.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        using var process = Process.Start(info) ?? throw Damaged();
        try
        {
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(output, errors);
            if (process.ExitCode != 0) throw Damaged();
            return (await output).Trim();
        }
        finally
        {
            if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); }
        }
    }

    internal async Task Probe(string folder, Version version, CancellationToken token)
    {
        string entry = Path.Combine(folder, EntryName(version));
        if (await ProbeProcess(Path.Combine(folder, EngineName), token) != version.ToString()) throw Damaged();
        if (windows)
        {
            var identity = FileVersionInfo.GetVersionInfo(entry);
            if (new Version(identity.FileMajorPart, identity.FileMinorPart, identity.FileBuildPart) != version) throw Damaged();
        }
        string output = await ProbeProcess(entry, token);
        if (!windows && output != version.ToString()) throw Damaged();
    }

    private async Task<FileStream> Lock(CancellationToken token)
    {
        string path = Path.Combine(root, "install.lock");
        Plain(path);
        for (int i = 0; i < 80; i++)
        {
            token.ThrowIfCancellationRequested();
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (i < 79) { await Task.Delay(100, token); }
        }
        throw new UpdateProblem("Другая копия программы устанавливает обновление. Попробуйте ещё раз.");
    }

    private const string StageLease = ".nabirashka-stage";
    private static FileStream OpenLease(string scratch, FileMode mode) =>
        new(Path.Combine(scratch, StageLease), mode, FileAccess.ReadWrite, FileShare.None);

    private static void RemoveStage(string scratch)
    {
        try
        {
            // Refuse to traverse an unexpected junction/symlink, even in a stale stage.
            var dirs = new Stack<string>();
            dirs.Push(scratch);
            while (dirs.TryPop(out var dir))
            {
                Plain(dir);
                foreach (string item in Directory.EnumerateFileSystemEntries(dir))
                {
                    Plain(item);
                    if (Directory.Exists(item)) dirs.Push(item);
                }
            }
            Directory.Delete(scratch, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateProblem) { }
    }

    private void CleanStaleStages()
    {
        foreach (var dir in Directory.EnumerateDirectories(root, ".stage-*"))
        {
            string name = Path.GetFileName(dir);
            if (!Guid.TryParseExact(name[7..], "N", out _)) continue;
            try
            {
                if (Directory.GetLastWriteTimeUtc(dir) >= DateTime.UtcNow.AddDays(-1)) continue;
                Plain(dir);
                Plain(Path.Combine(dir, StageLease));
                // A suspended download can outlive the age threshold. A live
                // owner still holds this lease, so only abandoned stages qualify.
                using (OpenLease(dir, FileMode.Open)) { }
                RemoveStage(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateProblem) { }
        }
    }

    private InstalledUpdate Reuse(UpdatePointer candidate, Version requested)
    {
        if (candidate == null) return null;
        Version saved = AppUpdate.VersionNumber(candidate.Version);
        if (saved != requested) return null;
        try { return Verify(candidate, Path.Combine(Versions, candidate.Build)); }
        catch (Exception ex) when (ex is IOException or UpdateProblem or JsonException)
        { return null; } // A verified fresh copy can repair this exact version.
    }

    internal async Task<InstalledUpdate> Install(StableRelease release, Action<object> report, CancellationToken token,
        Func<string, Version, CancellationToken, Task> probe = null)
    {
        CheckRoots();
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Versions);
        string build = Guid.NewGuid().ToString("N");
        string scratch = Path.Combine(root, ".stage-" + build);
        string payload = Path.Combine(scratch, "release"), bundle = Path.Combine(payload, "app");
        string package = Path.Combine(scratch, "package"), temporaryPointer = Path.Combine(scratch, "current.json");
        var version = release.Version;
        CleanStaleStages();
        using (var gate = await Lock(token))
        {
            var installed = Reuse(Pointer(version), version);
            if (installed != null) return installed;
        }
        Directory.CreateDirectory(scratch);
        try
        {
            using var lease = OpenLease(scratch, FileMode.CreateNew);
            Directory.CreateDirectory(bundle);
            long length = release.Package.Size;
            report(new { state = "downloading", received = 0, total = length });
            string expectedHash = await github.ExpectedHash(release, token);
            using (var file = new FileStream(package, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                var timer = Stopwatch.StartNew();
                await github.Download(release.Package, file, count => {
                    if (count != length && timer.ElapsedMilliseconds < 100) return;
                    report(new { state = "downloading", received = count, total = length }); timer.Restart();
                }, token);
                report(new { state = "verifying" });
                file.Position = 0;
                if (Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token)) != expectedHash)
                    throw new UpdateProblem("Контрольная сумма загруженного архива не совпала. Повторите загрузку.");
            }
            report(new { state = "installing" });
            var files = UpdateArchive.Extract(package, bundle, windows, token);
            byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(files, AppUpdate.Json);
            File.WriteAllBytes(Path.Combine(payload, "files.json"), manifest);
            var candidate = new UpdatePointer(version.ToString(), build, GithubRelease.Hash(manifest));
            // Verify paths, hashes and executable permissions before running bundled code.
            Verify(candidate, payload);
            await (probe ?? Probe)(bundle, version, token);
            Verify(candidate, payload);
            using var publish = await Lock(token);
            var winner = Reuse(Pointer(version), version);
            if (winner != null) return winner;
            string saved = Path.Combine(Versions, build);
            File.WriteAllBytes(temporaryPointer, JsonSerializer.SerializeToUtf8Bytes(candidate, AppUpdate.Json));
            Directory.Move(payload, saved);
            try { File.Move(temporaryPointer, PointerFile, true); }
            catch (IOException) { RemoveStage(saved); throw; }
            catch (UnauthorizedAccessException) { RemoveStage(saved); throw; }
            return new(version, Path.GetFullPath(Path.Combine(saved, "app", EntryName(version))));
        }
        finally
        {
            // Only our unique staging directory is removed. Running releases
            // and the previous pointer survive cancellation or failed validation.
            RemoveStage(scratch);
        }
    }
}
