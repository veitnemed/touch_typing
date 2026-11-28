#!/usr/bin/env python3
"""Запустить готовый «Код вслепую» из этой папки: python run.py."""

import hashlib
import os
import platform
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile
import zipfile


VERSION = "1.9.3"
PACKAGES = Path(__file__).resolve().parent / "app" / "packages"
CHECKSUMS = {
    "linux-x64.tar.gz": "136fac9fc66a00e82800eaa5f03ae07aa1480d3ae09b917e4243b5b683d3b31e",
    "windows-x64.zip": "74ec5fd4d264122f5c68bcb9e564193726086bea6ca0cc0117260d6acebfa4f1",
}


def package_for_host():
    system = platform.system()
    machine = platform.machine().lower()
    if system == "Windows":
        machine = os.environ.get("PROCESSOR_ARCHITEW6432", machine).lower()
    if system == "Linux" and machine in ("amd64", "x86_64"):
        return "linux-x64.tar.gz"
    if system == "Windows" and machine in ("amd64", "x86_64"):
        return "windows-x64.zip"
    raise RuntimeError(f"Для {system} ({machine}) в выпуске {VERSION} нет сборки. "
                       "Доступны Linux x64 и Windows x64.")


def unpack(package, cache):
    # Both self-contained releases host the same managed lesson engine.
    engine = (PACKAGES / "TouchTyping.Engine.dll").read_bytes()
    cache = cache / hashlib.sha256(engine).hexdigest()[:16]
    windows = package.endswith(".zip")
    destination = cache / ("windows-x64" if windows else "linux-x64")
    entry = "TouchTyping.exe" if windows else "touch_typing.py"
    if (destination / entry).is_file():
        return destination / entry

    archive = PACKAGES / f"touch-typing-v{VERSION}-{package}"
    cache.mkdir(parents=True, exist_ok=True)
    with archive.open("rb") as stream, tempfile.TemporaryDirectory(dir=cache) as temp:
        digest = hashlib.sha256()
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
        if digest.hexdigest() != CHECKSUMS[package]:
            raise RuntimeError(f"Контрольная сумма архива не совпадает: {archive}")
        stream.seek(0)
        # Only the exact, pinned release is extracted. Stage on the same volume
        # so a second launcher can never observe a partially unpacked program.
        if windows:
            staged = Path(temp) / "windows"
            with zipfile.ZipFile(stream) as bundle:
                bundle.extractall(staged)
        else:
            with tarfile.open(fileobj=stream, mode="r:gz") as bundle:
                bundle.extractall(temp)
            staged = Path(temp) / "touch-typing-linux-x64"
        if not (staged / entry).is_file():
            raise RuntimeError(f"В архиве отсутствует {entry}")
        (staged / "engine" / "TouchTyping.Engine.dll").write_bytes(engine)
        try:
            staged.rename(destination)
        except OSError:
            if not (destination / entry).is_file():
                raise
    return destination / entry


def main(args):
    if args == ["--version"]:
        print(VERSION)
        return 0
    package = package_for_host()
    if package.endswith(".zip"):
        base = Path(os.environ.get("LOCALAPPDATA") or Path.home() / "AppData/Local")
    else:
        base = Path(os.environ.get("XDG_CACHE_HOME") or Path.home() / ".cache")
    entry = unpack(package, base / "TouchTypingStudio" / VERSION)
    if package.endswith(".zip"):
        return subprocess.call([str(entry), *args], cwd=entry.parent)
    # Use the system interpreter that owns the distribution's GTK bindings.
    return subprocess.call([str(entry), *args])


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except (OSError, RuntimeError, tarfile.TarError, zipfile.BadZipFile) as error:
        message = f"Не удалось запустить «Код вслепую». {error}"
        if sys.stderr is None and os.name == "nt":  # Double-click via pythonw.
            import ctypes
            ctypes.windll.user32.MessageBoxW(None, message, "Код вслепую", 0x10)
        else:
            print(message, file=sys.stderr)
        sys.exit(1)
