#!/usr/bin/env python3
"""Launch a verified release or start the current checkout with --dev."""

import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import platform
import re
import shutil
import stat
import subprocess
import sys
import tarfile
import tempfile
from urllib.parse import urlparse
from urllib.request import HTTPRedirectHandler, build_opener
from uuid import uuid4
import zipfile


ROOT = Path(__file__).resolve().parent
VERSION = (ROOT / "VERSION").read_text(encoding="utf-8-sig").strip()
PACKAGES = ROOT / "app" / "packages"
REPOSITORY = "veitnemed/touch_typing"
RELEASE = f"https://github.com/{REPOSITORY}/releases/download/v{VERSION}"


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


class ReleaseRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        address = urlparse(newurl)
        if (address.scheme != "https" or address.hostname not in
                {"github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"}):
            raise RuntimeError("GitHub перенаправил загрузку на неожиданный адрес.")
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def asset_metadata(manifest, name):
    if (not isinstance(manifest, dict) or manifest.get("repository") != REPOSITORY
            or manifest.get("version") != VERSION or not isinstance(manifest.get("assets"), list)):
        raise ValueError("Манифест не соответствует запрошенному выпуску.")
    found = [row for row in manifest["assets"] if isinstance(row, dict) and row.get("name") == name]
    if len(found) != 1:
        raise ValueError(f"Нет однозначной записи для {name}.")
    asset = found[0]
    size = asset.get("size")
    digest = asset.get("sha256")
    if type(size) is not int or size <= 0 or not isinstance(digest, str) or not re.fullmatch(r"[a-fA-F0-9]{64}", digest):
        raise ValueError(f"Некорректная контрольная сумма или размер {name}.")
    return size, digest.lower()


def read_manifest(path, name, opener):
    for candidate in (path, PACKAGES / "update.json"):
        try:
            manifest = json.loads(candidate.read_text(encoding="utf-8"))
            return manifest, asset_metadata(manifest, name)
        except (OSError, ValueError):
            continue
    with opener.open(RELEASE + "/update.json", timeout=15) as stream:
        raw = stream.read(65537)
    if len(raw) > 65536:
        raise ValueError("Манифест выпуска слишком велик.")
    manifest = json.loads(raw)
    return manifest, asset_metadata(manifest, name)


def check_name(name):
    parts = PurePosixPath(name).parts
    if not parts or name.startswith("/") or "\\" in name or any(part == ".." or ":" in part for part in parts):
        raise ValueError(f"Некорректный путь в архиве: {name}")


def extract_verified(stream, package, temporary):
    if package.endswith(".zip"):
        staged = temporary / "windows"
        with zipfile.ZipFile(stream) as archive:
            for member in archive.infolist():
                check_name(member.filename)
                if stat.S_ISLNK(member.external_attr >> 16):
                    raise ValueError(f"В архиве обнаружена ссылка: {member.filename}")
            archive.extractall(staged)
        return staged
    with tarfile.open(fileobj=stream, mode="r:gz") as archive:
        members = archive.getmembers()
        for member in members:
            check_name(member.name)
            if not (member.isfile() or member.isdir()):
                raise ValueError(f"В архиве обнаружен специальный файл: {member.name}")
            member.mode &= 0o755
        archive.extractall(temporary, members)
    return temporary / "touch-typing-linux-x64"


def usable_installation(root, entry, windows):
    if windows:
        required = (entry, entry + ".config", "engine/TouchTyping.Engine.exe",
                    "engine/TouchTyping.Engine.dll", "engine/coreclr.dll")
    else:
        required = (entry, "VERSION", "runtime-files.txt", "engine/TouchTyping.Engine",
                    "engine/TouchTyping.Engine.dll", "engine/libcoreclr.so")
    try:
        if not all((root / file).is_file() and (root / file).stat().st_size for file in required):
            return False
        version_file = root / "VERSION"
        if version_file.is_file() and version_file.read_text(encoding="utf-8-sig").strip() != VERSION:
            return False
        if not windows:
            for line in (root / "runtime-files.txt").read_text(encoding="utf-8").splitlines():
                _, path = line.split(maxsplit=1)
                check_name(path)
                if not (root / path).is_file():
                    return False
            return os.access(root / "engine/TouchTyping.Engine", os.X_OK)
        return True
    except (OSError, ValueError):
        return False


def cached_installation(parent, edition, entry, windows):
    try:
        name = (parent / (edition + ".current")).read_text(encoding="ascii").strip()
        if re.fullmatch(re.escape(edition) + r"-[a-f0-9]{32}", name):
            repaired = parent / name
            if usable_installation(repaired, entry, windows):
                return repaired
    except (OSError, ValueError):
        pass
    original = parent / edition
    return original if usable_installation(original, entry, windows) else None


def unpack(package, cache):
    name = f"touch-typing-v{VERSION}-{package}"
    manifest_path = cache / "update.json"
    opener = build_opener(ReleaseRedirect())
    manifest, (expected_size, checksum) = read_manifest(manifest_path, name, opener)
    windows = package.endswith(".zip")
    parent = cache / checksum[:16]
    edition = "windows-x64" if windows else "linux-x64"
    entry = f"Nabirashka-{VERSION}.exe" if windows else "touch_typing.py"
    cached = cached_installation(parent, edition, entry, windows)
    if cached is not None and manifest_path.is_file():
        return cached / entry

    parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=parent) as stage:
        temporary = Path(stage)
        if cached is None:
            cached = install_archive(temporary, package, parent / edition, entry, name, (expected_size, checksum), opener)
        staged_manifest = temporary / "update.json"
        staged_manifest.write_text(json.dumps(manifest), encoding="utf-8")
        staged_manifest.replace(manifest_path)
    return cached / entry


def install_archive(temporary, package, target, entry, name, verification, opener):
    expected_size, checksum = verification
    windows = package.endswith(".zip")
    archive = PACKAGES / name
    if not archive.is_file():
        archive = temporary / name
        downloaded = 0
        with opener.open(RELEASE + "/" + name, timeout=30) as source, archive.open("wb") as target:
            for block in iter(lambda: source.read(1024 * 1024), b""):
                downloaded += len(block)
                if downloaded > expected_size:
                    raise ValueError(f"Размер {name} больше указанного в манифесте.")
                target.write(block)
    if archive.stat().st_size != expected_size:
        raise ValueError(f"Неверный размер архива {name}.")
    with archive.open("rb") as stream:
        digest = hashlib.sha256()
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
        if digest.hexdigest() != checksum:
            raise ValueError(f"Контрольная сумма архива не совпадает: {name}")
        stream.seek(0)
        staged = extract_verified(stream, package, temporary)
    if not usable_installation(staged, entry, windows):
        raise ValueError(f"Архив содержит неполную установку «Nabirashka» {VERSION}.")

    parent, edition = target.parent, target.name
    installed = cached_installation(parent, edition, entry, windows)
    if installed is not None:
        return installed
    if not target.exists():
        try:
            return staged.rename(target)
        except OSError:
            installed = cached_installation(parent, edition, entry, windows)
            if installed is not None:
                return installed
            if not target.exists():
                raise
    # Keep the old slot intact. Windows may still have files open there.
    # The pointer changes only after the replacement has been fully installed.
    repaired = staged.rename(parent / (edition + "-" + uuid4().hex))
    pointer = temporary / "current"
    pointer.write_text(repaired.name + "\n", encoding="ascii")
    pointer.replace(parent / (edition + ".current"))
    return repaired


def launch(entry, args, env=None):
    cmd = [str(entry), *args]
    if entry.suffix == ".py":
        cmd.insert(0, "/usr/bin/python3")
    return subprocess.call(cmd, cwd=entry.parent, env=env)


def dev_launch(base, windows, args):
    dotnet = os.environ.get("TOUCH_TYPING_DOTNET") or shutil.which("dotnet")
    if not dotnet:
        raise RuntimeError("Для запуска из исходников установите .NET SDK 10 или задайте TOUCH_TYPING_DOTNET.")
    checkout = hashlib.sha256(os.fsencode(ROOT)).hexdigest()[:16]
    dev_cache = base / "TouchTypingStudio" / "dev" / checkout
    dev_cache.mkdir(parents=True, exist_ok=True)
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if subprocess.check_output(["git", "status", "--porcelain", "--untracked-files=normal"], cwd=ROOT):
        revision += "-dirty"
    profile = dev_cache / "profile"
    env = os.environ | {"NABIRASHKA_DEV_PROFILE": str(profile), "NABIRASHKA_BUILD_SHA": revision,
                        "NABIRASHKA_UPDATE_OFFLINE": "1", "XDG_DATA_HOME": str(profile)}
    engine_project = ROOT / "app" / "linux" / "engine" / "TouchTyping.Engine.csproj"
    with tempfile.TemporaryDirectory(dir=dev_cache) as output:
        stage = Path(output)
        engine = stage / "engine"
        if windows:
            project = ROOT / "app" / "windows" / "TouchTyping.Windows.csproj"
            subprocess.run([dotnet, "build", str(project), "--nologo", "-o", str(stage)], check=True)
            subprocess.run([dotnet, "publish", str(engine_project), "-r", "win-x64", "--self-contained",
                            "--nologo", "-o", str(engine)], check=True)
            return launch(stage / f"Nabirashka-{VERSION}.exe", args, env)
        subprocess.run([dotnet, "build", str(engine_project), "--nologo", "-o", str(engine)], check=True)
        env["TOUCH_TYPING_ENGINE"] = str(engine / "TouchTyping.Engine")
        return launch(ROOT / "app" / "linux" / "touch_typing.py", args, env)


def main(args):
    if args == ["--version"]:
        print(VERSION)
        return 0
    package = package_for_host()
    windows = package.endswith(".zip")
    if windows:
        base = Path(os.environ.get("LOCALAPPDATA") or Path.home() / "AppData/Local")
    else:
        base = Path(os.environ.get("XDG_CACHE_HOME") or Path.home() / ".cache")
    if args[:1] == ["--dev"]:
        return dev_launch(base.resolve(), windows, args[1:])
    entry = unpack(package, base / "TouchTypingStudio" / VERSION)
    return launch(entry, args)


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except (OSError, RuntimeError, ValueError, tarfile.TarError, zipfile.BadZipFile, subprocess.CalledProcessError) as error:
        message = f"Не удалось запустить «Nabirashka». {error}"
        if sys.stderr is None and os.name == "nt":
            import ctypes
            ctypes.windll.user32.MessageBoxW(None, message, "Nabirashka", 0x10)
        else:
            print(message, file=sys.stderr)
        sys.exit(1)
