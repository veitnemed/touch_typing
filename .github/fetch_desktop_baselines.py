"""Cache the pinned published desktop archives used to check in-app upgrades."""

import hashlib
from pathlib import Path
import shutil
import sys
import tempfile
from urllib.request import build_opener

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from run import REPOSITORY, ReleaseRedirect


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def fetch(platform, target):
    suffix = "linux-x64.tar.gz" if platform == "linux" else "windows-x64.zip"
    target.mkdir(parents=True, exist_ok=True)
    opener = build_opener(ReleaseRedirect())
    for line in (ROOT / ".github/desktop-baselines.sha256").read_text(encoding="utf-8").splitlines():
        expected, asset = line.split()
        name = Path(asset).name
        if not name.endswith(suffix):
            continue
        path = target / name
        if path.is_file() and digest(path) == expected:
            continue
        tag = name.removeprefix("touch-typing-").removesuffix("-" + suffix)
        url = f"https://github.com/{REPOSITORY}/releases/download/{tag}/{name}"
        with tempfile.TemporaryDirectory(dir=target) as scratch:
            candidate = Path(scratch) / name
            with opener.open(url, timeout=30) as downloaded, candidate.open("wb") as stream:
                shutil.copyfileobj(downloaded, stream, length=1024 * 1024)
            if digest(candidate) != expected:
                raise RuntimeError(f"Контрольная сумма старого выпуска не совпадает: {name}")
            candidate.replace(path)


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("linux", "windows"):
        raise SystemExit("Usage: fetch_desktop_baselines.py linux|windows DIRECTORY")
    fetch(sys.argv[1], Path(sys.argv[2]))
