"""Check both desktop staging directories before creating release archives."""
import argparse
import json
from pathlib import Path, PurePosixPath
import re
import stat

ROOT = Path(__file__).resolve().parents[1]
MANIFEST = ROOT / ".github/desktop-files.txt"
RUNTIME = ROOT / "app/linux/runtime-files.txt"
ENGINE = "TouchTyping.Engine"
TEXT_SUFFIXES = {"", ".py", ".sh", ".css", ".txt", ".md", ".json", ".js", ".ps1", ".cs", ".cmd", ".config"}
PRIVATE = re.compile(rb"-----BEGIN (?:[A-Z0-9 ]+ )?PRIVATE KEY-----|"
                     rb"\b(?:gh[pousr]_[a-zA-Z0-9]{35,}|github_pat_[a-zA-Z0-9_]{60,})\b")


def check_name(name):
    parts = name.split("/")
    if (not name or "\\" in name or ":" in name or
            any(not item or item.startswith(".") or item.endswith((" ", ".")) or not item.isprintable()
                for item in parts)):
        raise ValueError(f"Invalid staged path {name!r}")
    path = PurePosixPath(name)
    if (path.suffix.lower() in {".key", ".pfx", ".pem", ".p12", ".pdb", ".user", ".log", ".db", ".sqlite"}
            or path.name.casefold() in {"progress.xml", "credentials", "id_rsa", "id_ed25519"}):
        raise ValueError(f"Local data in staging directory {name!r}")


def inventory(root):
    if not root.is_dir() or root.is_symlink():
        raise ValueError("Staging root must be a directory")
    files, directories, seen = set(), set(), set()
    for path in root.rglob("*"):
        name = path.relative_to(root).as_posix()
        check_name(name)
        if name.casefold() in seen:
            raise ValueError(f"Duplicate staged name {name}")
        seen.add(name.casefold())
        info = path.lstat()
        if stat.S_ISDIR(info.st_mode):
            directories.add(name)
        elif not stat.S_ISREG(info.st_mode) or info.st_size == 0 or info.st_nlink != 1:
            raise ValueError(f"Expected a nonempty regular file without links {name}")
        else:
            if path.suffix.lower() in TEXT_SUFFIXES and PRIVATE.search(path.read_bytes()):
                raise ValueError(f"Private credential marker in {name}")
            files.add(name)
    return files, directories


def expected_files(platform, version):
    names = set()
    for line in MANIFEST.read_text(encoding="utf-8").splitlines():
        if not line or line.startswith("#"):
            continue
        label, path = line.split()
        if label not in {"ubuntu", "windows", "both"}:
            raise ValueError(f"Unknown package {label}")
        if label in {"both", platform}:
            names.add(path.replace("{version}", version))
    if platform == "ubuntu":
        names.add("runtime-files.txt")
        for line in RUNTIME.read_text(encoding="utf-8").splitlines():
            _, module = line.split()
            names.add(module)
    return names


def engine_files(meta, platform, version):
    rid = {"ubuntu": "linux-x64", "windows": "win-x64"}[platform]
    runtime = meta["runtimeTarget"]["name"]
    target = meta["targets"][runtime]
    if not runtime.endswith("/" + rid) or f"{ENGINE}/{version}" not in target:
        raise ValueError("Wrong runtime or engine version")
    files = {ENGINE + (".exe" if platform == "windows" else ""), ENGINE + ".deps.json",
             ENGINE + ".runtimeconfig.json", "LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"}
    for library in target.values():
        for group in ("runtime", "native", "resources"):
            for value in library.get(group, {}):
                check_name(value)
                files.add(PurePosixPath(value).name)
    if ENGINE + ".dll" not in files or ("coreclr.dll" if platform == "windows" else "libcoreclr.so") not in files:
        raise ValueError("Incomplete engine dependency list")
    return {"engine/" + name for name in files}


def match(files, directories, wanted):
    if files != wanted:
        raise ValueError(f"Missing {sorted(wanted - files)}. Unexpected {sorted(files - wanted)}")
    parents = {str(parent) for name in wanted for parent in PurePosixPath(name).parents if parent.parts}
    if parents != directories:
        raise ValueError(f"Unexpected directory layout {sorted(parents ^ directories)}")


def verify(root, platform, version, sha):
    files, directories = inventory(root)
    if not re.fullmatch(r"[0-9a-f]{40}", sha) or (root / "BUILD_SHA").read_text().strip() != sha:
        raise ValueError("Wrong build identity")
    if platform == "ubuntu":
        if (root / "VERSION").read_text().strip() != version or (root / RUNTIME.name).read_bytes() != RUNTIME.read_bytes():
            raise ValueError("Stale Ubuntu version or module list")
    meta = json.loads((root / "engine" / (ENGINE + ".deps.json")).read_text(encoding="utf-8-sig"))
    match(files, directories, expected_files(platform, version) | engine_files(meta, platform, version))
    print(f"{platform} staging verified {len(files)} files, {version} {sha}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", type=Path)
    parser.add_argument("version")
    parser.add_argument("sha")
    args = parser.parse_args()
    verify(args.stage / "touch-typing-linux-x64", "ubuntu", args.version, args.sha)
    verify(args.stage / "windows-x64", "windows", args.version, args.sha)
