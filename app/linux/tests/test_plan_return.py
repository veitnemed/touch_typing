"""Run the real result and navigation handlers without requiring a display."""
import unittest
from unittest.mock import MagicMock, patch
import touch_typing as ui


class ResultReturn(unittest.TestCase):
    def test_plan_return_after_review(self):
        for origin, caption in (("plan", "К плану"), (None, "К урокам")):
            with self.subTest(origin=origin), patch.multiple(
                    ui, **{name: MagicMock() for name in
                           ("Gtk", "scroll", "box", "expand", "text", "row", "stamina_modal", "button")}):
                app = MagicMock()
                app.workout = None
                app.typing_origin = (origin, "WordsEN", 0) if origin else None
                app.plan_pin = None
                app.return_from_typing = ui.Studio.return_from_typing.__get__(app)
                state = dict(seconds=12, title="Контроль", count=160, errors=0, cpm=800,
                             accuracyLabel="100%", mode="mistake-review", isReview=True,
                             sourceMode="WordsEN", reviewStage=3, reviewTotalStages=3)
                ui.Studio.build_result(app, "typing", dict(state=state, series=[]), (), True)
                label, activate, _ = ui.button.call_args.args
                self.assertEqual(label, caption)
                activate()
                app.navigate.assert_called_once_with(origin or "typing")
                self.assertIsNone(app.typing_origin)
                self.assertIsNone(app.result_again)


    def test_same_text_preserves_plan(self):
        app = MagicMock()
        app.workout = None
        app.typing_session.phase = None
        pin = {"mode": "WordsEN", "kind": "typing"}
        origin = ("plan", "WordsEN", 0)
        app.typing_origin, app.plan_pin = origin, pin
        app.typing_start_options = dict(mode="WordsEN", cycles=2)
        def navigate(page):
            self.assertEqual(page, "typing")
            app.plan_pin = None
        app.navigate.side_effect = navigate
        ui.Studio.repeat_text(app, "token")
        request = app.open_typing_session.call_args
        self.assertEqual(request.kwargs, dict(mode="WordsEN", cycles=2, repeatSource="token"))
        self.assertNotIn("repeatSource", app.typing_start_options)
        request.args[1]({"id": "new"})
        app.accept_typing_run.assert_called_once_with({"id": "new"})
        self.assertEqual((app.typing_origin, app.plan_pin), (origin, pin))
        ui.Studio.replay_result(app, "typing", ())
        app.launch_pin.assert_called_once_with(pin)
