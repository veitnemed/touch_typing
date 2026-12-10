"""Transport for the release engine and the ordinary GTK launcher."""
import json
import os
from pathlib import Path
import re
import subprocess
import sys
from threading import Thread


ROOT = Path(__file__).resolve().parent
VERSION_PATTERN = re.compile(r"(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-beta\.([1-9][0-9]*))?")
HANDOFF = "NABIRASHKA_UPDATE_HANDOFF"


def package_version(root=ROOT):
    version_file = root / "VERSION"
    if root == ROOT and not version_file.is_file():
        version_file = root.parents[1] / "VERSION"
    value = version_file.read_text(encoding="utf-8-sig").strip()
    if not VERSION_PATTERN.fullmatch(value):
        raise ValueError("Неверная версия в файле VERSION.")
    return value


def is_beta(version):
    match = VERSION_PATTERN.fullmatch(version) if isinstance(version, str) else None
    return match is not None and match[4] is not None


def version_order(version):
    match = VERSION_PATTERN.fullmatch(version) if isinstance(version, str) else None
    if match is None:
        return None
    major, minor, patch, beta = match.groups()
    return int(major), int(minor), int(patch), beta is None, int(beta or 0)


def newer(candidate, current):
    candidate_order, current_order = version_order(candidate), version_order(current)
    return candidate_order is not None and current_order is not None and candidate_order > current_order


def ordinary_launch(args, env):
    return not (any(arg.startswith("--smoke") for arg in args)
                or any(env.get(key) for key in ("TOUCH_TYPING_QA_DATA_ROOT",
                                                "TOUCH_TYPING_ENGINE", "CI")))


def release_entry(event, current, local_root):
    if event.get("state") != "ready" or is_beta(event.get("version")) or not newer(event.get("version"), current):
        return None
    entry = Path(event.get("entry") or "")
    if not entry.is_absolute() or entry.name != "touch_typing.py" or not entry.is_file():
        return None
    entry = entry.resolve()
    if entry.parent == local_root.resolve() or package_version(entry.parent) != event["version"]:
        return None
    return entry


def managed_entry(root, current, env):
    if is_beta(current):
        return None
    home = Path(env.get("XDG_DATA_HOME") or "")
    if not home.is_absolute():
        home = Path.home() / ".local/share"
    if env.get(HANDOFF) or not (home / "nabirashka/updates/current.json").is_file():
        return None
    try:
        result = subprocess.run([str(root / "engine/TouchTyping.Engine"), "--app-update", "resolve", current],
                                stdin=subprocess.DEVNULL, capture_output=True, encoding="utf-8", check=True,
                                timeout=12, env=env)
        return release_entry(json.loads(result.stdout), current, root)
    except (OSError, ValueError, TypeError, AttributeError, subprocess.SubprocessError):
        return None


def run_new_copy(entry, args):
    """A failed handoff returns to the previous copy. Preserve the launching terminal's lifetime."""
    env = dict(os.environ, **{HANDOFF: "1", "PYTHONDONTWRITEBYTECODE": "1"})
    try:
        child = subprocess.Popen([sys.executable, "-B", str(entry), *args], env=env)
        try:
            status = child.wait(timeout=6)
            return 0 if status == 0 else None
        except subprocess.TimeoutExpired:
            return child.wait()
    except OSError:
        return None


class UpdateClient:
    """One process per request. Only the GTK main loop publishes state to widgets."""
    def __init__(self, version, dispatch, changed, command=None):
        self.version = version
        self.command = command or [str(ROOT / "engine/TouchTyping.Engine")]
        self.dispatch = dispatch
        self.changed = changed
        self.state = {"state": "idle"}
        self.target = ""
        self.process = None
        self.closed = False

    def start(self, action):
        if self.closed or self.process is not None or action == "download" and not self.target:
            return
        args = [*self.command, "--app-update", action, self.version]
        if action == "download":
            args.append(self.target)
        else:
            self.target = ""
        self.state = {"state": "checking" if action == "check" else "downloading"}
        self.changed()
        try:
            proc = subprocess.Popen(args, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                                    stderr=subprocess.DEVNULL, text=True, encoding="utf-8")
        except OSError:
            self.state = {"state": "error", "message": "Не удалось запустить службу обновления. Проверьте файлы программы."}
            self.changed()
            return
        self.process = proc
        Thread(target=self._read, args=(proc, action), daemon=True).start()

    def _read(self, proc, action):
        terminal = None
        try:
            with proc.stdout:
                for line in proc.stdout:
                    event = json.loads(line)
                    state = event["state"]
                    if state == "error" or state == "current" and action == "check":
                        terminal = event
                    elif (state == "available" and action == "check" and not is_beta(event.get("version"))
                          and newer(event.get("version"), self.version)):
                        terminal = event
                    elif state == "ready" and action == "download" and release_entry(event, self.version, ROOT):
                        terminal = event
                    elif state in ("downloading", "verifying", "installing") and action == "download":
                        self.dispatch(self._apply, proc, event, False)
                    else:
                        raise ValueError("Служба обновления вернула неожиданный ответ.")
            if proc.wait() and (not terminal or terminal["state"] != "error"):
                terminal = None
        except (OSError, ValueError, TypeError, KeyError, AttributeError) as exc:
            terminal = {"state": "error", "message": str(exc)}
            if proc.poll() is None:
                proc.kill()
            proc.wait()
        self.dispatch(self._apply, proc, terminal or {"state": "error", "message": "Служба обновления прервала операцию."}, True)

    def _apply(self, proc, event, finished):
        if not self.closed and self.process is proc:
            if finished:
                self.process = None
            if event["state"] in ("available", "ready"):
                self.target = event["version"]
            self.state = event
            self.changed()
        return False

    def close(self):
        self.closed = True
        if self.process is not None and self.process.poll() is None:
            self.process.terminate()
