"""Manual training choices are independent and survive older profiles and other writers."""
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class ModeOptionsTest(unittest.TestCase):
    def test_options_are_scoped_atomic_and_persistent(self):
        with tempfile.TemporaryDirectory() as temp, patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": temp}):
            profile = Path(temp) / "TouchTypingStudio-QA/progress.xml"
            profile.parent.mkdir()
            profile.write_text("<StudioProfile><ShowKeys>true</ShowKeys></StudioProfile>")
            engine, second = Engine(verify=True), Engine(verify=True)
            try:
                def options(client, scope="typing", mode="Bilingual", **params):
                    return client.call("mode-options", scope=scope, mode=mode, **params)

                self.assertFalse(options(engine)["configured"])
                self.assertEqual(options(engine, "live", "windows/chrome")["length"], 0)
                options(engine, level=2, length=5)
                options(second, timer=3)
                combined = options(engine)
                self.assertEqual((combined["level"], combined["length"], combined["timer"]), (2, 5, 3))
                self.assertFalse(options(engine, mode="WordsEN")["configured"])
                options(second, "live", "windows/chrome", level=1, mission="chrome-test")
                self.assertFalse(options(engine, "live", "ubuntu/chrome")["configured"])
                self.assertFalse(options(engine, "shortcuts", "Bilingual")["configured"])
                with self.assertRaises(EngineError):
                    options(engine, level=1, timer=99)
                self.assertEqual(options(second), combined)
            finally:
                engine.close()
                second.close()
            reopened = Engine(verify=True)
            try:
                self.assertEqual(reopened.call("mode-options", scope="typing", mode="Bilingual"), combined)
                self.assertTrue(reopened.call("library")["showKeys"])
            finally:
                reopened.close()
