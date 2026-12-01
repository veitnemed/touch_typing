"""Exercise endless mixed practice through the ordinary Live keyboard protocol."""
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

from platform_linux import Engine, EngineError
from test_editor_course import enter
from test_project_file_practice import active, chord


class CircleTest(unittest.TestCase):
    def setUp(self):
        temp = self.enterContext(TemporaryDirectory())
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=temp))
        self.path = Path(temp) / "TouchTypingStudio-QA/progress.xml"
        self.e = self.engine()

    def engine(self):
        engine = Engine(verify=True)
        self.addCleanup(engine.close)
        return engine

    def start(self, e, platform="linux", layout="EN", seed=17, native=True):
        e.call("configure", platform=platform, layout=layout)
        e.call("lab-start", app="workday", desktopProfile="windows", mode="sandbox", level=0,
               routeKind="circle", nativeEnglishInput=native, physicalHands=True,
               **({"seed": seed} if seed is not None else {}))
        return e.call("lab-resume")

    def step(self, e, state):
        task = state["task"]
        stroke = task["physicalKeys"] or task["keys"]
        if task["id"] == "circle-start-search":
            enter(e, task["text"])
            state = e.call("lab-state")
            self.assertEqual(state["scene"]["startQuery"], task["text"])
            self.assertEqual(state["scene"]["startApps"], [task["text"]])
        elif task["id"] == "circle-folder-open":
            entries = active(state)["entries"]
            self.assertGreaterEqual(len(entries), 2)
            for _ in entries:
                window = active(state)
                if window["entries"][window["optionIndex"]]["title"] == task["text"]:
                    break
                state = chord(e, "Down")
            else:
                self.fail(f'Folder {task["text"]} not found in {entries}')
            state = chord(e, "Enter")
        elif not stroke or task["id"] in ("code-rename-confirm", "palette-choose") and task["text"]:
            enter(e, task["text"])
            state = chord(e, stroke or "Enter")
        else:
            # Select an entry by reaching its preview; one navigation key
            # need not be enough when the variant puts it farther down the list.
            before = state["solved"]
            for _ in range(32 if task["keys"] in ("Down", "Tab") else 1):
                for keys in stroke.split(" → "):
                    state = chord(e, keys)
                if state["solved"] != before:
                    break
        return state

    def test_all_tracks_and_difficulties_repeat_with_real_scene_changes(self):
        for level, platform, layout, native in ((0, "linux", "EN", True), (1, "windows", "RU", False),
                                                (2, "linux", "EN", True)):
            with self.subTest(level=level):
                settings = self.e.call("circle-settings", windowsLevel=level, chromeLevel=level, codeLevel=level)
                prior = sum(settings[k + "Completed"] for k in ("code","windows","chrome"))
                s = self.start(self.e, platform, layout, native=native)
                routes, executed, project_states = [], set(), set()
                comparison = {}
                episodes = 10
                while s["circleCompleted"] < 2 * episodes:
                    if not routes or s["mission"] != routes[-1]: routes.append(s["mission"])
                    self.assertEqual((s["circleLevel"], s["routeKind"], s["actionLimit"], s["timeLimit"]),
                                     (level, "circle", 0, 0))
                    before = s
                    executed.add(s["task"]["id"])
                    s = self.step(self.e, s)
                    self.assertEqual(s["solved"], before["solved"] + 1, (before["task"], s["status"]))
                    self.check_project_action(before, s, project_states, comparison)
                self.assertEqual(len(set(routes[:episodes])), episodes)
                self.assertEqual(set(routes[:episodes]), set(routes[episodes:2 * episodes]))
                self.assertTrue({"win-start", "win-switch", "win-desktop", "win-maximize", "win-close", "new-tab",
                                 "navigate-pasted", "prev-tab", "circle-folder-picker", "circle-folder-open", "circle-run",
                                 "code-rename", "file-name-commit"}.issubset(executed))
                self.assertEqual(project_states, {"welcome", "picker", "open", "run", "split", "hidden", "reopened", "file", "left", "right", "unsplit", "closed"})
                if level:
                    self.assertIn("circle-start-search", executed)
                self.e.call("lab-stop")
                saved = self.e.call("circle-settings")
                self.assertEqual(sum(saved[k + "Completed"] for k in ("code","windows","chrome")), prior + 2 * episodes)
                doc = ET.parse(self.path)
                self.assertFalse(doc.findall("./LiveDrafts/LiveDraft"))
                self.assertFalse(doc.findall("./LabSessions/LabSessionRecord"))
                item, = self.e.call("practice-history")
                self.assertEqual((item["kind"], item["launch"]["routeKind"]), ("live", "circle"))
                state = self.e.call("lab-start", **item["launch"], seed=17)
                self.assertEqual((state["solved"], state["circleCompleted"]), (0, 0))
                self.e.call("lab-leave")

    @staticmethod
    def source_editor(window):
        return (window["tabs"][window["activeTab"]]["id"], window["url"], window["body"],
                window["bodyCursor"], window["bodyAnchor"])

    def check_project_action(self, before, state, witnessed, comparison):
        previous = before["scene"].get("circleProject")
        if before["circleTrack"] != "code" or not previous:
            return
        task = before["task"]["id"]
        earlier = active(before)
        if earlier["url"] == "welcome" and not previous["opened"]:
            witnessed.add("welcome")
        if task == "circle-folder-picker":
            window = active(state)
            self.assertEqual(window["url"], "welcome")
            self.assertIn(previous["path"], {entry["path"] for entry in window["entries"]})
            witnessed.add("picker")
        if task in ("circle-folder-open", "circle-project-open"):
            project = state["scene"]["circleProject"]
            self.assertTrue(project["opened"])
            self.assertEqual(active(state)["url"], project["file"])
            witnessed.add("open")
        if task == "circle-run":
            project = state["scene"]["circleProject"]
            window = active(state)
            terminal = state["scene"]["terminal"]["output"]
            self.assertTrue(project["lastOutput"].strip())
            self.assertEqual((earlier["url"], window["url"], window["focus"]),
                             (project["file"], project["file"], "terminal"))
            self.assertIn(project["lastOutput"].strip().splitlines()[-1], terminal)
            self.assertTrue(any("python" in line and project["file"].rsplit("/", 1)[-1] in line for line in terminal))
            witnessed.add("run")
        if before["mission"] == state["mission"]:
            window = active(state)
            if task == "split":
                comparison["source"] = self.source_editor(earlier)
                self.assertTrue(window["split"])
                self.assertEqual((window["group"], window["otherTab"]["id"]), (1, comparison["source"][0]))
                witnessed.add("split")
            if task == "sidebar":
                self.assertFalse(window["sidebar"])
                self.assertEqual(window["url"], earlier["url"])
                witnessed.add("hidden")
            if task == "explorer":
                self.assertTrue(window["sidebar"])
                self.assertEqual(window["focus"], "explorer")
                witnessed.add("reopened")
            if task == "file-name-commit":
                path = previous["targetDirectory"] + "/" + before["task"]["text"]
                self.assertTrue(window["comparisonSplit"])
                self.assertEqual((window["group"], window["id"], window["otherTab"]["url"], window["url"], window["body"]),
                                 (1, earlier["id"], previous["file"], path, ""))
                comparison["created"] = (window["tabs"][window["activeTab"]]["id"], path)
                witnessed.add("file")
            if task == "focus-editor":
                self.assertTrue(window["comparisonSplit"])
                self.assertEqual((window["group"], window["otherTab"]["id"], self.source_editor(window)),
                                 (0, comparison["created"][0], comparison["source"]))
                witnessed.add("left")
            if task == "focus-second":
                self.assertTrue(window["comparisonSplit"])
                self.assertEqual((window["group"], window["tabs"][window["activeTab"]]["id"], window["url"]),
                                 (1, *comparison["created"]))
                witnessed.add("right")
            if task == "close-tab" and earlier.get("comparisonSplit"):
                self.assertFalse(window["split"])
                self.assertEqual(self.source_editor(window), comparison["source"])
                self.assertNotIn(comparison["created"][0], {tab["id"] for tab in window["tabs"]})
                witnessed.add("unsplit")
        if task == "circle-folder-close":
            if before["circleCompleted"] == state["circleCompleted"]:
                self.assertEqual(active(state)["url"], "welcome")
            else:
                self.assertEqual(state["circleCompleted"], before["circleCompleted"] + 1)
            witnessed.add("closed")

    def test_relaunch_varies_both_episode_order_and_runnable_projects(self):
        self.e.call("circle-settings", windowsLevel=-1, chromeLevel=-1, codeLevel=1)

        def signature(seed):
            state = self.start(self.e, seed=seed)
            actions, projects = [], set()
            while state["circleCompleted"] < 4:
                task = state["task"]
                actions.append((state["mission"], task["id"]))
                before = state
                state = self.step(self.e, state)
                self.assertEqual(state["solved"], before["solved"] + 1, (task, state["status"]))
                if task["id"] == "circle-run":
                    project = state["scene"]["circleProject"]
                    projects.add((project["name"], project["lastOutput"]))
            self.e.call("lab-stop")
            self.assertTrue(projects)
            return tuple(actions), tuple(sorted(projects))

        self.assertEqual(signature(4), signature(4))
        launches = [signature(None) for _ in range(8)]
        self.assertGreater(len({order for order, _ in launches}), 1)
        self.assertGreater(len({projects for _, projects in launches}), 1)

    def test_retries_one_atomic_episode_after_storage_is_available(self):
        self.e.call("circle-settings", codeLevel=-1, chromeLevel=-1)
        state = self.start(self.e)
        # An existing directory at the staging path prevents atomic replacement.
        blocked = Path(str(self.path) + ".writing")
        blocked.mkdir()
        while state["circleCompleted"] == 0:
            state = self.step(self.e, state)
        self.assertTrue(state["saveError"])
        with self.assertRaises(EngineError):
            self.e.call("lab-leave")
        self.assertEqual(self.engine().call("circle-settings")["windowsCompleted"], 0)
        blocked.rmdir()
        self.e.call("lab-pause")
        self.assertEqual(self.e.call("circle-settings")["windowsCompleted"], 1)
        self.e.call("lab-leave")
        self.assertEqual(self.e.call("circle-settings")["windowsCompleted"], 1)

    def test_validation_shared_preferences_and_exact_credit(self):
        other = self.engine()
        initial = other.call("circle-settings")
        self.assertEqual(initial["windowsCompleted"], 0)
        with self.assertRaises(EngineError):
            self.e.call("circle-settings", windowsLevel=-1, chromeLevel=-1, codeLevel=-1)
        with self.assertRaises(EngineError):
            self.e.call("circle-settings", codeLevel=5)
        self.assertEqual(other.call("circle-settings"), initial)
        self.e.call("circle-settings", windowsLevel=2, chromeLevel=-1, codeLevel=-1)
        self.assertEqual(other.call("circle-settings")["windowsLevel"], 2)
        s = self.start(self.e)
        expected = s["task"]["id"]
        wrong = chord(self.e, "Ctrl+T")
        self.assertEqual((wrong["solved"], wrong["task"]["id"]), (0, expected))
        self.e.call("lab-pause")
        self.assertTrue(chord(self.e, "Enter")["paused"])
        s = self.e.call("lab-resume")
        while not s["circleCompleted"]:
            s = self.step(self.e, s)
        self.assertEqual(other.call("circle-settings")["windowsCompleted"], 1)
        self.e.call("lab-pause")
        self.e.call("lab-state")
        self.e.call("lab-stop")
        self.e.call("lab-leave")
        self.assertEqual(other.call("circle-settings")["windowsCompleted"], 1)
        profile = ET.parse(self.path)
        skills = profile.findall("./ShortcutHistory/ShortcutAttempt/Skill")
        self.assertTrue(skills and all(k.text.startswith("lab/windows/") for k in skills))
        self.assertEqual(self.start(other)["circleCompleted"], 0)
