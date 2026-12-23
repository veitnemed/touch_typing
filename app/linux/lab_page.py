"""The GTK Live lesson view, its scene, and native capture lifecycle."""

import re

from gi.repository import Gdk, GLib, Gtk, Pango

from lab_view import DesktopView
from paint import command_paint_action
from platform_linux import FINGERS, MODIFIERS, key_label
from practice_widgets import ControlPopover, ReferenceGlyph, display_chord, dropdown, inside_widget, pause_panel, result_stat
from studio_widgets import add, bind_name, box, button, clear, expand, row, scroll, text
from typing_keyboard import LessonGuide, physical_key_hint
from visuals import ArcadeFeedback, ArcadeMeter, series_chart


class LabPage(Gtk.Box):
    """Three-minute classes and a keyboard-operated simulated desktop."""

    arrow_names = {"Up": "Стрелка вверх", "Down": "Стрелка вниз",
                   "Left": "Стрелка влево", "Right": "Стрелка вправо"}
    def __init__(self, host, *, circle=False, desktop_profile=None):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=0)
        self.host = host
        self.active = False
        self.save_pending = False
        self.retry_save = None
        self.state = None
        self.pressed = set()
        # Actual GUI key state is separate from keys already sent to the
        # engine. Capture resets on pause, but a held F-key is not a new press.
        self.physical_down = set()
        self.surface = None
        self.window_only_keys = False
        self.handler = None
        self.capture_timeout = 0
        self.capture_denied_timer = 0
        self.capture_generation = 0
        self.waiting_capture = False
        self.limit_modal_signature = None
        self.limit_resume_wait = False
        self.limit_actions = ()
        self.pause_actions = ()
        self.pause_notice = ""
        self.pause_signature = None
        self.transition_visible = False
        self.window_switch_reason = ""
        self.result = False
        self.show_diagnostic = False
        self.last_physical = ("", None)
        self.add_css_class("lab-page")
        self.canvas = Gtk.Overlay()
        self.canvas.set_hexpand(True)
        self.canvas.set_vexpand(True)
        self.append(self.canvas)
        self.content = box(Gtk.Orientation.VERTICAL, 3, "lab-content")
        self.canvas.set_child(self.content)
        self.paint_stage = ArcadeFeedback(bezel=True, paint=True, paint_edges=True)
        self.canvas.add_overlay(self.paint_stage)
        self.modal_layer = box(Gtk.Orientation.VERTICAL, 0, "lab-modal-layer")
        self.modal_layer.set_halign(Gtk.Align.FILL)
        self.modal_layer.set_valign(Gtk.Align.FILL)
        self.modal_layer.set_hexpand(True)
        self.modal_layer.set_vexpand(True)
        self.modal_layer.set_visible(False)
        self.canvas.add_overlay(self.modal_layer)
        self.desktop_profile = "windows" if circle else desktop_profile or host.lab_desktop_profile()
        catalog = host.call("lab-catalog", desktopProfile=self.desktop_profile) or {"classes": []}
        self.all_classes = catalog["classes"]
        self.all_missions = catalog.get("missions", [])
        self.classes = []
        self.missions = []
        self.rebuilding_profile = False
        self.mission_picker = dropdown(["Подобрать поручение"])
        self.mission_picker.set_hexpand(True)
        self.picker = dropdown([])
        self.picker.set_visible(False)
        self.mode = dropdown(["По шагам", "Самостоятельно"])
        self.action_limits = (0, 20, 40, 60, 100)
        self.time_limits = (0, 180, 600)
        self.limit = bind_name(dropdown(["Без лимита действий", "20 действий", "40 действий",
                                         "60 действий", "100 действий"]), "Лимит действий")
        self.limit.set_tooltip_text("Действие — зачтённый шаг упражнения.")
        self.time_limit = bind_name(dropdown(["Без таймера", "3 минуты", "10 минут"]), "Таймер")
        self.time_limit.set_tooltip_text("Таймер считает только активное время занятия.")
        self.level_titles = ("Основы", "Рабочие приёмы", "Сложный")
        self.level = dropdown(self.level_titles)
        self.begin = button("Начать · Пробел", self.start, "primary")
        self.direct_module = None
        self.route_kind = ""
        self.exam_requested = False
        self.default_course_budget = False
        self.adaptive_guide = False
        self.prep = box(Gtk.Orientation.VERTICAL, 12, "lab-prep")
        self.prep.append(text("Практика без мыши", "h2"))
        self.os_selector = bind_name(dropdown(["Ubuntu", "Windows 10"]), "Учебная операционная система")
        self.os_selector.set_selected(self.desktop_profile == "windows")
        self.os_selector.set_tooltip_text("Меняет учебные сочетания, сценарии и рабочий стол, а не текущую систему.")
        self.os_selector.connect("notify::selected", self.change_desktop_profile)
        self.prep.append(add(row(8), text("Учебная операционная система", "muted"), self.os_selector))
        self.class_cards = row(10)
        self.class_buttons = []
        self.prep.append(self.class_cards)
        self.prep.append(self.mission_picker)
        self.prep.append(add(row(8), self.picker, self.mode, self.level, expand(box()), self.begin))
        self.prep.append(add(row(8), self.limit, self.time_limit))
        self.summary = text("", "muted", wrap=True)
        self.prep.append(self.summary)
        self.keyboard_profile = dropdown(["Huawei MateBook D16", "Обычная клавиатура"])
        self.keyboard_profile.set_selected(0 if host.library.get("keyboardProfile") == "matebook-d16" else 1)
        self.fn_mode = dropdown(["Fn + F1–F12", "F1–F12 без Fn"])
        self.fn_mode.set_selected(0 if host.library.get("fnMode") == "hotkeys" else 1)
        self.keyboard_profile.connect("notify::selected", lambda *_: self.hardware_setting())
        self.fn_mode.connect("notify::selected", lambda *_: self.hardware_setting())
        self.hardware = Gtk.Expander(label="Клавиатура и режим Fn")
        self.hardware.set_child(add(row(8), self.keyboard_profile, self.fn_mode,
                                    text("Фактически полученную клавишу видно во время занятия по кнопке «i».", "muted", wrap=True)))
        self.prep.append(self.hardware)
        self.check_status = text("", "muted", wrap=True)
        check_control = button("Автопроверка", lambda: host.run_checks(check_control, self.check_status))
        utilities = add(row(9), button("Клавиши", lambda: host.navigate("shortcut-presets")),
                        button("Редактор упражнений", lambda: host.navigate("editor")), check_control)
        self.prep.append(utilities)
        self.prep.append(self.check_status)
        for selector in (self.mode, self.picker, self.level):
            selector.connect("notify::selected", lambda *_: self.describe())
        self.content.append(self.prep)
        self.action_icon = ReferenceGlyph("practice", 30)
        self.action_icon.add_css_class("reference-practice-icon")
        self.task = text("", "reference-goal-title", "live-task-slot", wrap=True)
        self.task.set_max_width_chars(94)
        self.task.set_lines(2)
        self.task.set_ellipsize(Pango.EllipsizeMode.END)
        self.task.set_hexpand(True)
        self.task.set_valign(Gtk.Align.CENTER)
        self.task.set_justify(Gtk.Justification.CENTER)
        self.task.set_xalign(0.5)
        self.gesture = row(5, "reference-gesture")
        self.gesture.set_valign(Gtk.Align.CENTER)
        self.gesture.set_halign(Gtk.Align.CENTER)
        self.gesture_slot = add(box(), self.gesture)
        self.gesture_slot.set_halign(Gtk.Align.CENTER)
        self.gesture_slot.add_css_class("live-gesture-slot")
        self.timer = text("", "reference-step-heading")
        self.status = text("", "reference-live-feedback")
        self.status.set_ellipsize(Pango.EllipsizeMode.END)
        self.status.set_valign(Gtk.Align.CENTER)
        self.status.connect("notify::label", lambda label, _: label.set_tooltip_text(label.get_label() or None))
        self.pause = button("Ⅱ", self.toggle_pause, "reference-round-control")
        bind_name(self.pause, "Пауза")
        self.restart = button("↻", self.replay, "reference-round-control")
        bind_name(self.restart, "Начать сначала")
        self.restart.set_tooltip_text("Начать новую попытку с первого шага")
        self.finish = button("Завершить и посмотреть результат", lambda: (self.settings_menu.popdown(), self.stop()))
        self.capture = button("Разрешить клавиши", self.acquire)
        self.aids = {}
        aids_menu = box(Gtk.Orientation.VERTICAL, 7, "panel-inset")
        for name, title in (("keys", "Экранная клавиатура"), ("hands", "Подсказки по пальцам"),
                            ("mistakes", "Подсветка ошибки")):
            control = Gtk.CheckButton(label=title)
            setting = {"keys": "liveShowKeys", "hands": "liveShowHands", "mistakes": "showMistakeKey"}[name]
            control.set_active(host.library.get(setting, name == "mistakes"))
            control.connect("toggled", lambda widget, key=name: self.aid(key, widget.get_active()))
            self.aids[name] = control
            aids_menu.append(control)
        self.hint_button = button("Подсказка · F1", lambda: self.render(self.host.call("lab-hint")), "reference-hint")
        self.diagnostic_button = button("Показать коды клавиш", self.toggle_diagnostic)
        self.theory_choice = None
        self.theory_signature = None
        self.theory_button = button("Теория", self.toggle_terminal_theory, "reference-footer-settings")
        self.theory_button.set_tooltip_text("Теория терминала · " + physical_key_hint("F2", host.library))
        bind_name(self.theory_button, "Теория терминала")
        self.theory_button.set_visible(False)
        self.details = Gtk.Revealer()
        self.details.set_transition_type(Gtk.RevealerTransitionType.NONE)
        self.details_text = text("", "reference-long-help", wrap=True)
        details_scroll = scroll(self.details_text)
        details_scroll.set_propagate_natural_height(True)
        details_scroll.set_max_content_height(82)
        details_scroll.set_overlay_scrolling(False)
        self.details.set_child(details_scroll)
        options = ControlPopover(host)
        options.add_css_class("reference-config-popover")
        maximize = lambda: host.window.unmaximize() if host.window.is_maximized() else host.window.maximize()
        def window_action(action):
            options.popdown()
            action()

        options_actions = (
            button("Открыть описание задания", lambda: self.toggle_goal_details(options)),
            self.diagnostic_button, self.finish,
            button("Свернуть окно", lambda: window_action(host.window.minimize)),
            button("Развернуть / восстановить окно", lambda: window_action(maximize)),
        )
        options.controls = (*self.aids.values(), *options_actions)
        options_content = add(box(gap=8), aids_menu, *options_actions)
        host.guard_mouse_button(options_content, options_actions[-2], "restrictMouseMinimize")
        host.guard_mouse_button(options_content, options_actions[-1], "restrictMouseMaximize")
        options_content.add_css_class("reference-config-content")
        options.set_child(options_content)
        self.settings_menu = Gtk.MenuButton(label="Ещё")
        self.settings_menu.set_popover(options)
        options.connect("closed", self.restore_work_area_focus)
        bind_name(self.settings_menu, "Параметры занятия")
        self.settings_menu.set_tooltip_text("Подсказки и параметры занятия")
        self.hint_button.set_valign(Gtk.Align.CENTER)
        self.scene_context = text("", "live-scene-context")
        self.scene_context.set_xalign(.5)
        self.scene_context.set_ellipsize(Pango.EllipsizeMode.END)
        self.scene_context.set_max_width_chars(72)
        goal = add(box(gap=4), self.scene_context, self.task, self.gesture_slot)
        goal.set_hexpand(True)
        # Put equal side columns around the central task; the help button
        # should not pull the title or shortcut off the scene centre.
        self.toolbar = Gtk.CenterBox()
        self.toolbar.add_css_class("reference-goal")
        self.toolbar.set_center_widget(goal)
        self.toolbar.set_end_widget(self.hint_button)
        spacer = Gtk.Box()
        mirrored_width = Gtk.SizeGroup(mode=Gtk.SizeGroupMode.HORIZONTAL)
        mirrored_width.add_widget(spacer)
        mirrored_width.add_widget(self.hint_button)
        self.toolbar.set_start_widget(spacer)
        self.goal_side_width = mirrored_width
        self.transition_title = text("Эпизод завершён", "reference-config-title")
        self.transition_detail = text("", "muted", wrap=True)
        self.transition_detail.set_lines(2)
        self.transition_detail.set_ellipsize(Pango.EllipsizeMode.END)
        self.transition_next = button("Следующий эпизод", self.advance_scene, "reference-primary")
        self.transition_finish = button("Завершить занятие", self.stop, "reference-quiet")
        self.transition_bar = add(row(12, "reference-goal", "live-transition"),
                                  expand(add(box(gap=3), self.transition_title, self.transition_detail)),
                                  self.transition_finish, self.transition_next)
        self.transition_bar.set_visible(False)
        self.lesson_top = Gtk.Stack(vhomogeneous=True, hhomogeneous=False)
        self.arcade = ArcadeFeedback(bezel=True, edges_only=True)
        self.goal_frame = Gtk.Overlay(child=self.toolbar)
        self.goal_frame.add_overlay(self.arcade)
        self.lesson_top.add_named(self.goal_frame, "goal")
        self.lesson_top.add_named(self.transition_bar, "next")
        self.lesson_top.set_visible_child(self.goal_frame)
        self.content.append(self.lesson_top)
        self.desktop = DesktopView()
        self.desktop.notebook_command = self.apply_notebook_command
        self.desktop.terminal_command = lambda action, id: self.apply_editor_list_command("lab-terminal-action", action, id=id)
        self.desktop.picker_command = lambda action, index: self.apply_editor_list_command("lab-picker-action", action, index=index)
        self.desktop.editor_surface_command = lambda action, owner, slot: self.apply_editor_list_command(
            "lab-editor-surface-action", action, owner=owner, slot=slot)
        self.desktop.explorer_command = self.apply_explorer_command
        self.desktop.chrome_surface_command = self.apply_chrome_surface_command
        self.desktop.browser_history_command = self.apply_browser_history_command
        self.desktop.browser_tab_command = self.apply_browser_tab_command
        self.desktop.reference_chrome = True
        self.stage = Gtk.Overlay()
        self.stage.add_css_class("reference-workspace")
        self.stage.set_hexpand(True)
        self.stage.set_vexpand(True)
        self.stage.set_child(self.desktop)
        self.details.set_halign(Gtk.Align.FILL)
        self.details.set_valign(Gtk.Align.START)
        self.details.set_margin_start(8)
        self.details.set_margin_end(8)
        self.details.set_margin_top(8)
        self.stage.add_overlay(self.details)
        self.diagnostic = text("", "lab-diagnostic")
        self.diagnostic.set_halign(Gtk.Align.END)
        self.diagnostic.set_valign(Gtk.Align.START)
        self.stage.add_overlay(self.diagnostic)
        self.diagnostic.set_visible(False)
        # A sibling, never an overlay: the explanation must not cover the prompt.
        self.theory_shell = text("", "command-theory-kicker")
        self.theory_title = text("", "command-theory-title", wrap=True)
        self.theory_why = text("", "command-theory-body", wrap=True)
        self.theory_observe = text("", "command-theory-body", wrap=True)
        card = box(gap=7)
        card.add_css_class("command-theory-inner")
        for widget in (self.theory_shell, self.theory_title, self.theory_why,
                       text("Что проверить", "command-theory-caption"), self.theory_observe):
            card.append(widget)
        self.theory_rail = scroll(card)
        self.theory_rail.set_overlay_scrolling(False)
        self.theory_rail.add_css_class("command-theory-rail")
        self.theory_rail.set_visible(False)
        self.scene_row = add(row(8), self.stage, self.theory_rail)
        self.scene_row.set_vexpand(True)
        self.content.append(self.scene_row)
        self.exam_sheet = box(Gtk.Orientation.VERTICAL, 16, "live-exam-sheet")
        self.exam_sheet.set_valign(Gtk.Align.CENTER)
        self.exam_sheet.set_halign(Gtk.Align.CENTER)
        self.exam_sheet.set_vexpand(True)
        self.exam_sheet.set_focusable(True)
        self.exam_step = text("", "exam-kicker")
        self.exam_goal = text("", "exam-action", "live-exam-action-slot", wrap=True)
        self.exam_goal.set_max_width_chars(34)
        self.exam_goal.set_lines(2)
        self.exam_goal.set_ellipsize(Pango.EllipsizeMode.END)
        self.exam_goal.set_justify(Gtk.Justification.CENTER)
        self.exam_feedback = text("", "muted")
        for label in (self.exam_step, self.exam_goal, self.exam_feedback):
            label.set_xalign(.5)
            self.exam_sheet.append(label)
        self.exam_sheet.set_visible(False)
        self.content.append(self.exam_sheet)
        self.lesson_meter = ArcadeMeter()
        self.lesson_meter.add_css_class("reference-meter")
        self.lesson_meter.set_valign(Gtk.Align.CENTER)
        self.lesson_meter.set_hexpand(True)
        bind_name(self.lesson_meter, "Прогресс упражнения")
        progress = Gtk.Overlay()
        progress.set_hexpand(True)
        progress.set_child(self.lesson_meter)
        progress.add_overlay(self.status)
        back = button("‹ В каталог", host.return_live_catalog, "reference-footer-control")
        bind_name(back, "Вернуться к каталогу")
        back.set_tooltip_text("Вернуться к каталогу")
        self.settings_menu.add_css_class("reference-footer-settings")
        self.window_switch_demo = button("Учебное переключение", self.demonstrate_window_switch, "reference-hint")
        self.window_switch_demo.set_tooltip_text("Переключить только учебное окно. Сочетание не будет засчитано.")
        self.window_switch_demo.set_visible(False)
        self.circle_progress = text("", "journey-caption")
        self.circle_progress.set_visible(False)
        self.paint_toggle = host.paint_control(self.paint_stage, self.restore_work_area_focus)
        self.footer = add(row(8, "reference-lesson-footer"), back, self.circle_progress, progress,
                          self.window_switch_demo, self.timer, self.pause, self.restart,
                          self.theory_button, self.paint_toggle, self.settings_menu)
        self.content.append(self.footer)
        self.guide = LessonGuide(host.library["keyboard"])
        self.guide.add_css_class("lab-guide")
        self.guide_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.AUTOMATIC,
                                               vscrollbar_policy=Gtk.PolicyType.NEVER)
        self.guide_scroll.set_propagate_natural_height(True)
        self.guide_scroll.set_child(self.guide)
        self.content.append(self.guide_scroll)
        self.paint_stage.paint_guards = (self.lesson_top, self.footer, self.guide, self.details,
                                         self.theory_rail, self.diagnostic)
        self.guide.paint(self.live_guide_profile(), "RU" if host.layout == "RU" else "EN")
        self.set_desktop_classes()
        for widget in (self.lesson_top, self.scene_row, self.footer, self.guide_scroll, self.details):
            widget.set_visible(False)
        # Size-dependent styles must be present in the first rendered frame,
        # before the slower engine poll can run. Surface layout notifications
        # also cover resizes without keeping an animation/frame clock alive.
        self.layout_surface = None
        self.layout_handler = 0
        self.connect("map", self.bind_window_layout)
        self.connect("unmap", self.unbind_window_layout)
        self.layout_guide()
        self.os_selector.grab_focus()

    def set_desktop_classes(self):
        selected = self.picker.get_selected()
        previous = self.classes[selected]["id"] if selected < len(self.classes) else None
        if previous in ("ubuntu", "windows"):
            previous = self.desktop_profile
        self.rebuilding_profile = True
        clear(self.class_cards)
        self.class_buttons = []
        self.classes = [item for item in self.all_classes
                        if item["id"] not in ("ubuntu", "windows") or item["id"] == self.desktop_profile]
        self.missions = [item for item in self.all_missions
                         if (item.get("desktopProfile") or self.desktop_profile) == self.desktop_profile]
        for i, item in enumerate(self.classes):
            control = button(item["title"], lambda i=i: self.picker.set_selected(i), "class-button")
            control.set_tooltip_text(item["description"])
            self.class_cards.append(expand(control))
            self.class_buttons.append(control)
        self.picker.set_model(Gtk.StringList.new([item["title"] for item in self.classes]))
        if self.classes:
            self.picker.set_selected(next((i for i, item in enumerate(self.classes) if item["id"] == previous), 0))
        self.rebuilding_profile = False
        self.begin.set_sensitive(bool(self.classes))
        self.describe()

    def change_desktop_profile(self, *_):
        chosen = "windows" if self.os_selector.get_selected() == 1 else "ubuntu"
        if chosen == self.desktop_profile or self.active:
            return
        catalog = self.host.call("lab-catalog", desktopProfile=chosen)
        updated = self.host.call("settings", desktopProfile=chosen) if catalog else None
        if not updated or updated.get("desktopProfile") != chosen:
            self.os_selector.set_selected(self.desktop_profile == "windows")
            return
        self.desktop_profile = chosen
        self.host.library = updated
        self.all_classes = catalog["classes"]
        self.all_missions = catalog.get("missions", [])
        self.set_desktop_classes()

    def toggle_goal_details(self, options):
        options.popdown()
        self.toggle_details()

    def restore_work_area_focus(self, *_):
        if (self.active and self.state and not self.state["paused"] and not self.transition_visible
                and not self.state.get("limitDecisionPending") and not self.save_pending
                and self.host.window.is_active()):
            (self.exam_sheet if self.exam_mode else self.desktop).grab_focus()

    def toggle_terminal_theory(self):
        if (self.active and self.state and self.state.get("commandTheory") and not self.state["paused"]
                and not self.save_pending and not self.state.get("limitDecisionPending")):
            self.theory_choice = not self.theory_rail.get_visible()
            self.update_terminal_theory(self.state)
            self.desktop.grab_focus()

    def update_terminal_theory(self, state):
        card = state.get("commandTheory")
        self.theory_button.set_visible(bool(card))
        self.theory_button.set_sensitive(not state.get("paused", False))
        expanded = self.theory_choice if self.theory_choice is not None else state.get("showGuide", True)
        self.theory_rail.set_visible(bool(card and expanded))
        if not card:
            self.theory_signature = None
            return
        width = max(180, min(268, self.host.window.get_width() // 4))
        if self.theory_rail.get_size_request()[0] != width:
            self.theory_rail.set_size_request(width, -1)
        signature = (card["shell"], card["title"], card["why"], card["observe"], expanded)
        if self.theory_signature == signature:
            return
        self.theory_signature = signature
        self.theory_shell.set_label("ТЕОРИЯ   /   " + card["shell"])
        self.theory_title.set_label(card["title"])
        self.theory_why.set_label(card["why"])
        self.theory_observe.set_label(card["observe"])
        self.theory_button.set_label("Скрыть теорию" if expanded else "Теория")
        self.theory_button.set_tooltip_text(self.theory_button.get_label() + " · " +
                                           physical_key_hint("F2", self.host.library))
        self.theory_rail.get_vadjustment().set_value(0)

    def toggle_details(self):
        opened = not self.details.get_reveal_child()
        self.details.set_reveal_child(opened)
        self.details.set_visible(opened)
        if opened and self.state:
            self.render(self.state)
        self.desktop.grab_focus()

    def live_guide_profile(self):
        library = self.host.library
        return dict(library, showKeys=library.get("liveShowKeys", False),
                    showHands=library.get("liveShowHands", False))

    def bind_window_layout(self, *_):
        self.unbind_window_layout()
        self.layout_surface = self.host.window.get_surface()
        if self.layout_surface:
            self.layout_handler = self.layout_surface.connect_after("layout", lambda *_: self.layout_guide())
        self.layout_guide()

    def unbind_window_layout(self, *_):
        if self.layout_surface and self.layout_handler:
            self.layout_surface.disconnect(self.layout_handler)
        self.layout_surface = None
        self.layout_handler = 0

    def layout_guide(self):
        window_width, window_height = self.host.window.get_width(), self.host.window.get_height()
        compact_height = window_height <= 680
        if compact_height != self.has_css_class("compact-height"):
            if compact_height:
                self.add_css_class("compact-height")
            else:
                self.remove_css_class("compact-height")
        visible = (self.active and not self.exam_mode and not self.transition_visible
                   and (self.guide.show_keys or self.guide.show_hands))
        self.guide_scroll.set_visible(visible)
        short_window = window_height <= 510
        if short_window != self.has_css_class("short-live-window"):
            self.task.set_lines(1 if short_window else 2)
            if short_window:
                self.add_css_class("short-live-window")
            else:
                self.remove_css_class("short-live-window")
        compact = visible and short_window
        if compact != self.guide.has_css_class("compact-guide"):
            self.desktop.set_size_request(380, 135 if compact else 180)
            self.guide_scroll.set_policy(
                Gtk.PolicyType.AUTOMATIC, Gtk.PolicyType.AUTOMATIC if compact else Gtk.PolicyType.NEVER)
            if compact:
                self.guide.add_css_class("compact-guide")
            else:
                self.guide.remove_css_class("compact-guide")
        width = self.guide_scroll.get_width() if compact else window_width
        self.guide.reflow(width or window_width, compact)

    def describe(self):
        index = self.picker.get_selected()
        if not self.rebuilding_profile and index < len(self.classes):
            selected = self.classes[index]
            for index, item in enumerate(self.class_buttons):
                item.remove_css_class("selected")
                if index == self.picker.get_selected():
                    item.add_css_class("selected")
            app = selected["id"]
            level = self.level.get_selected()
            guidance = "guided" if self.mode.get_selected() == 0 else "independent"
            catalog = self.host.call("lab-catalog") or {}
            description = selected["description"]
            advice = next((r for r in catalog.get("recommendations", []) if r.get("app") == app
                           and (r.get("desktopProfile") or self.desktop_profile) == self.desktop_profile), None)
            if advice and advice.get("reason", "").strip():
                suggested = advice.get("level")
                title = (f"Рекомендуемый уровень: {self.level_titles[suggested]}. "
                         if type(suggested) is int and 0 <= suggested < len(self.level_titles) else "")
                description += "\n" + title + advice["reason"]
            self.summary.set_label(description)
            self.choices = [("", "Подобрать поручение")]
            self.choices.extend((m["id"], m["title"]) for m in self.missions if m["app"] == app and m["level"] == level)
            self.mission_picker.set_model(Gtk.StringList.new([title for _, title in self.choices]))
            self.mission_picker.set_selected(0)

    def hardware_setting(self):
        profile = "matebook-d16" if self.keyboard_profile.get_selected() == 0 else "standard"
        mode = "hotkeys" if self.fn_mode.get_selected() == 0 else "functions"
        updated = self.host.call("settings", keyboardProfile=profile, fnMode=mode)
        if updated:
            self.host.library = updated
            if self.state:
                self.render(self.state)

    def toggle_diagnostic(self):
        self.show_diagnostic = not self.show_diagnostic
        self.diagnostic.set_visible(self.show_diagnostic and self.active)
        self.update_diagnostic()

    def update_diagnostic(self):
        key, code = self.last_physical
        self.diagnostic.set_label("Получено: " + key_label(key or "—") +
                                  (f" · код {code}" if code is not None else ""))

    def reference_lesson_panel(self, title, subtitle, result=None, completed=False):
        panel = box(gap=14)
        panel.add_css_class("reference-modal-panel")
        panel.set_valign(Gtk.Align.CENTER)
        panel.set_margin_top(11)
        panel.set_margin_bottom(11)
        panel.set_margin_start(14)
        panel.set_margin_end(14)
        headline = text(title, "reference-modal-title")
        summary = expand(add(box(gap=3), headline, text(subtitle, "reference-modal-subtitle", wrap=True)))
        if completed:
            icon = ReferenceGlyph("check", 34)
            icon.add_css_class("reference-result-check")
            panel.append(add(row(13), icon, summary))
        else:
            panel.append(summary)
        if result is not None:
            seconds = max(0, int(result.get("seconds", 0)))
            solved = result.get("solved", 0)
            rate = f"{solved * 60 / max(1, seconds):.0f} д/мин"
            metrics = Gtk.Grid(column_homogeneous=True, column_spacing=8)
            for i, (name, value, tone) in enumerate((("Время", f"{seconds//60:02}:{seconds%60:02}", "time"),
                     ("Действия", str(solved), "count"), ("Темп", rate, "speed"))):
                metrics.attach(result_stat(name, value, tone), i, 0, 1, 1)
            panel.append(metrics)
            if demonstrations := result.get("simulatedWindowSwitches", 0):
                panel.append(text(f"Учебные переключения без зачёта клавиш: {demonstrations}.",
                                  "reference-modal-subtitle", wrap=True))
        return panel

    def add_reference_modal(self, panel):
        scroller = scroll(panel)
        scroller.set_size_request(max(440, min(674, self.host.window.get_width() - 35)), -1)
        scroller.set_halign(Gtk.Align.CENTER)
        scroller.set_vexpand(True)
        scroller.set_overlay_scrolling(False)
        self.modal_layer.append(scroller)
        self.modal_layer.set_visible(True)

    @staticmethod
    def append_summary_chart(panel, result):
        duration = max(1, result.get("seconds", 0))
        stride = max(1, (duration + 599) // 600)
        per_bin = {}
        errors = set()
        for point in result.get("series", []):
            index = point["second"] // stride
            if point["correct"]:
                per_bin[index] = per_bin.get(index, 0) + 1
            else:
                errors.add(index)
        points = []
        for index in range(duration // stride + 1):
            start = max(0, index - 4 // stride)
            end = min(duration + 1, (index + 1) * stride)
            count = sum(per_bin.get(i, 0) for i in range(start, index + 1))
            points.append((end - 1, count * 60 / (end - start * stride), index in errors))
        panel.append(series_chart(points, "Действий/мин", lambda count: f"{count:g} с",
                                  "Темп и ошибки занятия"))
        legend = row(17, "stamina-legend")
        legend.set_halign(Gtk.Align.CENTER)
        add(legend, text("● Темп", "stamina-legend-speed"),
            text("● Ошибки", "stamina-legend-error"))
        panel.append(legend)

    def show_pause_modal(self):
        can_demo = bool((self.state or {}).get("canSimulateWindowSwitch"))
        can_retry = bool((self.state or {}).get("canRetryStep"))
        notice = self.pause_notice
        if can_demo:
            reason = notice or self.window_switch_reason or "Система может перехватить сочетание."
            notice = reason + " Учебное переключение не засчитывает сочетание."
        signature = (notice, can_retry, can_demo)
        if self.pause_actions and self.modal_layer.get_visible() and signature == self.pause_signature:
            if self.host.window.get_focus() not in self.pause_actions:
                self.pause_actions[0].grab_focus()
            return  # A normal state refresh must not reset the selected modal action.
        self.settings_menu.popdown()
        self.content.set_sensitive(False)
        self.modal_layer.add_css_class("practice-pause-layer")
        clear(self.modal_layer)
        destination = "в каталог"
        resume = button("Продолжить", self.acquire, "reference-primary")
        resume.set_tooltip_text("Продолжить · Пробел")
        back = button("В каталог", self.host.return_live_catalog)
        restart = button("Начать сначала", self.replay)
        finish = button("Завершить", self.stop)
        demo = button("Учебное переключение", self.demonstrate_window_switch, "reference-quiet") if can_demo else None
        retry = button("Повторить шаг", self.retry_step, "reference-quiet") if can_retry else None
        if retry:
            retry.set_tooltip_text("Восстановить начало текущего шага и сохранить пройденные шаги")
        self.pause_signature = signature
        self.pause_actions = tuple(action for action in (resume, retry, demo, back, restart, finish) if action)
        self.modal_layer.append(pause_panel(resume, destination, back, restart, finish, notice=notice,
                                            extra=tuple(action for action in (retry, demo) if action)))
        self.modal_layer.set_visible(True)
        self.host.window.set_focus_visible(True)
        resume.grab_focus()

    def retry_step(self):
        if (not self.active or self.save_pending or self.waiting_capture or self.limit_resume_wait
                or not self.state["paused"] or not self.state.get("canRetryStep")):
            return
        state = self.host.call("lab-retry-step")
        if not state:
            self.pause_notice = "Не удалось восстановить шаг. Попробуйте ещё раз."
            self.show_pause_modal()
            return
        self.pause_notice = state.get("saveError") or state.get("status", "")
        self.desktop.reset_step_view()
        self.render(state)
        if self.pause_actions:
            self.pause_actions[0].grab_focus()

    def leave_pause_modal(self):
        self.modal_layer.remove_css_class("practice-pause-layer")
        if self.pause_actions:
            self.pause_actions = ()
            self.pause_notice = ""
            self.content.set_sensitive(True)

    def step_pause_focus(self, backwards):
        focus = self.host.window.get_focus()
        actions = self.pause_actions
        if focus in actions:
            index = (actions.index(focus) + (-1 if backwards else 1)) % len(actions)
        else:
            index = 0
        self.host.window.set_focus_visible(True)
        actions[index].grab_focus()

    def show_limit_choice(self, error=""):
        reason = (self.state or {}).get("limitReached")
        signature = ("choice", reason, error)
        if self.limit_modal_signature == signature:
            return
        self.settings_menu.popdown()
        self.limit_modal_signature = signature
        self.waiting_capture = False
        self.release_capture()
        self.leave_pause_modal()
        self.content.set_sensitive(False)
        clear(self.modal_layer)
        explanation = "Можно остановиться здесь или закончить текущую миссию без дополнительного лимита."
        title = {"timer": "Время вышло", "actions": "Лимит действий достигнут"}.get(reason, "Лимит достигнут")
        panel = self.reference_lesson_panel(title, explanation)
        panel.set_focusable(True)
        if error:
            panel.append(text(error, "bad", wrap=True))
        panel.append(text("Tab — выбрать действие · Enter — подтвердить", "reference-modal-subtitle", wrap=True))
        actions = row(8, "reference-modal-actions")
        actions.set_halign(Gtk.Align.CENTER)
        finish = button("Завершить занятие", lambda: self.choose_limit("finish"))
        extend = button("Доработать миссию", lambda: self.choose_limit("continue"), "reference-primary")
        self.limit_actions = (finish, extend)
        panel.append(add(actions, finish, extend))
        self.add_reference_modal(panel)
        # Focus the panel, not a choice: a key already in flight when the
        # limit arrived must not accidentally confirm a default action.
        panel.grab_focus()

    def choose_limit(self, choice):
        if not self.active or self.save_pending or not self.state.get("limitDecisionPending"):
            return
        if choice == "finish":
            self.stop(finish_limit=True)
            return
        state = self.host.call("lab-limit-choice", choice="continue")
        if not state or state.get("limitDecisionPending") or not state.get("finishingMission"):
            if state:
                self.state = state
            self.show_limit_choice((state or {}).get("saveError") or "Не удалось сохранить выбор. Повторите действие.")
            return
        self.state = state
        self.limit_resume_wait = True
        self.limit_modal_signature = ("release", "")
        self.limit_actions = ()
        self.host.message()
        clear(self.modal_layer)
        panel = self.reference_lesson_panel(
            "Доработка миссии", "Отпустите клавиши. Работа продолжится с того же места.")
        self.add_reference_modal(panel)
        GLib.timeout_add(25, self.resume_limit_after_release)

    def resume_limit_after_release(self):
        if not self.active or self.host.lab is not self or not self.limit_resume_wait or self.save_pending:
            return GLib.SOURCE_REMOVE
        if self.physical_down or not self.host.window.is_active():
            return GLib.SOURCE_CONTINUE
        self.limit_resume_wait = False
        self.limit_modal_signature = None
        self.content.set_sensitive(True)
        self.acquire()
        return GLib.SOURCE_REMOVE

    def start(self):
        if self.active or not self.classes or not self.host.ensure_menu_engine():
            return
        self.result = False
        self.content.set_can_focus(True)
        if not self.host.refresh():
            return
        app = self.classes[self.picker.get_selected()]["id"]
        mission = self.choices[self.mission_picker.get_selected()][0]
        budget = ({} if self.default_course_budget else
                  {"seconds": self.time_limits[self.time_limit.get_selected()],
                   "actionLimit": self.action_limits[self.limit.get_selected()]})
        exam_sheet = self.route_kind == "exam"
        options = dict(app=app, mode="drill" if exam_sheet else "sandbox", level=self.level.get_selected(), mission=mission,
                       singleSession=True, routeKind=self.route_kind, examMode=self.exam_mode,
                       adaptiveGuide=self.adaptive_guide, learningCycle=(self.adaptive_guide or self.route_kind in ("circle", "recorded-loop")) and not self.exam_requested, softFinish=True, combinedLimits=True, nativeEnglishInput=True,
                       desktopProfile=self.desktop_profile, explicitTransitions=True,
                       guidance="guided" if self.mode.get_selected() == 0 else "independent", **budget)
        self.state = self.host.call("lab-start", **options)
        if not self.state:
            return
        self.active = True
        self.arcade.reset()
        self.paint_stage.reset()
        self.paint_toggle.set_active(self.host.library.get("typingPaint", False))
        self.paint_stage.set_paint(self.paint_toggle.get_active())
        self.host.set_lesson_header(True)
        self.add_css_class("reference-live")
        self.action_icon.name = app
        self.action_icon.cached_key = None
        self.action_icon.queue_draw()
        self.prep.set_visible(False)
        for widget in (self.lesson_top, self.scene_row, self.footer):
            widget.set_visible(True)
        self.desktop.set_size_request(380, 180)
        self.settings_menu.set_visible(not self.exam_mode)
        if exam_sheet:
            self.lesson_top.set_visible(False)
            self.scene_row.set_visible(False)
            self.exam_sheet.set_visible(True)
            self.exam_sheet.grab_focus()
        else:
            self.desktop.grab_focus()
        if self.state.get("startBlocked"):
            self.show_save_retry(show=False, on_saved=self.start)
            return
        self.render(self.state)
        if self.active and not self.state.get("limitDecisionPending"):
            self.acquire()

    def acquire(self):
        if (not self.active or self.waiting_capture or self.save_pending or self.limit_resume_wait
                or (self.state or {}).get("limitDecisionPending") or self.transition_visible):
            return
        keyboard = self.host.window.get_display().get_default_seat().get_keyboard()
        modifiers = keyboard.get_modifier_state() if keyboard else Gdk.ModifierType(0)
        if modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                        Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
            self.pause_notice = "Отпустите Ctrl, Shift, Alt и ⊞ перед продолжением."
            self.show_pause_modal()
            return
        self.release_capture()
        surface = self.host.window.get_surface()
        if not isinstance(surface, Gdk.Toplevel):
            self.pause_notice = "Этот оконный сервер не передаёт системные клавиши."
            self.show_pause_modal()
            return
        if self.host.window.get_display().__gtype__.name == "GdkX11Display":
            # X11 has no shortcuts-inhibit consent. Accept keys delivered to
            # this focused window; never grab the whole keyboard. The window
            # manager can still keep its own global bindings.
            if self.host.window.is_active():
                self.window_only_keys = True
                self.resume_with_capture()
            return
        self.waiting_capture = True
        self.modal_layer.set_visible(False)
        self.surface = surface
        generation = self.capture_generation
        self.handler = surface.connect("notify::shortcuts-inhibited",
                                       lambda *_: GLib.idle_add(self.resolve_capture, generation))
        surface.inhibit_system_shortcuts(None)
        self.capture_timeout = GLib.timeout_add_seconds(15, self.capture_expired, generation)
        self.schedule_capture_denial(generation, 700)
        self.status.set_label("В диалоге GNOME разрешите перехват клавиш для учебного рабочего стола.")
        self.status.set_visible(True)
        GLib.idle_add(self.resolve_capture, generation)

    def resolve_capture(self, generation):
        if (self.host.focus_loss or generation != self.capture_generation or self.limit_resume_wait
                or (self.state or {}).get("limitDecisionPending")):
            return GLib.SOURCE_REMOVE
        if self.active and self.surface and self.surface.get_property("shortcuts-inhibited") and self.host.window.is_active():
            self.resume_with_capture()
        elif self.active and self.state and not self.state["paused"] and not self.waiting_capture:
            self.pause_run("Система вернула горячие клавиши. Разрешите их захват, чтобы продолжить.")
        return GLib.SOURCE_REMOVE

    def resume_with_capture(self):
        self.window_switch_reason = ""
        self.waiting_capture = False
        self.clear_capture_timers()
        state = self.host.call("lab-resume")
        if not state:
            self.release_capture()
            self.pause_notice = "Не удалось продолжить занятие. Попробуйте ещё раз."
            self.show_pause_modal()
            return
        self.render(state)
        if self.active and not state["paused"] and not state.get("limitDecisionPending"):
            (self.exam_sheet if self.state.get("routeKind") == "exam" else self.desktop).grab_focus()

    def schedule_capture_denial(self, generation, delay):
        if generation == self.capture_generation and not self.capture_denied_timer:
            self.capture_denied_timer = GLib.timeout_add(delay, self.check_denied, generation)

    def check_denied(self, generation):
        if generation != self.capture_generation:
            return GLib.SOURCE_REMOVE
        self.capture_denied_timer = 0
        if self.active and self.waiting_capture and self.host.window.is_active() and self.surface and not self.surface.get_property("shortcuts-inhibited"):
            self.waiting_capture = False
            self.release_capture()
            if (self.state or {}).get("canSimulateWindowSwitch"):
                self.window_switch_reason = "Передача системных клавиш не разрешена."
            self.pause_notice = "Захват клавиш отклонён. Нажмите «Продолжить», чтобы повторить."
            self.show_pause_modal()
        return GLib.SOURCE_REMOVE

    def capture_expired(self, generation):
        if generation != self.capture_generation:
            return GLib.SOURCE_REMOVE
        self.capture_timeout = 0
        if self.waiting_capture and self.host.window.is_active():
            self.waiting_capture = False
            self.release_capture()
            if (self.state or {}).get("canSimulateWindowSwitch"):
                self.window_switch_reason = "Передача системных клавиш не разрешена."
            self.pause_notice = "Захват клавиш не разрешён. Нажмите «Продолжить», чтобы повторить."
            self.show_pause_modal()
        return GLib.SOURCE_REMOVE

    def clear_capture_timers(self):
        for timer in ("capture_timeout", "capture_denied_timer"):
            source = getattr(self, timer)
            if source:
                GLib.source_remove(source)
                setattr(self, timer, 0)

    def release_capture(self):
        # GLib may already have dispatched a notification from the old
        # surface; it cannot resolve or deny the newer request.
        self.capture_generation += 1
        self.clear_capture_timers()
        if self.surface:
            self.surface.disconnect(self.handler)
            self.surface.restore_system_shortcuts()
        self.surface = self.handler = None
        self.window_only_keys = False
        self.pressed.clear()

    def pause_run(self, message=""):
        self.host.focus_loss = None
        if (not self.active or self.save_pending or self.limit_resume_wait
                or (self.state or {}).get("limitDecisionPending") or self.transition_visible):
            return
        self.settings_menu.popdown()
        if message or not self.state.get("paused"):
            self.pause_notice = message
        state = self.host.call("lab-pause")
        self.waiting_capture = False
        self.release_capture()
        if state:
            self.render(state)

    def forget_physical_keys(self):
        if (self.active and (self.state or {}).get("canSimulateWindowSwitch") and
                self.pressed & {"LAlt", "RAlt", "LSuper", "RSuper"}):
            self.window_switch_reason = "Тренажёр потерял фокус, не получив сочетание."
        self.physical_down.clear()

    def focus(self, active):
        if not active:
            self.forget_physical_keys()
            if self.active and self.limit_resume_wait:
                # We cannot observe releases while another window owns input.
                # Require an intentional normal-pause resume instead of
                # automatically treating the emptied local key set as safe.
                self.limit_resume_wait = False
                self.limit_modal_signature = None
                self.content.set_sensitive(True)
                self.render(self.state)
                return
        if not self.active:
            return
        if active:
            if self.waiting_capture:
                generation = self.capture_generation
                GLib.idle_add(self.resolve_capture, generation)
                self.schedule_capture_denial(generation, 300)
        elif not self.waiting_capture:
            self.pause_run()

    def toggle_pause(self):
        if self.state and self.state["paused"]:
            self.acquire()
        else:
            self.pause_run()

    def bindings(self):
        task = (self.state or {}).get("task") or {}
        tokens = task.get("keys", "").replace(" → ", "+").split("+")
        reserve_f8 = (self.state or {}).get("scene", {}).get("diagnosticWorkspace")
        return ("F6" if reserve_f8 or "F8" in tokens else "F8", "F9" if "F10" in tokens else "F10")

    def live_expects_escape(self):
        if self.state and "sceneUsesEscape" in self.state:
            return self.state["sceneUsesEscape"]
        task = (self.state or {}).get("task") or {}
        return "Esc" in (task.get("physicalKeys") or task.get("keys") or "").replace(" → ", "+").split("+")

    def demonstrate_window_switch(self):
        if (not self.active or not self.state.get("canSimulateWindowSwitch") or not self.host.window.is_active()
                or self.save_pending or self.waiting_capture or self.limit_resume_wait
                or self.state.get("limitDecisionPending")):
            return
        response = self.host.call("lab-switch-demonstration")
        if response:
            self.render(response)
        if self.active and not self.state["paused"]:
            self.desktop.grab_focus()

    def apply_notebook_command(self, action, cell, offset=-1):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-notebook-action", action=action, cell=cell, offset=offset)
        if response:
            self.render(response)

    def apply_editor_list_command(self, command, action, **target):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call(command, action=action, **target)
        if response:
            self.render(response)

    def apply_explorer_command(self, action, path):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-explorer-action", action=action, path=path)
        if response:
            self.render(response)

    def apply_chrome_surface_command(self, action, owner, slot):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-browser-surface-action", action=action, owner=owner, slot=slot)
        if response:
            self.render(response)

    def apply_browser_history_command(self, action, path):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-browser-history-focus", action=action, path=path)
        if response:
            self.render(response)

    def apply_browser_tab_command(self, action, index):
        if (not self.active or self.state["paused"] or self.limit_resume_wait or self.save_pending
                or self.state.get("limitDecisionPending") or self.settings_menu.get_popover().get_mapped()):
            return
        response = self.host.call("lab-browser-tab-search", action=action, index=index)
        if response:
            self.render(response)

    def key_down(self, key, character, modifiers=Gdk.ModifierType(0), keycode=None):
        if self.settings_menu.get_popover().get_mapped():
            return False  # Settings keyboard navigation is not lesson input.
        has_modifiers = bool(modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK |
                                         Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK))
        if self.transition_visible and not self.save_pending:
            if key in self.physical_down:
                return True
            if key == "Esc" and not has_modifiers:
                self.host.return_live_catalog()
                return True
            if key in ("Enter", "Space") and not has_modifiers:
                self.physical_down.add(key)
                return False
            return key != "Tab"
        repeat = bool(key) and key in self.physical_down
        if key:
            self.physical_down.add(key)
        editing_repeat = key in ("Left", "Right", "Up", "Down", "Home", "End", "PageUp", "PageDown", "Backspace", "Delete")
        printable_repeat = bool(character) and character.isprintable()
        exam = self.exam_mode
        if repeat and (not self.active or exam or self.state["paused"] or key not in self.pressed
                       or not (editing_repeat or printable_repeat)):
            return True
        if self.active and key:
            self.last_physical = (key, keycode)
            self.update_diagnostic()
        if not self.active:
            if self.result and exam and key == "Esc" and not has_modifiers:
                self.host.return_live_catalog()
                return True
            if self.result and key in ("Space", "F5") and not has_modifiers:
                if key == "Space" and inside_widget(self.host.window.get_focus(), self.modal_layer):
                    return False
                self.replay()
                return True
            if key in ("Space", "F5") and not self.result and not has_modifiers:
                if key == "Space" and isinstance(self.host.window.get_focus(), (Gtk.Button, Gtk.DropDown)):
                    return False
                self.start()
                return True
            return False
        pause_key, finish_key = self.bindings()
        if key == "Esc" and not has_modifiers and self.state["paused"]:
            self.host.return_live_catalog()
            return True
        if self.save_pending:
            if key == finish_key and not has_modifiers:
                self.retry_save()
                return True
            return key not in ("Enter", "Space", "Tab")
        if self.limit_resume_wait:
            return True
        if self.state.get("limitDecisionPending"):
            if key == "Tab":
                return False  # Let GTK navigate the two explicit choices.
            focused = self.host.window.get_focus()
            return not (key in ("Space", "Enter") and not has_modifiers
                        and self.physical_down <= {key} and focused in self.limit_actions)
        if not exam and not self.state["paused"] and self.desktop.workspace_menu_open():
            if not has_modifiers:
                if key == "Esc":
                    self.desktop.close_workspace_menus()
                elif key in ("Up", "Down", "Enter"):
                    self.desktop.notebook_viewport_key(key)
            return True
        if (not exam and key == "F2" and not has_modifiers and not self.state["paused"] and self.state.get("commandTheory")
                and "F2" not in self.state.get("task", {}).get("keys", "").split("+")):
            self.toggle_terminal_theory()
            return True
        if not exam and key == "F1" and not has_modifiers and not self.state.get("showGuide", True) and not self.state["paused"]:
            self.render(self.host.call("lab-hint"))
            return True
        if key == "Esc" and not has_modifiers:
            if (not exam and not self.state["paused"] and not self.state.get("editorClosePending")
                    and self.desktop.notebook_viewport_key("Esc")):
                return True
            if not self.live_expects_escape():
                self.pause_run()
                return True
        if not exam and key == pause_key and not has_modifiers:
            self.toggle_pause()
            return True
        if not exam and key == finish_key and not has_modifiers:
            self.stop()
            return True
        if self.state["paused"]:
            if self.pause_actions and self.modal_layer.get_visible() and key == "Tab":
                if not modifiers & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK):
                    self.step_pause_focus(bool(modifiers & Gdk.ModifierType.SHIFT_MASK))
                return True
            if key == "Space" and not has_modifiers:
                if inside_widget(self.host.window.get_focus(), self.modal_layer):
                    return False
                self.acquire()
            if key == "Enter":
                # Enter is common in exercises. Only explicit secondary actions
                # use it on pause; Resume intentionally uses Space or the pause key.
                return self.host.window.get_focus() not in self.pause_actions[1:]
            return key in ("Space", pause_key, finish_key)
        if not self.window_only_keys and (not self.surface or not self.surface.get_property("shortcuts-inhibited")):
            self.pause_run("Захват клавиш прерван. Разрешите его, чтобы продолжить.")
            return True
        if key in ("Enter", "Space") and not has_modifiers and self.window_switch_demo.get_mapped() and (
                self.host.window.get_focus() == self.window_switch_demo):
            return False
        notebook_modifiers = Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.ALT_MASK | Gdk.ModifierType.SUPER_MASK
        if not exam and not self.state.get("editorClosePending") and not (modifiers & notebook_modifiers) and self.desktop.notebook_viewport_key(
                key, shift=bool(modifiers & Gdk.ModifierType.SHIFT_MASK)):
            return True
        self.pressed.add(key)
        if key == "Print" and not exam:
            active_only = (self.state.get("scene", {}).get("debugDay") and
                           bool(self.pressed & {"LAlt", "RAlt"}))
            character = self.desktop.capture_png(active_only=active_only)
        self.send_key(key, True, character, space=key == "Space" and not has_modifiers,
                      nativeLayout=self.host.layout)
        return True

    def key_up(self, key):
        self.physical_down.discard(key)
        if self.active and key in self.pressed:
            self.pressed.remove(key)
            if not self.state["paused"]:
                self.send_key(key, False, "")

    def send_key(self, key, pressed, text, *, space=False, **extra):
        def display(state):
            if state and self.active and self.host.lab is self:
                self.render_input(state, space=space)
        self.host.practice_input.request("lab-key", display,
                                        **self.host.engine_options("lab-key", dict(key=key, pressed=pressed, text=text, **extra)))

    def render_input(self, state, *, space=False):
        action = command_paint_action(state["solved"], state["errors"], self.state["solved"],
                                      self.state["errors"], space=space)
        self.host.workout_feedback_action(self.paint_stage, action)
        self.render(state)

    def aid(self, key, enabled):
        field = {"keys": "liveKeys", "hands": "liveHands", "mistakes": "mistakeKeys"}[key]
        result = self.host.call("settings", **{field: enabled})
        if result:
            self.host.library = result
            if self.state:
                self.render(self.state)

    @staticmethod
    def gesture_pieces(gesture):
        # Positions, not glyphs, distinguish the right-arrow key from a
        # sequence separator. Keep the canonical token for AT and matching.
        return tuple((part, bool(index % 2)) for index, part in
                     enumerate(re.split(r" (\+|→) ", gesture))) if gesture else ()

    @property
    def exam_mode(self):
        return self.route_kind == "exam" or self.exam_requested or bool((self.state or {}).get("examMode"))

    @staticmethod
    def exam_notice(state):
        used = state.get("examHintsUsed", 0)
        limit = state.get("examHintLimit", 3)
        errors = state.get("examStepErrors", 0)
        threshold = state.get("examAttemptsPerHint", 3)
        return f"Ошибки в задании: {errors} из {threshold}  ·  Подсказки: {used} из {limit}"

    def advance_scene(self):
        if not self.transition_visible or self.save_pending:
            return
        state = self.host.call("lab-advance-scene")
        if state:
            self.render(state)
            self.acquire()

    def render(self, state):
        self.state = state
        self.paint_stage.pause_paint(bool(state["paused"] or state.get("transitionPending")
                                         or state.get("limitDecisionPending") or self.save_pending
                                         or self.limit_resume_wait))
        if state["paused"] or state["finished"] or state.get("transitionPending") or state.get("limitDecisionPending"):
            self.desktop.close_workspace_menus()
        if self.save_pending or self.limit_resume_wait:
            return
        exam = self.exam_mode
        circle = state.get("routeKind") == "circle"
        recorded = state.get("routeKind") == "recorded-loop"
        self.circle_progress.set_visible(circle or recorded)
        if circle:
            prefix = "" if exam else "∞   "
            self.circle_progress.set_label(f'{prefix}Эпизодов: {state.get("circleCompleted", 0)}')
        elif recorded:
            self.circle_progress.set_label(f'Кругов: {state.get("recordedLaps", 0)}')
        bounded_course = state.get("routeKind") == "course" and state.get("actionLimit", 0) > 0
        total = state.get("actionLimit" if bounded_course else "scenarioLength", 0)
        complete = state.get("solved" if bounded_course else "scenarioCompletedGoals", 0)
        if state.get("routeKind") == "exam":
            complete = max(0, state["scenarioStep"] - 1)
        fraction = min(1.0, complete / max(1, total))
        level = self.level.get_selected()
        self.lesson_meter.update(fraction, level)
        self.host.practice_effect(self.arcade, state.get("solved", complete), state.get("errors", 0), fraction, level,
                                  active=not state["paused"], command=True)
        bind_name(self.lesson_meter, "Прогресс занятия" if bounded_course else "Прогресс упражнения")
        if state["finished"]:
            self.transition_visible = False
            self.transition_bar.set_visible(False)
            self.footer.set_sensitive(True)
            self.stop()
            return
        if state.get("transitionPending"):
            if not self.transition_visible:
                self.transition_visible = True
                self.settings_menu.popdown()
                self.waiting_capture = False
                self.release_capture()
                self.leave_pause_modal()
            self.details.set_visible(False)
            self.modal_layer.set_visible(False)
            self.transition_bar.set_visible(True)
            self.lesson_top.set_visible_child(self.transition_bar)
            self.footer.set_sensitive(False)
            save_error = state.get("saveError")
            detail = (f"Не удалось сохранить эпизод. {save_error} Повторите переход." if save_error
                      else state.get("scenario") or "Результат последнего действия виден в окне.")
            self.transition_detail.set_label(detail)
            self.transition_detail.set_tooltip_text(detail)
            next_title = state.get("transitionNextTitle")
            self.transition_next.set_tooltip_text(next_title or "Открыть следующую учебную сцену")
            self.desktop.update(state["scene"])
            self.layout_guide()
            if self.host.window.get_focus() not in (self.transition_next, self.transition_finish):
                self.transition_next.grab_focus()
            return
        if self.transition_visible:
            self.transition_visible = False
            self.lesson_top.set_visible_child(self.goal_frame)
            self.transition_bar.set_visible(False)
            self.footer.set_sensitive(True)
        task = state.get("task") or {}
        if state.get("routeKind") == "exam":
            title = state.get("scenario") or self.classes[self.picker.get_selected()]["title"]
            self.exam_step.set_label(f'{title}   /   Экзамен   ·   {state["scenarioStep"]} из {total}')
            self.exam_goal.set_label(task.get("title", ""))
            feedback = {"error": "Ответ не засчитан", "good": "Предыдущее действие выполнено"}
            initial = ("Отсчёт начнётся с первого верного действия" if state.get("waitingForInput")
                       else "Выполните действие")
            self.exam_feedback.set_label(feedback.get(state.get("feedback"), initial))
            hint = state.get("examHintKeys") or state.get("examHintText")
            self.status.set_label(("Подсказка: " + hint + "  ·  " if hint else "") + self.exam_notice(state))
            self.status.set_visible(not state["paused"])
            self.pause.set_tooltip_text("Пауза · Esc")
            self.pause.set_label("▶" if state["paused"] else "Ⅱ")
            if state["paused"] and not self.waiting_capture:
                self.show_pause_modal()
            else:
                self.leave_pause_modal()
                self.modal_layer.set_visible(False)
            return
        guided = not exam and state.get("showGuide", True)
        coach_prompt = state.get("coachPrompt") or ""
        self.task.set_label(task.get("title", "") if exam or guided else coach_prompt or state.get("phase", ""))
        context = state.get("phase") or state.get("scenario") or ""
        if state.get("learningCycle"):
            context = state["learningCaption"] + ("  ·  " + context if context else "")
        if exam:
            context = "Экзамен" + ("  /  " + context if context else "")
        self.scene_context.set_label(context if context != self.task.get_label() else "")
        hints = [task.get("hint", ""), (state.get("guide") or {}).get("note", "")] if guided else []
        authored_keys = task.get("keys", "")
        raw_keys = task.get("physicalKeys") or authored_keys
        gesture = raw_keys.replace("+", " + ") or task.get("text", "")
        if guided and not task.get("keys") and task.get("id", "").startswith("open-"):
            gesture = "⊞ → " + task["text"] + " → Enter"
        elif guided and task.get("id") == "command/delivery-read-match":
            gesture = ("Get-Content" if state.get("desktopProfile") == "windows" else "cat") + " [CSV]"
        elif guided and task.get("id") == "command/filter-incident":
            gesture = "grep [ID] app.log"
        elif guided and task.get("id") == "command/powershell-incident":
            gesture = "Select-String [ID] sync.log"
        scene = state.get("scene") or {}
        active = next((w for w in scene.get("windows", ()) if w.get("active")), {})
        folder_tip = "Выберите папку стрелками или введите часть её имени."
        picking_folder = False
        if guided and task.get("id") == "circle-folder-open" and active.get("pickerMode") == "open-folders":
            choices = active.get("entries", ())
            index = active.get("optionIndex", 0)
            picking_folder = (not 0 <= index < len(choices) or
                              choices[index]["title"].casefold() != task["text"].casefold())
            if picking_folder:
                gesture = "↑ / ↓"
                self.task.set_label("Выберите папку «" + task["text"] + "»")
                self.scene_context.set_label((state["learningCaption"] + "  ·  " if state.get("learningCycle") else "") + folder_tip)
                self.scene_context.set_visible(True)
        if guided and active.get("focus") == "palette" and task.get("text") and authored_keys == "Enter":
            choices = active.get("entries", ())
            index = active.get("optionIndex", 0)
            selected = choices[index]["title"] if 0 <= index < len(choices) else ""
            if task["text"].casefold() not in selected.casefold():
                gesture = ""
                self.task.set_label("Найдите команду «" + task["text"] + "»")
                tip = "Введите часть названия или выберите строку стрелками" if choices else "Совпадений нет. Измените запрос"
                self.scene_context.set_label((state["learningCaption"] + "  ·  " if state.get("learningCycle") else "") + tip)
                self.scene_context.set_visible(True)
        if not guided:
            gesture = ""
        if exam:
            gesture = (state.get("examHintKeys") or state.get("examHintText") or "").replace("+", " + ")
        coach_reason = state.get("coachReason") or ""
        notes = [coach_reason] if coach_prompt else [*state.get("objectives", []), *hints, coach_reason]
        details = "\n".join(filter(None, [state.get("scenario", ""), *notes]))
        self.task.set_tooltip_text(None if exam else details)
        self.update_terminal_theory({} if exam else state)
        self.details_text.set_label("" if exam else details)
        self.hint_button.set_visible(not guided and not exam)
        tokens = self.gesture_pieces(gesture)
        if tokens != getattr(self, "gesture_signature", ()):
            self.gesture_signature = tokens
            self.gesture_tokens = tuple(token for token, _ in tokens)
            clear(self.gesture)
            for token, connector in tokens:
                label = key_label(token) if token in self.arrow_names or token in MODIFIERS else token
                tile = text(label, "reference-key-join" if connector else "reference-keycap")
                tile.set_ellipsize(Pango.EllipsizeMode.END)
                tile.set_max_width_chars(25 if len(tokens) == 1 else 11)
                explanation = self.arrow_names.get(token)
                if explanation:
                    bind_name(tile, explanation)
                tile.set_tooltip_text(None if exam else folder_tip if picking_folder else explanation or
                                      (display_chord(raw_keys, self.host.library) if raw_keys else token))
                tile.set_xalign(.5)
                self.gesture.append(tile)
        self.gesture.set_visible(bool(tokens))
        remaining = max(0, state.get("remaining", 180))
        budget = []
        if state.get("finishingMission"):
            budget.append("Доработка")
        else:
            if state.get("timeLimit"):
                minutes, seconds = divmod(int(remaining), 60)
                budget.append(f"{minutes:02}:{seconds:02}")
        self.timer.set_visible(bool(budget))
        self.timer.set_label(" · ".join(budget))
        self.timer.set_tooltip_text(
            ("Отсчёт начнётся с первого верного действия" if state.get("waitingForInput") else "Оставшееся активное время")
            if state.get("timeLimit") and not state.get("finishingMission") else None)
        status = state.get("status", "") or (task.get("hint", "") if guided else "")
        if exam:
            status = self.exam_notice(state)
        elif state["held"]:
            status += "  ·  Нажато " + " + ".join(key_label(k) for k in state["held"])
        self.status.set_label(status.replace("LSuper", "⊞").replace("RSuper", "⊞ прав.").replace("Super", "⊞"))
        # A global shortcut not delivered by X11 must never earn key credit.
        # The explicit demonstration has its own control and no key record.
        demo_available = not exam and self.window_only_keys and state.get("canSimulateWindowSwitch") and not state["paused"]
        self.window_switch_demo.set_visible(bool(demo_available))
        x11_reserved = self.window_only_keys and guided and (
            "Super" in authored_keys or authored_keys in ("Alt+Tab", "Alt+Shift+Tab", "Alt+F4", "Print", "Alt+Print")
            or task.get("id", "").startswith("open-"))
        important = state["paused"] or state.get("waitingForCommandChord") or state.get("feedback") in ("error", "layout", "simulation", "recovery")
        if not important and (x11_reserved or demo_available):
            self.status.set_label("X11: сочетание может перехватить система.")
        self.status.set_visible(exam or important or x11_reserved or demo_available)
        self.status.remove_css_class("bad")
        self.status.remove_css_class("good")
        if state.get("feedback") in ("error", "good"):
            self.status.add_css_class("bad" if state["feedback"] == "error" else "good")
        pause_key, finish_key = self.bindings()
        self.pause.set_tooltip_text(("Продолжить · Пробел" if state["paused"] else
                                     "Пауза · " + (physical_key_hint(pause_key, self.host.library) if self.live_expects_escape() else "Esc")))
        self.finish.set_tooltip_text("Результат · " + physical_key_hint(finish_key, self.host.library))
        show_alt_pause = not state["paused"] and state["scene"].get("diagnosticWorkspace")
        self.pause.set_label("▶" if state["paused"] else "Ⅱ F6" if show_alt_pause else "Ⅱ")
        bind_name(self.pause, "Продолжить" if state["paused"] else "Пауза · F6" if show_alt_pause else "Пауза")
        track = state.get("circleTrack")
        if track and self.action_icon.name != track:
            self.action_icon.name = track
            self.action_icon.cached_key = None
            self.action_icon.queue_draw()
        self.desktop.presentation_app = state["app"]
        self.desktop.update(state["scene"])
        self.update_diagnostic()
        self.diagnostic.set_visible(self.show_diagnostic and self.active and not exam)
        guide = {} if exam else state.get("guide") or {}
        steps = guide.get("steps") or [[]]
        actions = steps[0]
        targets = {item["key"]: item["finger"] for item in actions}
        notes = "  ·  ".join(f'{key_label(k)} — {FINGERS[f]}' for k, f in targets.items() if 0 <= f < len(FINGERS))
        miss = (state.get("lastKey") if not exam and state.get("feedback") == "error" and
                self.host.library.get("showMistakeKey", True) else None)
        scene = state["scene"]
        exercise_layout = scene.get("layout", "EN") if scene.get("layoutIsVirtual") else self.host.layout
        self.guide.paint(self.live_guide_profile(), exercise_layout, targets,
                         () if exam else state["held"], miss=miss, notes=notes, chosen=targets.values())
        self.layout_guide()
        if state.get("limitDecisionPending"):
            self.show_limit_choice(state.get("saveError") or "")
        elif state["paused"] and not self.waiting_capture:
            self.show_pause_modal()
        elif self.active:
            if not state["paused"]:
                self.leave_pause_modal()
            self.modal_layer.set_visible(False)

    def tick(self):
        self.layout_guide()
        if self.active and not self.save_pending and self.state and not self.state["paused"]:
            self.host.practice_input.request("lab-state", self.render_poll, poll=True)

    def render_poll(self, state):
        if state and self.active and self.host.lab is self:
            self.render(state)

    def show_save_retry(self, show, on_saved, finish_limit=False):
        self.save_pending = True
        self.retry_save = lambda: self.stop(show=show, on_saved=on_saved, retry=True,
                                            finish_limit=finish_limit)
        self.status.set_label("Не удалось сохранить занятие. Повторите сохранение.")
        self.status.set_visible(True)
        self.leave_pause_modal()
        clear(self.modal_layer)
        details = "Занятие осталось на паузе. Закройте другое окно тренажёра или проверьте доступ к папке профиля."
        panel = self.reference_lesson_panel("Прогресс не сохранён", details)
        retry = button("Повторить сохранение", self.retry_save, "reference-primary")
        panel.append(add(row(8), button("В каталог", self.host.return_live_catalog), retry))
        self.add_reference_modal(panel)
        retry.grab_focus()

    def leave(self):
        self.settings_menu.popdown()
        self.waiting_capture = False
        self.release_capture()
        self.active = False
        self.save_pending = False
        self.host.call("lab-leave")

    def stop(self, show=True, on_saved=None, retry=False, finish_limit=None):
        if self.active and not show:
            self.leave()
            if on_saved:
                on_saved()
            return True
        if not self.active or self.save_pending and not retry:
            return False
        self.settings_menu.popdown()
        if finish_limit is None:
            # Explicit Stop atomically distinguishes early finish from a limit
            # crossed since the last client poll. Close/navigation never choose.
            finish_limit = bool(show and not self.exam_mode and self.route_kind != "recorded-loop" and not self.transition_visible and
                                not (self.state or {}).get("finished"))
        self.waiting_capture = False
        self.limit_resume_wait = False
        self.paint_stage.pause_paint(True)
        self.release_capture()
        # Closing or navigating (show=False) checkpoints; only an explicit
        # Finish commits a result when waiting at the limit or extending.
        state = (self.host.call("lab-limit-choice", choice="finish") if finish_limit
                 else self.host.call("lab-stop"))
        if not state or not state.get("saved", False) or (finish_limit and not state.get("finished")):
            if state:
                self.state = state
                self.desktop.update(state["scene"])
            self.show_save_retry(show, on_saved, finish_limit)
            return False
        self.state = state
        self.transition_visible = False
        self.transition_bar.set_visible(False)
        self.footer.set_sensitive(True)
        self.limit_modal_signature = None
        self.limit_actions = ()
        self.leave_pause_modal()
        self.content.set_sensitive(True)
        self.save_pending = False
        self.retry_save = None
        self.active = False
        self.paint_stage.set_paint(False)
        self.paint_stage.reset()
        self.theory_button.set_visible(False)
        self.details.set_reveal_child(False)
        self.details.set_visible(False)
        self.theory_rail.set_visible(False)
        self.host.message()
        if on_saved:
            on_saved()
        if not show:
            return True
        result = self.host.call("lab-result")
        if not result:
            return True
        self.result = True
        clear(self.modal_layer)
        exam = result.get("examMode") or self.exam_mode
        completed = result.get("completed", False)
        title, subtitle = "Результат", self.state.get("scenario", "Практикум")
        if exam:
            title = ("Экзамен сдан" if result["examPassed"] else
                     "Экзамен не сдан" if completed or result.get("examFailed") else "Экзамен прерван")
            subtitle = (f'Верно {result["examCorrect"]} из {result["examTotal"]}. '
                        f'Для зачёта нужно {result["examRequired"]}.')
            if result.get("examFailed"):
                subtitle += " Лимит подсказок исчерпан."
        panel = self.reference_lesson_panel(title, subtitle, result, completed=result["examPassed"] if exam else completed)
        panel.add_css_class("amber-result")
        if exam:
            panel.add_css_class("result-passed" if result["examPassed"] else
                                "result-failed" if completed or result.get("examFailed") else "result-interrupted")
        if result.get("routeKind") == "recorded-loop":
            panel.append(text(f'Кругов пройдено: {result.get("recordedLaps", 0)}', "reference-modal-subtitle"))
        if receipt := result.get("sourceReview"):
            panel.append(text("Код сверки: " + receipt["code"] + "\n" + receipt["url"],
                              "reference-modal-subtitle", wrap=True))
        if disk_verdict := result.get("diskCapacityConclusion"):
            panel.append(text(disk_verdict, "reference-modal-subtitle", wrap=True))
        note = f'Ошибки: {result["errors"]}'
        if exam:
            note += f'    ·    Подсказки: {result.get("examHintsUsed", 0)} из 3'
            panel.append(text(note, "reference-modal-subtitle", wrap=True))
        else:
            note += f'    ·    Рекорд: {result.get("record", 0)}'
            if result.get("newRecord"):
                note += "    ·    Новый рекорд"
            analysis = add(box(gap=5), text(note, "reference-modal-subtitle", wrap=True))
            weak = result.get("weak", [])[:4]
            if weak:
                analysis.append(text("  ·  ".join(f'{item["title"]} ×{item["errors"]}' for item in weak),
                                     "reference-modal-subtitle", wrap=True))
            self.append_summary_chart(analysis, result)
            details = Gtk.Expander(label="Работа над ошибками")
            details.add_css_class("reference-result-details")
            details.set_child(analysis)
            panel.append(details)
        actions = row(8, "reference-modal-actions")
        actions.set_halign(Gtk.Align.CENTER)
        restart = button("Начать сначала", self.replay)
        restart.set_tooltip_text("Начать сначала · Пробел")
        back = button("В каталог", self.host.return_live_catalog,
                      "reference-quiet")
        add(actions, back, restart)
        panel.append(actions)
        # The result is modal even though it is drawn in an overlay.
        # Exclude the covered lesson subtree from GTK's focus traversal.
        self.content.set_can_focus(False)
        self.add_reference_modal(panel)
        restart.grab_focus()
        self.host.refresh()
        return True

    def replay(self):
        if self.active:
            self.stop(show=False, on_saved=self.replay)
            return
        if (self.state or {}).get("routeKind") == "circle":
            self.host.launch_circle(exam=self.exam_mode)
            return
        direct_module = self.direct_module
        selected_class = self.classes[self.picker.get_selected()]["id"]
        route_kind = (self.state or {}).get("routeKind", "")
        desktop_profile = self.desktop_profile
        selected_mode = self.mode.get_selected()
        selected_level = self.level.get_selected()
        def selection(widget, options, key):
            value = (self.state or {}).get(key)
            return options.index(value) if value in options else widget.get_selected()
        limit = selection(self.limit, self.action_limits, "actionLimit")
        time_limit = selection(self.time_limit, self.time_limits, "timeLimit")
        self.host.navigate("lab")
        self.host.lab.direct_module = direct_module
        self.host.lab.route_kind = route_kind
        self.host.lab.exam_requested = self.exam_mode
        self.host.lab.adaptive_guide = (self.state or {}).get("adaptiveGuide", False)
        self.host.lab.os_selector.set_selected(desktop_profile == "windows")
        class_index = next((i for i, item in enumerate(self.host.lab.classes) if item["id"] == selected_class), None)
        if class_index is None:
            return
        self.host.lab.picker.set_selected(class_index)
        self.host.lab.mode.set_selected(selected_mode)
        self.host.lab.level.set_selected(selected_level)
        self.host.lab.limit.set_selected(limit)
        self.host.lab.time_limit.set_selected(time_limit)
        mission = "" if route_kind == "course" else self.state.get("mission")
        for index, (identifier, _) in enumerate(self.host.lab.choices):
            if identifier == mission:
                self.host.lab.mission_picker.set_selected(index)
                break
        self.host.lab.start()
