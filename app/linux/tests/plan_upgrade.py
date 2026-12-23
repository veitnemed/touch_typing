"""Upgrade an isolated 3.4.14 profile. Drive the binaries bundled with each release."""
import json
import os
from pathlib import Path
import subprocess
import sys


def plan_profile(root, env, seed=False, remove=False):
    windows = sys.platform == "win32"
    exe = root / "engine" / ("TouchTyping.Engine.exe" if windows else "TouchTyping.Engine")
    course = root / "course" if windows else root

    def call(command, **options):
        result = subprocess.run([exe], env=env, timeout=20, check=True, capture_output=True,
                                input=(json.dumps(dict(command=command, **options)) + "\n").encode())
        msg = json.loads(result.stdout)
        assert msg["ok"] and not msg.get("storageError"), msg.get("error")
        return msg["value"]

    def plan(action="", **options):
        return call("training-plan", action=action, **options)["pins"]

    draft = """import sys
sys.path.insert(0, sys.argv[1])
from course_data import CourseProgress
p = CourseProgress()
text = 'print("План сохранён")'
if sys.argv[2] == 'seed':
    p.drafts['config_first_book'] = text
    p.save()
assert not p.error and CourseProgress().drafts['config_first_book'] == text
"""
    subprocess.run([sys.executable, "-IB", "-X", "utf8", "-c", draft, course, "seed" if seed else "verify"],
                   check=True, env=env, timeout=15)
    if seed:
        assert not plan()
        call("settings", restrictMouseMinimize=True)
        for mode, alternate in (("WordsEN", False), ("Project", True), ("WordsEN", True)):
            call("mode-options", scope="typing", mode=mode, level=1, length=1)
            plan("pin", kind="typing", mode=mode, title=mode, layout="EN", trueType=alternate)
        pins = plan("pin", kind="command", mode="edit-copy", title="Копировать", level=2, count=20)
        assert len(pins) == 4 and pins[1]["trueType"] and pins[2]["trueType"]
        for _ in range(2):
            plan("up", key=pins[-1]["key"])
        assert [p["mode"] for p in plan()] == ["WordsEN", "edit-copy", "Project", "WordsEN"]
        return
    assert call("configure", platform="windows" if windows else "linux", layout="EN")["restrictMouseMinimize"]
    pins = plan()
    assert [p["mode"] for p in pins] == ["WordsEN", "edit-copy", "Project"]
    for p in pins:
        if p["kind"] == "command":
            assert (p["level"], p["volume"]) == (2, 20)
            run = call("shortcut-start", ids=[p["mode"]], level=p["level"]-1, limit=p["volume"])
            assert run["skill"]["id"] == "edit-copy" and run["limit"] == 20
        else:
            assert (p["layout"], p["level"], p["volume"]) == ("EN", 1, 1)
            for alternate in (True, False):
                run = call("typing-start", mode=p["mode"], level=p["level"], layout=p["layout"],
                           cycles=p["volume"]+1, trueType=alternate)
                assert run["mode"] == p["mode"] and run["trueType"] == alternate and run["cycles"] == 2
    if remove:
        for p in pins:
            plan("remove", key=p["key"])
        assert not plan()
        print("PASS 3.4.14 plan, merge, order, launch choices, shortcut, mouse setting, draft, removal")


def windows_handoff(baselines, archive, version):
    import hashlib
    import tempfile
    import zipfile
    if (sys.platform != "win32" or os.environ.get("GITHUB_ACTIONS") != "true"
            or os.environ.get("RUNNER_ENVIRONMENT", "github-hosted" if os.environ.get("ImageOS") == "win25" else "") != "github-hosted"
            or os.environ.get("WINDOWS_SUITE") != "desktop"):
        raise SystemExit("Only the disposable hosted Windows desktop is supported")
    old = baselines / "touch-typing-v3.4.14-windows-x64.zip"
    with old.open("rb") as stream:
        assert hashlib.file_digest(stream, "sha256").hexdigest() == "e17ebaf318de306ebccf7da6d6dcd777b70382672f004afd9681ae0c24d01436"
    # The ordinary launcher disables handoff in developer profiles. Use a clean
    # runner account and refuse any machine with existing application data.
    local = Path(os.environ["LOCALAPPDATA"])
    assert not (local / "TouchTypingStudio/progress.xml").exists()
    assert not (local / "Nabirashka/updates").exists()
    assert not os.environ.get("NABIRASHKA_DEV_PROFILE")
    env = os.environ | dict(NABIRASHKA_UPDATE_OFFLINE="1", XDG_DATA_HOME=str(local))
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp).resolve()
        with zipfile.ZipFile(old) as z:
            z.extractall(folder)
        plan_profile(folder, env, seed=True)
        shortcut = folder / "Start.lnk"
        env.update(PLAN_LINK=str(shortcut), PLAN_EXE=str(folder / "Nabirashka-3.4.14.exe"))
        subprocess.run(["pwsh", "-NoProfile", "-Command", """
            $link = (New-Object -ComObject WScript.Shell).CreateShortcut($env:PLAN_LINK)
            $link.TargetPath = $env:PLAN_EXE
            $link.Save()
        """], env=env, check=True)
        original = shortcut.read_bytes()
        result = subprocess.check_output(["dotnet", "run", "--project", "app/linux/tests/AppUpdateTests.csproj",
                                          "-c", "Release", "--no-build", "--", "--stage-native-upgrade",
                                          archive, "3.4.14", version, local / "Nabirashka/updates"],
                                         text=True, env=env, timeout=120)
        entry = Path(result.splitlines()[-1])
        assert entry.is_file() and entry.is_relative_to(local / "Nabirashka/updates")
        env.update(PLAN_TARGET=str(entry))
        try:
            subprocess.run(["pwsh", "-NoProfile", "-Command", """
                $ErrorActionPreference = 'Stop'
                $launcher = Start-Process -FilePath $env:PLAN_LINK -PassThru
                if (!$launcher) { throw 'Missing original launcher process' }
                $deadline = [DateTime]::UtcNow.AddSeconds(60)
                do {
                    Start-Sleep -Milliseconds 400
                    $p = Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($env:PLAN_TARGET)) -ErrorAction SilentlyContinue |
                        Where-Object { $_.Path -eq $env:PLAN_TARGET -and $_.MainWindowHandle -ne 0 } | Select-Object -First 1
                } until ($p -or [DateTime]::UtcNow -gt $deadline)
                if (!$p) { throw 'Original shortcut did not open the upgraded native window' }
                try {
                    if (!$p.WaitForInputIdle(15000)) { throw 'Updated UI did not become idle' }
                    # The original launcher waits for ContentRendered and then checks
                    # that its child stays alive. Closing early causes fallback to the
                    # old EXE, leaving the original engine loaded during cleanup.
                    if (!$launcher.WaitForExit(30000) -or $launcher.ExitCode -ne 0) {
                        throw '3.4.14 did not complete the handoff to the new version'
                    }
                    $p.Refresh()
                    if ($p.HasExited -or !$p.MainWindowHandle) { throw 'Updated window did not survive handoff' }
                    Write-Host "PASS original 3.4.14 shortcut opened $($p.Path) and launcher exited"
                } finally {
                    $p.Kill($true)
                    $p.WaitForExit()
                }
            """], env=env, check=True, timeout=115)
        finally:
            # Only exact executables in these two unique test installations.
            # Report a surviving process even if forced cleanup succeeds.
            subprocess.run(["pwsh", "-NoProfile", "-Command", """
                $ErrorActionPreference = 'Stop'
                $owned = @($env:PLAN_EXE, $env:PLAN_TARGET)
                foreach ($exe in @($env:PLAN_EXE, $env:PLAN_TARGET)) {
                    $owned += Join-Path (Split-Path -Parent $exe) 'engine/TouchTyping.Engine.exe'
                }
                $leaks = @()
                Get-Process -Name 'Nabirashka-3.4.14',([IO.Path]::GetFileNameWithoutExtension($env:PLAN_TARGET)),'TouchTyping.Engine' -ErrorAction SilentlyContinue |
                    Where-Object { $_.Path -in $owned } | ForEach-Object {
                        $process = $_
                        if (!$process.WaitForExit(5000)) {
                            $leaks += "$($process.Id) $($process.Path)"
                            $process.Kill()
                            $process.WaitForExit()
                        }
                    }
                if ($leaks.Count) { throw "Leaked test processes after handoff: $leaks" }
                Write-Host 'PASS no surviving launcher or engine in either installation'
            """], check=True, env=env, timeout=40)
        assert shortcut.read_bytes() == original
        plan_profile(entry.parent, env, remove=True)


if __name__ == "__main__":
    windows_handoff(Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3])
