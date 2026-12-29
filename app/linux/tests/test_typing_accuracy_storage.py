"""Regression coverage for independent typing data and its 2.8.4 migration."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
import hashlib
import json
import os
from pathlib import Path
import sys
import tarfile
from tempfile import TemporaryDirectory
import time
import unittest
from unittest.mock import patch

from platform_linux import Engine, EngineError


class TypingAccuracyStorage(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(TemporaryDirectory()))
        self.profile = self.root / "TouchTypingStudio-QA"
        self.profile.mkdir()
        self.xml = self.profile / "progress.xml"
        self.sidecar = self.profile / "typing-key-accuracy.v1.json"
        self.enterContext(patch.dict(os.environ, TOUCH_TYPING_QA_DATA_ROOT=str(self.root)))

    def open(self, executable=None):
        if executable is None:
            engine = Engine(verify=True)
        else:
            with patch.dict(os.environ, TOUCH_TYPING_ENGINE=str(executable)):
                engine = Engine(verify=True)
        return self.enterContext(closing(engine))

    def seed_legacy(self):
        self.xml.write_text(
            "<StudioProfile><ShowKeys>true</ShowKeys><TypingKeyAccuracies>"
            "<TypingKeyAccuracy><Layout>EN</Layout><Key>A</Key><Attempts>3</Attempts><Correct>2</Correct></TypingKeyAccuracy>"
            "<TypingKeyAccuracy><Layout>EN</Layout><Key>A</Key><Attempts>2</Attempts><Correct>1</Correct></TypingKeyAccuracy>"
            "<TypingKeyAccuracy><Layout>RU</Layout><Key>A</Key><Attempts>1</Attempts><Correct>1</Correct></TypingKeyAccuracy>"
            "</TypingKeyAccuracies></StudioProfile>",
            encoding="utf-8",
        )

    @staticmethod
    def counts(engine, layout="EN"):
        return engine.call("typing-key-accuracy", layout=layout)

    @staticmethod
    def make_attempt(engine):
        library = engine.call("typing-save-set", title="Точность клавиш", content="a" * 400)
        mode = library["typing"]["sets"][-1]["id"]
        engine.call("typing-start", mode=mode, seed=1, layout="EN")
        engine.call("typing-key", text="a", layout="EN")
        return mode

    @staticmethod
    def wait_for_file(path):
        start = time.monotonic()
        while not path.exists():
            if time.monotonic() - start > 8:
                raise AssertionError("Timed out waiting for background accuracy persistence")
            time.sleep(.025)

    def test_last_mistakes_are_only_offered_without_measurements_for_the_requested_map(self):
        def row(evidence, errors=8):
            return (f"<TypingResult><Activity>TypingPractice</Activity><Errors>{errors}</Errors>"
                    f"<ErrorEvidence>{evidence}</ErrorEvidence></TypingResult>")

        def miss(value, language="EN", count=1, kind="text"):
            return dict(kind=kind, value=value, layout=language, count=count)

        evidence = json.dumps([miss("f", count=2), miss("F"), miss("а", "RU"), miss("a", "RU"),
                               miss("Ctrl+C", kind="command"), miss("!"), miss(" ")])
        rows = [row(evidence), row(json.dumps([miss("f")])), row("broken"), row("null"),
                row(json.dumps([miss("z", count=99)])), row("[null]"), row(json.dumps([miss("j", count=-1)]))]
        self.xml.write_text("<StudioProfile><Results>" + "".join(rows) + "</Results></StudioProfile>")
        engine = self.open()
        engine.call("configure", layout="EN", platform="linux", freshAttempts=True)

        def read(language="EN", layer="base"):
            return engine.call("typing-key-accuracy", layout=language, layer=layer, includeHistory=True)

        self.assertEqual({}, self.counts(engine))
        self.assertEqual({}, read(layer=""))
        self.assertEqual({"F": {"historyMisses": 3}, "Space": {"historyMisses": 1}}, read())
        self.assertEqual({"F": {"historyMisses": 1}}, read("RU"))
        self.assertEqual({"F": {"historyMisses": 1}, "1": {"historyMisses": 1}}, read(layer="symbols"))
        self.assertEqual({}, read("RU", "symbols"))
        self.assertFalse(self.sidecar.exists())
        self.make_attempt(engine)
        measured = engine.call("typing-key-accuracy", layout="EN", layer="base")
        self.assertEqual({"A"}, set(measured))
        self.assertEqual(measured, read())
        self.assertEqual({"F": {"historyMisses": 1}}, read("RU"))

    def test_older_measurements_without_a_known_layer_keep_their_original_counts(self):
        self.seed_legacy()
        engine = self.open()
        original = engine.call("typing-key-accuracy", layout="EN", layer="base")
        self.assertEqual(original, engine.call("typing-key-accuracy", layout="EN", layer="base", includeHistory=True))
        self.assertEqual(5, original["A"]["legacyAttempts"])

    def test_two_workers_merge_batches_while_typing_concurrently(self):
        first = self.open()
        mode = self.make_attempt(first)
        second = self.open()
        second.call("typing-start", mode=mode, seed=2, layout="EN")

        def train(engine):
            for _ in range(64):
                engine.call("typing-key", text="a", layout="EN")
            engine.call("typing-stop")

        with ThreadPoolExecutor(max_workers=2) as threads:
            for result in (threads.submit(train, first), threads.submit(train, second)):
                result.result(timeout=12)
        self.assertEqual(self.counts(self.open()), {"A": {"correct": 129, "attempts": 129}})

    def test_batched_strokes_and_polls_leave_the_main_profile_untouched(self):
        engine = self.open()
        self.make_attempt(engine)
        modified = self.xml.stat().st_mtime_ns
        for _ in range(31):
            engine.call("typing-key", text="a", layout="EN")
            engine.call("typing-state", layout="EN")
        self.wait_for_file(self.sidecar)
        self.assertEqual(self.xml.stat().st_mtime_ns, modified)
        self.assertEqual(self.counts(engine), {"A": {"correct": 32, "attempts": 32}})

    def test_idle_writer_does_not_need_a_subsequent_command(self):
        engine = self.open()
        self.make_attempt(engine)
        self.wait_for_file(self.sidecar)
        data = json.loads(self.sidecar.read_text())
        self.assertEqual(data, {"version": 1, "keys": [
            {"layout": "EN", "key": "A", "attempts": 1, "correct": 1, "layer": "base"},
        ]})

    def test_legacy_migration_is_once_only_and_ignores_interrupted_write(self):
        self.seed_legacy()
        interrupted = self.sidecar.with_suffix(".crashed.writing")
        interrupted.write_text('{"version":', encoding="utf-8")
        first = self.open()
        self.assertEqual(self.counts(first), {"A": {"correct": 3, "attempts": 5}})
        self.assertEqual(self.counts(first, "RU"), {"A": {"correct": 1, "attempts": 1}})
        second = self.open()
        self.assertEqual(self.counts(second), {"A": {"correct": 3, "attempts": 5}})
        self.assertEqual(interrupted.read_text(), '{"version":')

    def test_corrupt_storage_is_preserved_and_failed_batch_retries_once(self):
        self.seed_legacy()
        corrupt = b'{"version":1,"keys":'
        self.sidecar.write_bytes(corrupt)
        engine = self.open()
        self.make_attempt(engine)
        with self.assertRaises(EngineError):
            self.counts(engine)
        self.assertEqual(corrupt, self.sidecar.read_bytes())
        self.assertIn("TypingKeyAccuracies", self.xml.read_text())
        backup = self.sidecar.with_suffix(".damaged.json")
        self.sidecar.rename(backup)
        self.assertEqual(self.counts(engine), {"A": {"correct": 4, "attempts": 6}})
        self.assertEqual(self.counts(engine, "RU"), {"A": {"correct": 1, "attempts": 1}})
        self.assertEqual(self.counts(self.open()), {"A": {"correct": 4, "attempts": 6}})
        self.assertEqual(corrupt, backup.read_bytes())

    def test_existing_sidecar_counts_are_preserved_without_inventing_shift(self):
        self.sidecar.write_text('{"version":1,"keys":[{"layout":"EN","key":"A","attempts":7,"correct":4}]}', encoding="utf-8")
        engine = self.open()
        library = engine.call("typing-save-set", title="Слои", content="A" * 400)
        engine.call("typing-start", mode=library["typing"]["sets"][-1]["id"], seed=2, layout="EN")
        engine.call("typing-key", text="A", layout="EN")
        engine.call("typing-stop")
        reader = self.open()
        self.assertEqual(self.counts(reader), {"A": {"correct": 5, "attempts": 8}})
        self.assertEqual(reader.call("typing-key-accuracy", layout="EN", layer="base"), {"A": {
            "correct": 0, "attempts": 0, "legacyCorrect": 4, "legacyAttempts": 7,
        }})
        self.assertEqual(reader.call("typing-key-accuracy", layout="EN", layer="symbols")["A"]["attempts"], 1)

    def test_future_file_version_is_never_rewritten(self):
        future = b'{"version":2,"keys":[]}'
        self.sidecar.write_bytes(future)
        engine = self.open()
        self.make_attempt(engine)
        with self.assertRaises(EngineError):
            self.counts(engine)
        self.assertEqual(future, self.sidecar.read_bytes())

    @unittest.skipUnless(sys.platform.startswith("linux"), "the archived previous engine is Linux x64")
    def test_migrate_then_v284_settings_save_keeps_accuracy(self):
        self.seed_legacy()
        first = self.open()
        self.make_attempt(first)
        self.assertEqual(self.counts(first), {"A": {"correct": 4, "attempts": 6}})
        first.close()

        archived = os.environ.get("TOUCH_TYPING_PREVIOUS_ENGINE")
        if archived is None:
            baseline_dir = os.environ.get("TOUCH_TYPING_BASELINE_DIR")
            directory = Path(baseline_dir) if baseline_dir else Path(__file__).resolve().parents[2] / "packages"
            archive = directory / "touch-typing-v2.8.4-linux-x64.tar.gz"
            with archive.open("rb") as stream:
                self.assertEqual(hashlib.file_digest(stream, "sha256").hexdigest(),
                                 "762e80f61bcba973a6c6c6e2108aacf9c015af49aa462a766527bee02f4ddef2")
            prefix = "touch-typing-linux-x64/engine"
            with tarfile.open(archive, "r:gz") as bundle:
                bundle.extractall(self.root, filter="data", members=(
                    item for item in bundle if item.name.startswith(prefix + "/")))
            archived = self.root / prefix / "TouchTyping.Engine"

        previous = self.open(archived)
        self.assertFalse(previous.call("settings", keys=False)["showKeys"])
        previous.close()
        self.assertNotIn("TypingKeyAccuracies", self.xml.read_text())
        reopened = self.open()
        self.assertEqual(self.counts(reopened), {"A": {"correct": 4, "attempts": 6}})
        self.assertEqual(self.counts(reopened, "RU"), {"A": {"correct": 1, "attempts": 1}})


if __name__ == "__main__":
    unittest.main()
