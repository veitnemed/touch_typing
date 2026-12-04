"""The ordinary Live cards must continue on real scene results, not on placeholders."""
import os
from tempfile import TemporaryDirectory
from time import monotonic, sleep
import unittest
from unittest.mock import patch

from platform_linux import Engine
from test_debug_day import png_fixture
from test_editor_course import advance as advance_editor, enter
from test_project_file_practice import active, chord
from test_chrome_tab_search import (BASICS_MISSION as TAB_REVIEW_BASICS, MISSION as TAB_REVIEW,
                                    MISSIONS as TAB_REVIEWS, advance_tabs, documents)

TERMINAL_FULL = (
    {"terminal-explore", "terminal-handoff", "terminal-backup", "terminal-investigate"},
    {"terminal-access", "terminal-catalog", "terminal-triage", "terminal-transfer"},
    {"terminal-revision", "terminal-snapshot", "terminal-incident", "terminal-changes"},
)
TERMINAL_PRACTICAL = "terminal-practical-incident"
TERMINAL_POWERSHELL = "terminal-powershell-diagnostic"


def terminal_course(desktop):
    return "terminal-delivery-sync-" + ("ps" if desktop == "windows" else "bash")

BASE_START = {
    "ubuntu": ("ubuntu-start", "ubuntu-research", "ubuntu-briefing"),
    "windows": ("windows-desktop-0", "windows-desktop-1", "windows-desktop-2"),
    "chrome": ("chrome-reader", "chrome-library", "chrome-review"),
    "code": ("code-guide", "code-refactor", "code-handover"),
    "terminal": (TERMINAL_PRACTICAL,) * 3,
    "workday/ubuntu": ("workday-report", "workday-analysis", "workday-handover"),
    "workday/windows": ("workday-windows-0", "workday-windows-1", "workday-windows-2"),
}


def options(app, level, desktop, **overrides):
    return dict(app=app, level=level, mode="sandbox", guidance="guided", desktopProfile=desktop,
                softFinish=True, combinedLimits=True, preserveDraft=True, nativeEnglishInput=True,
                seed=0) | overrides


def begin(e, app, level=0, desktop="ubuntu", **overrides):
    e.call("lab-start", **options(app, level, desktop, **{"routeKind": "course"} | overrides))
    return e.call("lab-resume")


def advance(e, s):
    if s["mission"] in TAB_REVIEWS:
        return advance_tabs(e, s)
    if s["app"] == "code":
        return advance_editor(e, s)
    if s["task"]["id"] == "terminal-interrupt":
        deadline = monotonic() + 8
        while not s["scene"]["terminal"]["logIncidentArrived"] and monotonic() < deadline:
            sleep(.09)
            s = e.call("lab-state")
        assert s["scene"]["terminal"]["logIncidentArrived"], s["scene"]["terminal"]
    task = s["task"]
    before = s["solved"]
    key = task["keys"]
    if task["id"] == "disk-capacity-verdict":
        from test_terminal_disk_space import visible_capacity
        needed, free = visible_capacity(s["scene"]["terminal"]["output"], s["desktopProfile"] == "windows")
        return chord(e, "2" if free >= needed else "1")
    if task["id"] == "project-search-submit":
        enter(e, task["text"])
    if key:
        for _ in range(35 if key in ("Down", "Tab") else 1):
            state = chord(e, key, png_fixture() if task["id"] == "debug-window-shot" else "")
            if state["solved"] > before:
                break
    else:
        if task["id"].startswith("open-"):
            # Application goals name a target; their explicit submit opens
            # the named app, which must actually become the active window.
            assert not s["scene"].get("overview") or s["scene"].get("search", "") == ""
        enter(e, task["text"])
        state = e.call("lab-state") if task["id"] == "file-search-query" else chord(e, "Enter")
    assert state["solved"] == before + 1, (s["mission"], task, state["status"], state["scene"]["layout"])
    return state


class LiveRoutePolicyTests(unittest.TestCase):
    def run_profile(self, callback, desktop="ubuntu"):
        with TemporaryDirectory() as root, patch.dict(os.environ, {"TOUCH_TYPING_QA_DATA_ROOT": root}):
            e = Engine(verify=True)
            try:
                e.call("configure", platform="windows" if desktop == "windows" else "linux", layout="EN")
                return callback(e)
            finally:
                e.close()

    def test_custom_layout_chord_checks_both_hands_on_release(self):
        def check(e):
            e.call("configure", platform="linux", layout="RU", forward="Ctrl+Shift")
            state = begin(e, "terminal", desktop="ubuntu", physicalHands=True,
                          nativeEnglishInput=False, layout="RU")
            self.assertEqual(state["task"]["physicalKeys"], "LCtrl+RShift")
            rejected = chord(e, "LCtrl+LShift")
            self.assertEqual(rejected["solved"], 0)
            self.assertEqual(rejected["scene"]["layout"], "RU")
            accepted = chord(e, "RCtrl+LShift")
            self.assertEqual(accepted["solved"], 1)
            self.assertEqual(accepted["scene"]["layout"], "EN")
        self.run_profile(check)

    def test_two_hand_chords_in_chrome_require_the_free_hand(self):
        for desktop in ("ubuntu", "windows"):
            def check(e):
                state = begin(e, "chrome", desktop=desktop, singleSession=True, physicalHands=True)
                self.assertEqual(state["task"]["physicalKeys"], "LCtrl+L")
                blocked = chord(e, "RCtrl+L")
                self.assertEqual(blocked["solved"], 0)
                self.assertEqual(blocked["scene"], state["scene"])
                self.assertIn("левый Ctrl", blocked["status"])
                state = chord(e, "LCtrl+L")
                self.assertEqual(state["task"]["physicalKeys"], "RCtrl+C")
                for key in ("LCtrl", "C", "C"):
                    blocked = e.call("lab-key", key=key, pressed=True)
                self.assertEqual(blocked["solved"], 1)
                self.assertEqual(blocked["errors"], state["errors"] + 1)
                self.assertIn("правый Ctrl", blocked["status"])
                e.call("lab-key", key="C", pressed=False)
                e.call("lab-key", key="LCtrl", pressed=False)
                self.assertEqual(chord(e, "RCtrl+C")["solved"], 2)
            with self.subTest(desktop=desktop):
                self.run_profile(check, desktop)

    def test_quick_terminal_exit_starts_fresh_and_preserves_prior_records(self):
        for desktop in ("ubuntu", "windows"):
            def check(e):
                old = advance(e, begin(e, "terminal", desktop=desktop))
                e.call("lab-stop")
                drafts = e.call("lab-catalog")["drafts"]
                self.assertTrue(drafts)
                fresh = begin(e, "terminal", desktop=desktop, singleSession=True, **{"continue": True})
                self.assertEqual(fresh["solved"], 0)
                fresh = advance(e, fresh)
                e.call("lab-pause")
                self.assertEqual(e.call("lab-catalog")["drafts"], drafts)
                self.assertEqual(e.call("lab-resume")["solved"], 1)
                e.call("lab-leave")
                self.assertIsNone(e.call("lab-state"))
                self.assertEqual(begin(e, "terminal", desktop=desktop, singleSession=True)["solved"], 0)
                e.call("lab-leave")
                self.assertEqual(begin(e, "terminal", desktop=desktop, **{"continue": True})["solved"], old["solved"])
            with self.subTest(desktop=desktop):
                self.run_profile(check, desktop)

    def test_chrome_level_zero_reaches_tab_review_with_selected_40_action_limit(self):
        old_basics = {"chrome-reader", "chrome-sources", "chrome-return", "chrome-report",
            "chrome-docs-reference", "chrome-download-verify", "chrome-search-clone", "chrome-project-file-inbox"}
        for desktop in ("ubuntu", "windows"):
            with self.subTest(desktop=desktop):
                def check(e):
                    missions = {m["id"]: m for m in e.call("lab-catalog", desktopProfile=desktop)["missions"]}
                    self.assertTrue(old_basics <= {k for k, m in missions.items() if m["app"] == "chrome" and m["level"] == 0})
                    self.assertEqual((missions[TAB_REVIEW_BASICS]["level"], missions[TAB_REVIEW]["level"]), (0, 1))
                    encountered = []
                    for session in range(1, 7):
                        s = begin(e, "chrome", desktop=desktop, adaptiveGuide=True, actionLimit=40)
                        self.assertEqual((s["level"], s["routeKind"], s["actionLimit"], s["timeLimit"]), (0, "course", 40, 0))
                        self.assertNotIn(s["mission"], TAB_REVIEWS)
                        if session == 1:
                            self.assertEqual(s["mission"], "chrome-reader")
                        for _ in range(41):
                            if s["limitDecisionPending"] or s["finished"]:
                                break
                            mission = s["mission"]
                            if not encountered or encountered[-1] != mission:
                                encountered.append(mission)
                            if mission == TAB_REVIEW_BASICS:
                                published = s["solved"]
                                current, _, _, _ = documents(s)
                                self.assertEqual((len(active(s)["tabs"]), s["scenarioLength"]), (8,10))
                                s = advance(e, s)
                                self.assertEqual((s["solved"],active(s)["focus"]), (published+1,"tab-search"))
                                s = advance(e, s)
                                self.assertEqual((s["solved"],active(s)["url"]), (published+2,current["url"]))
                                self.assertTrue(e.call("lab-stop")["saved"])
                                s = begin(e,"chrome",desktop=desktop,adaptiveGuide=True,**{"continue": True})
                                self.assertEqual((s["mission"],s["solved"],active(s)["url"]),
                                                 (TAB_REVIEW_BASICS,published+2,current["url"]))
                                while s["mission"] == TAB_REVIEW_BASICS and not s["limitDecisionPending"]:
                                    s = advance(e,s)
                                self.assertEqual(s["solved"], published+10)
                                self.assertNotEqual(s["mission"], TAB_REVIEW_BASICS)
                                self.assertFalse(s["finished"])
                                self.assertIn("chrome-reader", encountered)
                                print(f"Chrome {desktop} ordinary 40 actions: tab review on session {session}, after {published} actions.")
                                return
                            s = advance(e, s)
                        self.assertTrue(s["finished"] or s["limitDecisionPending"])
                        if not s["finished"]:
                            s = e.call("lab-limit-choice", choice="finish")
                            self.assertTrue(s["finished"])
                    self.fail(f"Default Chrome course did not reach tab review: {encountered}")
                self.run_profile(check, desktop)

    def test_all_default_cards_start_foundation_and_progress_past_it(self):
        observations = []
        for desktop in ("ubuntu", "windows"):
            for app in (desktop, "chrome", "code", "terminal", "workday"):
                for level in range(3):
                    with self.subTest(desktop=desktop, app=app, level=level):
                        def check(e):
                            catalog = e.call("lab-catalog", desktopProfile=desktop)
                            ids = {m["id"] for m in catalog["missions"] if m["app"] == app and m["level"] == level}
                            first = (terminal_course(desktop) if app == "terminal" else
                                     BASE_START[f"workday/{desktop}" if app == "workday" else app][level])
                            # An explicit 100 allows a full first route even in
                            # advanced Workday instead of overriding the cap.
                            limits = {} if level == 0 else {"actionLimit": 100}
                            s = begin(e, app, level, desktop, **limits)
                            self.assertEqual((s["mission"], s["routeKind"], s["timeLimit"], s["actionLimit"]),
                                             (first, "course", 0, limits.get("actionLimit", 0)))
                            start_length = s["scenarioLength"]
                            if app == "terminal":
                                ids |= {m["id"] for m in catalog["missions"] if m["app"] == "terminal"
                                        and m["desktopProfile"] == desktop}
                                seen = {first}
                                for _ in range(30):
                                    s = advance(e, s); seen.add(s["mission"])
                                self.assertEqual((s["solved"], s["finished"]), (30, False))
                                self.assertTrue(seen <= ids and len(seen) >= 5, seen)
                                observations.append(f"{desktop}/{app}/{level}: {first} → {s['mission']}, 30 квитанций")
                                return
                            visited = [first]
                            for _ in range(max(30, start_length + 1)):
                                if s["limitDecisionPending"]:
                                    # A rehearsal may have a more verbose first
                                    # phase on a different key profile. Respect
                                    # the cap rather than forcing an extra credit.
                                    self.fail((app, level, start_length, s["solved"]))
                                old_section = s["scenarioStep"]
                                s = advance(e, s)
                                if s["mission"] != visited[-1] or s["scenarioStep"] < old_section:
                                    visited.append(s["mission"])
                            self.assertFalse(s["finished"])
                            self.assertGreaterEqual(len(visited), 2)
                            self.assertTrue(set(visited) <= ids)
                            # Windows basic routes can finish two distinct
                            # sections before the twentieth action.
                            if len(ids) > 1:
                                self.assertNotEqual(visited[1], first)
                            observations.append(f"{desktop}/{app}/{level}: {first}({start_length}) → " +
                                                " → ".join(visited[1:]) + f" ({s['solved']} credited)")
                        self.run_profile(check, desktop)
        self.assertEqual(len(observations), 30)
        print("\nCourse checks (" + str(len(observations)) + ")\n" + "\n".join(observations))

    def test_all_twelve_original_terminal_workflows_remain_directly_selectable(self):
        for desktop in ("ubuntu", "windows"):
            for level, original in enumerate(TERMINAL_FULL):
                with self.subTest(desktop=desktop, level=level):
                    def check(e):
                        # Windows ordinary practice is PowerShell. Its manual catalog still exposes
                        # the old Bash lessons under a precise label, not disguised as PowerShell.
                        catalog = e.call("lab-catalog", desktopProfile=desktop)
                        ids = {m["id"] for m in catalog["missions"] if m["app"] == "terminal" and m["level"] == level}
                        self.assertTrue(original <= ids)
                        if desktop == "windows":
                            self.assertTrue(all(m["title"].startswith("Bash (учебный Ubuntu) · ")
                                                for m in catalog["missions"] if m["id"] in original))
                        self.assertFalse(set.union(*[ids for i, ids in enumerate(TERMINAL_FULL) if i != level]) & ids)
                        for mission in sorted(original):
                            s = begin(e, "terminal", level, desktop, routeKind="mission", mission=mission,
                                      actionLimit=0, seconds=0)
                            self.assertGreaterEqual(s["scenarioLength"], 20)
                            for _ in range(s["scenarioLength"]):
                                self.assertEqual(s["mission"], mission)
                                card = s.get("commandTheory")
                                if s["task"]["id"].startswith("command/"):
                                    self.assertTrue(card and card["shell"] == "Bash" and
                                                    all(card.get(part) for part in ("title","why","observe")), s["task"])
                                else:
                                    self.assertIsNone(card, s["task"])
                                s = advance(e, s)
                            self.assertTrue(s["finished"] and e.call("lab-result")["completed"], mission)
                    self.run_profile(check, desktop)

    def test_history_chooses_a_different_established_route_and_preserves_the_old_draft(self):
        for desktop in ("ubuntu", "windows"):
            for app in (desktop, "chrome", "code", "terminal", "workday"):
                with self.subTest(desktop=desktop, app=app):
                    def check(e):
                        profile = "ubuntu" if app == "terminal" else desktop
                        old = "terminal-explore" if app == "terminal" else BASE_START[
                            f"workday/{desktop}" if app == "workday" else app][0]
                        e.call("lab-start", **options(app, 0, profile, mission=old, actionLimit=0, seconds=0))
                        used = advance(e, e.call("lab-resume"))
                        self.assertTrue(e.call("lab-stop")["saved"])
                        fresh = begin(e, app, desktop=profile)
                        self.assertNotEqual(fresh["mission"], old)
                        self.assertEqual((fresh["solved"], fresh["actionLimit"]), (0, 0))
                        self.assertFalse(fresh["mission"].startswith(("code-notebook-", "code-project-file-", "terminal-essentials-")))
                        advance(e, fresh)
                        self.assertTrue(e.call("lab-stop")["saved"])
                        restored = begin(e, app, desktop=profile, **{"continue": True})
                        self.assertEqual((restored["mission"], restored["solved"], restored["task"]),
                                         (old, used["solved"], used["task"]))
                        self.assertEqual((restored["routeKind"], restored["actionLimit"], restored["timeLimit"]), ("", 0, 0))
                    self.run_profile(check, desktop)

    def test_finite_selection_and_both_budget_choices(self):
        def check(e):
            s = begin(e, "chrome", routeKind="mission", mission="chrome-reader", actionLimit=100, seconds=180)
            length = s["scenarioLength"]
            for _ in range(length):
                s = advance(e, s)
            self.assertEqual((s["solved"], s["routeKind"], s["mission"], s["finished"]),
                             (length, "mission", "chrome-reader", True))
            self.assertTrue(e.call("lab-result")["completed"])
            s = begin(e, "chrome", actionLimit=20, seconds=180)
            while s["solved"] < 20:
                s = advance(e, s)
            self.assertEqual((s["limitReached"], s["limitDecisionPending"], s["paused"]), ("actions", True, True))
            e.call("lab-limit-choice", choice="continue")
            s = e.call("lab-resume")
            while not s["finished"]:
                s = advance(e, s)
            self.assertGreater(s["solved"], 20)
            self.assertTrue(e.call("lab-result")["completed"])
            s = begin(e, "windows", desktop="windows", actionLimit=20, seconds=1)
            s = advance(e, s)
            deadline = monotonic() + 3
            while not s["limitDecisionPending"] and monotonic() < deadline:
                sleep(.025)
                s = e.call("lab-state")
            self.assertEqual((s["limitReached"], s["limitDecisionPending"], s["paused"]), ("timer", True, True))
            s = e.call("lab-limit-choice", choice="finish")
            self.assertEqual((s["solved"],e.call("lab-result")["completed"]), (1,True))
        self.run_profile(check)

    def test_chrome_exact_key_and_context_with_retry(self):
        def check(e):
            s = begin(e, "chrome")
            self.assertEqual(s["task"]["keys"], "Ctrl+L")
            s = chord(e, "Alt+D")
            self.assertEqual((active(s)["focus"], s["solved"]), ("url", 0))
            s = chord(e, "Ctrl+L")
            self.assertEqual((active(s)["focus"], s["solved"]), ("url", 1))
            self.assertEqual(s["task"]["keys"], "Ctrl+C")
            s = chord(e, "Esc")
            self.assertNotEqual(active(s)["focus"], "url")
            s = chord(e, "Ctrl+C")
            self.assertEqual(s["solved"], 1)
            chord(e, "Ctrl+L")
            s = chord(e, "Ctrl+C")
            self.assertEqual(s["solved"], 2)
            self.assertTrue(s["scene"]["clipboard"].startswith("https://"))
        self.run_profile(check)

    def test_copying_the_already_copied_address_requires_a_fresh_valid_copy(self):
        def check(e):
            begin(e, "chrome", desktop="windows", physicalHands=True)
            chord(e, "RAlt+D")
            early = chord(e, "RCtrl+C")
            self.assertEqual(early["solved"], 0)
            address = active(early)["url"]
            self.assertEqual(early["scene"]["clipboard"], address)

            state = chord(e, "LCtrl+L")
            self.assertEqual((state["task"]["id"], state["solved"]), ("copy", 1))
            chord(e, "Esc")
            rejected = chord(e, "RCtrl+C")
            self.assertEqual((active(rejected)["focus"], rejected["solved"]), ("body", 1))
            chord(e, "LCtrl+L")
            self.assertEqual(chord(e, "LCtrl+C")["solved"], 1)

            copied = chord(e, "RCtrl+C")
            self.assertEqual((copied["scene"]["clipboard"], copied["solved"]), (address, 2))
            self.assertEqual(chord(e, "RCtrl+C")["solved"], 2)
        self.run_profile(check, "windows")

    def test_shortcuts_survive_an_unrelated_layout_change(self):
        for app, mission in (("code", "code-notebook-repair"), ("code", "code-python-edit"),
                             ("code", "code-repair-checkout"), ("ubuntu", "ubuntu-matebook-layout")):
            for initial, switched in (("EN", "RU"), ("RU", "EN")):
                with self.subTest(mission=mission, layout=switched):
                    def check(e):
                        e.call("configure", platform="windows", layout=initial)
                        e.call("lab-start", app=app, desktopProfile="ubuntu", level=1, mode="sandbox",
                               mission=mission, seed=0, seconds=0, nativeEnglishInput=True)
                        state = e.call("lab-resume")
                        keys = state["task"]["keys"]
                        state = e.call("lab-native-layout", layout=switched, takeOver=True)
                        self.assertEqual((state["scene"]["layout"], state["solved"]), (switched, 0))
                        state = chord(e, keys)
                        self.assertEqual((state["scene"]["layout"], state["solved"]), (switched, 1))
                    self.run_profile(check, "windows")

    def test_terminal_native_style_caret_delete_backspace_and_repeat(self):
        for desktop in ("ubuntu", "windows"):
            for erase, expected in (("Delete", "abXd"), ("Backspace", "aXcd")):
                with self.subTest(desktop=desktop, erase=erase):
                    def check(e):
                        s = begin(e, "terminal", desktop=desktop)
                        self.assertEqual(s["mission"], terminal_course(desktop))
                        enter(e, "abcd")
                        chord(e, "End")
                        chord(e, "Left")
                        s = chord(e, "Left")
                        self.assertEqual(s["scene"]["terminalInput"], "abcd")
                        self.assertEqual(active(s)["cursor"], 2)
                        chord(e, erase)
                        s = chord(e, "Shift+X", "X")
                        self.assertEqual((s["scene"]["terminalInput"], s["solved"]), (expected, 0))
                        self.assertEqual(active(s)["cursor"], expected.index("X") + 1)
                        chord(e, "End")
                        for _ in range(3):
                            s = e.call("lab-key", key="Backspace", pressed=True)
                        self.assertEqual(s["scene"]["terminalInput"], "a")
                        s = e.call("lab-key", key="Backspace", pressed=False)
                        self.assertEqual(s["solved"], 0)
                        # The failed command genuinely enters shell history.
                        # Recalling it must place the cursor at its real end.
                        enter(e, "bcd")
                        s = chord(e, "Enter")
                        self.assertEqual((s["solved"], s["scene"]["terminalInput"]), (0, ""))
                        s = chord(e, "Up")
                        self.assertEqual((s["scene"]["terminalInput"], active(s)["cursor"]), ("abcd", 4))
                        chord(e, "Left")
                        chord(e, "Left")
                        chord(e, erase)
                        s = chord(e, "Shift+X", "X")
                        self.assertEqual((s["scene"]["terminalInput"], active(s)["cursor"], s["solved"]),
                                         (expected, expected.index("X") + 1, 0))
                    self.run_profile(check, desktop)


if __name__ == "__main__":
    unittest.main()
