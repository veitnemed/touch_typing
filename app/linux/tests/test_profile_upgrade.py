"""Upgrade a populated ordinary profile using the actual last stable Linux engine."""
from contextlib import closing
from catalog_expectations import CODE_MISSIONS, CORE_CODE, PUBLIC_COUNT
import hashlib
import os
from pathlib import Path
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import patch
from xml.etree import ElementTree

from platform_linux import Engine
from test_editor_workshop import gestures


@unittest.skipUnless(sys.platform.startswith("linux"), "Linux archives")
class ProfileUpgrade(unittest.TestCase):
    def old_engine(self, directory, version):
        root = Path(__file__).resolve().parents[3]
        archive = f"touch-typing-v{version}-linux-x64.tar.gz"
        checksums = dict(line.split()[::-1] for line in (root / ".github/desktop-baselines.sha256").read_text().splitlines())
        package = Path(os.environ["TOUCH_TYPING_BASELINE_DIR"]) / archive
        with package.open("rb") as source:
            self.assertEqual(hashlib.file_digest(source, "sha256").hexdigest(), checksums[archive])
        engine = "touch-typing-linux-x64/engine"
        with tarfile.open(package, "r:gz") as bundle:
            bundle.extractall(directory, filter="data",
                              members=(entry for entry in bundle if entry.name.startswith(engine + "/")))
        return directory / engine / "TouchTyping.Engine"

    def ordinary_courses(self, engine):
        catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        self.assertFalse(catalog["legacyTraining"])
        cards = {(course["id"], group): [item["id"] for item in course.get(group, []) if item["available"]]
                 for course in catalog["classes"] for group in ("assignments", "terminalLessons")}
        cards[("code", "workshops")] = [item["id"] for item in catalog["selection"]["lessons"] if item["available"]]
        return cards

    def catalog_record(self, engine):
        catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        lessons = catalog["selection"]["lessons"]
        return next(lesson["best"] for lesson in lessons if lesson["id"] == "diagnostics")

    @staticmethod
    def tap(engine, chord):
        for key in chord.split("+"):
            engine.call("selection-key", key=key, pressed=True, repeat=False)
        for key in reversed(chord.split("+")):
            result = engine.call("selection-key", key=key, pressed=False, repeat=False)
        return result

    def test_stable_to_current_to_restart_with_real_records_and_settings(self):
        for version in ("2.9.39", "2.9.46", "3.0.0"):
            with self.subTest(version=version):
                self.upgrade_profile(version)

    def upgrade_profile(self, version):
        # Ordinary production path, no "verify", no XML fixture, no personal data.
        root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.enterContext(patch.dict(os.environ, XDG_DATA_HOME=str(root), XDG_CONFIG_HOME=str(root / "config"),
                                     NABIRASHKA_DEV_PROFILE="", TOUCH_TYPING_QA_LEGACY_LIVE="0"))
        profile = root / "TouchTypingStudio" / "progress.xml"

        def skills():
            return {row.get("Key"): int(row.get("Solved")) for row in
                    ElementTree.parse(profile).findall("./LiveSkills/LiveSkillRecord")}

        with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(self.old_engine(root, version))), closing(Engine()) as old:
            original = self.ordinary_courses(old)
            self.assertEqual(76, sum(map(len, original.values())))
            old.call("settings", keys=False)
            preset = old.call("shortcut-preset-save", id="", title="Работа с буфером",
                              items=[dict(id="edit-copy", weight=2), dict(id="edit-paste", weight=1)])["selectedId"]
            library = old.call("typing-save-set", title="Короткая практика", content="abc " * 100)
            mode = library["typing"]["sets"][-1]["id"]
            old.call("typing-start", mode=mode, layout="EN")
            old.call("typing-key", text="a", layout="EN")
            old.call("typing-stop")
            state = old.call("selection-start", id="diagnostics", desktopProfile="ubuntu", practiceSeconds=600)
            for _ in range(20):
                for chord in gestures(state, "ubuntu"):
                    state = self.tap(old, chord)
            self.assertEqual((20, 1, 0), tuple(state["practice"][k] for k in ("solved", "completed", "errors")))
            final = old.call("selection-finish")
            self.assertFalse(final["practice"]["saveError"])
            old.call("selection-leave")
            best = self.catalog_record(old)
            self.assertIsNotNone(best)
        prior = skills()
        self.assertEqual((10, 10), (prior["ubuntu/issue"], prior["ubuntu/fix"]))

        def check_profile(engine):
            active = self.ordinary_courses(engine)
            self.assertEqual(PUBLIC_COUNT, sum(map(len, active.values())))
            self.assertEqual(CORE_CODE, original["code", "assignments"])
            self.assertEqual(CODE_MISSIONS, active["code", "assignments"])
            for group, cards in original.items():
                self.assertEqual(cards, [card for card in active[group] if card in cards], group)
            self.assertEqual(best, self.catalog_record(engine))
            library = engine.call("library")
            self.assertFalse(library["showKeys"])
            self.assertIn(mode, [entry["id"] for entry in library["typing"]["sets"]])
            shortcuts = engine.call("shortcut-presets")["presets"]
            self.assertEqual("Работа с буфером", next(p["title"] for p in shortcuts if p["id"] == preset))
            self.assertEqual({"correct": 1, "attempts": 1}, engine.call("typing-key-accuracy", layout="EN")["A"])

        with closing(Engine()) as current:
            check_profile(current)
            self.assertEqual(prior, skills())
            current.call("selection-start", id="diagnostics", desktopProfile="ubuntu", practiceSeconds=600)
            self.assertEqual(1, self.tap(current, "F8")["solved"])
            result = current.call("selection-finish")["practice"]
            self.assertEqual(1, result["skills"][0]["returning"])
            self.assertFalse(result["saveError"])
            current.call("selection-result")
            current.call("selection-leave")
        with closing(Engine()) as reopened:
            check_profile(reopened)
            self.assertEqual(prior | {"ubuntu/issue": 11}, skills())
