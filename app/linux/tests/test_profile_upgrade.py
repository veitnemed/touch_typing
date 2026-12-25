"""Open ordinary profiles written by released Linux engines, save again and restart."""
from contextlib import closing
from catalog_expectations import CODE_MISSIONS, CORE_CODE, PUBLIC_COUNT
import hashlib
import json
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

    def test_352_legacy_shortcut_names_categories_and_weights_survive(self):
        with tempfile.TemporaryDirectory() as home, patch.dict(os.environ, HOME=home, XDG_DATA_HOME=home,
                XDG_CONFIG_HOME=home, NABIRASHKA_DEV_PROFILE=""):
            root = Path(home)
            with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(self.old_engine(root, "3.5.2"))), closing(Engine()) as old:
                old.call("configure", layout="EN", platform="linux")
                saved = old.call("shortcut-preset-save", title="Старый набор",
                    items=[dict(id="recorded/legacy", weight=3), dict(id="edit-copy", weight=2)],
                    recorded=[dict(id="recorded/legacy", keys="LAlt+F9")])
                preset_id = saved["selectedId"]
                preset = next(item for item in saved["presets"] if item["id"] == preset_id)
                original = [(item["id"], item["keys"], item["legacyWeight"]) for item in preset["items"]]
                self.assertFalse(preset["canRecall"])
            with closing(Engine()) as current:
                current.call("configure", layout="EN", platform="linux")
                preset = next(item for item in current.call("shortcut-presets")["presets"] if item["id"] == preset_id)
                self.assertEqual([(i["id"], i["keys"], i["legacyWeight"]) for i in preset["items"]], original)
                self.assertFalse(preset["canRecall"])
                current.call("shortcut-start", preset=preset_id)
                current.call("shortcut-preset-save", id=preset_id, title=preset["title"],
                    items=[dict(id=original[0][0], weight=3, customTitle="Открыть архив", customCategory="Windows"),
                           dict(id=original[1][0], weight=2)])
            with closing(Engine()) as reopened:
                reopened.call("configure", layout="EN", platform="linux")
                preset = next(item for item in reopened.call("shortcut-presets")["presets"] if item["id"] == preset_id)
                self.assertTrue(preset["canRecall"])
                self.assertEqual([(i["id"], i["keys"], i["legacyWeight"]) for i in preset["items"]], original)
                self.assertEqual((preset["items"][0]["customTitle"], preset["items"][0]["category"]), ("Открыть архив", "Windows"))
                self.assertTrue(reopened.call("shortcut-start", preset=preset_id, namesOnly=True)["namesOnly"])

    def ordinary_courses(self, engine):
        catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        self.assertFalse(catalog["legacyTraining"])
        cards = {(course["id"], group): [item["id"] for item in course.get(group, []) if item["available"]]
                 for course in catalog["classes"] for group in ("assignments", "terminalLessons")}
        cards[("code", "workshops")] = [item["id"] for item in catalog["selection"]["lessons"] if item["available"]]
        return cards

    def workshop_card(self, engine, name):
        catalog = engine.call("lab-catalog", desktopProfile="ubuntu", menuOnly=True)
        lessons = catalog["selection"]["lessons"]
        return next(lesson for lesson in lessons if lesson["id"] == name)

    def catalog_record(self, engine, name="diagnostics"):
        return self.workshop_card(engine, name)["best"]

    @staticmethod
    def tap(engine, chord):
        for key in chord.split("+"):
            engine.call("selection-key", key=key, pressed=True, repeat=False)
        for key in reversed(chord.split("+")):
            result = engine.call("selection-key", key=key, pressed=False, repeat=False)
        return result

    def finish_workshop(self, engine, lesson, *, legacy=False):
        state = engine.call("selection-start", id=lesson, desktopProfile="ubuntu")
        for step in range(20):
            if legacy and step and step % 4 == 0:
                self.assertEqual("Проект готов", state["task"])
                state = self.tap(engine, "Enter")
            if legacy and lesson == "diagnostics":
                # The old lesson only offered an F8 marker and a missing comma.
                path = ["," if "запятую" in state["task"] else "F8"]
            else:
                path = gestures(state, "ubuntu")
            for chord in path:
                state = self.tap(engine, chord)
            self.assertEqual(step + 1, state["solved"], state["task"])
        self.assertTrue(state["finished"] and state["report"]["saved"])
        record = self.catalog_record(engine, lesson)
        self.assertEqual((100, 0), (record["accuracy"], record["errors"]))
        return record

    def test_old_typing_history_custom_text_and_shortcut_survive_first_write_and_restart(self):
        for version in ("2.6.0", "2.8.0", "2.8.4", "2.8.6", "2.8.8", "2.8.9", "2.8.10",
                        "2.8.12", "2.8.14", "2.9.0"):
            with self.subTest(version=version), tempfile.TemporaryDirectory() as home, patch.dict(
                    os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home,
                    NABIRASHKA_DEV_PROFILE="", TOUCH_TYPING_QA_LEGACY_LIVE="0"):
                self.upgrade_legacy(Path(home), version)

    def test_interrupted_first_lesson_from_260_offers_the_actual_missed_key_without_fake_accuracy(self):
        with tempfile.TemporaryDirectory() as home, patch.dict(
                os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home, NABIRASHKA_DEV_PROFILE=""):
            root = Path(home)
            with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(self.old_engine(root, "2.6.0"))), closing(Engine()) as old:
                old.call("configure", layout="EN", platform="linux")
                state = old.call("typing-start", mode="lesson:stamina-en-25", layout="EN")
                expected = state["after"][0].upper()
                self.assertIn(expected, "DFJK")
                old.call("typing-key", text="x", layout="EN")
                old.call("typing-pause")
                old.call("typing-stop")
            folder = root / "TouchTypingStudio"
            profile = folder / "progress.xml"
            evidence = ElementTree.parse(profile).findtext("Results/TypingResult/ErrorEvidence")
            self.assertTrue(evidence)
            for _ in range(2):
                with closing(Engine()) as current:
                    view = current.call("configure", layout="EN", platform="linux", freshAttempts=True)
                    row, = view["typingHistory"]
                    self.assertEqual((0, 1), (row["count"], row["errors"]))
                    self.assertEqual({}, current.call("typing-key-accuracy", layout="EN"))
                    self.assertEqual({expected: {"historyMisses": 1}}, current.call(
                        "typing-key-accuracy", layout="EN", layer="base", includeHistory=True))
                    self.assertFalse((folder / "typing-key-accuracy.v1.json").exists())
                    current.call("settings", hands=True)
                self.assertEqual(evidence, ElementTree.parse(profile).findtext("Results/TypingResult/ErrorEvidence"))

    def upgrade_legacy(self, root, version):
        workshops = version in {"2.8.14", "2.9.0"}
        with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(self.old_engine(root, version))), closing(Engine()) as old:
            old.call("configure", layout="EN", platform="linux")
            old.call("settings", keys=False, hands=False, monochromeKeyboard=True)
            cmd = old.call("shortcut-save", title="Команда ученика", group="Личные", keys="Ctrl+Y")["selectedId"]
            preset = old.call("shortcut-preset-save", id="", title="Правка текста",
                              items=[dict(id=cmd, weight=2), dict(id="edit-paste", weight=1)])["selectedId"]
            item = old.call("typing-save-set", title="Проба", content="abc " * 15)["typing"]["sets"][-1]
            state = old.call("typing-start", mode=item["id"], layout="EN", cycles=1)
            for _ in range(2000):
                if state["finished"]:
                    break
                state = old.call("typing-key", text=state["after"][0], layout="EN")
            self.assertTrue(state["finished"])
            history, = old.call("library")["typingHistory"]
            self.assertEqual(("Проба", 0), (history["lesson"], history["errors"]))
            self.assertGreater(history["count"], 0)
            if workshops:
                courses = self.ordinary_courses(old)
                self.assertEqual(6 if version == "2.8.14" else 76, sum(map(len, courses.values())))
                cells = self.finish_workshop(old, "run-cells", legacy=True)
                marker = self.finish_workshop(old, "diagnostics", legacy=True)
            self.assertFalse(old.storage_error)

        def check_saved(engine, hands):
            view = engine.call("configure", layout="EN", platform="linux", freshAttempts=True)
            self.assertFalse(engine.storage_error)
            self.assertEqual((False, hands, True), (view["showKeys"], view["showHands"], view["monochromeKeyboard"]))
            self.assertIn(item, view["typing"]["sets"])
            row, = view["typingHistory"]
            for key in ("lesson", "count", "errors", "accuracy", "date", "seconds", "speed"):
                self.assertEqual(history[key], row[key], key)
            found, = [p for p in engine.call("shortcut-presets")["presets"] if p["id"] == preset]
            self.assertEqual(found["title"], "Правка текста")
            self.assertEqual([(cmd, 2), ("edit-paste", 1)], [(p["id"], p["legacyWeight"]) for p in found["items"]])
            action = found["items"][0]
            self.assertEqual(("Ctrl+Y", "Команда ученика", True), (action["keys"], action["title"], action["available"]))

        with closing(Engine()) as current:
            check_saved(current, hands=False)
            if workshops:
                active = self.ordinary_courses(current)
                self.assertEqual(PUBLIC_COUNT, sum(map(len, active.values())))
                for group, cards in courses.items():
                    self.assertEqual(cards, [card for card in active[group] if card in cards], group)
                self.assertEqual(cells, self.catalog_record(current, "run-cells"))
                self.assertIsNone(self.catalog_record(current))
                self.assertEqual(marker, self.workshop_card(current, "diagnostics")["earlierDrill"])
                self.assertIsNone(self.workshop_card(current, "run-cells").get("earlierDrill"))
                problems = self.finish_workshop(current, "diagnostics")
            current.call("settings", hands=True)
            self.assertFalse(current.storage_error)
        with closing(Engine()) as reopened:
            check_saved(reopened, hands=True)
            if workshops:
                self.assertEqual(cells, self.catalog_record(reopened, "run-cells"))
                self.assertEqual(problems, self.catalog_record(reopened))
                self.assertEqual(marker, self.workshop_card(reopened, "diagnostics")["earlierDrill"])
                # The two diagnostics editions have distinct goals and independent records.
                profile = ElementTree.parse(root / "TouchTypingStudio" / "progress.xml")
                records = {r.findtext("Lesson"): r.find("Best") for r in
                           profile.findall("./EditorLessonBests/EditorLessonRecord")}
                for key, record in (("diagnostics", marker), ("diagnostics-problems", problems)):
                    row = records[key]
                    self.assertEqual(("20", "0", record["seconds"]),
                                     (row.findtext("Correct"), row.findtext("Errors"), float(row.findtext("Seconds"))))
            start = reopened.call("typing-start", mode=item["id"], layout="EN", cycles=1)
            self.assertEqual((0, 0), (start["progressDone"], start["errors"]))
            reopened.call("typing-stop")

    def test_saved_custom_lesson_survives_upgrade_edit_and_restart_without_replacing_the_plan(self):
        # The two passages have different lengths. The engine draws the order,
        # so use its actual first character and compare every subsequent one.
        home = self.enterContext(tempfile.TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, HOME=home, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home,
                                     NABIRASHKA_DEV_PROFILE="", TOUCH_TYPING_QA_LEGACY_LIVE="0"))
        root = Path(home)
        profile = root / "TouchTypingStudio/progress.xml"
        passages = ("река поле " * 39 + "три облака", "море река " * 49 + "два облака")
        source = "\n\n".join(passages)
        replacement = "книга " * 70 + "ночь"
        title = "Два отрывка"

        def open_desktop(engine):
            return engine.call("configure", layout="RU", platform="linux", freshAttempts=True)["typing"]

        with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(self.old_engine(root, "3.3.15"))), closing(Engine()) as old:
            open_desktop(old)
            item, = old.call("typing-save-set", title=title, content=source)["typing"]["sets"]
            before = old.call("typing-start", mode=item["id"], cycles=2, layout="RU")
            first, second = passages if before["after"][0] == passages[0][0] else passages[::-1]
            self.assertEqual([len(first), len(second)], before["cycleLengths"])
            for position, char in enumerate(first + second[:7]):
                self.assertEqual(char, before["after"][0])
                if position == 1:
                    self.assertEqual(1, old.call("typing-key", text="я", layout="RU")["progressDone"])
                before = old.call("typing-key", text=char, layout="RU")
            self.assertEqual((2, len(first) + 7, 900, 1),
                             tuple(before[key] for key in ("cycle", "progressDone", "progressTotal", "errors")))
            old.call("typing-pause", layout="RU")
            old.call("typing-suspend", layout="RU", saveForLater=True)
            saved = old.call("library")["typing"]["savedClassic"]
            self.assertEqual(before["id"], saved["id"])
        snapshot = ElementTree.parse(profile)
        self.assertEqual([], snapshot.findall("Results/TypingResult"))
        draft = snapshot.findtext("ClassicTypingDraft")
        self.assertEqual([first, second], ["".join(cycle) for cycle in json.loads(draft)["plan"]["cycles"]])

        with closing(Engine()) as current:
            catalog = open_desktop(current)
            self.assertEqual([item], catalog["sets"])
            self.assertEqual(saved, catalog["savedClassic"])
            changed = current.call("typing-save-set", id=item["id"].removeprefix("set:"), title=title,
                                   content=replacement)["typing"]
            self.assertEqual([dict(item, content=replacement)], changed["sets"])
            self.assertEqual(saved, changed["savedClassic"])
        self.assertEqual(draft, ElementTree.parse(profile).findtext("ClassicTypingDraft"))

        with closing(Engine()) as resumed:
            self.assertEqual(saved, open_desktop(resumed)["savedClassic"])
            state = resumed.call("typing-continue", layout="RU", id=saved["id"], revision=saved["revision"])
            for field in ("id", "mode", "cycle", "cycles", "cycleLengths", "progressDone", "progressTotal",
                          "progressFraction", "after", "before", "errors", "expected", "round", "topMistakes"):
                self.assertEqual(before[field], state[field], field)
            for char in second[7:]:
                self.assertEqual(char, state["after"][0])
                state = resumed.call("typing-key", text=char, layout="RU")
            self.assertTrue(state["finished"])
            resumed.call("typing-stop")
        with closing(Engine()) as reopened:
            final = open_desktop(reopened)
            self.assertIsNone(final["savedClassic"])
            self.assertEqual(changed["sets"], final["sets"])
            row, = reopened.call("library")["typingHistory"]
            self.assertEqual((900, 1), (row["count"], row["errors"]))
        result, = ElementTree.parse(profile).findall("Results/TypingResult")
        self.assertEqual((saved["id"], "true", "900", "1"),
                         tuple(result.findtext(key) for key in ("PracticeAttemptId", "Completed", "Count", "Errors")))

    def test_stable_to_current_to_restart_with_real_records_and_settings(self):
        for version in ("2.9.39", "2.9.46", "3.0.0", "3.1.10", "3.3.14", "3.3.15"):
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
            journal = tuple(map(int, version.split("."))) >= (3, 1, 9)
            self.assertEqual(77 if journal else 76, sum(map(len, original.values())))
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
            self.assertEqual(CODE_MISSIONS if journal else CORE_CODE, original["code", "assignments"])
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
