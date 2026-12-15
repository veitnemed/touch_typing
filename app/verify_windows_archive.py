"""Verify the cross-compiled Windows ZIP on Linux without starting either executable."""
import argparse
import hashlib
import json
import re
from pathlib import Path, PurePosixPath
import stat
import zipfile


def check_executable(data, name):
    offset = int.from_bytes(data[60:64], "little")
    if data[:2] != b"MZ" or offset < 64 or data[offset:offset+6] != b"PE\0\0\x64\x86":
        raise ValueError(f"Expected an x64 PE file: {name}")


def verify(archive, version, sha):
    entry = f"Nabirashka-{version}.exe"
    required = {
        "README.md", "START-RU.txt", entry, entry + ".config", "BUILD_SHA", "Start-Live.cmd", "Start-Workday.cmd",
        "engine/TouchTyping.Engine.exe", "engine/TouchTyping.Engine.dll",
        "engine/TouchTyping.Engine.deps.json", "engine/TouchTyping.Engine.runtimeconfig.json",
        "engine/coreclr.dll", "engine/LICENSE.TXT", "engine/THIRD-PARTY-NOTICES.TXT",
        "fonts/Roboto-Regular.ttf", "fonts/DejaVuSansMono.ttf", "aircheck/chronicle.json",
        "aircheck/wgn09.air", "web/lake.jpg", "web/night.jpg", "web/cinema.jpg",
    }
    with zipfile.ZipFile(archive) as bundle:
        seen = set()
        files = set()
        for member in bundle.infolist():
            name = member.filename
            path = PurePosixPath(name)
            if (not path.parts or path.is_absolute() or "\\" in name or ":" in name or
                    any(part.startswith(".") or part.endswith((" ", ".")) for part in path.parts) or
                    stat.S_ISLNK(member.external_attr >> 16) or
                    path.as_posix().casefold() in seen):
                raise ValueError(f"Invalid or duplicate Windows archive path: {name}")
            seen.add(path.as_posix().casefold())
            if member.is_dir():
                continue
            if path.suffix.lower() in {".pfx", ".pem", ".key", ".pdb", ".user"} or path.name == "progress.xml":
                raise ValueError(f"Unexpected local file: {name}")
            if member.file_size:
                files.add(name)
        missing = required - files
        if missing:
            raise ValueError(f"Missing or empty Windows files: {sorted(missing)}")
        broken = bundle.testzip()
        if broken:
            raise ValueError(f"ZIP CRC mismatch: {broken}")
        if bundle.read("BUILD_SHA").decode("ascii").strip() != sha:
            raise ValueError("Windows archive belongs to a different commit")
        if {name for name in files if "/" not in name and name.lower().endswith(".exe")} != {entry}:
            raise ValueError("Ambiguous Windows entry point")
        for name in ("README.md", "START-RU.txt"):
            guide = bundle.read(name).decode("utf-8-sig")
            if "Start-Live.cmd" not in guide or "../README.md" in guide:
                raise ValueError(f"Missing local start instructions in {name}")
            if any(file != entry for file in re.findall(r"Nabirashka-\d[.\w-]*\.exe", guide)):
                raise ValueError(f"Outdated executable in {name}")
        app = bundle.read(entry)
        check_executable(app, entry)
        for name in ("engine/TouchTyping.Engine.exe", "engine/TouchTyping.Engine.dll"):
            check_executable(bundle.read(name), name)
        if (version + "+" + sha + "\0").encode("utf-16le") not in app:
            raise ValueError("Incorrect Windows product version or source revision")
        for launcher, flag in (("Start-Live.cmd", "--live"), ("Start-Workday.cmd", "--windows")):
            if f'"%~dp0{entry}" {flag}' not in bundle.read(launcher).decode("utf-8-sig"):
                raise ValueError(f"Stale Windows launcher: {launcher}")
        deps = json.loads(bundle.read("engine/TouchTyping.Engine.deps.json"))
        runtime = deps["runtimeTarget"]["name"]
        if not runtime.endswith("/win-x64") or f"TouchTyping.Engine/{version}" not in deps["targets"][runtime]:
            raise ValueError("Incorrect Windows engine runtime or version")
    return len(files)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("version")
    parser.add_argument("sha")
    args = parser.parse_args()
    count = verify(args.archive, args.version, args.sha)
    with args.archive.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    print(f"Windows x64 ZIP: {count} files, CRC, build identity and launchers verified. SHA-256 {digest}")
