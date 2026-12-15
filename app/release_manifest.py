"""Emit metadata for an exact desktop release tag."""
import hashlib
import json
from pathlib import Path
import re
import sys


def release_manifest(tag, directory):
    if not re.fullmatch(r"v(?:0|[1-9][0-9]*)(?:[.](?:0|[1-9][0-9]*)){2}(?:-beta[.][1-9][0-9]*)?", tag):
        raise ValueError("Expected a vX.Y.Z or vX.Y.Z-beta.N tag")
    names = (f"touch-typing-{tag}-linux-x64.tar.gz", f"touch-typing-{tag}-windows-x64.zip", "SHA256SUMS.txt")
    assets = []
    for name in names:
        path = directory / name
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        assets.append({"name": name, "size": path.stat().st_size, "sha256": digest})
    return {"repository": "veitnemed/touch_typing", "version": tag[1:], "assets": assets}


if __name__ == "__main__":
    print(json.dumps(release_manifest(sys.argv[1], Path(sys.argv[2])), indent=2))
