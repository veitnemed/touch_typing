// Exercises the public updater using the original WPF menu and real buttons.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

internal static class VerifyPublicWindowsUpdate
{
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr context);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr context);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    private static AutomationElement Find(AutomationElement root, string id, Process process)
    {
        return root.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.AutomationIdProperty, id),
            new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id)));
    }

    private static AutomationElement FindMenuItem(Process process, string id)
    {
        AutomationElement found = null;
        EnumWindows(delegate(IntPtr handle, IntPtr context)
        {
            int owner;
            GetWindowThreadProcessId(handle, out owner);
            if (owner != process.Id || !IsWindowVisible(handle)) return true;
            try
            {
                var root = AutomationElement.FromHandle(handle);
                var element = root == null ? null : Find(root, id, process);
                if (element == null || element.Current.IsOffscreen) return true;
                found = element;
                return false;
            }
            catch (ElementNotAvailableException) { return true; }
        }, IntPtr.Zero);
        return found;
    }

    private static T WaitFor<T>(Func<T> read, string goal, int seconds) where T : class
    {
        var clock = Stopwatch.StartNew();
        do
        {
            try
            {
                var value = read();
                if (value != null) return value;
            }
            catch (ElementNotAvailableException) { }
            Thread.Sleep(150);
        } while (clock.Elapsed.TotalSeconds < seconds);
        throw new TimeoutException(goal);
    }

    private static AutomationElement Window(Process process)
    {
        process.Refresh();
        return process.MainWindowHandle == IntPtr.Zero
            ? null : AutomationElement.FromHandle(process.MainWindowHandle);
    }

    private static void Invoke(AutomationElement element)
    {
        ((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    private static AutomationElement Action(Process process, AutomationElement window, int seconds, params string[] names)
    {
        return WaitFor(delegate
        {
            var status = Find(window, "AppUpdateStatus", process);
            if (status != null && (status.Current.Name == "Обновление не завершено" ||
                status.Current.Name == "Не удалось перезапустить"))
                throw new InvalidOperationException(status.Current.Name);
            var button = Find(window, "AppUpdateAction", process);
            return button != null && Array.IndexOf(names, button.Current.Name) >= 0 && button.Current.IsEnabled
                ? button : null;
        }, "Waiting for update button " + String.Join(" or ", names), seconds);
    }

    private static Process Start(string path)
    {
        return Process.Start(new ProcessStartInfo(path) {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)
        });
    }

    private static void Stop(Process process)
    {
        if (process == null) return;
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit(5000);
            }
        }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string baselineExe = args[0], target = args[1];
        string updates = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Nabirashka", "updates");
        string targetName = "Nabirashka-" + target;
        Process baseline = null, upgraded = null;
        try
        {
            baseline = Start(baselineExe);
            var window = WaitFor(() => Window(baseline), "Opening the original app", 45);
            Invoke(WaitFor(() => Find(window, "ReferenceNavigation", baseline), "Opening the main menu", 20));
            Invoke(WaitFor(() => FindMenuItem(baseline, "ReferenceNav-updates"),
                "Opening Updates from the main menu", 20));
            Console.WriteLine("Opened Updates using the real WPF menu");
            var action = Action(baseline, window, 540, "Обновить", "Перезапустить");
            // If startup already found the release, invoking the menu starts the transfer.
            if (action.Current.Name == "Обновить")
            {
                Invoke(action);
                Console.WriteLine("Clicked Update on the published release");
                action = Action(baseline, window, 540, "Перезапустить");
            }
            Invoke(action);
            Console.WriteLine("Clicked Restart after public download and install");
            if (!baseline.WaitForExit(100000) || baseline.ExitCode != 0)
                throw new InvalidOperationException("The original app did not hand off successfully");
            upgraded = WaitFor(delegate
            {
                Process match = null;
                foreach (var candidate in Process.GetProcessesByName(targetName))
                {
                    if (match == null && !candidate.HasExited && candidate.MainModule.FileName.StartsWith(
                        updates + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Window(candidate) != null)
                        match = candidate;
                    else candidate.Dispose();
                }
                return match;
            }, "Opening the managed new app window", 60);
            var upgradedWindow = Window(upgraded);
            Invoke(WaitFor(() => Find(upgradedWindow, "ReferenceNavigation", upgraded), "Opening updated menu", 15));
            var version = WaitFor(() => FindMenuItem(upgraded, "ReferenceNav-version"),
                "Reading the updated app's version", 15).Current.Name;
            if (version != "Версия " + target)
                throw new InvalidOperationException("Unexpected version in the new app menu: " + version);
            Console.WriteLine("PASS: real WPF menu, download, restart, and new window " + version);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            Stop(baseline);
            Stop(upgraded);
        }
    }
}
