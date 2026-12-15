"""Visual contract for the optional Live phase marker (run under Xvfb)."""
import unittest
import gi
gi.require_version("Gtk", "4.0")
from gi.repository import Gtk
from selection_live import LiveCue


class LiveCueTests(unittest.TestCase):
    def test_optional_phase_and_destination(self):
        cue = LiveCue()
        cue.update(None)
        self.assertFalse(cue.get_visible())
        cue.update(None, finished=True)
        self.assertFalse(cue.get_visible())
        cue.update({"icon": "M 2 2 L 20 20", "phase": 2, "phases": 4,
                    "label": "Передача", "focus": "Редакция", "skill": "Копирование"})
        self.assertTrue(cue.get_visible())
        self.assertEqual(cue.caption.get_label(), "2 / 4   ·   Передача   ·   →  Редакция")
        self.assertTrue(cue.mark.get_visible())
        cue.update({"label": "Принято"}, finished=True)
        self.assertEqual(cue.caption.get_label(), "ГОТОВО   ·   Принято")
        self.assertFalse(cue.mark.get_visible())
        cue.update({})
        self.assertFalse(cue.get_visible())


if __name__ == "__main__":
    Gtk.init()
    unittest.main()
