"""Verify exact stable and beta release identities accepted by the launcher."""
import hashlib
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from app.release_manifest import release_manifest
import run


class ReleaseManifestTest(unittest.TestCase):
    def test_exact_tag_assets_work_with_launcher(self):
        directory = Path(self.enterContext(tempfile.TemporaryDirectory()))
        for version in ("2.8.7", "2.8.7-beta.1"):
            with self.subTest(version=version), patch.object(run, "VERSION", version):
                tag = "v" + version
                linux = f"touch-typing-{tag}-linux-x64.tar.gz"
                windows = f"touch-typing-{tag}-windows-x64.zip"
                for name in (linux, windows, "SHA256SUMS.txt"):
                    (directory / name).write_bytes(name.encode("ascii"))
                manifest = release_manifest(tag, directory)
                self.assertEqual(manifest["version"], version)
                for name in (linux, windows):
                    data = name.encode("ascii")
                    self.assertEqual(run.asset_metadata(manifest, name), (len(data), hashlib.sha256(data).hexdigest()))

    def test_rejects_noncanonical_tags(self):
        for tag in ("2.8.7", "v2.8.7-beta.0", "v2.8.7-beta.01", "v2.8.7-alpha.1", "v02.8.7"):
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                release_manifest(tag, Path("."))
