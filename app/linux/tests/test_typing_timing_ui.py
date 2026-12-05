"""Keep the timing readout clear for current and older typing results."""

import unittest

from touch_typing import typing_timing_brief, typing_timing_text


class TimingReadoutTests(unittest.TestCase):
    def test_space_and_letter_show_median_and_sample_size(self):
        self.assertEqual(
            typing_timing_text({"key": "·", "medianMs": 618, "count": 6, "errors": 2}),
            "Пробел · 618 мс · замеров: 6 · ошибок: 2",
        )
        self.assertEqual(
            typing_timing_text({"key": "ф", "medianMs": 174, "count": 7, "errors": 0}),
            "ф · 174 мс · замеров: 7 · ошибок: 0",
        )

    def test_pair_and_older_result_without_timing(self):
        self.assertEqual(typing_timing_brief({"pair": "jk", "medianMs": 482}, "pair"), "jk 482 мс")
        self.assertEqual(
            typing_timing_text({"pair": "jk", "medianMs": 482, "count": 5, "errors": 1}, "pair"),
            "jk · 482 мс · замеров: 5 · ошибок: 1",
        )
        self.assertEqual(
            typing_timing_text({"key": "Ctrl+V", "count": 2, "errors": 0}),
            "Ctrl+V · нет замера · замеров: 2 · ошибок: 0",
        )


if __name__ == "__main__":
    unittest.main()
