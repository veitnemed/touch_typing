using System;
using System.IO;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TouchTypingStudio;

internal sealed class UpdateProblem(string message) : Exception(message);

internal static class AppUpdate
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static bool TryVersionNumber(string text, out Version version) =>
        Version.TryParse(text, out version) && version.Build >= 0 && version.Revision < 0 && version.ToString(3) == text;

    internal static Version VersionNumber(string text) => TryVersionNumber(text, out var version) ? version :
        throw new UpdateProblem("Некорректный номер версии программы.");

    private static string UserRoot()
    {
        if (RuntimeInformation.OSArchitecture != Architecture.X64 || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
            throw new UpdateProblem("Для этой системы нет пакета обновления. Доступны Windows x64 и Linux x64.");
        bool windows = OperatingSystem.IsWindows();
        string root = Environment.GetEnvironmentVariable(windows ? "LOCALAPPDATA" : "XDG_DATA_HOME");
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            root = windows ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        if (!Path.IsPathFullyQualified(root)) throw new UpdateProblem("Не удалось определить папку приложений пользователя.");
        return Path.Combine(root, windows ? "Nabirashka" : "nabirashka", "updates");
    }

    internal static async Task<int> Run(string[] args)
    {
        void Report(object value) => Console.WriteLine(JsonSerializer.Serialize(value, Json));
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
            using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(8));
            var service = new UpdateInstallation(UserRoot(), OperatingSystem.IsWindows(), new GithubRelease(client));
            await Execute(args, service, Report, cancel.Token);
            return 0;
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or StackOverflowException))
        {
            var message = ex switch {
                UpdateProblem known => known.Message,
                UnauthorizedAccessException => "Нет доступа к папке обновлений. Проверьте права пользователя.",
                OperationCanceledException => "Истекло время ожидания. Повторите обновление.",
                HttpRequestException => "Не удалось связаться с GitHub. Проверьте подключение к интернету.",
                InvalidDataException or JsonException or KeyNotFoundException or FormatException =>
                    "Сведения о выпуске или файлы обновления повреждены. Проверьте наличие нового выпуска.",
                IOException => "Не удалось прочитать или записать обновление. Проверьте свободное место и повторите попытку.",
                _ => "Не удалось проверить или установить обновление."
            };
            Report(new { state = "error", message });
            return 1;
        }
    }

    internal static async Task Execute(string[] args, UpdateInstallation service, Action<object> report, CancellationToken token)
    {
        if (args is not ([("check" or "resolve"), _] or ["download", _, _]))
            throw new UpdateProblem("Ожидалась команда проверки, загрузки или запуска установленной версии.");
        var current = VersionNumber(args[1]);
        if (args[0] == "resolve")
        {
            var saved = service.Resolve(current);
            if (saved == null) report(new { state = "current", version = current.ToString() });
            else report(new { state = "ready", version = saved.Version.ToString(), entry = saved.Entry });
            return;
        }
        Version target = args.Length == 3 ? VersionNumber(args[2]) : null;
        if (target != null && target <= current)
            throw new UpdateProblem("Для установки выберите выпуск новее запущенной версии.");
        var latest = await service.Latest(token);
        if (target == null)
        {
            bool newer = latest.Version > current;
            report(new { state = newer ? "available" : "current", version = (newer ? latest.Version : current).ToString() });
            return;
        }
        if (latest.Version != target)
            throw new UpdateProblem("Список выпусков изменился. Проверьте обновления ещё раз.");
        var installed = await service.Install(latest, report, token);
        report(new { state = "ready", version = installed.Version.ToString(), entry = installed.Entry });
    }
}
