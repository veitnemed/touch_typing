using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace TouchTypingStudio;

internal sealed record InstalledFile(string Path, long Size, string Digest, bool Executable);

internal static class UpdateArchive
{
    internal const int FileLimit = 8192;
    private const long ExpandedLimit = 768L * 1024 * 1024, PerFileLimit = 256L * 1024 * 1024;
    private const string TarRoot = "touch-typing-linux-x64";
    private static readonly string[] Reserved = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        .. Enumerable.Range(0, 10).Select(n => "COM" + n), .. Enumerable.Range(0, 10).Select(n => "LPT" + n),
        "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³"];
    internal static void ValidateName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 700) throw InvalidArchive();
        foreach (var part in name.Split('/'))
            if (part.Length is 0 or > 200 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') ||
                part.Any(c => char.IsControl(c) || "\\:*?\"<>|".Contains(c)) ||
                Reserved.Contains(part.Split('.')[0], StringComparer.OrdinalIgnoreCase)) throw InvalidArchive();
    }
    private static UpdateProblem InvalidArchive() => new("Архив содержит недопустимые или повторяющиеся пути.");

    internal static List<InstalledFile> Extract(string package, string destination, bool windows, CancellationToken token)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<InstalledFile>();
        long total = 0;
        byte[] buffer = new byte[65536];
        void Add(string name, bool directory, long size, bool executable, Stream source)
        {
            token.ThrowIfCancellationRequested();
            if (directory) name = name.TrimEnd('/');
            ValidateName(name);
            if (!windows)
            {
                if (directory && name == TarRoot) return;
                if (!name.StartsWith(TarRoot + "/", StringComparison.Ordinal)) throw InvalidArchive();
                name = name[(TarRoot.Length + 1)..];
            }
            if (!seen.Add(name) || seen.Count > FileLimit) throw InvalidArchive();
            // The destination is newly created. Only ordinary directories and files
            // are created below it, exclusively from validated path components.
            var target = Path.Combine(destination, name.Replace('/', Path.DirectorySeparatorChar));
            if (directory) { Directory.CreateDirectory(target); return; }
            if (size < 0 || size > PerFileLimit || size > ExpandedLimit - total) throw InvalidArchive();
            total += size;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long count = 0;
            while (count < size)
            {
                token.ThrowIfCancellationRequested();
                int read = source?.Read(buffer, 0, (int)Math.Min(buffer.Length, size - count)) ?? 0;
                if (read == 0) throw new InvalidDataException();
                hash.AppendData(buffer, 0, read);
                output.Write(buffer, 0, read);
                count += read;
            }
            if (source != null && source.ReadByte() != -1) throw new InvalidDataException();
            if (!windows && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(target, executable ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute :
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            files.Add(new(name, size, Convert.ToHexStringLower(hash.GetHashAndReset()), executable));
        }

        using var input = File.OpenRead(package);
        if (windows)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read);
            if (zip.Entries.Count > FileLimit) throw InvalidArchive();
            foreach (var entry in zip.Entries)
            {
                bool dir = entry.FullName.EndsWith('/');
                int type = (entry.ExternalAttributes >> 16) & 0xF000;
                if (((FileAttributes)entry.ExternalAttributes & FileAttributes.ReparsePoint) != 0 ||
                    type != 0 && type != (dir ? 0x4000 : 0x8000) || dir && entry.Length != 0) throw InvalidArchive();
                using var data = dir ? null : entry.Open();
                Add(entry.FullName, dir, entry.Length, false, data);
            }
        }
        else
        {
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var tar = new TarReader(gzip);
            int entries = 0;
            while (tar.GetNextEntry() is { } entry)
            {
                if (++entries > FileLimit || entry.EntryType is not (TarEntryType.Directory or TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                    throw InvalidArchive();
                Add(entry.Name, entry.EntryType == TarEntryType.Directory, entry.Length, entry.Mode.HasFlag(UnixFileMode.UserExecute), entry.DataStream);
            }
        }
        return files;
    }
}
