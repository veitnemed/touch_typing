"""Hosted X11: use real ordinary cards and continue active practice past the first task."""
import json
from test_preview2_native import QA, out
from test_home_focus_x11 import exercise_header_focus

TEXT_PREFIX = {"code-rename-confirm", "project-search-submit", "exact-find-submit", "quick-choose"}
TYPED_FINISH = {"notebook-type", "python-edit-write", "file-search-query"}


class CourseCards(QA):
    def chord(self, label):
        # XTest posts to the display asynchronously. Under CI load a fixed
        # number of GTK timer ticks can elapse before routing the events. Wait
        # for observed press AND release on every physical key; never repeat a
        # credited shortcut merely because the renderer has not seen it yet.
        keys = self.chord_codes(label)
        receipts = {(key, down): self.received.get((key, down), 0) for key in keys for down in (True, False)}
        yield from super().chord(label)
        for _ in range(100):
            if all(self.received.get(event, 0) > prior for event, prior in receipts.items()):
                return
            yield
        observed = {event: self.received.get(event, 0) - prior for event, prior in receipts.items()}
        raise AssertionError(("native X11 delivery did not settle", label, observed))

    def advance_card(self, lab):
        s = lab.state
        t, m = s["task"], s["mission"]
        goal, previous = t["id"], s["solved"]
        value = t.get("text","")
        if goal == "disk-capacity-verdict":
            from test_terminal_disk_space import visible_capacity
            need, free = visible_capacity(s["scene"]["terminal"]["output"], s["desktopProfile"] == "windows")
            yield from self.chord("2" if free >= need else "1")
            assert lab.state["solved"] == previous + 1
            return
        if goal == "terminal-interrupt":
            for _ in range(750):
                if lab.state["scene"]["terminal"]["logIncidentArrived"]: break
                yield
            assert lab.state["scene"]["terminal"]["logIncidentArrived"]
        if m == "code-traceback-line" and goal == "save":
            for key in ("End", "Backspace", value):
                yield from self.chord(key)
        elif goal == "project-search-repair":
            for key in ("End","Backspace","5"):
                yield from self.chord(key)
        elif goal == "save" and m == "code-project-file-move":
            yield from self.chord("Ctrl+End")
            yield from self.typed({"id":"type-code","text":value})
        elif value and (goal in TEXT_PREFIX or m.startswith("code-notebook-") and goal == "save"
                        or m == "code-find-exact-edit" and goal == "save"):
            yield from self.typed({"id":"type-code","text":value})
        if t["keys"]:
            for _ in range(28 if t["keys"] in ("Down","Up","Tab","Shift+Tab") else 1):
                yield from self.chord(t["keys"])
                if lab.state["solved"] > previous:
                    break
        elif goal in TYPED_FINISH:
            yield from self.typed({"id":"type-code","text":value})
        else:
            yield from self.typed(t)
        assert lab.state["solved"] == previous+1, (
            m, goal, value, s["phase"], t.get("keys"), lab.state.get("status"), lab.state["solved"], previous
        )

    def selected_journal(self, ps):
        choose, picker, level, mode, actions, timer, start = self.home_configure["terminal"]
        choose.grab_focus()
        yield from self.chord("Space")
        titles = picker.get_model()
        name = "Разобрать сбой синхронизации в Windows PowerShell" if ps else "Найти новый сбой в журнале Bash"
        picker.set_selected(next(i for i in range(titles.get_n_items()) if titles.get_string(i)==name))
        # The journal tests check consecutive steps in one terminal workspace.
        # The adaptive coaching mode can insert recall in an earlier workspace.
        mode.set_selected(0)
        actions.set_selected(0); timer.set_selected(0); start.grab_focus()
        yield from self.chord("Enter")
        for _ in range(90):
            if self.lab and self.lab.active and not self.lab.state["paused"]: break
            yield
        return self.lab

    def ordinary_card(self, app):
        self.home_cards[app].grab_focus()
        yield from self.chord("Enter")
        for _ in range(90):
            if self.lab and self.lab.active and not self.lab.state["paused"]:
                break
            yield
        return self.lab

    def exercise(self):
        yield from exercise_header_focus(self)
        witness = []
        for environment, apps in (
            ("ubuntu", ("chrome","code","terminal","ubuntu","workday")),
            ("windows", ("windows","terminal","workday")),
        ):
            for app in apps:
                self.navigate("home")
                for _ in range(25): yield
                self.focus_window()
                self.live_os_choices[environment].grab_focus()
                yield from self.chord("Space")
                for _ in range(18): yield
                lab = yield from self.ordinary_card(app)
                assert (lab and lab.active and not lab.state["paused"] and lab.window_only_keys and lab.surface is None
                    and lab.state["app"] == app and lab.state["actionLimit"] == 0), (environment,app,lab.state if lab else None)
                assert not lab.prep.get_visible(), "a card must not open a new catalog"
                self.focus_window()
                lab.desktop.grab_focus()
                first=lab.state["mission"]
                length=lab.state["scenarioLength"]
                trace=[]
                self.capture_widget_png(out/f"card-{environment}-{app}-01-start.png")
                if app == "terminal":
                    assert first == "terminal-delivery-sync-" + ("ps" if environment == "windows" else "bash") and length == 4
                while lab.state["solved"] < 20 or lab.state["mission"] == first:
                    s=lab.state
                    assert lab.active and not s.get("limitDecisionPending") and s["solved"] < 100, (app,s["solved"],s["mission"],length)
                    if s["transitionPending"]:
                        yield from self.chord("Enter")
                        assert not lab.state["transitionPending"] and lab.state["solved"] == s["solved"]
                        continue
                    yield from self.advance_card(lab)
                    trace.append(s["task"]["id"])
                s=lab.state
                assert lab.active and not s["finished"] and s["mission"] != first, (app,s["mission"])
                self.capture_widget_png(out/f"card-{environment}-{app}-02-continuation.png")
                witness.append(dict(environment=environment,app=app,initial=first,first_actions=length,
                                    second=s["mission"],successful=s["solved"],trace=trace))
                self.return_live_catalog(app)
                for _ in range(22): yield
                assert self.mode == "home" and self.lab is None
                assert not any(card.has_css_class("reference-selected") for card in self.home_cards.values())
                if app == "code":
                    self.capture_widget_png(out/f"card-{environment}-{app}-03-returned-focus.png")
                fresh = yield from self.ordinary_card(app)
                assert fresh and not fresh.state["paused"]
                assert fresh.state["solved"] == 0 and fresh.state["scenarioCompletedGoals"] == 0
                self.return_live_catalog(app)
                for _ in range(20): yield
                print("PASS GTK", environment, app, first, "→", s["mission"], s["solved"], flush=True)
        (out/"live-card-success.json").write_text(json.dumps(witness,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
        print("PASS GTK card boundaries:", [(x["environment"],x["app"],x["successful"]) for x in witness],flush=True)


if __name__=="__main__":
    app=CourseCards()
    result=app.run([])
    raise SystemExit(1 if app.smoke_failure else result)
