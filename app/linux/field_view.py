"""The Live mission host for the existing simulated desktop surfaces."""

from gi.repository import Gtk, Pango

from lab_view import DesktopView
from selection_live import EditorStatus, LiveCue, editor_caption, practice_label, instruction_with_focus, format_accuracy
from studio_widgets import add, box, clear, expand, row, text


class FieldCanvas(Gtk.Box):
    """Use the same application windows and desktop as archived Live lessons."""

    def __init__(self, owner):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=0)
        self.owner = owner
        self.set_hexpand(True)
        self.set_vexpand(True)
        self.add_css_class("field-live")
        self.desktop = DesktopView(owner.view_signals)
        self.desktop.reference_chrome = True
        self.desktop.notebook_command = lambda action, cell, offset, **extra: self.pointer(
            "notebook", action, cell=cell, offset=offset,
            **({"cellId": extra["cell_id"]} if extra.get("cell_id") else {}),
            **({"anchor": extra["anchor"]} if "anchor" in extra else {}))
        self.desktop.chrome_surface_command = lambda action, owner_id, slot: self.pointer(
            "chrome", action, owner=owner_id, slot=slot)
        self.desktop.explorer_command = lambda action, path: self.pointer(
            "explorer", action, **({} if action == "desktop-show-desktop" else {"path": path}))
        self.desktop.editor_surface_command = lambda action, owner_id, slot: self.pointer(
            "editor", action, owner=owner_id, slot=slot)
        self.desktop.picker_command = lambda action, index: self.pointer("picker", action, index=index)
        self.desktop.terminal_command = lambda action, ident: self.pointer("terminal", action, id=ident)
        self.desktop.browser_history_command = lambda action, path: self.pointer("browser-history", action, path=path)
        self.desktop.browser_tab_command = lambda action, index: self.pointer("browser-tabs", action, index=index)
        self.desktop.field_page_command = lambda action, index: self.pointer("field-page", action, index=index)
        self.desktop.confirmation_command = lambda action: self.pointer("confirmation", action)
        self.stage = Gtk.Overlay()
        self.stage.set_hexpand(True)
        self.stage.set_vexpand(True)
        self.stage.set_child(self.desktop)
        self.layer = box(Gtk.Orientation.VERTICAL, 0, "field-live-layer")
        self.layer.set_halign(Gtk.Align.FILL)
        self.layer.set_valign(Gtk.Align.FILL)
        self.layer.set_hexpand(True)
        self.layer.set_vexpand(True)
        self.layer.set_visible(False)
        self.stage.add_overlay(self.layer)
        self.append(expand(self.stage, True))
        self.task = text("", "field-live-task", wrap=True)
        self.feedback = text("", "field-live-feedback", wrap=True)
        self.hint = text("", "field-live-hint", wrap=True)
        self.task.set_hexpand(True)
        self.status = text("", "field-live-count")
        self.progress = Gtk.ProgressBar()
        self.progress.add_css_class("field-live-progress")
        self.progress.set_size_request(96, -1)
        self.controls = text("", "field-live-controls")
        self.cue = LiveCue()
        self.pause_button = self.owner.view_signals.button("Пауза  ·  Esc", self.owner.pause, "live-minimal-pause")
        self.demo_button = self.owner.view_signals.button("Показать · F7", lambda: self.owner.demo.toggle(), "live-demo-trigger")
        self.demo_button.set_visible(False)
        self.editor = self.owner.mission_id.startswith("field-code-")
        if self.editor:
            self.hud_overlay = EditorStatus(self.task, (self.feedback, self.hint), text(), self.status,
                                            self.pause_button, branch=True, issues=True)
            self.hud = self.hud_content = self.hud_overlay.body
        else:
            detail = add(box(Gtk.Orientation.VERTICAL, 3), self.task, self.feedback, self.hint)
            detail.set_hexpand(True)
            sidebar = add(box(Gtk.Orientation.VERTICAL, 5), self.status, self.progress, self.pause_button)
            sidebar.set_size_request(145, -1)
            self.hud = add(row(16, "field-live-hud"), detail, sidebar)
        self.coach_task = text("", "field-coach-task", wrap=True)
        self.coach_task.set_hexpand(True)
        self.coach_shell = text("", "field-coach-shell")
        self.coach_cue = LiveCue()
        self.coach_demo_button = self.owner.view_signals.button("Показать · F7", lambda: self.owner.demo.toggle(), "live-demo-trigger")
        self.coach_explanation = text("", "field-coach-explanation", wrap=True)
        self.coach_example_label = text("Пример", "field-coach-example-label")
        self.coach_command = text("", "field-coach-command", wrap=True)
        self.coach_command.set_hexpand(True)
        self.coach_enter = text("Enter ↵", "field-coach-enter")
        self.coach_example = add(row(10, "field-coach-example"), self.coach_example_label,
                                 self.coach_command, self.coach_enter)
        self.coach_feedback = text("", "field-coach-feedback", wrap=True)
        self.coach_help = text("", "field-coach-help", wrap=True)
        self.coach_actions = row(8, "field-coach-actions")
        self.coach_next = self.owner.view_signals.button("Далее", lambda: owner.advance_coach(), "field-coach-primary")
        self.coach_repeat = self.owner.view_signals.button("Повторить", owner.restart, "field-coach-secondary")
        self.coach_catalog = self.owner.view_signals.button("К урокам", owner.go_catalog, "field-coach-secondary")
        add(self.coach_actions, self.coach_next, self.coach_repeat, self.coach_catalog)
        self.coach_hud = add(box(Gtk.Orientation.VERTICAL, 4, "field-coach-hud"),
                             add(row(12), self.coach_task, self.coach_cue, self.coach_shell, self.coach_demo_button),
                             self.coach_explanation, self.coach_example,
                             self.coach_feedback, self.coach_help, self.coach_actions)
        self.coach_hud.set_visible(False)
        if not self.editor:
            self.hud_content = add(box(Gtk.Orientation.VERTICAL, 0), self.hud, self.coach_hud)
            self.hud_overlay = Gtk.Overlay(child=self.hud_content)
            self.hud_overlay.set_size_request(-1, 88)
            self.hud_overlay.set_hexpand(True)
        self.append(self.hud_overlay)
        self.set_focusable(True)

    def set_demo_hud_visible(self, visible):
        if self.editor:
            self.hud_overlay.demonstration(visible)
            return
        # Preserve the allocation in the desktop and terminal workspaces.
        self.hud_content.set_opacity(0.0 if visible else 1.0)
        self.hud_content.set_can_target(not visible)
        self.hud_overlay.set_size_request(-1, 88)

    def grab_focus(self):
        return self.desktop.grab_focus()

    def pointer(self, source, action, **payload):
        demo = getattr(self.owner, "demo", None)
        if demo and demo.active:
            demo.stop(notify=True)
            return
        state = self.owner.state or {}
        if state.get("paused") or state.get("finished"):
            return
        scene = state.get("scene") or {}
        active = next((window for window in scene.get("windows", ()) if window.get("active")), {})
        # windowId guards the event against a focus change; an inactive
        # desktop target is carried separately in the action's path.
        target = active.get("id", "")
        self.owner.send("selection-pointer", session=state.get("session", ""), windowId=target,
                        source=source, action=action, **payload)

    def release_view(self):
        self.desktop.clear_commands()
        self.owner = None

    def key_action(self, key):
        self.owner.key_down(key)
        self.owner.key_up(key)

    def redraw(self):
        state = getattr(self.owner, "demo_state", None) or self.owner.state or {}
        scene = state.get("scene") or {}
        # Text cursors in transient fields belong to the field, not the
        # selected row or the editor buffer. Keep the native widgets in sync
        # with the per-window field projection when it is present.
        text_focus = {"url", "find", "file-address", "file-search", "file-name", "quick-open", "goto-line"}
        windows = []
        for source in scene.get("windows", ()):
            window = dict(source)
            page = window.get("fieldPage") or {}
            if window.get("focus") in text_focus and page.get("field") and "input" in page:
                window["input"] = page.get("input") or ""
                caret = page.get("caret", 0)
                anchor = page.get("inputAnchor", -1)
                window["cursor"] = caret
                window["anchor"] = anchor if isinstance(anchor, int) and anchor >= 0 else caret
            windows.append(window)
        if "windows" in scene:
            scene = dict(scene, windows=windows, fieldMission=True, _fieldFinished=bool(state.get("finished")))
            # Demo snapshots may omit story metadata on older engines. The
            # original session supplies context without altering either model.
            live_story = (self.owner.state or {}).get("story") or {}
            story = state.get("story") or live_story
            if story:
                scene["_campaignClock"] = True
                scene["_campaignTime"] = story.get("time") or live_story.get("time") or ""
                scene["_campaignDate"] = story.get("date") or live_story.get("date") or ""
            if isinstance(state.get("preview"), int) and state["preview"] >= 0:
                scene["fieldTabPreview"] = True
                if (not scene.get("switcher") and state.get("switcher") and
                        any(window.get("active") and window.get("app") == "code" for window in windows)):
                    scene["fieldEditorSwitcher"] = {"rows": state["switcher"], "index": state["preview"]}
        if self.editor:
            # The workbench already has an accessible GTK status bar.
            scene = dict(scene, _nativeEditorStatus=True)
            active = next((item for item in windows if item.get("active")), {})
            self.hud_overlay.document(scene, active, state.get("finished"))
        self.desktop.presentation_app = scene.get("presentationApp") or ("windows" if state.get("windows") else "ubuntu")
        finished, paused = bool(state.get("finished")), bool(state.get("paused"))
        if getattr(self.owner, "demo_active", False):
            self.desktop.update(scene)
            self.show_overlay(state, scene, paused, finished)
            return
        # Reserve enough room for every demo frame during an active lesson;
        # a finished result needs only its own natural height.
        if self.editor:
            self.hud_overlay.set_visible(not paused)
        else:
            self.hud_overlay.set_size_request(-1, -1 if finished else 88)
        task = state.get("task") or ""
        if isinstance(task, dict):
            task = task.get("title") or task.get("text") or ""
        feedback = state.get("saveError") or state.get("feedback") or ""
        hint = state.get("hint") or ""
        if getattr(self.owner, "shortcut_access", "inactive") == "fallback" and state.get("windowFallback"):
            hint = state["windowFallback"]
        coach = state.get("coach")
        self.hud.set_visible(not (coach and finished))
        self.coach_hud.set_visible(bool(coach and finished))
        self.demo_button.set_visible(False)
        self.coach_demo_button.set_visible(False)
        self.pause_button.set_visible(not finished)
        active_window = next((window for window in scene.get("windows", ()) if window.get("active")), {})
        active_issue = ((active_window.get("fieldPage") or {}).get("activeIssue")
                        if active_window.get("app") == "code" else None)
        self.pause_button.set_label("Пауза · F9" if state.get("app") == "terminal" else
                                    "Пауза" if active_issue else "Пауза  ·  Esc")
        for panel in (self.hud, self.coach_hud):
            if finished:
                panel.add_css_class("field-live-finished")
            else:
                panel.remove_css_class("field-live-finished")
        terminal = state.get("app") == "terminal"
        error = ""
        if coach and finished:
            self.redraw_coach(state, coach, task, feedback)
        if finished:
            self.task.set_label(("Готово · " + str(feedback)) if feedback and not state.get("saveError") else (feedback or "Задание выполнено"))
            self.feedback.set_label(self.result_summary(state))
            self.hint.set_label("Enter / Ctrl+S — сохранить  ·  Esc — в каталог" if state.get("saveError") else
                                "Enter — заново  ·  Esc — к тренировкам")
        else:
            focus = str((state.get("cue") or {}).get("focus") or "")
            task = str(task or (state.get("cue") or {}).get("label") or "")
            task = instruction_with_focus(task, focus)
            self.task.set_label(task)
            show_hint = (bool(hint) and not hint.startswith("F1 — подсказка") if terminal else
                         bool(getattr(self.owner, "hint_requested", False) or state.get("failed") or state.get("taskErrors", 0) >= 2))
            permission = "Разрешите системные клавиши" if getattr(self.owner, "shortcut_access", "inactive") == "pending" else ""
            error = feedback if state.get("failed") or state.get("taskErrors", 0) else ""
            if terminal and error:
                output = (scene.get("terminal") or {}).get("output") or []
                if any(str(line).strip() == str(error).strip() for line in output):
                    error = ""  # Already printed in the terminal itself.
            entry_cue = ""
            if (terminal and isinstance(coach, dict) and coach.get("guided") and not coach.get("recall")
                    and not show_hint and not state.get("failed") and not state.get("taskErrors") and not permission):
                entry_cue = str(coach.get("entryCue") or "")
            messages = [part for part in (error, hint if show_hint else "", permission, entry_cue) if part]
            if len(messages) == 2 and messages[0].split() == messages[1].split():
                messages.pop()
            # Keep guidance and feedback on the same flowing line, so a new
            # message does not add a whole extra row to the desktop HUD.
            self.feedback.set_label("  ·  ".join(messages))
            self.hint.set_label("")
        self.feedback.set_visible(bool(self.feedback.get_label()))
        self.hint.set_visible(bool(self.hint.get_label()))
        files = active_window.get("app") == "files" and (active_window.get("fieldPage") or {}).get("kind") == "ubuntu"
        if (self.editor or files) and not (paused or scene.get("examMode")):
            # Expose only visible instructions and feedback. The engine can
            # supply an unrequested hint even while its label is empty.
            if files:
                scene["_nativeFileStatus"] = True
            labels = (self.task, self.feedback, self.hint)
            if finished:
                scene["_nativeTaskResult"] = self.task.get_label()
                labels = labels[1:]
            description = [label.get_label() for label in labels if label.get_visible()]
            if files and not finished:
                tabs = active_window["fieldPage"].get("tabs") or ()
                if tabs:
                    description.append("Вкладки. " + " · ".join(
                        f'{i} — {tab["title"]}' + (" (открыта)" if tab.get("active") else "")
                        for i, tab in enumerate(tabs, 1)))
            scene["_nativeTaskDescription"] = " ".join(description)
        self.desktop.update(scene)
        if state.get("saveError") or (state.get("failed") and (not terminal or error)):
            self.feedback.add_css_class("field-live-error")
        else:
            self.feedback.remove_css_class("field-live-error")
        solved, total = state.get("solved", 0), state.get("total", 0)
        solved = solved if isinstance(solved, int) else 0
        total = total if isinstance(total, int) else 0
        step = min(total, solved + 1) if total else solved
        self.update_practice_status(state)
        practice = state.get("practice") or {}
        fraction = (practice.get("remaining", 0) / practice["duration"] if practice.get("duration") else solved / total if total else 0)
        self.progress.set_fraction(max(0, min(1, fraction)))
        self.progress.set_visible(not finished and not self.editor)
        modal = bool(state.get("consumesEscape")) or bool(state.get("switcher")) or any(
            scene.get(name) for name in ("overview", "desktopOverlay", "switcher")) or state.get("field") not in (None, "", "terminal")
        controls = "Esc · отмена   ·   F1" if modal else "Esc · пауза   ·   F1"
        if getattr(self.owner, "shortcut_access", "inactive") == "pending":
            controls = "Разрешите системные клавиши"
        self.controls.set_label("" if finished else controls)
        self.controls.set_visible(False)
        self.show_overlay(state, scene, paused, finished)

    def story_time_in_document(self, clock):
        """The night shift document already prints its issue time."""
        if not clock:
            return False
        scene = self.desktop.scene
        active = next((w for w in scene.get("windows", ()) if w.get("active")), {})
        page = active.get("fieldPage") or {}
        dossier = page.get("dossier") or {}
        # Right-hand Chrome overlays cover the document's issue line.
        return (active.get("app") == "chrome" and not active.get("chromeMenu")
                and active.get("focus") not in ("find", "downloads", "history", "bookmarks")
                and page.get("role") == "review" and isinstance(dossier, dict)
                and clock in str(dossier.get("issue") or ""))

    def update_practice_status(self, state):
        solved, total = state.get("solved", 0), state.get("total", 0)
        solved = solved if isinstance(solved, int) else 0
        total = total if isinstance(total, int) else 0
        step = min(total, solved + 1) if total else solved
        practice = state.get("practice") or {}
        story = state.get("story") or {}
        if story: self.status.add_css_class("broadcast-progress")
        else: self.status.remove_css_class("broadcast-progress")
        status = practice_label(practice) if practice and not state.get("finished") else ""
        if story and not state.get("finished"):
            if status and practice.get("duration"):
                status = "Осталось " + status
            count = max(0, int(story.get("collected") or 0))
            total_story = max(0, int(story.get("required") or 0))
            chapter = ("Повтор главы" if story.get("replay") else
                       "Глава пройдена" + (f" · {count}/{total_story}" if total_story else "")
                       if story.get("complete") else (f"{count}/{total_story} материалов" if total_story else ""))
            # Full-screen Chrome/code and a maximized terminal have no OS bar.
            # In those views the HUD carries the story time exactly once.
            story_time = str(story.get("time") or "")
            clock = "" if self.desktop.system_shell_visible() or self.story_time_in_document(story_time) else story_time
            prefix = " · ".join(part for part in (clock, chapter) if part)
            status = "\n".join(part for part in (prefix, status) if part)
        if self.editor and not state.get("finished"):
            status = editor_caption(state)
        self.status.set_label(status)
        self.status.set_visible(bool(status))
        if practice.get("duration"):
            self.progress.set_fraction(max(0, min(1, practice.get("remaining", 0) / practice["duration"])))
        coach = state.get("coach") or {}
        if coach:
            shell = coach.get("shell") or ("PowerShell" if state.get("windows") else "Bash")
            number = coach.get("number")
            caption = f"{shell}  ·  Урок {number}" if number else shell
            if state.get("practice") and not state.get("finished"):
                caption += "  ·  " + practice_label(state["practice"])
            self.coach_shell.set_label(caption)

    @staticmethod
    def result_summary(state):
        facts = []
        if state.get("accuracy") is not None and state.get("solved"):
            facts.append("Точность " + format_accuracy(state["accuracy"]))
        if state.get("errors"):
            facts.append(f"Ошибок — {state['errors']}")
        seconds = state.get("seconds") or 0
        if seconds > 0:
            facts.append(f"{seconds:.0f} с" if seconds >= 1 else "Меньше секунды")
        if state.get("newRecord"):
            facts.append("Новый рекорд")
        return "  ·  ".join(facts)

    def redraw_coach(self, state, coach, task, feedback):
        """Render the completed lesson; active steps use the shared HUD."""
        self.update_practice_status(state)
        self.coach_task.set_label(task or "Урок завершён")
        self.coach_actions.set_visible(True)
        self.coach_example.set_visible(True)
        self.coach_feedback.set_visible(True)
        self.coach_help.set_visible(False)
        self.coach_enter.set_visible(False)
        self.coach_explanation.set_label(coach.get("summary") or feedback or "Урок завершён.")
        self.coach_example_label.set_label("Памятка")
        self.coach_command.set_label(coach.get("keys") or "Повторите изученные команды в практике.")
        self.coach_enter.set_label("")
        error = state.get("saveError") or ""
        self.coach_feedback.set_label(error or self.result_summary(state))
        next_id = coach.get("nextId") or ""
        self.coach_next.set_label("Сохранить · Enter / Ctrl+S" if error else
                                  "Следующий урок · Enter" if next_id else "К урокам · Enter / Esc")
        self.coach_repeat.set_label("Повторить · Ctrl+R")
        self.coach_catalog.set_label("К урокам · Esc")
        self.coach_catalog.set_visible(bool(next_id) or bool(error))
        self.coach_repeat.set_sensitive(not bool(error))
        self.coach_help.set_label("")
        if state.get("failed") or error:
            self.coach_feedback.add_css_class("field-live-error")
        else:
            self.coach_feedback.remove_css_class("field-live-error")

    def show_overlay(self, state, scene, paused, finished):
        clear(self.layer)
        self.layer.set_visible(False)
        if paused:
            card = add(box(Gtk.Orientation.VERTICAL, 14, "field-live-modal"), text("Пауза", "field-live-modal-title"),
                       text("F1 — подсказка  ·  F7 — показать приём" if state.get("app") == "terminal" else
                            "F1 — подсказка  ·  F7 — показать приём после продолжения", "field-live-modal-text", wrap=True))
            actions = row(8)
            for i, (name, action) in enumerate(self.owner.pause_actions()):
                control = self.owner.view_signals.button(name, action, "field-live-modal-button")
                if i == self.owner.pause_selection:
                    control.add_css_class("selected")
                actions.append(control)
            card.append(actions)
        elif (state.get("field") == "confirm" and not finished and not any(
                window.get("active") and (window.get("fieldPage") or {}).get("confirmation")
                for window in scene.get("windows", ()))):
            card = add(box(Gtk.Orientation.VERTICAL, 12, "field-live-modal"),
                       text("Подтверждение", "field-live-modal-title"),
                       text(state.get("input") or "", "field-live-modal-text", wrap=True),
                       add(row(8), self.owner.view_signals.button("Подтвердить", lambda: self.key_action("Enter"), "field-live-modal-button"),
                           self.owner.view_signals.button("Отмена", lambda: self.key_action("Esc"), "field-live-modal-button")))
        else:
            return
        card.set_halign(Gtk.Align.CENTER)
        card.set_valign(Gtk.Align.CENTER)
        self.layer.append(expand(box(), True))
        self.layer.append(card)
        self.layer.append(expand(box(), True))
        self.layer.set_visible(True)
