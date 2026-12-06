"""The optional paint flag persists with old profiles and atomic settings writes."""
from contextlib import closing
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from platform_linux import Engine


class PaintSettings(unittest.TestCase):
    def test_code_splash_defaults_on_in_old_profiles_and_persists_independently(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root):
            profile = Path(root) / "TouchTypingStudio-QA" / "progress.xml"
            profile.parent.mkdir()
            profile.write_text('<StudioProfile><TypingVisualEffects>false</TypingVisualEffects></StudioProfile>')
            with closing(Engine(verify=True)) as engine:
                self.assertTrue(engine.call("library")["typingCodeSplash"])
                self.assertFalse(engine.call("settings", typingCodeSplash=False, typingPaint=True)["typingCodeSplash"])
            with closing(Engine(verify=True)) as engine:
                live = engine.call("library")
                self.assertFalse(live["typingCodeSplash"])
                self.assertTrue(live["typingPaint"])
                self.assertFalse(live["typingVisualEffects"])
                gate = profile.with_suffix(".xml.writing")
                gate.mkdir()
                try:
                    self.assertFalse(engine.call("settings", typingCodeSplash=True)["typingCodeSplash"])
                    self.assertTrue(engine.storage_error)
                    self.assertIn("<TypingCodeSplash>false</TypingCodeSplash>", profile.read_text())
                finally:
                    gate.rmdir()
                self.assertTrue(engine.call("settings", typingCodeSplash=True)["typingCodeSplash"])

    def test_paint_defaults_off_and_persists_without_changing_training_options(self):
        with TemporaryDirectory() as root, patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=root):
            profile = Path(root) / "TouchTypingStudio-QA" / "progress.xml"
            profile.parent.mkdir()
            profile.write_text('<StudioProfile><ShowKeys>false</ShowKeys><TypingSounds>true</TypingSounds></StudioProfile>')
            with closing(Engine(verify=True)) as engine:
                before = engine.call("library")
                self.assertFalse(before["typingPaint"])
                enabled = engine.call("settings", typingPaint=True, typingVisualEffects=False)
                self.assertTrue(enabled["typingPaint"])
                self.assertFalse(enabled["showKeys"])
                self.assertTrue(enabled["typingSounds"])
                self.assertFalse(enabled["typingVisualEffects"])
                self.assertTrue(engine.call("library")["typingPaint"])
            with closing(Engine(verify=True)) as engine:
                self.assertTrue(engine.call("library")["typingPaint"])
                self.assertFalse(engine.call("library")["typingVisualEffects"])
                gate = profile.with_suffix(".xml.writing")
                gate.mkdir()
                try:
                    engine.call("settings", typingPaint=False)
                    self.assertTrue(engine.storage_error)
                    self.assertIn("<TypingPaint>true</TypingPaint>", profile.read_text())
                    self.assertTrue(engine.call("library")["typingPaint"])
                finally:
                    gate.rmdir()
                self.assertFalse(engine.call("settings", typingPaint=False)["typingPaint"])
