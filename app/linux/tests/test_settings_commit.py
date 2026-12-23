"""Check that a failed settings transaction does not take effect in memory."""
from test_selection_live import EditorCase


class SettingsCommit(EditorCase):
    change = {"keys": "showKeys", "hands": "showHands", "lightTheme": "lightTheme",
              "liveKeys": "liveShowKeys", "liveHands": "liveShowHands",
              "mistakeKeys": "showMistakeKey", "paired": "rightHandChord",
              **{k: k for k in ("typingVisualEffects", "typingSideAnimation", "typingSounds",
                                  "typingPaint", "typingCodeSplash", "monochromeKeyboard")}}

    def blocked(self, **values):
        obstacle = self.path.with_suffix(".xml.writing")
        obstacle.mkdir()
        try:
            response = self.engine.call("settings", **values)
            self.assertTrue(self.engine.storage_error)
            return response
        finally:
            obstacle.rmdir()

    def test_rejected_batch_keeps_the_last_saved_state_until_retry(self):
        before = self.engine.call("settings", typingPracticeLayout="RU", typingErrorPauseSeconds=3)
        data = self.path.read_bytes()
        desired = {key: not before[field] for key, field in self.change.items()}
        desired.update(typingPracticeLayout="EN", typingErrorPauseSeconds=0)
        rejected = self.blocked(**desired)
        fields = list(self.change.values()) + ["typingPracticeLayout", "typingErrorPauseSeconds"]
        for after in rejected, self.engine.call("library"), self.open().call("library"):
            self.assertEqual([field for field in fields if before[field] != after[field]], [])
        self.assertEqual(data, self.path.read_bytes())
        confirmed = self.engine.call("settings", **desired)
        self.assertFalse(self.engine.storage_error)
        for after in confirmed, self.open().call("library"):
            for key, value in desired.items():
                self.assertEqual(value, after[self.change.get(key, key)], key)

    def test_mouse_actions_default_off_persist_independently_and_reset_together(self):
        fields = ("restrictMouseMinimize", "restrictMouseMaximize", "restrictMouseClose", "restrictMouseHome")
        # An old profile contains no mouse fields at all.
        self.path.parent.mkdir(parents=True, exist_ok=True)
        self.path.write_text('<StudioProfile><CustomName>Старый профиль</CustomName></StudioProfile>', encoding="utf-8")
        engine = self.open()
        for field in fields:
            self.assertIs(engine.call("library")[field], False)
        for index, field in enumerate(fields):
            settings = engine.call("settings", **{field: True})
            self.assertEqual([settings[key] for key in fields], [i <= index for i in range(len(fields))])
        self.assertTrue(all(self.open().call("library")[key] for key in fields))
        reset = dict.fromkeys(fields, False)
        self.assertTrue(all(self.blocked(**reset)[key] for key in fields))
        self.assertFalse(any(engine.call("settings", **reset)[key] for key in fields))
        self.assertFalse(any(self.open().call("library")[key] for key in fields))
        self.assertIn("Старый профиль", self.path.read_text(encoding="utf-8"))

    def test_reject_only_my_edits_and_keep_the_other_launchers_saved_settings(self):
        self.engine.call("settings", hands=False, keys=False, lightTheme=False)
        self.open().call("settings", keys=True, lightTheme=True)
        rejected = self.blocked(hands=True, lightTheme=False)
        self.assertEqual((True, True, False), (rejected["showKeys"], rejected["lightTheme"], rejected["showHands"]))

    def test_lost_access_does_not_substitute_defaults_or_replace_user_data(self):
        before = self.engine.call("settings", hands=False, keys=False, typingErrorPauseSeconds=4)
        stored = self.path.read_bytes()
        self.path.write_bytes(b"<StudioProfile>")
        rejected = self.engine.call("settings", hands=True, keys=True, typingErrorPauseSeconds=0)
        self.assertTrue(self.engine.storage_error)
        for key in ("showHands", "showKeys", "typingErrorPauseSeconds"):
            self.assertEqual(before[key], rejected[key], key)
        self.assertEqual(b"<StudioProfile>", self.path.read_bytes())
        self.path.write_bytes(stored)
        saved = self.engine.call("settings", keys=True)
        self.assertTrue(saved["showKeys"])
        self.assertFalse(saved["showHands"])
        self.assertFalse(self.engine.storage_error)

    def test_failed_disable_does_not_clear_a_running_error_pause(self):
        self.engine.call("configure", layout="EN", platform="linux")
        self.engine.call("settings", typingErrorPauseSeconds=10)
        start = self.engine.call("typing-start", mode="WordsEN", layout="EN", seed=4, pauseOnError=True)
        self.engine.call("typing-key", text=start["after"][0], layout="EN")
        mistake = self.engine.call("typing-key", text="1", layout="EN")
        self.assertGreater(mistake["errorPause"]["remainingMs"], 0)
        self.assertEqual(10, self.blocked(typingErrorPauseSeconds=0)["typingErrorPauseSeconds"])
        waiting = self.engine.call("typing-state", layout="EN")
        self.assertGreater(waiting["errorPause"]["remainingMs"], 0)
        self.assertEqual(mistake["progressDone"], waiting["progressDone"])
        self.engine.call("settings", typingErrorPauseSeconds=0)
        self.assertIsNone(self.engine.call("typing-state", layout="EN")["errorPause"])

    def test_empty_xml_profile_and_unavailable_path_never_acknowledge_changes(self):
        self.engine.call("settings", typingErrorPauseSeconds=4)
        original = self.path.read_bytes()
        empty = b'<StudioProfile xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:nil="true"/>'
        self.path.write_bytes(empty)
        self.assertEqual(4, self.engine.call("settings", typingErrorPauseSeconds=0)["typingErrorPauseSeconds"])
        self.assertTrue(self.engine.storage_error)
        self.assertEqual(empty, self.path.read_bytes())
        self.path.rename(self.path.with_suffix(".empty"))
        self.path.mkdir()
        self.assertEqual(4, self.engine.call("settings", typingErrorPauseSeconds=0)["typingErrorPauseSeconds"])
        self.assertTrue(self.engine.storage_error)
        self.path.rmdir()
        self.path.write_bytes(original)
        self.assertEqual(4, self.open().call("library")["typingErrorPauseSeconds"])
