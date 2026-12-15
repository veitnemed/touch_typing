"""Only static physical tables may be retained between configure requests."""
from copy import deepcopy
import json
from unittest.mock import Mock

from platform_linux import KEYBOARD_TABLES, refresh_library
from test_selection_live import EditorCase


class LibraryRefresh(EditorCase):
    def setUp(self):
        super().setUp()
        self.first = self.engine.call("configure", layout="EN", platform="linux", freshAttempts=True)

    def test_compact_response_is_opt_in_and_removes_at_least_40_kib(self):
        compact = self.engine.call("configure", layout="EN", keepKeyboard=True)
        self.assertEqual(set(compact), set(self.first))
        for name in KEYBOARD_TABLES:
            self.assertTrue(self.first[name])
            self.assertIsNone(compact[name])
        self.assertEqual(self.engine.call("configure", layout="EN"), self.first)
        self.assertEqual(self.engine.call("library"), self.first)
        def size(result):
            return len(json.dumps(result, ensure_ascii=False, separators=(",", ":")).encode("utf8"))
        self.assertGreater(size(self.first) - size(compact), 40 * 1024)

    def test_reuse_only_the_tables_after_layout_setting_content_and_score_changes(self):
        before = deepcopy(self.first)
        self.engine.call("settings", keyboardProfile="ansi-tkl", fnMode="functions", typingPracticeLayout="RU",
                         keys=not before["showKeys"])
        self.engine.call("typing-save-set", title="Свой текст", content="abcd " * 20)
        self.engine.call("shortcut-save", title="Своя команда", group="Личные", keys="Ctrl+Y")
        state = self.engine.call("shortcut-start", ids=["edit-copy"], physicalHands=True)
        keys = [part["key"] for part in state["guide"]["steps"][state["step"]]]
        for down in (True, False):
            for key in keys if down else reversed(keys):
                self.engine.call("shortcut-key", key=key, pressed=down)
        self.engine.call("shortcut-result")
        previous = self.first
        for layout, alt in (("RU", "altgr"), ("EN", "unknown"), ("EN", "alt")):
            options = dict(layout=layout, forward="Super+Space", backward="Super+Shift+Space",
                           rightAltMode=alt, freshAttempts=True)
            current = refresh_library(self.engine.call, previous, **options)
            self.assertEqual(current, self.engine.call("configure", **options))
            self.assertEqual((layout, alt, "ansi-tkl", "functions", "RU"),
                             tuple(current[k] for k in ("layout", "rightAltMode", "keyboardProfile", "fnMode",
                                                        "typingPracticeLayout")))
            for name in KEYBOARD_TABLES:
                self.assertIs(self.first[name], current[name])
            self.assertNotEqual(before["showKeys"], current["showKeys"])
            self.assertNotEqual(before["typing"]["sets"], current["typing"]["sets"])
            previous = current
        def copy_score(library):
            return next(i["score"] for i in library["skills"] if i["skill"]["id"] == "edit-copy")
        self.assertNotEqual(copy_score(before), copy_score(current))
        self.assertGreater(len(current["skills"]), len(before["skills"]))
        self.assertEqual(self.first, before)

    def test_initial_missing_or_bad_tables_request_complete_data(self):
        for previous in (None, {}, {**self.first, "keyboard": None},
                         {**self.first, "keyboardAux": []}, {**self.first, "keyboardProfiles": "bad"}):
            call = Mock(wraps=self.engine.call)
            self.assertEqual(refresh_library(call, previous, layout="EN"), self.first)
            call.assert_called_once_with("configure", layout="EN")

    def test_old_full_replies_win_and_failure_is_not_replayed(self):
        replacement = self.engine.call("configure", layout="RU")
        call = Mock(side_effect=[replacement, None])
        updated = refresh_library(call, self.first, layout="RU")
        call.assert_called_once_with("configure", layout="RU", keepKeyboard=True)
        for name in KEYBOARD_TABLES:
            self.assertIs(updated[name], replacement[name])
            self.assertIsNot(updated[name], self.first[name])
        self.assertIsNone(refresh_library(call, updated, layout="EN"))
        self.assertEqual(call.call_count, 2)
