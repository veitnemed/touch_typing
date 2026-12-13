"""Archive metadata, device behaviour and failures, without opening a desktop."""
from array import array
from copy import deepcopy
from io import BytesIO
import json
from pathlib import Path
import sys
import tempfile
from threading import Event
import time
import unittest
from unittest.mock import patch
import wave
import zipfile

from air_audio import AirAudio
from air_source import AirArchive, MAX_INDEX, MAX_JPEG, archive_path, chronicle


class SignalArchive(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.path = archive_path()
        cls.archive = AirArchive(cls.path)
        cls.addClassCleanup(cls.archive.close)

    def test_measured_boundaries_and_whole_recording(self):
        a = self.archive
        self.assertEqual(a.index["sourceSha256"], "840aa371bede576eae925793e600d6cd9b647ed0f608880baa35ceb8a46b7224")
        self.assertEqual(a.index["durationMs"], 33226)
        self.assertEqual(a.count, 995)
        self.assertEqual([x["frame"] for x in a.lessons], [149, 287, 783])
        self.assertEqual([i for i, reading in enumerate(a.luma) if reading >= 48], list(range(287, 783)))
        self.assertEqual(a.times[783] - a.times[287], 16550)
        self.assertEqual((a.times[287], a.times[783]), (9590, 26140))
        for index in range(a.count):
            self.assertTrue(a.frame(index))
        for index in (-1, 995, 1.0, False, None):
            with self.assertRaises(ValueError):
                a.frame(index)

    def test_levels_match_pcm_without_an_audio_device(self):
        a = self.archive
        with wave.open(BytesIO(a.wave)) as wav:
            self.assertEqual(wav.getparams()[:3], (1, 2, 24000))
            pcm = array("h", wav.readframes(wav.getnframes()))
        if sys.byteorder == "big":
            pcm.byteswap()
        self.assertEqual(round(len(pcm)/24), a.index["durationMs"])
        times = [ms*24 for ms in a.times] + [len(pcm)]
        peaks = [max(map(abs, pcm[start:end])) for start, end in zip(times, times[1:])]
        high = max(peaks)
        self.assertEqual(a.audio, [round(p*255/high) for p in peaks])
        self.assertEqual(max(range(287), key=peaks.__getitem__), 149)

    def test_chronicle_separates_sources_and_fiction(self):
        entries = chronicle(self.path.with_name("chronicle.json"))
        by_id = {entry["id"]: entry for entry in entries}
        self.assertEqual(len(entries), len(by_id))
        self.assertEqual(len(entries), 10)
        self.assertEqual(by_id["wgn"]["frame"], 287)
        self.assertEqual(by_id["copy"]["frame"], 783)
        self.assertNotIn("frame", by_id["wttw"])
        self.assertIn("23:10", by_id["wttw"]["when"])
        self.assertIn("23:15", by_id["timings"]["when"])
        self.assertEqual(by_id["timings"]["status"], "Расхождение")
        self.assertEqual(by_id["theory"]["status"], "Гипотеза")
        self.assertEqual(by_id["story"]["status"], "Вымысел")
        callouts = [e for e in entries if "frame" not in e]
        self.assertEqual(len({e["aside"]["headline"] for e in callouts}), len(callouts))
        for entry in callouts:
            related = entry["aside"]["related"]
            self.assertIn(related, by_id)
            self.assertNotEqual(entry["id"], related)
        self.assertTrue(all(i["url"].startswith("https://") for i in entries))
        self.assertGreaterEqual(len({i["url"] for i in entries}), 7)

    def test_bad_notes_are_skipped_independently_of_the_player(self):
        with tempfile.TemporaryDirectory() as root:
            file = Path(root) / "chronicle.json"
            self.assertEqual(chronicle(file), [])
            for invalid in (b"[]", b"{", b'{"entries":[false, {}, null]}', b"!" * (MAX_INDEX+1)):
                file.write_bytes(invalid)
                self.assertEqual(chronicle(file), [])
            valid = chronicle(self.path.with_name("chronicle.json"))[0]
            file.write_text(json.dumps({"entries": [{**valid, "url": "file://abc"}, valid]}), encoding="utf-8")
            self.assertEqual(chronicle(file), [valid])

    def test_incomplete_or_corrupt_index_and_frames(self):
        original = self.archive.index
        with tempfile.TemporaryDirectory() as root:
            path = Path(root) / "copy.air"

            def build(index, picture=None):
                with zipfile.ZipFile(path, "w") as archive:
                    archive.writestr("index.json", json.dumps(index))
                    archive.writestr("audio.wav", b"wav")
                    if picture is not None:
                        archive.writestr("frames/0000.jpg", picture)
                        for i in range(1, self.archive.count):
                            archive.writestr(f"frames/{i:04d}.jpg", b"bad")

            for field, value in (("version", True), ("frames", 0), ("frames", 995.0),
                                 ("timeMs", [0]*995), ("timeMs", [1]), ("durationMs", 200),
                                 ("durationMs", 35001), ("luma", [256]*995), ("audio", [-1]*995),
                                 ("lessons", [original["lessons"][0]]*3),
                                 ("lessons", [None]*3), ("recap", "x" * MAX_INDEX)):
                with self.subTest(field=field):
                    build({**original, field: value})
                    with self.assertRaises(ValueError):
                        AirArchive(path)
            lessons = deepcopy(original["lessons"])
            lessons[1]["frame"] = 995
            build({**original, "lessons": lessons})
            with self.assertRaises(ValueError):
                AirArchive(path)
            for raw in (None, b"!"*(MAX_JPEG+1)):
                build(original, raw)
                with self.assertRaises(ValueError):
                    AirArchive(path)
            build(original, b"bad")
            a = AirArchive(path)
            try:
                for idx in (0, 1):
                    with self.assertRaises(ValueError):
                        a.frame(idx)
            finally:
                a.close()
                a.close()

    def sound(self):
        sound = AirAudio(self.archive.wave)
        self.addCleanup(sound.close)
        return sound

    def test_invalid_or_closed_sounds_never_spawn_workers(self):
        for invalid in (None, b"", b"RIFF", self.archive.wave[:-1], b"0"*2_000_000):
            self.assertFalse(AirAudio(invalid).play(0))
        sound = self.sound()
        for when in (-1, None, "20", True, float("nan"), float("inf"), 33226, 35000):
            self.assertFalse(sound.play(when))
        self.assertIsNone(sound._worker)
        sound.stop()
        sound.close()
        self.assertFalse(sound.play(0))

    def wait_idle(self, player):
        worker = player._worker
        if worker:
            worker.join(3)
        self.assertIsNone(player._worker)

    def test_offline_sound_failure_is_reported_without_stalling_video(self):
        sound = self.sound()
        with patch.object(sound, "_backend", side_effect=OSError("no device")):
            self.assertTrue(sound.play(250))
            self.wait_idle(sound)
        self.assertTrue(sound.failed)

    def test_slow_device_cannot_restart_a_stale_request_or_block_close(self):
        sound = self.sound()
        opened, proceed = Event(), Event()
        invoked = []

        def play(request):
            invoked.append(request[1])
            opened.set()
            proceed.wait(3)
            return request[1] == 750
        with patch.object(sound, "_stream", side_effect=play):
            for closing in (False, True):
                invoked.clear()
                opened.clear()
                proceed.clear()
                sound.play(0)
                self.assertTrue(opened.wait(2))
                start = time.monotonic()
                try:
                    worker = sound._worker
                    for ms in [500, 600, 750]:
                        self.assertTrue(sound.play(ms))
                        self.assertIs(worker, sound._worker)
                    if closing:
                        sound.close()
                    self.assertLess(time.monotonic()-start, 1)
                finally:
                    proceed.set()
                self.wait_idle(sound)
                self.assertEqual(invoked, [0] if closing else [0, 750])
                self.assertFalse(sound.failed)

    def test_repeated_seek_on_a_real_gstreamer_pipeline_with_discard_sink(self):
        try:
            import gi
            gi.require_version("Gst", "1.0")
            from gi.repository import Gst
            Gst.init(None)
        except (ImportError, ValueError):
            self.skipTest("GStreamer not installed on this test host")
        if not all(Gst.ElementFactory.find(m) for m in ("appsrc", "audioconvert", "audioresample", "fakesink")):
            self.skipTest("GStreamer elements unavailable")
        original = Gst.parse_launch
        pipelines = []

        def pipeline(description):
            p = original(description.replace("autoaudiosink", "fakesink sync=true"))
            pipelines.append(p)
            return p

        sound = self.sound()
        with patch.object(sound, "_backend", return_value=Gst), patch.object(Gst, "parse_launch", pipeline):
            for ms in (0, 9590, 26140):
                sound.play(ms)
                time.sleep(.04)
            sound.stop()
            self.wait_idle(sound)
            self.assertFalse(sound.failed)
            sound.play(33000)
            self.wait_idle(sound)
            self.assertFalse(sound.failed)
        self.assertGreaterEqual(len(pipelines), 2)
        for p in pipelines:
            self.assertEqual(p.get_state(0).state, Gst.State.NULL)
