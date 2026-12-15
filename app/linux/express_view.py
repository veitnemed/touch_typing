"""Keyboard and engine bridge for the Night Express workbench."""

from copy import copy

from gi.repository import Gdk, GLib, Gtk

from night_express import ExpressCanvas
from selection_live import (LiveCue, LiveDemonstration, PracticePoller, practice_label,
                            same_except_clock, format_accuracy, note_practice_episode, clear_practice_notice, instruction_with_focus,
                            practice_result_widget, cycle_practice_focus)


class ExpressView(Gtk.Box):
    def __init__(self, host, mission_id="night-express"):
        super().__init__(orientation=Gtk.Orientation.VERTICAL)
        self.host = host
        self.mission_id = mission_id
        self.state = None
        self.pressed = set()
        self.leave_on_release = False
        self.csv_scroll = {}
        self.csv_caret = {}
        self.csv_viewport = {}
        self.notebook_scroll = 0
        self.notebook_hscroll = 0
        self.notebook_max_hscroll = 0
        self.notebook_signature = None
        self.notebook_max_scroll = 0
        self.pause_selection = 0
        self.hint_requested = False
        self.last_practice_notice = ""
        self.practice_notice_timer = 0
        self.shortcut_access = "inactive"
        self.capture_surface = None
        self.capture_handler = 0
        self.capture_generation = 0
        self.capture_pending = False
        self.capture_denied = False
        self.capture_timer = 0
        self.capture_denial_timer = 0
        self.capture_focus_timer = 0
        self._demo_key_down = False
        self._notebook_ui_keys = set()
        if mission_id.startswith("field-"):
            from field_view import FieldCanvas
            self.canvas = FieldCanvas(self)
        else:
            self.canvas = ExpressCanvas(self)
        self.canvas.connect("map", self.canvas_mapped)
        self.canvas.connect("unmap", self.canvas_unmapped)
        self.demo_overlay = Gtk.Overlay(child=self.canvas)
        from studio_widgets import add, box, button, expand, row, text
        self.practice_result_card = box(Gtk.Orientation.VERTICAL, 0)
        self.practice_result_card.set_halign(Gtk.Align.CENTER)
        self.practice_result_card.set_valign(Gtk.Align.CENTER)
        self.practice_result_card.set_vexpand(True)
        self.practice_result_layer = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER)
        self.practice_result_layer.add_css_class("live-practice-result-layer")
        self.practice_result_layer.set_child(self.practice_result_card)
        self.practice_result_layer.set_visible(False)
        self.practice_result_layer.set_hexpand(True); self.practice_result_layer.set_vexpand(True)
        self.practice_result_signature = None
        self.demo_overlay.add_overlay(self.practice_result_layer)
        self.demo_overlay.set_measure_overlay(self.practice_result_layer, False)
        self.practice_result_selection = 0
        self.practice_result_buttons = []
        self.demo_overlay.set_hexpand(True)
        self.demo_overlay.set_vexpand(True)
        field_mission = mission_id.startswith("field-")
        target = self.canvas.stage if field_mission else self.canvas
        if field_mission:
            placement = self.canvas.hud_overlay
        else:
            from studio_widgets import add, box, button, expand, row, text
            self.demo_button = button("Показать · F7", lambda: self.demo.toggle(), "live-demo-trigger")
            self.demo_button.set_valign(Gtk.Align.CENTER)
            self.night_status = text("", "live-practice-status")
            self.night_status.set_visible(False)
            self.night_instruction = text("", "live-night-instruction", wrap=True)
            self.night_instruction.set_lines(2)
            self.night_hint = text("", "selection-feedback", wrap=True)
            self.night_hint.set_visible(False)
            self.night_progress = Gtk.ProgressBar()
            self.night_progress.add_css_class("live-minimal-progress")
            self.night_progress.set_hexpand(False)
            self.night_progress.set_size_request(150, -1)
            self.night_pause = button("Пауза  ·  Esc", self.pause, "live-minimal-pause")
            self.demo_button.set_visible(False)
            night_controls = add(box(Gtk.Orientation.VERTICAL, 3), self.night_status, self.night_progress, self.night_pause)
            self.night_demo_bar = add(box(Gtk.Orientation.VERTICAL, 2, "selection-live-hud"),
                                      add(row(12), expand(add(box(Gtk.Orientation.VERTICAL, 3), self.night_instruction, self.night_hint)), night_controls))
            self.night_demo_overlay = Gtk.Overlay(child=self.night_demo_bar)
            self.night_demo_overlay.set_size_request(-1, 88)
            placement = self.night_demo_overlay
        self.demo = LiveDemonstration(self, placement, target,
                                      self.show_demo_frame, self.restore_demo_frame, inline=True)
        self.demo_panel = self.demo.panel
        self.practice_poller = PracticePoller(self)
        if field_mission:
            self.demo_button = self.canvas.demo_button
        self.append(self.demo_overlay)
        if not field_mission:
            self.append(self.night_demo_overlay)
        self.start()

    def set_demo_hud_visible(self, visible):
        if hasattr(self, "night_demo_bar"):
            self.night_demo_bar.set_opacity(0.0 if visible else 1.0)
            self.night_demo_bar.set_can_target(not visible)

    @property
    def demo_active(self):
        return bool(self.demo.active)

    @property
    def demo_state(self):
        return self.demo.state if self.demo.active else None

    def show_demo_frame(self, _state):
        self.canvas.redraw()

    def begin_demo_view(self):
        self._demo_viewport_backup = {
            "csv_scroll": dict(self.csv_scroll), "csv_caret": dict(self.csv_caret),
            "csv_viewport": dict(self.csv_viewport), "notebook_scroll": self.notebook_scroll,
            "notebook_signature": self.notebook_signature, "notebook_max_scroll": self.notebook_max_scroll,
            "notebook_hscroll": self.notebook_hscroll, "notebook_max_hscroll": self.notebook_max_hscroll,
        }
        desktop = getattr(self.canvas, "desktop", None)
        if desktop is not None:
            self._demo_viewport_backup["desktop"] = {
                "field_scroll": dict(desktop.field_scroll),
                "_field_files_scroll": dict(desktop._field_files_scroll),
                "_terminal_scroll": dict(desktop._terminal_scroll),
                "_notebook_views": {key: copy(value) for key, value in desktop._notebook_views.items()},
                "field_grid_columns": desktop.field_grid_columns,
            }

    def end_demo_view(self, restore):
        saved = getattr(self, "_demo_viewport_backup", None)
        self._demo_viewport_backup = None
        if not saved or not restore:
            return
        for name in ("csv_scroll", "csv_caret", "csv_viewport", "notebook_scroll",
                     "notebook_signature", "notebook_max_scroll", "notebook_hscroll", "notebook_max_hscroll"):
            setattr(self, name, saved[name])
        desktop = getattr(self.canvas, "desktop", None)
        if desktop is not None and "desktop" in saved:
            for name, value in saved["desktop"].items():
                setattr(desktop, name, value)

    def restore_demo_frame(self):
        self.canvas.redraw()

    def start(self):
        # Keep physically held keys until release, including a held Enter that
        # completed the last cell or triggered this restart.
        self.demo.stop(notify=True, restore=False)
        self.csv_scroll.clear()
        self.csv_caret.clear()
        self.csv_viewport.clear()
        self.notebook_scroll = 0
        self.notebook_hscroll = 0
        self.notebook_max_hscroll = 0
        self.notebook_signature = None
        payload = {"id": self.mission_id, "practiceSeconds": getattr(self.host, "live_practice_seconds", 600)}
        if hasattr(self.host, "native_layout"):
            payload["nativeLayout"] = self.host.native_layout() or ""
        if hasattr(self.host, "lab_desktop_profile"):
            payload["desktopProfile"] = self.host.lab_desktop_profile()
        if getattr(self.host, "live_recall_next", False): payload["recall"] = True
        self.state = None
        self.story_was_complete = False
        self.render(self.host.call("selection-start", **payload))
        story = ((self.state or {}).get("story") or {})
        self.story_was_complete = bool(story.get("replay", story.get("complete")))
        return self.state

    def advance_coach(self):
        state = self.state or {}
        if not state.get("finished") or not state.get("coach"):
            return
        if state.get("saveError"):
            self.send("selection-result")
            return
        next_id = state["coach"].get("nextId") or ""
        if next_id:
            # Reuse the view so an Enter held across lessons stays pressed
            # until its physical release reaches the new session.
            self.mission_id = next_id
            if self.start() is None:
                self.go_catalog()
            elif self.canvas.get_mapped():
                self.canvas.grab_focus()
        else:
            self.go_catalog()

    def send(self, operation, **payload):
        if self.demo.active and operation == "selection-pointer":
            self.demo.stop(notify=True)
            return None
        state = self.host.call(operation, **payload)
        if state:
            # F1 also toggles a client-side visibility flag. The engine may
            # return an otherwise identical snapshot, which still needs paint.
            refresh_hint = (self.mission_id.startswith("field-") and operation == "selection-key"
                            and payload.get("key") == "F1" and payload.get("pressed"))
            self.render(state, force=refresh_hint)
        elif getattr(getattr(self.host, "engine", None), "disconnected", False):
            self.host.navigate("selection-catalog", manual=False)
        return state

    def render(self, state, *, force=False):
        if state is None:
            return
        previous = self.state
        self.state = state
        note_practice_episode(self, previous, state)
        if previous and previous.get("session") != state.get("session"):
            self.hint_requested = False
            self.csv_scroll.clear(); self.csv_caret.clear(); self.csv_viewport.clear()
            self.notebook_scroll = 0; self.notebook_hscroll = 0; self.notebook_max_hscroll = 0
            self.notebook_signature = None; self.notebook_max_scroll = 0
            desktop = getattr(self.canvas, "desktop", None)
            if desktop is not None: desktop.reset_step_view()
        self.update_practice_status(state)
        practice = state.get("practice") or {}
        done = bool(state.get("finished") and practice.get("done"))
        single_error = bool(state.get("finished") and state.get("saveError") and not done)
        self.practice_result_layer.set_visible(done or single_error)
        signature = (("practice", repr(practice), str(state.get("saveError") or ""), state.get("session"), repr(state.get("story"))) if done
                     else ("single", str(state.get("saveError")), state.get("session")) if single_error else None)
        if signature != self.practice_result_signature:
            self.practice_result_signature = signature
            if done: self.show_practice_result(practice)
            elif single_error: self.show_single_save_error(state)
        if hasattr(self, "night_demo_overlay"):
            instruction = state.get("task") or ""
            if isinstance(instruction, dict):
                instruction = instruction.get("title") or instruction.get("text") or ""
            focus = str((state.get("cue") or {}).get("focus") or "")
            instruction = instruction_with_focus(instruction, focus)
            single_done = bool(state.get("finished") and not practice.get("done") and not state.get("saveError"))
            if single_done:
                report = state.get("report") or {}
                accuracy = float(report.get("accuracy", 0) or 0)
                shown = "< 100%" if report.get("errors") and accuracy >= 99.95 else format_accuracy(accuracy)
                instruction = "Задание выполнено  ·  Точность " + shown
            if single_done: self.night_demo_bar.add_css_class("live-night-result")
            else: self.night_demo_bar.remove_css_class("live-night-result")
            self.night_instruction.set_label(str(instruction))
            hint = "Enter — заново  ·  Esc — к тренировкам" if single_done else str(state.get("hint") or "")
            self.night_hint.set_label(hint)
            self.night_hint.set_visible(bool(hint) and not state.get("paused"))
            self.night_pause.set_visible(not single_done)
            self.night_progress.set_visible(not single_done)
            self.night_demo_overlay.set_size_request(-1, -1 if single_done else 88)
            total = state.get("total", 0) or 0
            fraction = (practice.get("remaining", 0) / practice["duration"] if practice.get("duration")
                        else state.get("solved", 0) / total if total else 0)
            self.night_progress.set_fraction(max(0, min(1, fraction)))
            self.night_instruction.set_visible(bool(instruction))
            self.night_demo_overlay.set_visible(not bool(state.get("finished")) or single_done)
        if state.get("paused") or state.get("finished"):
            self.release_shortcuts()
        elif previous is None or previous.get("paused") or previous.get("finished"):
            self.acquire_shortcuts()
        if (
            previous is not None
            and not force
            and same_except_clock(previous, state)
        ):
            return
        self.canvas.redraw()

    def update_practice_status(self, state):
        practice = state.get("practice")
        if hasattr(self, "night_status"):
            caption = practice_label(practice)
            self.night_status.set_label(("Осталось " + caption) if practice and practice.get("duration") and caption else caption)
            self.night_status.set_visible(bool(practice) and not state.get("finished"))
        if hasattr(self.canvas, "update_practice_status"):
            self.canvas.update_practice_status(state)

    def extend_practice(self):
        session = (self.state or {}).get("session")
        if not session: return
        state = self.send("selection-extend", session=session)
        if state and not state.get("finished") and self.canvas.get_mapped():
            self.canvas.grab_focus()

    def recommend_practice(self, ident):
        self.host.live_practice_seconds = 600
        self.host.live_recall_next = True
        try:
            self.host.navigate("selection-live", selection_id=ident)
        finally:
            self.host.live_recall_next = False

    def show_practice_result(self, practice):
        from studio_widgets import clear
        clear(self.practice_result_card)
        story = (self.state or {}).get("story") or {}
        count, required = story.get("collected"), story.get("required")
        progress = f"{count}/{required}" if isinstance(count, int) and isinstance(required, int) and required > 0 else ""
        content, self.practice_result_controls = practice_result_widget(
            practice, repeat=self.restart, catalog=self.go_catalog, extend=self.extend_practice,
            recommend=self.recommend_practice, save=lambda: self.send("selection-result"),
            discard=lambda: self.host.confirm_live_discard(self.go_catalog), save_error=(self.state or {}).get("saveError", ""),
            session=(self.state or {}).get("session", ""), lesson_title=(self.state or {}).get("lessonTitle") or (self.state or {}).get("title") or "",
            story=bool(story), story_complete=bool(story.get("complete") and not self.story_was_complete),
            story_progress=progress, story_replay=bool(story.get("replay", self.story_was_complete)))
        self.practice_result_card.append(content)
        self.practice_result_buttons = [self.practice_result_controls["repeat"], self.practice_result_controls["catalog"]]
        GLib.idle_add(self.focus_result_selection)

    def show_single_save_error(self, state):
        from studio_widgets import add, box, button, clear, text
        clear(self.practice_result_card)
        content = box(Gtk.Orientation.VERTICAL, 10, "live-practice-result")
        content.set_halign(Gtk.Align.CENTER)
        content.append(text("Результат не сохранён", "live-practice-result-title", wrap=True))
        content.append(text(str(state.get("saveError") or ""), "live-practice-result-error", wrap=True))
        save = button("Повторить сохранение", lambda: self.send("selection-result"), "live-practice-secondary")
        discard = button("Выйти без сохранения", lambda: self.host.confirm_live_discard(self.go_catalog), "live-practice-secondary")
        save.set_halign(Gtk.Align.START); discard.set_halign(Gtk.Align.START)
        add(content, save, discard)
        self.practice_result_controls = {"save": save, "discard": discard}
        self.practice_result_card.append(content)
        GLib.idle_add(self.focus_result_selection)

    def focus_result_selection(self):
        if self.practice_result_layer.get_mapped() and self.practice_result_controls:
            controls = self.practice_result_controls
            control = controls.get("save") or (controls.get("catalog") if controls.get("catalog") and controls["catalog"].has_css_class("live-practice-primary") else None) or (controls.get("extend") if controls.get("extend") and controls["extend"].has_css_class("live-practice-primary") else controls.get("repeat"))
            if control: control.grab_focus()
        return GLib.SOURCE_REMOVE

    def pause_actions(self):
        actions = [("Продолжить", self.resume)]
        if (self.state or {}).get("practice"):
            actions.append(("Завершить", self.finish_practice))
        return actions + [("Заново", self.restart), ("Архив · 1987", lambda: self.host.open_aircheck(self.canvas)),
                          ("К истории" if (self.state or {}).get("story") else "В каталог", self.go_catalog)]

    def finish_practice(self):
        self.send("selection-finish")

    def desktop_shortcuts(self):
        return (self.mission_id.startswith("field-") and
                (self.state or {}).get("app") in ("ubuntu", "windows", "workday", "circle"))

    def canvas_mapped(self, widget):
        self.practice_poller.start()
        widget.grab_focus()
        self.acquire_shortcuts()

    def canvas_unmapped(self, _widget):
        self.practice_poller.stop()
        clear_practice_notice(self)
        self.demo.stop(notify=False)
        self.release_shortcuts()

    def shortcut_status(self, value):
        if self.shortcut_access != value:
            self.shortcut_access = value
            if self.state and self.mission_id.startswith("field-"):
                self.canvas.redraw()

    def clear_shortcut_timers(self):
        for name in ("capture_timer", "capture_denial_timer", "capture_focus_timer"):
            timer = getattr(self, name)
            if timer:
                GLib.source_remove(timer)
                setattr(self, name, 0)

    def release_shortcuts(self):
        self.capture_generation += 1
        self.clear_shortcut_timers()
        surface, handler = self.capture_surface, self.capture_handler
        self.capture_surface = None
        self.capture_handler = 0
        self.capture_pending = False
        if surface is not None:
            try:
                if handler:
                    surface.disconnect(handler)
                surface.restore_system_shortcuts()
            except (TypeError, RuntimeError, GLib.Error):
                # The toplevel can have been destroyed during unmapping.
                pass
        if self.shortcut_access in ("pending", "captured"):
            self.shortcut_status("fallback" if self.capture_denied else "inactive")

    def acquire_shortcuts(self):
        state = self.state or {}
        window = getattr(self.host, "window", None)
        if (not self.desktop_shortcuts() or not window or state.get("paused") or state.get("finished")
                or not self.canvas.get_mapped() or not window.is_active() or self.capture_surface):
            return
        if self.capture_denied:
            self.shortcut_status("fallback")
            return
        display = window.get_display()
        if display.__gtype__.name != "GdkWaylandDisplay":
            # X11 remains strictly window-only: never use a global keyboard grab.
            self.shortcut_status("fallback")
            return
        surface = window.get_surface()
        if not isinstance(surface, Gdk.Toplevel):
            self.capture_denied = True
            self.shortcut_status("fallback")
            return
        self.capture_surface = surface
        self.capture_pending = True
        generation = self.capture_generation
        self.capture_handler = surface.connect("notify::shortcuts-inhibited",
                                               lambda *_: GLib.idle_add(self.resolve_shortcuts, generation))
        self.shortcut_status("pending")
        try:
            surface.inhibit_system_shortcuts(None)
        except (TypeError, RuntimeError, GLib.Error):
            self.capture_denied = True
            self.release_shortcuts()
            self.shortcut_status("fallback")
            return
        self.capture_timer = GLib.timeout_add_seconds(15, self.shortcut_timeout, generation)
        self.capture_denial_timer = GLib.timeout_add(700, self.shortcut_denial_check, generation)
        GLib.idle_add(self.resolve_shortcuts, generation)

    def resolve_shortcuts(self, generation):
        if generation != self.capture_generation or self.capture_surface is None:
            return GLib.SOURCE_REMOVE
        surface = self.capture_surface
        if surface.get_property("shortcuts-inhibited"):
            window = getattr(self.host, "window", None)
            if not self.canvas.get_mapped() or not window:
                self.release_shortcuts()
                self.pause()
            elif not window.is_active():
                # GNOME may report approval just before returning focus from
                # its system dialog to our toplevel.
                if self.capture_pending and not self.capture_focus_timer:
                    self.capture_focus_timer = GLib.timeout_add(250, self.shortcut_focus_grace, generation)
                elif not self.capture_pending:
                    self.release_shortcuts()
                    self.pause()
            else:
                self.capture_pending = False
                self.clear_shortcut_timers()
                self.shortcut_status("captured")
        elif not self.capture_pending:
            # A compositor can revoke an already granted inhibition.
            self.capture_denied = True
            self.release_shortcuts()
            self.shortcut_status("fallback")
        return GLib.SOURCE_REMOVE

    def shortcut_focus_grace(self, generation):
        if generation != self.capture_generation:
            return GLib.SOURCE_REMOVE
        self.capture_focus_timer = 0
        window = getattr(self.host, "window", None)
        if window and window.is_active() and self.canvas.get_mapped():
            self.resolve_shortcuts(generation)
            if self.capture_pending and not self.capture_denial_timer:
                self.capture_denial_timer = GLib.timeout_add(350, self.shortcut_denial_check, generation)
        else:
            self.release_shortcuts()
            self.pause()
        return GLib.SOURCE_REMOVE

    def shortcut_denial_check(self, generation):
        if generation != self.capture_generation:
            return GLib.SOURCE_REMOVE
        self.capture_denial_timer = 0
        window = getattr(self.host, "window", None)
        if (self.capture_pending and window and window.is_active() and self.capture_surface
                and not self.capture_surface.get_property("shortcuts-inhibited")):
            self.capture_denied = True
            self.release_shortcuts()
            self.shortcut_status("fallback")
        return GLib.SOURCE_REMOVE

    def shortcut_timeout(self, generation):
        if generation != self.capture_generation:
            return GLib.SOURCE_REMOVE
        self.capture_timer = 0
        if self.capture_pending:
            self.capture_denied = True
            self.release_shortcuts()
            self.shortcut_status("fallback")
            window = getattr(self.host, "window", None)
            if window and not window.is_active():
                self.pause()
        return GLib.SOURCE_REMOVE

    def restart(self):
        if self.host.live_save_blocked():
            self.host.confirm_live_discard(self.restart)
            return
        self._live_discarded = False
        if self.start() is None:
            self.host.set_lesson_header()
            self.host.navigate("home", manual=False)
        elif self.canvas.get_mapped():
            self.canvas.grab_focus()

    def resume(self):
        self.send("selection-resume")
        if self.canvas.get_mapped():
            self.canvas.grab_focus()

    def pause(self):
        self.demo.stop(notify=False)
        if self.state and not self.state.get("paused") and not self.state.get("finished"):
            self.pause_selection = 0
            self.release_shortcuts()
            self.send("selection-pause")

    def leave(self):
        if not getattr(self, "_live_discarded", False):
            if self.host.call("selection-leave") is not True:
                return False
        self.practice_poller.stop()
        clear_practice_notice(self)
        self.demo.stop(notify=False, restore=False)
        self.release_shortcuts()
        self.pressed.clear()
        return True

    def go_catalog(self):
        self.host.navigate("broadcast" if self.mission_id.startswith("field-night-") else "selection-catalog")

    def focus(self, active):
        if not active:
            self.demo.stop(notify=False)
            self.pressed.clear()
            self.leave_on_release = False
            if self.capture_pending and self.capture_surface:
                # The compositor's permission dialog may temporarily take
                # focus before or just after it grants the request.
                if self.capture_surface.get_property("shortcuts-inhibited") and not self.capture_focus_timer:
                    self.capture_focus_timer = GLib.timeout_add(250, self.shortcut_focus_grace, self.capture_generation)
                return
            self.release_shortcuts()
            self.pause()
        elif self.capture_pending:
            generation = self.capture_generation
            GLib.idle_add(self.resolve_shortcuts, generation)
            if not self.capture_denial_timer:
                self.capture_denial_timer = GLib.timeout_add(350, self.shortcut_denial_check, generation)
        else:
            self.acquire_shortcuts()

    def key_down(self, key, keyval=None):
        if not self.state or not key:
            return True
        # A terminal learner can request help directly from the pause. Resume
        # the same session first; an already visible hint must not be toggled off.
        if (self.state.get("paused") and self.state.get("app") == "terminal" and
                key in ("F1", "F7") and not self.pressed & {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper"}):
            if key in self.pressed or (key == "F7" and self._demo_key_down):
                return True
            visible_hint = str(self.state.get("hint") or "")
            self.resume()
            if key == "F1" and visible_hint and not visible_hint.startswith("F1 — подсказка"):
                self.pressed.add(key)
                self._notebook_ui_keys.add(key)
                return True
        if key == "F7":
            if not self._demo_key_down:
                self._demo_key_down = True
                self.demo.toggle()
            return True
        if self.demo.active:
            self.demo.stop(notify=True)
        else:
            self.demo.dismiss_notice()
        repeat = key in self.pressed
        scene = self.state.get("scene") or {}
        terminal_menu = (scene.get("terminalWindow") or {}).get("menu")
        overlay = any(scene.get(name) for name in ("overview", "desktopOverlay", "switcher")) or self.state.get("switcher")
        if (key == "F9" and not repeat and self.state.get("app") == "terminal" and
                not self.state.get("paused") and not self.state.get("finished") and
                not terminal_menu and not overlay and not self.pressed & {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper", "LShift", "RShift"}):
            # Keep the terminal's Escape semantics, including an unfinished line.
            self.pressed.add(key)
            self._notebook_ui_keys.add(key)
            self.pause()
            return True
        if key == "F1" and not repeat and self.mission_id.startswith("field-"):
            self.hint_requested = not self.hint_requested
        self.pressed.add(key)
        if self.state.get("paused") or self.state.get("finished"):
            if self.state.get("finished") and self.state.get("saveError") and not (self.state.get("practice") or {}).get("done"):
                if key == "Tab" and not repeat:
                    cycle_practice_focus(self.practice_result_controls, self.get_root(), bool(self.pressed & {"LShift", "RShift"}))
                    return True
                if key == "Esc":
                    if not repeat: self.leave_on_release = True
                    return True
                if key == "S" and self.pressed & {"LCtrl", "RCtrl"} and not repeat:
                    self.send("selection-result")
                    return True
                if key in ("Enter", "NumEnter", "Space"):
                    if repeat: return True
                    focused = self.get_root().get_focus() if self.get_root() else None
                    if isinstance(focused, Gtk.Button): return False
                    if key != "Space": self.send("selection-result")
                    return True
                return True
            if self.state.get("finished") and self.state.get("saveError") and key == "S" and self.pressed & {"LCtrl", "RCtrl"} and not repeat:
                self.send("selection-result")
                return True
            if self.state.get("finished") and (self.state.get("practice") or {}).get("done"):
                if key == "Tab" and not repeat:
                    cycle_practice_focus(self.practice_result_controls, self.get_root(),
                                         bool(self.pressed & {"LShift", "RShift"}))
                    return True
                if key == "Esc":
                    if not repeat: self.leave_on_release = True
                    return True
                if key in ("Enter", "NumEnter", "Space"):
                    if repeat: return True
                    focused = self.get_root().get_focus() if self.get_root() else None
                    if isinstance(focused, (Gtk.Button, Gtk.Expander)) or focused and focused.is_ancestor(self.practice_result_card):
                        return False
                    if key != "Space":
                        if self.host.live_save_blocked(): self.send("selection-result")
                        elif (self.state.get("story") or {}).get("complete") and not self.story_was_complete: self.go_catalog()
                        elif (self.state.get("practice") or {}).get("canExtend"): self.extend_practice()
                        else: self.restart()
                        return True
                return False
            coach_finished = self.state.get("finished") and bool(self.state.get("coach"))
            if coach_finished:
                if key == "R" and self.pressed & {"LCtrl", "RCtrl"} and not repeat and not self.state.get("saveError"):
                    self.restart()
                elif key in ("Enter", "NumEnter") and not repeat:
                    self.advance_coach()
                elif key == "Esc" and not repeat:
                    self.leave_on_release = True
                return True
            if (
                self.state.get("paused")
                and key in ("Tab", "Right", "Down", "Left", "Up")
                and not repeat
            ):
                backwards = key in ("Left", "Up") or (
                    key == "Tab" and bool(self.pressed & {"LShift", "RShift"})
                )
                self.pause_selection = (self.pause_selection + (-1 if backwards else 1)) % len(self.pause_actions())
                self.canvas.redraw()
            elif key in ("Enter", "NumEnter", "Space") and not repeat:
                if self.state.get("paused"):
                    self.pause_actions()[self.pause_selection][1]()
                elif self.mission_id.startswith("field-") and self.state.get("saveError"):
                    if key in ("Enter", "NumEnter"):
                        self.send("selection-result")
                else:
                    self.restart()
            elif key == "Esc" and not repeat:
                self.leave_on_release = True
            return True
        scene = self.state.get("scene") or {}
        desktop = getattr(self.canvas, "desktop", None)
        active_window = next((window for window in scene.get("windows", ()) if window.get("active")), {})
        if (desktop and key in ("PageUp", "PageDown") and not self.state.get("field") and
                not active_window.get("tabSearch") and not active_window.get("chromeMenu") and
                not self.pressed & {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper", "LShift", "RShift"} and
                desktop.mail_viewport_key(key)):
            self._notebook_ui_keys.add(key)
            return True
        notebook = active_window.get("notebook") or {}
        if desktop and notebook and not self.pressed & {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper"}:
            shift = bool(self.pressed & {"LShift", "RShift"})
            menu = bool(getattr(desktop, "_notebook_menu", ""))
            viewport = key in ("PageUp", "PageDown") and not notebook.get("editing")
            if (menu or viewport or key == "F10" and shift) and desktop.notebook_viewport_key(key, shift):
                self._notebook_ui_keys.add(key)
                return True
        if not scene and self.state.get("active") == 0 and not self.pressed & {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper"}:
            shift = bool(self.pressed & {"LShift", "RShift"})
            if self.canvas.notebook_menu and self.canvas.notebook_menu_key(key):
                self._notebook_ui_keys.add(key)
                return True
            if key == "F10" and shift:
                self.canvas.open_notebook_menu()
                self._notebook_ui_keys.add(key)
                return True
        desktop_overlay = any(scene.get(name) for name in ("overview", "desktopOverlay", "switcher"))
        if key == "Esc" and not self.state.get("consumesEscape") and not desktop_overlay and not self.state.get("switcher") and not self.state.get("find") and (not self.state.get("field") or self.state.get("field") == "terminal"):
            if not repeat:
                self.pause()
            return True
        code = Gdk.keyval_to_unicode(keyval) if keyval is not None else 0
        payload = dict(key=key, pressed=True, repeat=repeat)
        active_window = next((window for window in scene.get("windows", ()) if window.get("active")), {})
        if self.mission_id.startswith("field-") and active_window.get("app") == "files":
            desktop = getattr(self.canvas, "desktop", None)
            if desktop is not None:
                payload["gridColumns"] = max(1, int(getattr(desktop, "field_grid_columns", 1)))
        if self.state.get("app") == "terminal" and hasattr(self.host, "native_layout"):
            payload["nativeLayout"] = self.host.native_layout() or ""
        payload["character"] = chr(code) if code and code >= 32 else ""
        self.send("selection-key", **payload)
        return True

    def key_up(self, key):
        if key in self._notebook_ui_keys:
            self._notebook_ui_keys.discard(key)
            self.pressed.discard(key)
            return
        if key == "F7" and self._demo_key_down:
            self._demo_key_down = False
            return
        if key not in self.pressed:
            return
        self.pressed.discard(key)
        if self.demo.active:
            self.demo.released_keys.append(key)
            return
        if key == "Esc" and self.leave_on_release:
            self.leave_on_release = False
            self.go_catalog()
            return
        if self.state and not self.state.get("paused") and not self.state.get("finished"):
            self.send("selection-key", key=key, pressed=False, repeat=False, character="")

    def chord(self, modifier, key):
        self.key_down(modifier)
        self.key_down(key)
        self.key_up(key)
        self.key_up(modifier)

    def select_tab(self, index):
        self.chord("LAlt", str(index + 1))

    def notebook_pointer(self, action, cell=-1, offset=-1, *, anchor=None, cell_id=""):
        if not self.state or self.state.get("paused") or self.state.get("finished"):
            return
        payload = {"session": self.state.get("session", ""), "source": "notebook", "action": action}
        if cell >= 0: payload["cell"] = cell
        if offset >= 0: payload["offset"] = offset
        if anchor is not None: payload["anchor"] = anchor
        if cell_id: payload["cellId"] = cell_id
        self.send("selection-pointer", **payload)

    def run_cell(self):
        self.notebook_pointer("run-all")

    def select_cell(self, index):
        cells = ((self.state or {}).get("notebook") or {}).get("cells") or []
        if 0 <= index < len(cells):
            self.notebook_pointer("select", index, cell_id=str(cells[index].get("id") or ""))

    def scroll_by(self, dy, horizontal=False):
        if not self.state:
            return
        active = self.state.get("active", 0)
        if not active:
            if horizontal:
                self.notebook_hscroll = max(0, min(self.notebook_max_hscroll, self.notebook_hscroll + dy * 54))
            else:
                self.notebook_scroll = max(0, min(self.notebook_max_scroll, self.notebook_scroll + dy * 54))
            self.canvas.redraw()
            return
        files = self.state.get("files") or []
        if active < len(files):
            count = len(files[active].get("text", "").split("\n"))
            position = self.csv_scroll.get(active, 0) + int(dy * 3)
            self.csv_scroll[active] = max(0, min(max(0, count - 1), position))
            self.canvas.redraw()
