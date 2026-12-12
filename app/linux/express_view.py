"""Keyboard and engine bridge for the Night Express workbench."""

from copy import copy

from gi.repository import Gdk, GLib, Gtk

from night_express import ExpressCanvas
from selection_live import LiveDemonstration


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
        self.notebook_signature = None
        self.notebook_max_scroll = 0
        self.pause_selection = 0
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
        if mission_id.startswith("field-"):
            from field_view import FieldCanvas
            self.canvas = FieldCanvas(self)
        else:
            self.canvas = ExpressCanvas(self)
        self.canvas.connect("map", self.canvas_mapped)
        self.canvas.connect("unmap", self.canvas_unmapped)
        self.demo_overlay = Gtk.Overlay(child=self.canvas)
        self.demo_overlay.set_hexpand(True)
        self.demo_overlay.set_vexpand(True)
        field_mission = mission_id.startswith("field-")
        target = self.canvas.stage if field_mission else self.canvas
        if field_mission:
            placement = self.canvas.hud_overlay
        else:
            from studio_widgets import add, button, expand, row, text
            self.demo_button = button("Показать · F7", lambda: self.demo.toggle(), "live-demo-trigger")
            self.night_demo_bar = add(row(12, "live-demo-dock"),
                                      expand(text("F7 — показать приём", "live-demo-dock-hint")),
                                      self.demo_button)
            self.night_demo_overlay = Gtk.Overlay(child=self.night_demo_bar)
            self.night_demo_overlay.set_size_request(-1, 120)
            placement = self.night_demo_overlay
        self.demo = LiveDemonstration(self, placement, target,
                                      self.show_demo_frame, self.restore_demo_frame, inline=True)
        self.demo_panel = self.demo.panel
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
                     "notebook_signature", "notebook_max_scroll"):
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
        self.notebook_signature = None
        payload = {"id": self.mission_id}
        if hasattr(self.host, "lab_desktop_profile"):
            payload["desktopProfile"] = self.host.lab_desktop_profile()
        self.state = None
        self.render(self.host.call("selection-start", **payload))
        if self.state:
            self.demo.request()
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
            self.render(state)
        elif getattr(getattr(self.host, "engine", None), "disconnected", False):
            self.host.navigate("selection-catalog", manual=False)
        return state

    def render(self, state):
        if state is None:
            return
        previous = self.state
        self.state = state
        if hasattr(self, "night_demo_overlay"):
            self.night_demo_overlay.set_visible(not bool(state.get("finished")))
        if state.get("paused") or state.get("finished"):
            self.release_shortcuts()
        elif previous is None or previous.get("paused") or previous.get("finished"):
            self.acquire_shortcuts()
        if (
            previous is not None
            and previous.keys() == state.keys()
            and all(key == "seconds" or previous[key] == value for key, value in state.items())
        ):
            return
        self.canvas.redraw()

    def desktop_shortcuts(self):
        return (self.mission_id.startswith("field-") and
                (self.state or {}).get("app") in ("ubuntu", "windows", "workday", "circle"))

    def canvas_mapped(self, widget):
        widget.grab_focus()
        self.acquire_shortcuts()

    def canvas_unmapped(self, _widget):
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
        self.demo.stop(notify=False, restore=False)
        self.release_shortcuts()
        self.pressed.clear()
        self.host.call("selection-leave")

    def go_catalog(self):
        self.host.navigate("selection-catalog")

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
        self.pressed.add(key)
        if self.state.get("paused") or self.state.get("finished"):
            if self.state.get("finished") and self.state.get("saveError") and key == "S" and self.pressed & {"LCtrl", "RCtrl"} and not repeat:
                self.send("selection-result")
                return True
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
                self.pause_selection = (self.pause_selection + (-1 if backwards else 1)) % 3
                self.canvas.redraw()
            elif key in ("Enter", "NumEnter", "Space") and not repeat:
                if self.state.get("paused"):
                    (self.resume, self.restart, self.go_catalog)[self.pause_selection]()
                elif self.mission_id.startswith("field-") and self.state.get("saveError"):
                    if key in ("Enter", "NumEnter"):
                        self.send("selection-result")
                else:
                    self.restart()
            elif key == "Esc" and not repeat:
                self.leave_on_release = True
            return True
        scene = self.state.get("scene") or {}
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
        payload["character"] = chr(code) if code and code >= 32 else ""
        self.send("selection-key", **payload)
        return True

    def key_up(self, key):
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

    def run_cell(self):
        self.chord("LCtrl", "Enter")

    def select_cell(self, index):
        if not self.state:
            return
        selected = (self.state.get("notebook") or {}).get("selected", 0)
        for _ in range(abs(index - selected)):
            key = "Down" if index > selected else "Up"
            self.key_down(key)
            self.key_up(key)

    def scroll_by(self, dy):
        if not self.state:
            return
        active = self.state.get("active", 0)
        if not active:
            self.notebook_scroll = max(
                0, min(self.notebook_max_scroll, self.notebook_scroll + dy * 54)
            )
            self.canvas.redraw()
            return
        files = self.state.get("files") or []
        if active < len(files):
            count = len(files[active].get("text", "").split("\n"))
            position = self.csv_scroll.get(active, 0) + int(dy * 3)
            self.csv_scroll[active] = max(0, min(max(0, count - 1), position))
            self.canvas.redraw()
