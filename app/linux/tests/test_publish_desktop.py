"""Exercise the real release script without credentials or a network."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

from app.release_manifest import release_manifest


ROOT = Path(__file__).resolve().parents[3]
# The fake persists state between calls in the test's private directory.
GH = r'''#!/usr/bin/env bash
set -eu
cd "$RUNNER_TEMP"
printf '%s\n' "$*" >> calls
if [[ "$1" == api ]]; then
  case "$2" in
    */git/ref/heads/*) echo "$PRODUCT_SHA" ;;
    */releases/latest) echo "${PREVIOUS:-v1.0.0}" ;;
    */git/matching-refs/*) test ! -f tag && echo false || echo true ;;
    --method) test "$3" = POST; test ! -e tag; echo "$PRODUCT_SHA" > tag ;;
    */commits/*) cat tag ;;
    *) exit 2 ;;
  esac
  exit 0
fi
test "$1" = release
case "$2" in
  view)
    test -s body
    case "$*" in
      *"--json body"*) cat body ;;
      *"--json isDraft"*) test -e published && echo false || echo true ;;
      *"--json assets"*) ls assets ;;
    esac ;;
  create) test ! -e body; cp "${!#}" body ;;
  upload) test ! -e "assets/${!#}"; cp "pkg/${!#}" assets/ ;;
  download)
    cp assets/* "${!#}"
    if [[ -e damage ]]; then echo bad >> "${!#}/update.json"; fi ;;
  edit) test ! -f published; touch published ;;
  *) exit 2 ;;
esac
'''


@unittest.skipUnless(os.name == "posix" and shutil.which("sha256sum"), "Linux release job only")
class PublishDesktop(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = self.root = Path(temp.name)
        (root / "gh").write_text(GH)
        (root / "gh").chmod(0o700)
        (root / "assets").mkdir()
        pkg = root / "pkg"
        pkg.mkdir()
        version = (ROOT / "VERSION").read_text().strip()
        self.tag = "v" + version
        sha = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
        self.env = dict(PATH=str(root) + os.pathsep + os.environ["PATH"], RUNNER_TEMP=str(root),
                        GITHUB_SERVER_URL="https://github.com", GITHUB_REPOSITORY="veitnemed/touch_typing",
                        GITHUB_EVENT_NAME="push", GITHUB_REF="refs/heads/release/verified-" + self.tag,
                        GITHUB_RUN_ID="112", PRODUCT_SHA=sha)
        (pkg / "SOURCE-SHA.txt").write_text(sha + "\n")
        (pkg / "VERSION").write_text(version + "\n")
        with (pkg / "SHA256SUMS.txt").open("w") as checks:
            for suffix in ("linux-x64.tar.gz", "windows-x64.zip"):
                filename = f"touch-typing-{self.tag}-{suffix}"
                data = filename.encode()
                (pkg / filename).write_bytes(data)
                print(hashlib.sha256(data).hexdigest(), filename, sep="  ", file=checks)
        (pkg / "update.json").write_text(json.dumps(release_manifest(self.tag, pkg), indent=2) + "\n")

    def publish(self, **env):
        return subprocess.run(["bash", ".github/publish_desktop.sh", str(self.root / "pkg")],
                              cwd=ROOT, env=self.env | env, capture_output=True, text=True)

    def test_verified_draft_and_public_download_then_read_only_repeat(self):
        result = self.publish()
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertTrue((self.root / "published").exists())
        self.assertEqual(5, len(list((self.root / "assets").iterdir())))
        log = self.root / "calls"
        self.assertEqual(2, log.read_text().count("release download"))
        result = self.publish(GITHUB_REF="refs/tags/" + self.tag)
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(1, log.read_text().count("release edit"))
        self.assertEqual(5, log.read_text().count("release upload"))

    def test_wrong_ref_and_newer_release_never_create_a_tag(self):
        for env in ({"GITHUB_REF": "refs/heads/main"}, {"PREVIOUS": "v99.99.99"},
                    {"GITHUB_EVENT_NAME": "pull_request"}, {"PRODUCT_SHA": "a" * 40}):
            with self.subTest(env=env):
                self.assertNotEqual(0, self.publish(**env).returncode)
                self.assertFalse((self.root / "tag").exists())

    def test_download_mismatch_blocks_promotion_and_only_same_run_can_resume(self):
        (self.root / "damage").touch()
        self.assertNotEqual(0, self.publish().returncode)
        self.assertTrue((self.root / "body").exists())
        (self.root / "damage").unlink()
        self.assertNotEqual(0, self.publish(GITHUB_RUN_ID="998").returncode)
        self.assertFalse((self.root / "published").exists())
        result = self.publish()
        self.assertEqual(0, result.returncode, result.stderr)

    def test_tag_for_another_commit_is_never_moved(self):
        tag = self.root / "tag"
        tag.write_text("b" * 40)
        self.assertNotEqual(0, self.publish().returncode)
        self.assertEqual("b" * 40, tag.read_text())
        self.assertFalse((self.root / "body").exists())
