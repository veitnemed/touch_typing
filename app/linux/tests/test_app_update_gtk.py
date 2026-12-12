"""GTK update regressions. Local fixtures only, using the ordinary engine wire format."""
import importlib.util
import json
import os
from pathlib import Path
import queue
import subprocess
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import app_update


class UpdateTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.entry = self.root / "новая версия/touch_typing.py"
        self.entry.parent.mkdir()
        self.entry.write_text("import sys\n", encoding="utf-8")
        (self.entry.parent / "VERSION").write_text("2.7.0\n", encoding="utf-8")
        self.ready = {"state": "ready", "version": "2.7.0", "entry": str(self.entry)}

    def test_stream_retry_and_committed_version(self):
        events = queue.Queue()
        states = []
        client = app_update.UpdateClient("2.6.0", lambda *args: events.put(args),
                                         lambda: states.append(client.state.copy()))
        self.addCleanup(client.close)

        def send(action, messages, exit_code=0):
            payload = "\n".join(json.dumps(item, ensure_ascii=True) for item in messages)
            client.command = [sys.executable, "-c", f"print({payload!r}); raise SystemExit({exit_code})"]
            client.start(action)
            while client.process is not None:
                callback, *args = events.get(timeout=5)
                callback(*args)

        send("check", [{"state": "available", "version": "2.7.0"}])
        self.assertEqual(client.target, "2.7.0")
        send("download", [{"state": "downloading", "received": 300, "total": 900},
                          {"state": "error", "message": "Нет места"}], 1)
        self.assertEqual(client.state["message"], "Нет места")
        self.assertEqual(client.target, "2.7.0")
        send("download", [{"state": "downloading", "received": 900, "total": 900},
                          {"state": "verifying"}, {"state": "installing"}, self.ready])
        self.assertEqual(client.state, self.ready)
        self.assertIn({"state": "downloading", "received": 300, "total": 900}, states)
        self.assertEqual([s["state"] for s in states[-5:]], ["downloading", "downloading", "verifying", "installing", "ready"])
        send("check", [{"state": "current", "version": "2.6.0"}])
        self.assertEqual(client.state["state"], "current")
        self.assertFalse(client.target)

    def test_bootstrap_offline_validation_and_loop_guard(self):
        data = self.root / "data"
        pointer = data / "nabirashka/updates/current.json"
        env = dict(os.environ, XDG_DATA_HOME=str(data), NABIRASHKA_UPDATE_OFFLINE="1")
        env.pop(app_update.HANDOFF, None)
        with patch("app_update.subprocess.run") as resolve:
            resolve.return_value.stdout = json.dumps(self.ready)
            self.assertIsNone(app_update.managed_entry(self.root, "2.6.0", env))
            resolve.assert_not_called()
            pointer.parent.mkdir(parents=True)
            pointer.write_text("{}", encoding="utf-8")
            self.assertIsNone(app_update.managed_entry(self.root, "2.6.0", dict(env, **{app_update.HANDOFF: "1"})))
            resolve.assert_not_called()
            self.assertEqual(app_update.managed_entry(self.root, "2.6.0", env), self.entry)
            self.assertEqual(resolve.call_args.args[0][-3:], ["--app-update", "resolve", "2.6.0"])
            self.assertIsNone(app_update.managed_entry(self.root, "2.7.0", env))
            (self.entry.parent / "VERSION").write_text("2.6.5", encoding="utf-8")
            self.assertIsNone(app_update.managed_entry(self.root, "2.6.0", env))
            resolve.side_effect = subprocess.TimeoutExpired("resolve", 12)
            self.assertIsNone(app_update.managed_entry(self.root, "2.6.0", env))
        self.assertTrue(app_update.ordinary_launch([], {}))
        self.assertFalse(app_update.ordinary_launch(["--smoke", "-"], {}))
        self.assertFalse(app_update.ordinary_launch([], {"TOUCH_TYPING_QA_DATA_ROOT": str(data)}))

    def test_launch_arguments_and_early_failure(self):
        receipt = self.root / "args.json"
        self.entry.write_text("import json, os, sys\nfrom pathlib import Path\n"
                              "Path(sys.argv[1]).write_text(json.dumps([os.environ['NABIRASHKA_UPDATE_HANDOFF'], *sys.argv[2:]]))\n",
                              encoding="utf-8")
        self.assertEqual(app_update.run_new_copy(self.entry, [str(receipt), "два слова", "--typing"]), 0)
        self.assertEqual(json.loads(receipt.read_text()), ["1", "два слова", "--typing"])
        self.entry.write_text("raise SystemExit(4)\n", encoding="utf-8")
        self.assertIsNone(app_update.run_new_copy(self.entry, []))

    def test_beta_identity_is_displayed_without_joining_stable_auto_updates(self):
        beta = "2.8.7-beta.2"
        (self.entry.parent / "VERSION").write_text(beta, encoding="utf-8")
        self.assertEqual(app_update.package_version(self.entry.parent), beta)
        self.assertTrue(app_update.newer(beta, "2.8.7-beta.1"))
        self.assertTrue(app_update.newer("2.8.7", beta))
        self.assertIsNone(app_update.release_entry({**self.ready, "version": beta}, "2.8.6", self.root))
        pointer = self.root / "nabirashka/updates/current.json"
        pointer.parent.mkdir(parents=True)
        pointer.write_text("{}", encoding="utf-8")
        with patch("app_update.subprocess.run") as resolver:
            self.assertIsNone(app_update.managed_entry(self.root, beta, {"XDG_DATA_HOME": str(self.root)}))
            resolver.assert_not_called()

    @unittest.skipUnless(importlib.util.find_spec("gi") and (os.environ.get("DISPLAY") or os.environ.get("WAYLAND_DISPLAY")),
                         "requires a disposable GTK display")
    def test_card_actions_real_fraction_reduced_motion_and_lesson_guard(self):
        from touch_typing import Gtk, Studio, UpdateCard
        Gtk.init()
        settings = Gtk.Settings.get_default()
        motion = settings.get_property("gtk-enable-animations")
        self.addCleanup(settings.set_property, "gtk-enable-animations", motion)
        settings.set_property("gtk-enable-animations", False)
        client = app_update.UpdateClient("2.6.0", None, None)
        restarted = []
        card = UpdateCard(client, lambda: restarted.append(True))
        self.assertEqual(card.action.get_label(), "Проверить")
        client.target = "2.7.0"
        for state, caption in (("available", "Обновить"), ("error", "Повторить")):
            client.state = {"state": state}
            card.refresh()
            self.assertEqual(card.action.get_label(), caption)
            with patch.object(client, "start") as start:
                card.action.emit("clicked")
                start.assert_called_once_with("download")
        client.state = {"state": "downloading", "received": 500_000, "total": 2_000_000}
        card.refresh()
        self.assertEqual(card.bar.get_fraction(), .25)
        self.assertIn("25%", card.details.get_label())
        self.assertIn("0,5 из 2,0 МБ", card.details.get_label())
        self.assertEqual(card.ticker, 0)
        client.state = self.ready
        card.refresh()
        self.assertEqual(card.action.get_label(), "Перезапустить")
        card.action.emit("clicked")
        self.assertEqual(restarted, [True])
        studio = Studio()
        studio.updater = client
        studio.mode = "settings"
        for workout, recorded, live in (("typing", False, False), (None, True, False), (None, False, True)):
            studio.workout, studio.recording, studio.lab = workout, recorded, SimpleNamespace(active=live)
            studio.open_updates()
            studio.restart_updated()
            self.assertIsNone(studio.restart_entry)

    @unittest.skipUnless(importlib.util.find_spec("gi"), "requires GTK Python bindings")
    def test_local_dictionary_file_boundary_and_encoding(self):
        from touch_typing import read_review_dictionary
        path = self.root / "words.txt"
        path.write_bytes("ветер\nискра".encode("utf-8-sig"))
        self.assertEqual(read_review_dictionary(path, path.stat().st_size), "ветер\nискра")
        with self.assertRaisesRegex(ValueError, "не больше"):
            read_review_dictionary(path, path.stat().st_size - 1)
        path.write_bytes("ветер".encode("cp1251"))
        with self.assertRaises(UnicodeDecodeError):
            read_review_dictionary(path, 128)
        pipe = self.root / "pipe.txt"
        os.mkfifo(pipe)
        with self.assertRaisesRegex(ValueError, "обычный текстовый файл"):
            read_review_dictionary(pipe, 128)


if __name__ == "__main__":
    unittest.main()
