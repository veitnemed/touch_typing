"""Cache the pinned published desktop archives used to check in-app upgrades."""

import argparse
import hashlib
from pathlib import Path
import shutil
import sys
import tempfile
from urllib.request import build_opener

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from run import REPOSITORY, ReleaseRedirect

HISTORICAL_SNAPSHOT = "f4847256d6cb61d568a1f907e2b9e0a8215f9b0b"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def stable_version(text):
    fields = text.split(".")
    if len(fields) != 3 or any(not part.isascii() or not part.isdigit() or (len(part) > 1 and part.startswith("0"))
                               for part in fields):
        raise argparse.ArgumentTypeError("Expected a numeric X.Y.Z version")
    return tuple(map(int, fields))


def fetch(platform, target, before=None):
    suffix = "linux-x64.tar.gz" if platform == "linux" else "windows-x64.zip"
    target.mkdir(parents=True, exist_ok=True)
    opener = build_opener(ReleaseRedirect())
    for line in (ROOT / ".github/desktop-baselines.sha256").read_text(encoding="utf-8").splitlines():
        expected, asset = line.split()
        name = Path(asset).name
        if not name.endswith(suffix):
            continue
        tag = name.removeprefix("touch-typing-").removesuffix("-" + suffix)
        if before is not None and stable_version(tag[1:]) >= before:
            continue
        path = target / name
        if path.is_file() and digest(path) == expected:
            continue
        # Version 2.8.0 was distributed in the repository. Validate those exact
        # files as well as assets distributed through GitHub Releases.
        if tag == "v2.8.0":
            url = f"https://raw.githubusercontent.com/{REPOSITORY}/{HISTORICAL_SNAPSHOT}/app/packages/{name}"
        else:
            url = f"https://github.com/{REPOSITORY}/releases/download/{tag}/{name}"
        with tempfile.TemporaryDirectory(dir=target) as scratch:
            candidate = Path(scratch) / name
            with opener.open(url, timeout=30) as downloaded, candidate.open("wb") as stream:
                shutil.copyfileobj(downloaded, stream, length=1024 * 1024)
            if digest(candidate) != expected:
                raise RuntimeError(f"Контрольная сумма старого выпуска не совпадает: {name}")
            candidate.replace(path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("platform", choices=("linux", "windows"))
    parser.add_argument("directory", type=Path)
    parser.add_argument("--before", type=stable_version, help="Download only releases older than the numeric X.Y.Z version")
    args = parser.parse_args()
    fetch(args.platform, args.directory, args.before)
