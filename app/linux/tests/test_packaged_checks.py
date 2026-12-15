"""The packaged runtime must be the only provider of desktop modules."""
from io import StringIO
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from app import check
import run_engine_suites


class LinuxBundle(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory(prefix="проверка сборки ")
        self.addCleanup(sandbox.cleanup)
        self.root = Path(sandbox.name)
        self.bundle = self.root / "bundle"
        engine = self.bundle / "engine" / "TouchTyping.Engine"
        engine.parent.mkdir(parents=True)
        engine.touch(mode=0o755)
        manifest = self.bundle / "runtime-files.txt"
        shutil.copyfile(check.ROOT / "app/linux" / manifest.name, manifest)
        for row in manifest.read_text().splitlines():
            mode, name = row.split(maxsplit=1)
            (self.bundle / name).touch(mode=int(mode, 8))

    def test_source_and_current_directory_cannot_mask_a_missing_module(self):
        name = "studio_widgets.py"
        (self.root / name).touch()
        checkout = check.ROOT / "app/linux"
        with patch.dict(os.environ, PYTHONPATH=str(checkout)):
            env = check.test_environment(self.bundle)
        self.assertNotIn(str(checkout), env["PYTHONPATH"].split(os.pathsep))
        probe = [sys.executable, "-B", "-c",
                 "from importlib.util import find_spec; m=find_spec('studio_widgets'); print(m and m.origin)"]
        def find_module():
            return subprocess.check_output(probe, cwd=self.root, env=env, text=True, timeout=10).strip()
        self.assertEqual(find_module(), str(self.bundle / name))
        (self.bundle / name).unlink()
        self.assertEqual(find_module(), "None")
        with self.assertRaisesRegex(ValueError, name):
            check.test_environment(self.bundle)

    def test_partial_manifest_cannot_exempt_a_missing_file(self):
        m = self.bundle / "runtime-files.txt"
        m.write_text(m.read_text().replace("644 studio_widgets.py\n", ""))
        (self.bundle / "studio_widgets.py").unlink()
        with self.assertRaisesRegex(ValueError, m.name):
            check.test_environment(self.bundle)

    def test_link_to_checkout_is_not_a_packaged_module(self):
        module = self.bundle / "lab_view.py"
        module.unlink()
        module.symlink_to(check.ROOT / "app/linux" / module.name)
        with self.assertRaisesRegex(ValueError, module.name):
            check.test_environment(self.bundle)

    def test_non_executable_engine_and_launcher_are_not_a_ready_bundle(self):
        for name in ("engine/TouchTyping.Engine", "touch_typing.py", "check.sh"):
            with self.subTest(name=name):
                file = self.bundle / name
                file.chmod(0o644)
                with self.assertRaisesRegex(ValueError, name):
                    check.test_environment(self.bundle)
                file.chmod(0o755)


class TestReporting(unittest.TestCase):
    def test_skips_are_explained_and_fail_strict_acceptance(self):
        class MissingDependency(unittest.TestCase):
            def test_seek(self):
                self.skipTest("audio element missing")
        for strict in (True, False):
            stream = StringIO()
            self.assertEqual(run_engine_suites.run(MissingDependency("test_seek"), strict=strict,
                                                    stream=stream), not strict)
            self.assertIn(".test_seek — audio element missing", stream.getvalue())

    def test_an_empty_run_never_passes(self):
        self.assertFalse(run_engine_suites.run(unittest.TestSuite(), strict=False, stream=StringIO()))

    def test_failures_propagate_without_strict_mode(self):
        class Broken(unittest.TestCase):
            def test_content(self):
                self.fail("wrong file")
        self.assertFalse(run_engine_suites.run(Broken("test_content"), strict=False, stream=StringIO()))
