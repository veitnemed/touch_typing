"""GTK presentation for the selection and editor-tab lesson."""

import io
import math
import os

import cairo
import keyword
import re
import tokenize
import time

from gi.repository import Gdk, GLib, Graphene, Gtk, Pango

from studio_widgets import ViewSignals, add, bind_name, box, button, catalog_heading, clear, expand, expander_content, row, text
from practice_widgets import ReferenceCanvas, pause_panel, result_stat
from lab_render import CODE_SYNTAX, WORKBENCH_PATHS, WORKBENCH_RINGS
from lab_view import DesktopView


class ActivityMark(ReferenceCanvas):
    """Non-interactive counterpart of the workbench rail in the file exercises."""
    def __init__(self, name, size=18):
        self.name = name
        super().__init__(self.draw, size)
        self.set_halign(Gtk.Align.CENTER)
        if name == "files":
            self.add_css_class("selection-vscode-active")

    def draw(self, widget, cr, width, height):
        color = widget.get_style_context().get_color()
        cr.set_source_rgba(color.red, color.green, color.blue, color.alpha)
        size = min(width, height)
        cr.translate((width - size) / 2, (height - size) / 2)
        cr.scale(size / 16, size / 16)
        cr.set_line_width(1.35)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.set_line_join(cairo.LINE_JOIN_ROUND)
        for path in WORKBENCH_PATHS[self.name]:
            cr.move_to(*path[0])
            for point in path[1:]:
                cr.line_to(*point)
            cr.stroke()
        for cx, cy, outer, inner in WORKBENCH_RINGS.get(self.name, ()):
            cr.set_line_width(outer - inner)
            cr.arc(cx, cy, (outer + inner) / 2, 0, math.tau)
            cr.stroke()


def editor_caption(state):
    """The timer and step count are alternatives, never two progress meters."""
    practice = state.get("practice") or {}
    if practice.get("duration"):
        return practice_label(practice)
    total = state.get("total") or 0
    return f'{state.get("solved", 0)}/{total}' if total else ""


def editor_position(window):
    """Read the same UTF-16 caret and notebook mode as the file surface."""
    notebook = window.get("notebook")
    if notebook:
        mode = ("Фокус вне блокнота" if window.get("focus") != "body" else
                "Редактирование" if notebook.get("editing") else "Выбор ячеек")
        return f'Ячейка {notebook.get("selected", 0) + 1}/{len(notebook.get("cells") or [])}  ·  {mode}'
    before = (window.get("body") or "").encode("utf-16-le")[:max(0, window.get("bodyCursor", 0)) * 2]
    before = before.decode("utf-16-le", "ignore")
    line = before.count("\n") + 1
    col = len(before.rsplit("\n", 1)[-1].encode("utf-16-le")) // 2 + 1
    path = window.get("url") or ""
    language = "Python" if path.lower().endswith(".py") else "Текст"
    return f"Стр {line}, стлб {col}   UTF-8   {language}"


class EditorStatus(Gtk.Box):
    """One workbench status bar. The instruction never becomes part of a file."""
    def __init__(self, task, notes, position, clock, pause, *, branch=False, issues=False, notice=None):
        super().__init__(orientation=Gtk.Orientation.VERTICAL)
        self.set_hexpand(True)
        self.add_css_class("workbench-status")
        bind_name(self, "Строка состояния редактора")
        self.body = row(12, "workbench-status-line")
        self.markers = row(7, "workbench-status-marks")
        self.position = position
        if branch:
            self.branch = text("main")
            self.branch.set_max_width_chars(10)
            self.branch.set_ellipsize(Pango.EllipsizeMode.END)
            add(self.markers, ActivityMark("branch", 14), self.branch)
        if issues:
            self.issues = text("0")
            add(self.markers, ActivityMark("error", 14), self.issues, ActivityMark("warning", 14), text("0"))
        if branch or issues:
            self.body.append(self.markers)
        messages = box(Gtk.Orientation.VERTICAL, 1)
        messages.set_valign(Gtk.Align.CENTER)
        for message in (task, *notes):
            message.set_xalign(0)
            message.set_width_chars(1)
            message.set_wrap(True)
            message.set_wrap_mode(Pango.WrapMode.WORD_CHAR)
            message.add_css_class("workbench-instruction" if message is task else "workbench-note")
            if notice is not None and message is task:
                notice.set_max_width_chars(40)
                messages.append(add(row(10), expand(task), notice))
            else:
                messages.append(message)
        position.add_css_class("workbench-position")
        clock.add_css_class("workbench-clock")
        pause.add_css_class("workbench-pause")
        pause.set_valign(Gtk.Align.CENTER)
        add(self.body, expand(messages), position, clock, pause)
        self.append(self.body)

    def demonstration(self, visible):
        self.body.set_visible(not visible)
        self.body.set_opacity(0.0 if visible else 1.0)
        self.body.set_can_target(not visible)

    def document(self, scene, active, finished):
        self.markers.set_visible(not finished)
        self.position.set_visible(not finished)
        if finished:
            return
        self.branch.set_label((scene.get("terminal") or {}).get("branch") or "main")
        problems = str(scene.get("diagnosticProblemCount", 0))
        self.issues.set_label(problems)
        bind_name(self.issues, "Проблем в файлах · " + problems)
        self.position.set_label(editor_position(active))


def display_shortcut(value):
    arrows = {"Left": "←", "Right": "→", "Up": "↑", "Down": "↓"}
    return re.sub(r"\b(?:Left|Right|Up|Down)\b", lambda match: arrows[match.group()], value or "")


def short_tab_names(names):
    """Keep the differentiating part visible when several long names share edges."""
    if len(names) < 2:
        return names
    prefix = os.path.commonprefix(names)
    suffix = os.path.commonprefix([name[::-1] for name in names])[::-1]
    if len(prefix) < 10 or len(suffix) < 5:
        return names
    result = []
    for name in names:
        if len(name) <= 28:
            result.append(name)
            continue
        unique = name[len(prefix):len(name)-len(suffix)]
        if not unique:
            result.append(name)
            continue
        extension = os.path.splitext(name)[1]
        result.append(prefix[:9] + "…" + unique + "…" + extension)
    return tuple(result)


def instruction_with_focus(task, focus):
    task, focus = str(task or ""), str(focus or "").strip()
    if not focus or focus.casefold() in task.casefold():
        return task
    task_words = re.findall(r"[\w]+", task.casefold())
    focus_words = re.findall(r"[\w]+", focus.casefold())
    if any(len(word) >= 6 and any(other.startswith(word[:5]) for other in task_words)
           for word in focus_words):
        return task
    return task + ("  ·  " if task else "") + focus


def format_accuracy(value):
    rounded = f"{value:.1f}".rstrip("0").rstrip(".").replace(".", ",")
    return "< 100%" if value < 100 and rounded == "100" else rounded + "%"


def earlier_drill_caption(lesson):
    record = lesson.get("earlierDrill")
    if not record:
        return ""
    duration = "< 1" if record["seconds"] < 1 else f"{record['seconds']:.0f}"
    return f"Прежний урок F8  ·  {format_accuracy(record['accuracy'])} · ошибок {record['errors']} · {duration} с"


def reveal_practice_control(control):
    """Keep keyboard focus visible even after the skills section grows."""
    root = control.get_root()
    if not isinstance(root, Gtk.Window) or not control.get_mapped() or root.get_focus() is not control:
        return GLib.SOURCE_REMOVE
    scroller = control.get_ancestor(Gtk.ScrolledWindow)
    if scroller is None:
        return GLib.SOURCE_REMOVE
    ok, bounds = control.compute_bounds(scroller)
    if ok:
        adjustment = scroller.get_vadjustment()
        top, bottom = bounds.get_y(), bounds.get_y() + bounds.get_height()
        height = scroller.get_height()
        value = adjustment.get_value()
        if top < 0: value += top - 8
        elif bottom > height: value += bottom - height + 8
        adjustment.set_value(max(adjustment.get_lower(), min(value, adjustment.get_upper() - adjustment.get_page_size())))
    return GLib.SOURCE_REMOVE


def cycle_practice_focus(controls, root, backwards=False):
    """Keep keyboard navigation in the visible result, including its expander."""
    if not isinstance(root, Gtk.Window):
        return
    items = [control for control in controls.values() if control.get_mapped() and control.get_sensitive()]
    if not items:
        return
    focused = root.get_focus()
    current = next((index for index, control in enumerate(items)
                    if focused is control or focused and focused.is_ancestor(control)), None)
    target = items[((current + (-1 if backwards else 1)) % len(items)) if current is not None
                   else items.index(controls["save"]) if controls.get("save") in items
                   else items.index(controls["extend"]) if controls.get("extend") in items and controls["extend"].has_css_class("live-practice-primary")
                   else items.index(controls["repeat"]) if controls.get("repeat") in items else 0]
    root.set_focus_visible(True)
    target.grab_focus()


def practice_result_widget(practice, *, make_button=button, repeat, catalog, extend, recommend, save, discard, save_error="", session="", lesson_title="", story=False, story_complete=False, story_progress="", story_replay=False):
    """A result shared by every timed Live host, using only observed evidence."""
    content = box(Gtk.Orientation.VERTICAL, 12, "live-practice-result")
    content.set_halign(Gtk.Align.CENTER)
    content.set_valign(Gtk.Align.START)
    content.set_size_request(500, -1)
    content.append(text(str(lesson_title or "Тренировка"), "live-practice-result-title", wrap=True))
    solved = max(0, int(practice.get("solved", 0) or 0))
    errors = max(0, int(practice.get("errors", 0) or 0))
    end_reason = practice.get("endReason")
    ending = (("Глава пройдена" + (" · " + story_progress if story_progress else "")) if story_complete else
              {"time": "Повтор завершён", "user": "Повтор главы остановлен"}.get(end_reason) if story_replay else
              {"time": "Время тренировки закончилось", "user": "Тренировка остановлена"}.get(end_reason))
    if ending: content.append(text(ending, "live-practice-result-copy", wrap=True))
    elapsed = max(0, int(practice.get("activeMilliseconds", 0) or 0))
    if not elapsed and "activeMilliseconds" not in practice:
        elapsed = max(0, int(practice.get("seconds", 0) or 0)) * 1000
    duration = ("Меньше секунды" if 0 < elapsed < 1000 else
                f"{elapsed // 60000:02d}:{(elapsed // 1000) % 60:02d}" if elapsed else "")
    observations = [item for item in (practice.get("skills") or []) if isinstance(item, dict)]
    error = str(save_error or practice.get("saveError") or "")
    if solved:
        metrics = row(28, "live-practice-metrics")
        accuracy = box(Gtk.Orientation.VERTICAL, 0)
        accuracy_value = float(practice.get("accuracy", 0) or 0)
        accuracy_text = "< 100%" if errors and accuracy_value >= 99.95 else format_accuracy(accuracy_value)
        accuracy.append(text(accuracy_text, "live-practice-accuracy"))
        assisted = any(item.get("assisted", 0) for item in observations)
        accuracy.append(text("Точность · с помощью" if assisted else "Точность", "live-practice-metric-label"))
        facts = box(Gtk.Orientation.VERTICAL, 4, "live-practice-facts")
        volume = f"Выполнено шагов: {solved}"
        if errors: volume += f"  ·  Ошибок: {errors}"
        facts.append(text(volume, "live-practice-result-copy"))
        if duration: facts.append(text("Время: " + duration, "live-practice-result-copy"))
        metrics.append(accuracy); metrics.append(facts)
        content.append(metrics)
    else:
        content.append(text("Пока нет выполненных шагов", "live-practice-empty", wrap=True))
        if errors: content.append(text(f"Ошибок: {errors}", "live-practice-result-copy"))
        if duration: content.append(text("Время: " + duration, "live-practice-result-copy"))
        if not errors and any(item.get("demos", 0) for item in observations):
            content.append(text("Вы открыли показ. Просмотр не засчитывается как шаг.",
                                "live-practice-result-copy", wrap=True))
    if not error and practice.get("skillsSaved"):
        content.append(text("Статистика навыков сохранена", "live-practice-saved"))
    skills = [item for item in observations if item.get("solved", 0) or item.get("errors", 0)]
    suggestion = practice.get("suggestion")
    suggestion = suggestion if isinstance(suggestion, dict) and suggestion.get("id") and suggestion.get("title") else None
    takeaway = practice.get("takeaway")
    takeaway = takeaway if isinstance(takeaway, dict) else None
    controls = {}
    if takeaway:
        if (takeaway.get("title") and takeaway.get("reason") != "clean" and
                str(takeaway["title"]).strip().casefold() != str(lesson_title or "").strip().casefold()):
            content.append(text(str(takeaway["title"]), "live-practice-result-skill", wrap=True))
        if takeaway.get("text"):
            content.append(text(str(takeaway["text"]), "live-practice-result-copy", wrap=True))
    if suggestion:
        controls["suggestion"] = make_button("", lambda: recommend(str(suggestion["id"])), "live-practice-secondary")
        label = text("Попробовать «" + str(suggestion["title"]) + "»", wrap=True)
        label.set_width_chars(1); label.set_max_width_chars(45)
        controls["suggestion"].set_child(label)
        controls["suggestion"].set_halign(Gtk.Align.START)
        content.append(controls["suggestion"])
    if skills:
        details = Gtk.Expander(label="По навыкам")
        details.add_css_class("live-practice-details")
        skill_list = box(Gtk.Orientation.VERTICAL, 12)
        for item in skills:
            block = box(Gtk.Orientation.VERTICAL, 3, "live-practice-skill-row")
            heading = str(item.get("title") or "Навык")
            block.append(text(heading, "live-practice-detail-title", wrap=True))
            detail = str(item.get("detail") or "")
            if detail:
                block.append(text(detail, "live-practice-result-copy", wrap=True))
            skill_list.append(block)
        details.set_child(skill_list)
        controls["details"] = details
        content.append(details)
    if error:
        content.append(text("Не удалось сохранить результат: " + error, "live-practice-result-error", wrap=True))
        controls["save"] = make_button("Повторить сохранение", save, "live-practice-secondary")
        controls["save"].set_halign(Gtk.Align.START)
        content.append(controls["save"])
        controls["discard"] = make_button("Выйти без сохранения", discard, "live-practice-secondary")
        controls["discard"].set_halign(Gtk.Align.START)
        content.append(controls["discard"])
    actions = row(8, "live-practice-actions")
    if practice.get("canExtend") and session:
        label = "Продолжить с этого места" if practice.get("remaining", 0) > 0 else "Ещё 10 минут"
        style = "live-practice-primary" if not error and not story_complete else "live-practice-secondary"
        controls["extend"] = make_button(label, extend, style)
        controls["extend"].set_tooltip_text("Вернуться к текущей тренировке" if practice.get("remaining", 0) > 0 else "Продолжить это занятие ещё 10 минут")
        actions.append(controls["extend"])
    resume_default = bool((controls.get("extend") or story_complete) and not error)
    controls["repeat"] = make_button("Заново", repeat, "live-practice-secondary" if resume_default else "live-practice-primary")
    controls["repeat"].set_tooltip_text("Начать тренировку заново")
    actions.append(controls["repeat"])
    controls["catalog"] = make_button("К истории" if story else "К тренировкам", catalog,
                                 "live-practice-primary" if story_complete and not error else "live-practice-secondary")
    actions.append(controls["catalog"])
    if error:
        for name in ("repeat", "catalog", "extend", "suggestion"):
            if name in controls: controls[name].set_sensitive(False)
        if controls.get("suggestion"): controls["suggestion"].set_visible(False)
        actions.set_visible(False)
    content.append(actions)
    for control in controls.values():
        focus = Gtk.EventControllerFocus.new()
        def entered(controller):
            widget = controller.get_widget()
            if widget is None:
                return
            GLib.idle_add(reveal_practice_control, widget)
            GLib.timeout_add(60, reveal_practice_control, widget)
        focus.connect("enter", entered)
        control.add_controller(focus)
    return content, controls


def mission_count(total):
    ending = "миссия" if total % 10 == 1 and total % 100 != 11 else (
        "миссии" if 2 <= total % 10 <= 4 and not 12 <= total % 100 <= 14 else "миссий")
    return f"{total} {ending}"


def step_count(total):
    try:
        total = int(total)
    except (TypeError, ValueError):
        total = 0
    ending = "ШАГ" if total % 10 == 1 and total % 100 != 11 else (
        "ШАГА" if 2 <= total % 10 <= 4 and not 12 <= total % 100 <= 14 else "ШАГОВ")
    return f"{total} {ending}"


def practice_label(practice):
    if not isinstance(practice, dict): return ""
    remaining = max(0, int(practice.get("remaining", 0)))
    count = max(0, int(practice.get("completed", 0)))
    noun = "дело" if count % 10 == 1 and count % 100 != 11 else (
        "дела" if 2 <= count % 10 <= 4 and not 12 <= count % 100 <= 14 else "дел")
    return f"{remaining // 60:02d}:{remaining % 60:02d}"


def same_except_clock(old, new):
    if not isinstance(old, dict) or not isinstance(new, dict) or old.keys() != new.keys(): return False
    for key in old:
        if key == "seconds": continue
        if key == "practice" and isinstance(old[key], dict) and isinstance(new[key], dict):
            left = {k: v for k, v in old[key].items() if k not in ("remaining", "seconds")}
            right = {k: v for k, v in new[key].items() if k not in ("remaining", "seconds")}
            if left != right: return False
        elif old[key] != new[key]: return False
    return True


def note_practice_episode(owner, old, new):
    previous = (old or {}).get("practice") or {}
    current = (new or {}).get("practice") or {}
    if current.get("completed", 0) <= previous.get("completed", 0): return
    message = str(current.get("lastResult") or "")
    if not message: return
    owner.last_practice_notice = "✓  " + message
    if getattr(owner, "practice_notice_timer", 0): GLib.source_remove(owner.practice_notice_timer)
    def clear_notice():
        owner.practice_notice_timer = 0
        owner.last_practice_notice = ""
        if owner.get_mapped() and owner.state and not owner.demo_active: owner.render(owner.state)
        return GLib.SOURCE_REMOVE
    owner.practice_notice_timer = GLib.timeout_add_seconds(6, clear_notice)


def clear_practice_notice(owner):
    if getattr(owner, "practice_notice_timer", 0):
        GLib.source_remove(owner.practice_notice_timer); owner.practice_notice_timer = 0
    owner.last_practice_notice = ""


class PracticePoller:
    """Poll only a live session; clock-only replies do not reconstruct the scene."""
    def __init__(self, owner):
        self.owner = owner; self.timer = 0; self.last = 0.0

    def start(self):
        if not self.timer: self.timer = GLib.timeout_add(350, self.tick)

    def stop(self):
        if self.timer: GLib.source_remove(self.timer); self.timer = 0

    def tick(self):
        owner = self.owner; state = owner.state or {}; practice = state.get("practice") or {}
        if not owner.get_mapped(): self.timer = 0; return GLib.SOURCE_REMOVE
        active = not state.get("paused") and not state.get("finished") and not owner.demo_active
        interval = .35 if state.get("following") else 1.0
        navigation = getattr(owner, "navigation_practice", False)
        if navigation and active:
            owner.refresh_navigation_layout(read_native=True)
            # A logical scale change need not resize the native surface.
            if owner.nav_layout_size != (owner.get_width(), owner.get_height()):
                owner.schedule_responsive_layout()
        if active and (state.get("following") or practice.get("running") or navigation) and time.monotonic() - self.last >= interval:
            self.last = time.monotonic()
            owner.send("selection-state", clockOnly=not state.get("following"))
        return GLib.SOURCE_CONTINUE


def workspace_request(view, operation, **payload):
    """Keep the identity of the emitting view, including deferred GTK events."""
    active = getattr(view.host, "selection", view)
    if getattr(view, "_workspace_closed", False) or (active is not None and active is not view):
        return None
    session = (view.state or {}).get("session")
    if session and operation != "selection-start":
        payload.setdefault("session", session)
    result = view.host.call(operation, **payload)
    if operation == "selection-state" and isinstance(result, dict) and result.get("clockOnly"):
        # Only the clock poll opts in. Never restore an old file over a new
        # workspace or replace its state with an incomplete response.
        if (not session or session != result.get("session") or session != (view.state or {}).get("session")
                or getattr(view, "_workspace_closed", False)):
            return None
        return {**view.state, "seconds": result["seconds"], "practice": result["practice"]}
    return result


def start_recall(host, ident):
    """Use the same no-example entry from the saved review and the result."""
    host.live_practice_seconds = 600
    host.live_recall_next = True
    try:
        host.navigate("selection-live", selection_id=ident)
    finally:
        host.live_recall_next = False


def add_catalog_review(host, parent, module, course, selected):
    host.selection_review_card = None
    review = course.get("review") or {}
    if not review or review.get("app") != module:
        return
    ident, skill = review.get("id"), review.get("skill")
    choices = list(course.get("assignments") or []) + list(course.get("terminalLessons") or [])
    if module == "code":
        choices.extend(selected.get("lessons") or [])
    target = next((item for item in choices if item.get("available") and item.get("id") == ident), None)
    if not target or not skill or not target.get("title"):
        return
    caption = f'Закрепить навык «{skill}»  ·  {target["title"]}'
    card = button("", lambda: start_recall(host, ident), "live-practice-secondary")
    label = text(caption, wrap=True)
    label.set_width_chars(1)
    label.set_hexpand(True)
    label.set_xalign(0)
    card.set_child(label)
    bind_name(card, caption + ". 10 минут. Начать без образца")
    card.set_tooltip_text("Начать без образца. Подсказки по F1 и F7 останутся доступны.")
    card.connect("notify::has-focus", reveal_catalog_card)
    search = host.catalog_search
    search.review = card
    search.ten = host.live_duration_controls["ten"]
    search.review_connection = search.ten.connect("toggled", search.show_review)
    search.show_review()
    parent.append(card)
    host.selection_review_card = card


def duration_switch(host):
    if not hasattr(host, "live_practice_seconds"): host.live_practice_seconds = 600
    controls = {}; host.live_duration_controls = controls
    group = row(0, "live-duration-switch")
    bind_name(group, "Длительность тренировки")
    for key, label, seconds in (("ten", "10 минут", 600), ("one", "Одно задание", 0)):
        control = Gtk.ToggleButton(label=label)
        control.add_css_class("live-duration-choice")
        if controls: control.set_group(controls["ten"])
        control.set_active(host.live_practice_seconds == seconds)
        def changed(widget, value=seconds):
            if widget.get_active(): host.live_practice_seconds = value
        control.connect("toggled", changed)
        controls[key] = control; group.append(control)
    return add(row(10, "live-duration-row"), text("ФОРМАТ", "workshop-number"), group)


class MissionMark(ReferenceCanvas):
    """Draw the engine's small, absolute SVG path without loading an image."""
    def __init__(self, path, size=24):
        self.path = str(path or "")[:4096]
        super().__init__(self.draw_mark, size)
        self.set_size_request(size, size)
        self.set_valign(Gtk.Align.CENTER)
        self.add_css_class("workshop-skill-mark")

    def draw_mark(self, _widget, cr, width, height):
        tokens = re.findall(r"[MLCZ]|[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?", self.path)
        cr.save()
        size = min(width, height)
        cr.translate((width - size) / 2, (height - size) / 2)
        cr.scale(size / 24, size / 24)
        cr.set_source_rgb(206 / 255, 185 / 255, 237 / 255)
        cr.set_line_width(1.65)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.set_line_join(cairo.LINE_JOIN_ROUND)
        index, command = 0, None
        try:
            while index < len(tokens):
                if tokens[index] in ("M", "L", "C", "Z"):
                    command = tokens[index]
                    index += 1
                    if command == "Z":
                        cr.close_path()
                        command = None
                        continue
                count = {"M": 2, "L": 2, "C": 6}.get(command, 0)
                if not count or index + count > len(tokens):
                    break
                points = [float(value) for value in tokens[index:index + count]]
                if not all(math.isfinite(value) and abs(value) <= 1000 for value in points):
                    break
                index += count
                if command == "M":
                    cr.move_to(*points)
                    command = "L"
                elif command == "L":
                    cr.line_to(*points)
                else:
                    cr.curve_to(*points)
            cr.stroke()
        except (ValueError, TypeError):
            pass
        cr.restore()


class LiveCue(Gtk.Box):
    """A compact, optional phase marker shared by the Live workspaces."""
    def __init__(self):
        super().__init__(orientation=Gtk.Orientation.HORIZONTAL, spacing=7)
        self.add_css_class("live-cue")
        self.mark = MissionMark("", 18)
        self.mark.add_css_class("live-cue-mark")
        self.caption = text("", "live-cue-caption")
        self.caption.set_ellipsize(Pango.EllipsizeMode.END)
        self.caption.set_width_chars(1)
        self.caption.set_hexpand(True)
        self.append(self.mark)
        self.append(self.caption)
        self.set_visible(False)

    def update(self, cue, finished=False):
        cue = cue if isinstance(cue, dict) else {}
        if not cue:
            self.set_visible(False)
            return
        label = str(cue.get("label") or "")
        focus = str(cue.get("focus") or "")
        phase, phases = cue.get("phase"), cue.get("phases")
        progress = f"{phase} / {phases}" if isinstance(phase, int) and isinstance(phases, int) and phases > 0 else ""
        parts = ["ГОТОВО" if finished else progress, label, ("→  " + focus) if focus else ""]
        caption = "   ·   ".join(part for part in parts if part)
        self.caption.set_label(caption)
        self.caption.set_tooltip_text(caption or None)
        path = str(cue.get("icon") or "")[:4096]
        if self.mark.path != path:
            self.mark.path = path
            self.mark.queue_draw()
        self.mark.set_visible(bool(path))
        self.set_visible(bool(caption or path))


class LiveDemonstration:
    """Play immutable engine snapshots while the real session stays untouched."""
    def __init__(self, owner, overlay, target, present, restore, *, inline=False):
        self.owner, self.present, self.restore = owner, present, restore
        self.inline = inline
        self.active = False
        self.state = None
        self.session = ""
        self.steps = []
        self.released_keys = []
        self.index = -1
        self.objective = ""
        self.timer = 0
        self.reveal_timer = 0
        self.notice_timer = 0
        self.panel = box(Gtk.Orientation.VERTICAL, 5, "live-demo-panel")
        self.panel.set_halign(Gtk.Align.FILL if inline else Gtk.Align.END)
        self.panel.set_valign(Gtk.Align.FILL if inline else Gtk.Align.END)
        if inline:
            self.panel.add_css_class("live-demo-inline")
            self.panel.set_margin_start(3)
            self.panel.set_margin_end(3)
            self.panel.set_margin_top(2)
            self.panel.set_margin_bottom(4)
        else:
            self.panel.set_margin_end(14)
            self.panel.set_margin_bottom(12)
            self.panel.set_size_request(250, -1)
        self.panel.set_accessible_role(Gtk.AccessibleRole.GROUP)
        self.skip_button = owner.view_signals.button("Пропустить", lambda: self.stop(notify=True, notice=True), "live-demo-skip")
        self.keys = text("", "live-demo-keys", wrap=True)
        self.action = text("", "live-demo-action", wrap=True)
        self.action.set_max_width_chars(42)
        if inline:
            self.action.set_lines(2)
            self.action.set_width_chars(1)
            self.action.set_ellipsize(Pango.EllipsizeMode.END)
        self.frame_revealer = Gtk.Revealer()
        self.frame_revealer.set_transition_type(Gtk.RevealerTransitionType.NONE)
        self.frame_revealer.set_transition_duration(160)
        if inline:
            self.keys.set_max_width_chars(26)
            self.action.set_hexpand(True)
            self.frame_revealer.set_child(add(row(12), self.keys, self.action, self.skip_button))
        else:
            self.frame_revealer.set_child(add(box(Gtk.Orientation.VERTICAL, 4), self.keys, self.action))
        self.panel.append(self.frame_revealer)
        self.panel.set_visible(False)
        if isinstance(overlay, EditorStatus):
            # Give the visible row its full natural height, including margins.
            # Gtk.Overlay allocated F7 against the height of the hidden task.
            overlay.append(self.panel)
        else:
            overlay.add_overlay(self.panel)
            overlay.set_measure_overlay(self.panel, False)
        click = Gtk.GestureClick()
        click.set_button(0)
        click.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        owner.view_signals.connect(click, "pressed", self._on_surface_press)
        target.add_controller(click)
        scroll = Gtk.EventControllerScroll.new(Gtk.EventControllerScrollFlags.BOTH_AXES)
        scroll.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        owner.view_signals.connect(scroll, "scroll", self._on_surface_scroll)
        target.add_controller(scroll)

    def _on_surface_press(self, gesture, _count, _x, _y):
        if self.active:
            self.stop(notify=True)
            gesture.set_state(Gtk.EventSequenceState.CLAIMED)

    def _on_surface_scroll(self, _controller, _dx, _dy):
        if self.active:
            self.stop(notify=True)
        return False

    def _set_trigger_label(self):
        if self.inline:
            return
        label = "Пропустить · F7" if self.active else "Показать · F7"
        trigger = getattr(self.owner, "demo_button", None)
        if trigger:
            trigger.set_label(label)
        canvas = getattr(self.owner, "canvas", None)
        coach_trigger = getattr(canvas, "coach_demo_button", None)
        if coach_trigger:
            coach_trigger.set_label(label)

    def _set_inline_visible(self, visible):
        canvas = getattr(self.owner, "canvas", None)
        if self.inline and canvas is not None and hasattr(canvas, "set_demo_hud_visible"):
            canvas.set_demo_hud_visible(visible)
        elif self.inline and hasattr(self.owner, "set_demo_hud_visible"):
            self.owner.set_demo_hud_visible(visible)

    def request(self):
        if not self.owner.state or self.owner.state.get("paused") or self.owner.state.get("finished"):
            return False
        if self.active:
            self.stop(notify=True, notice=True)
        data = workspace_request(self.owner, "selection-demo",
                                 windowFallback=getattr(self.owner, "shortcut_access", "inactive") != "captured") or {}
        raw_steps = data.get("steps") if isinstance(data, dict) else None
        steps = [step for step in raw_steps
                 if isinstance(step, dict) and isinstance(step.get("state"), dict)] if isinstance(raw_steps, list) else []
        if not steps:
            # The engine may have started its preview clock even when no
            # renderable frames were returned. Resume the real session now.
            workspace_request(self.owner, "selection-demo-end", session=(self.owner.state or {}).get("session", ""))
            return False
        self._clear_timers()
        if hasattr(self.owner, "begin_demo_view"):
            self.owner.begin_demo_view()
        self.steps, self.index = steps, -1
        self.released_keys = []
        self.objective = str(data.get("objective") or data.get("title") or "")
        self.panel.set_tooltip_text(self.objective or None)
        self.session = (self.owner.state or {}).get("session", "")
        self.active = True
        self._set_trigger_label()
        self._set_inline_visible(True)
        self.panel.set_visible(True)
        self.skip_button.set_visible(True)
        if self.owner.get_mapped():
            self._next()
        else:
            # A freshly constructed page has not been attached yet. Do not
            # spend the learner's first demonstration before it is visible.
            self.timer = GLib.timeout_add(60, self._wait_for_map)
        return True

    def _wait_for_map(self):
        if not self.active:
            self.timer = 0
            return GLib.SOURCE_REMOVE
        if not self.owner.get_mapped():
            return GLib.SOURCE_CONTINUE
        self.timer = 0
        self._next()
        return GLib.SOURCE_REMOVE

    def toggle(self):
        if self.active:
            self.stop(notify=True, notice=True)
        else:
            self.request()

    def _clear_timers(self):
        for name in ("timer", "reveal_timer", "notice_timer"):
            source = getattr(self, name)
            if source:
                GLib.source_remove(source)
                setattr(self, name, 0)

    def _reveal(self):
        self.reveal_timer = 0
        if self.active:
            self.frame_revealer.set_reveal_child(True)
        return GLib.SOURCE_REMOVE

    def _next(self):
        self.timer = 0
        if not self.active:
            return GLib.SOURCE_REMOVE
        self.index += 1
        if self.index >= len(self.steps):
            self.stop(notify=True, notice=True)
            return GLib.SOURCE_REMOVE
        step = self.steps[self.index]
        self.state = step["state"]
        bind_name(self.panel, f"Показ, шаг {self.index + 1} из {len(self.steps)}")
        self.keys.set_label(str(step.get("keys") or ""))
        self.keys.set_visible(bool(step.get("keys")))
        action = str(step.get("action") or self.objective)
        self.action.set_label(action)
        self.action.set_tooltip_text(action or None)
        self.frame_revealer.set_reveal_child(True)
        self.present(self.state)
        duration = step.get("ms", 1200)
        duration = max(300, min(2000, int(duration))) if isinstance(duration, (int, float)) and math.isfinite(duration) else 1200
        self.timer = GLib.timeout_add(duration, self._next)
        return GLib.SOURCE_REMOVE

    def _hide_notice(self):
        self.notice_timer = 0
        self.panel.set_visible(False)
        self._set_inline_visible(False)
        return GLib.SOURCE_REMOVE

    def stop(self, *, notify=False, notice=False, restore=True):
        was_active = self.active
        first = next((step for step in self.steps if step.get("keys")), self.steps[0] if self.steps else {})
        first_action = str(first.get("action") or "")
        first_keys = str(first.get("keys") or "")
        # Typing demonstrations may show a command one character per frame.
        if len(first_keys) == 1:
            chars = []
            for step in self.steps:
                keys = str(step.get("keys") or "")
                if not keys:
                    continue
                if len(keys) == 1 and keys.isprintable():
                    chars.append(keys)
                else:
                    break
            if chars:
                first_keys = "".join(chars)
        self._clear_timers()
        self.active, self.state = False, None
        self._set_trigger_label()
        self.steps, self.index = [], -1
        if was_active and hasattr(self.owner, "end_demo_view"):
            self.owner.end_demo_view(restore)
        if was_active and notify:
            workspace_request(self.owner, "selection-demo-end", session=self.session)
        if was_active and restore:
            self.restore()
        released, self.released_keys = self.released_keys, []
        if was_active and restore:
            for key in released:
                self.owner.send("selection-key", key=key, pressed=False, repeat=False, character="")
        # Return immediately to the learner's own editor and instruction.
        self.panel.set_visible(False)
        self._set_inline_visible(False)

    def dismiss_notice(self):
        if not self.active and self.notice_timer:
            self._clear_timers()
            self.panel.set_visible(False)
            self._set_inline_visible(False)


class SkillMark(ReferenceCanvas):
    """The catalog glyphs are drawn with Cairo, without image loaders."""
    def __init__(self, lesson_id):
        self.lesson_id = lesson_id
        super().__init__(self.draw_mark, 24)
        self.set_size_request(24, 24)
        self.add_css_class("workshop-skill-mark")

    def draw_mark(self, _widget, cr, width, height):
        size = min(width, height)
        cr.translate((width - size) / 2, (height - size) / 2)
        cr.scale(size / 24, size / 24)
        cr.set_source_rgb(206 / 255, 185 / 255, 237 / 255)
        cr.set_line_width(1.5)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.set_line_join(cairo.LINE_JOIN_ROUND)
        def line(*points):
            cr.move_to(*points[0])
            for point in points[1:]: cr.line_to(*point)
            cr.stroke()
        kind = self.lesson_id
        if kind == "selection-tabs":
            cr.rectangle(3, 4, 13, 12); cr.stroke()
            line((8, 8), (15, 8)); line((8, 11), (13, 11))
            line((11, 20), (19, 20), (21, 18), (21, 9))
        elif kind == "run-cells":
            cr.rectangle(3, 4, 18, 16); cr.stroke()
            line((3, 9), (21, 9)); line((9, 4), (9, 9))
            line((11, 12), (16, 15), (11, 18), (11, 12))
        elif kind == "definitions":
            cr.rectangle(4, 5, 7, 5); cr.rectangle(13, 14, 7, 5); cr.stroke()
            line((11, 7), (14, 7), (17, 10), (17, 14))
            line((7, 10), (7, 14), (10, 17), (13, 17))
        elif kind == "comments":
            for y, end in ((5, 19), (10, 15), (15, 19), (20, 15)):
                line((5, y), (end, y))
            line((3, 3), (1, 8)); line((3, 13), (1, 18))
        elif kind == "diagnostics":
            line((12, 3), (22, 20), (2, 20), (12, 3))
            line((12, 9), (12, 14)); line((12, 17), (12, 17.2))
        elif kind == "quick-open":
            cr.arc(10, 10, 6, 0, math.tau); cr.stroke()
            line((14.5, 14.5), (20, 20)); line((7, 10), (13, 10)); line((10, 7), (10, 13))


class ExpressMark(ReferenceCanvas):
    """A small train drawn in the catalogue's accent color."""

    def __init__(self):
        super().__init__(self.draw_train, 30)
        self.set_size_request(30, 30)
        self.set_valign(Gtk.Align.CENTER)

    def draw_train(self, _widget, cr, width, height):
        cr.save()
        cr.scale(width / 30, height / 30)
        cr.set_source_rgb(.81, .70, .91)
        cr.set_line_width(1.6)
        cr.set_line_join(cairo.LINE_JOIN_ROUND)
        cr.rectangle(6, 3, 18, 19)
        cr.move_to(6, 13); cr.line_to(24, 13)
        cr.move_to(15, 3); cr.line_to(15, 13)
        cr.move_to(10, 22); cr.line_to(7, 27)
        cr.move_to(20, 22); cr.line_to(23, 27)
        cr.move_to(9, 25); cr.line_to(21, 25)
        cr.stroke()
        cr.arc(10, 18, 1, 0, math.tau)
        cr.arc(20, 18, 1, 0, math.tau)
        cr.fill()
        cr.restore()


def skill_mark(lesson_id):
    return SkillMark(lesson_id)


def workshop_chart_axis(values):
    """Return a readable axis that contains every actual measurement."""
    if not values:
        return 0.0, 1.0, .5
    minimum, maximum = min(values), max(values)
    spread = maximum - minimum
    if minimum >= 0 and maximum > 0 and 0 < spread <= maximum / 4:
        low, high = max(0, minimum - spread * .1), maximum + spread * .1
    else:
        low, high = min(0, minimum), max(0, maximum)
    if high <= low:
        high = low + 1
    raw = (high - low) / 4
    power = 10 ** math.floor(math.log10(raw))
    magnitude = raw / power
    step = next(n * power for n in (1, 2, 5, 10) if n >= magnitude)
    low = math.floor(low / step) * step
    high = math.ceil(high / step) * step
    return low, high, step


class WorkshopChart(ReferenceCanvas):
    """Native plot of the actual readings, with an explicit adaptive axis."""
    def __init__(self, compact=False):
        self.samples = []
        self.axis_low, self.axis_high, self.axis_step = 0, 1, .5
        self.compact = compact
        super().__init__(self.draw_chart, 0)

    def do_measure(self, orientation, _constraint):
        natural = ((250 if self.compact else 420) if orientation == Gtk.Orientation.HORIZONTAL
                   else (145 if self.compact else 230))
        minimum = 0 if self.compact else (240 if orientation == Gtk.Orientation.HORIZONTAL else 180)
        return minimum, natural, -1, -1

    def set_samples(self, values):
        samples = [value for value in values if isinstance(value, (int, float)) and math.isfinite(value)]
        if samples != self.samples:
            self.samples = samples
            self.axis_low, self.axis_high, self.axis_step = workshop_chart_axis(samples)
            self.cached_key = None
            self.queue_draw()
        bind_name(self, "График: " + ", ".join(str(value) for value in samples))

    def draw_chart(self, _widget, cr, width, height):
        samples = self.samples
        if not samples or width < 50 or height < 50:
            return
        low, high, step = self.axis_low, self.axis_high, self.axis_step
        count = round((high - low) / step)
        ticks = [low + i * step for i in range(count + 1)]
        labels = [("0" if abs(v) < step * 1e-8 else f"{v:.8g}").replace(".", ",") for v in ticks]
        cr.set_font_size(12 if height >= 140 else 10)
        left = max(38.0, max(cr.text_extents(label).x_advance for label in labels) + 13.0)
        right = max(left + 1, width - 18.0)
        top, bottom = 18.0, max(19.0, height - 27.0)
        cr.set_line_width(1)
        for value, label in zip(ticks, labels):
            y = bottom - (value - low) * (bottom - top) / (high - low)
            cr.set_source_rgb(65 / 255, 64 / 255, 82 / 255)
            cr.move_to(left, y); cr.line_to(right, y); cr.stroke()
            cr.set_source_rgb(180 / 255, 176 / 255, 190 / 255)
            cr.move_to(left - 8 - cr.text_extents(label).x_advance, y + 4); cr.show_text(label)
        cr.move_to(left, height - 7); cr.show_text("1")
        cr.move_to(right - 12, height - 7); cr.show_text("10")
        points = [(left + i * (right - left) / 9, bottom - (value - low) * (bottom - top) / (high - low))
                  for i, value in enumerate(samples)]
        def line(group, color):
            if not group: return
            cr.set_source_rgb(*color); cr.set_line_width(2.5)
            cr.move_to(*group[0])
            for point in group[1:]: cr.line_to(*point)
            cr.stroke()
        violet = (200 / 255, 169 / 255, 244 / 255)
        amber = (230 / 255, 191 / 255, 130 / 255)
        line(points[:5], violet)
        if len(points) > 5: line(points[4:], amber)
        for i, (x, y) in enumerate(points):
            cr.set_source_rgb(*(amber if i >= 5 else violet))
            cr.arc(x, y, 3.5, 0, math.tau); cr.fill()


class ArtifactArt(ReferenceCanvas):
    """Quiet, cached native illustrations; only the real step changes their ink."""
    def __init__(self):
        self.kind, self.step = "label", 0
        super().__init__(self.draw_art, 0)
        self.set_size_request(92, 72)
        self.set_can_target(False)
        self.add_css_class("workshop-art-illustration")

    def do_measure(self, orientation, _constraint):
        size = 92 if orientation == Gtk.Orientation.HORIZONTAL else 72
        return size, size, -1, -1

    def update(self, artifact):
        kind = artifact.get("kind", "label")
        step = max(0, min(4, int(artifact.get("step", 0))))
        if (kind, step) != (self.kind, self.step):
            self.kind, self.step = kind, step
            self.cached_key = None
            self.queue_draw()

    def draw_art(self, _widget, cr, width, height):
        cr.save()
        scale = min(width / 100, height / 78)
        cr.translate((width - 100 * scale) / 2, (height - 78 * scale) / 2)
        cr.scale(scale, scale)
        violet = (.76, .64, .86)
        amber = (.90, .75, .53)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        cr.set_line_join(cairo.LINE_JOIN_ROUND)
        maturity = .48 + self.step * .13
        def line(points, color=violet, alpha=.72, thickness=1.6):
            cr.set_source_rgba(*color, alpha * maturity); cr.set_line_width(thickness)
            cr.move_to(*points[0])
            for point in points[1:]: cr.line_to(*point)
            cr.stroke()
        def ring(x, y, radius, color=violet, alpha=.65, thickness=1.5):
            cr.set_source_rgba(*color, alpha * maturity); cr.set_line_width(thickness)
            cr.arc(x, y, radius, 0, math.tau); cr.stroke()
        def fill(x, y, radius, color=amber, alpha=.9):
            cr.set_source_rgba(*color, alpha); cr.arc(x, y, radius, 0, math.tau); cr.fill()
        def box(x, y, w, h, color=violet, alpha=.65):
            cr.set_source_rgba(*color, alpha * maturity); cr.set_line_width(1.5)
            cr.rectangle(x, y, w, h); cr.stroke()
        kind = self.kind
        if kind == "ticket":
            box(13, 16, 74, 46); line(((65, 16), (65, 62)), alpha=.4)
            for y in (22, 30, 38, 46, 54): fill(65, y, .9, violet, .5)
            line(((22, 29), (53, 29)), amber, .8, 2)
            line(((22, 37), (47, 37)), alpha=.45)
            line(((22, 45), (39, 45)), alpha=.45)
        elif kind == "signal":
            line(((50, 58), (50, 33)), amber, .85, 2); fill(50, 29, 3)
            line(((37, 61), (63, 61)), alpha=.65)
            for radius in (12, 20, 28):
                cr.set_source_rgba(*violet, .52); cr.set_line_width(1.7)
                cr.arc(50, 29, radius, math.pi * 1.18, math.pi * 1.82); cr.stroke()
        elif kind == "label":
            line(((15, 26), (51, 15), (83, 25), (83, 53), (50, 64), (15, 53), (15, 26)))
            ring(68, 32, 3, amber, .9); line(((25, 35), (54, 35)), amber, .8, 2)
            line(((25, 43), (47, 43)), alpha=.45)
        elif kind == "compass":
            ring(50, 39, 27); ring(50, 39, 21, alpha=.3)
            line(((50, 18), (50, 13)), amber, .8); line(((50, 60), (50, 65)), amber, .8)
            line(((29, 39), (24, 39)), alpha=.6); line(((71, 39), (76, 39)), alpha=.6)
            line(((44, 46), (57, 28), (54, 42), (44, 46)), amber, .85, 2)
            fill(50, 39, 2, violet)
        elif kind == "score":
            line(((19, 61), (81, 61)), alpha=.55)
            for x, h in ((28, 17), (48, 30), (68, 42)):
                box(x, 61-h, 12, h, amber if x == 68 else violet, .8)
            ring(74, 13, 4, amber, .75)
        elif kind == "receipt":
            line(((27, 12), (73, 12), (73, 62), (68, 58), (63, 62), (58, 58), (53, 62),
                  (48, 58), (43, 62), (38, 58), (33, 62), (27, 58), (27, 12)))
            line(((35, 25), (64, 25)), amber, .85, 2)
            for y, end in ((34, 64), (42, 59), (50, 64)): line(((35, y), (end, y)), alpha=.45)
        else:  # poster, including unknown future types
            box(19, 12, 62, 54); ring(62, 27, 5, amber, .85)
            line(((26, 54), (39, 38), (49, 48), (57, 40), (74, 54)), alpha=.7)
            line(((27, 20), (43, 20)), amber, .75, 2)
        # Four restrained marks show actual progress without invented content.
        for i in range(4):
            fill(36 + i * 9, 72, 1.8, amber if i < self.step else violet,
                 .95 if i < self.step else .28)
        cr.restore()


def catalog_top_control(widget):
    # On the way back from the last card GTK may scroll just far enough
    # to show the focused toggle, clipping both the title and the query.
    # Bring the short pair of rows back together, leaving regular cards
    # and deliberate scrolling alone.
    def reveal(focus):
        control = focus.get_widget()
        if control is not None and control.get_mapped() and focus.contains_focus():
            parent = control.get_ancestor(Gtk.ScrolledWindow)
            if parent:
                adjustment = parent.get_vadjustment()
                adjustment.set_value(adjustment.get_lower())
        return GLib.SOURCE_REMOVE

    def entered(focus):
        GLib.idle_add(reveal, focus)

    controller = Gtk.EventControllerFocus()
    controller.connect("enter", entered)
    widget.add_controller(controller)
    return widget


def reveal_catalog_card(card, *_):
    if not card.get_mapped() or not card.get_root() or not card.has_focus():
        return
    def reveal():
        scroller = card.get_ancestor(Gtk.ScrolledWindow)
        if not scroller or not card.get_mapped() or not card.get_root() or not card.has_focus():
            return GLib.SOURCE_REMOVE
        found, bounds = card.compute_bounds(scroller)
        if found:
            adjustment = scroller.get_vadjustment()
            top, bottom = bounds.get_y(), bounds.get_y() + bounds.get_height()
            offset = top if top < 0 else max(0, bottom - scroller.get_height())
            if offset:
                adjustment.set_value(max(adjustment.get_lower(), min(adjustment.get_value() + offset,
                                      adjustment.get_upper() - adjustment.get_page_size())))
        return GLib.SOURCE_REMOVE
    GLib.idle_add(reveal)


def catalog_description(*parts):
    """Separate the spoken fields without doubling punctuation from the course."""
    return " ".join(text if text.endswith((".", "!", "?", "…")) else text + "."
                    for item in parts if item and (text := str(item).strip()))


def catalog_copy(value, style, max_chars=38):
    """Keep FlowBox's natural width independent of the longest card text."""
    label = text(value, style, wrap=True)
    label.set_width_chars(1)
    label.set_max_width_chars(max_chars)
    return label


def catalog_terms(value):
    """Match words in any order. Keep key chords intact, including Ctrl+/."""
    value = value.casefold().replace("ё", "е").replace("−", "-")
    value = re.sub(r"\b(?:control|контрол)\b", "ctrl", value)
    value = re.sub(r"\b(?:left|right|up|down)\b", lambda match: {
        "left": "←", "right": "→", "up": "↑", "down": "↓"
    }[match.group()], value)
    return re.sub(r"\s*\+\s*", "+", value)


def catalog_query(value):
    # A whole key matters: neither Ctrl+P nor F1 should pick PageDown or F12.
    words = catalog_terms(value[:120]).split()
    return tuple(re.compile(re.escape(word) + (r"(?![a-z0-9])" if "+" in word or
                 re.fullmatch(r"f[0-9]+", word) else "")) for word in words)


def catalog_index(item, shortcuts):
    return catalog_terms(" ".join((item.get("title", ""), item.get("skill", ""),
                                   item.get("description", ""), shortcuts)))


def catalog_match(query, index, skills):
    """Show the name that explains a hit on a skill from the practice result."""
    missing = [term for term in query if not term.search(index)]
    if not missing:
        return ""
    for skill in skills:
        title = catalog_terms(skill)
        if all(term.search(title) for term in missing):
            return skill
    return None


def catalog_layout_lookup(value, keyboard, candidates):
    """Only try the same keys in the other layout if the original has no hit."""
    def lookup(query):
        return {key: skill for key, index, skills in candidates
                if (skill := catalog_match(query, index, skills)) is not None}

    value = value[:120].strip().lower()
    found = lookup(catalog_query(value))
    if found:
        return "", found
    russian = bool(re.search("[а-яё]", value))
    english = bool(re.search("[a-z]", value))
    if russian == english or (not re.fullmatch(r"а[0-9]{1,2}", value) and
                              sum(c.isalpha() for c in value) < 3):
        return "", {}
    source, target = ("ru", "en") if russian else ("en", "ru")
    table = {cap[source]: cap[target] for row in keyboard for cap in row
             if len(cap.get(source, "")) == len(cap.get(target, "")) == 1}
    other = value.translate(str.maketrans(table))
    matches = lookup(catalog_query(other))
    return (other if matches else ""), matches


class CatalogSearch:
    """Filter existing, numbered controls without changing the course or profile."""
    def __init__(self, title, skills, keyboard):
        self.skills = skills or {}
        self.keyboard = keyboard
        self.entry = bind_name(Gtk.SearchEntry(), "Найти занятие в разделе «" + title + "»")
        self.entry.set_valign(Gtk.Align.CENTER)
        self.entry.set_property("placeholder-text", "Навык или клавиши · Ctrl+F")
        self.entry.set_size_request(260, -1)
        self.entry.set_tooltip_text("Поиск в этом разделе. Enter переходит к первой карточке. Esc очищает поиск.")
        self.summary = text("", "workshop-intro", wrap=True)
        self.summary.set_visible(False)
        self.groups = []
        self.archive = self.review = self.first = None
        self.connection = self.entry.connect("changed", self.update)

    def close(self):
        self.entry.disconnect(self.connection)
        if self.review is not None:
            self.ten.disconnect(self.review_connection)
        self.groups.clear()

    def group(self, heading, grid):
        self.groups.append((heading, grid, []))

    def add(self, item, card, shortcuts):
        self.groups[-1][2].append((card, display_shortcut(shortcuts), catalog_index(item, shortcuts),
                                   self.skills.get(item.get("id"), ())))

    @staticmethod
    def show_shortcuts(card, caption):
        # Only search hits need a strip. Keep the ordinary card tree intact
        # even after a query has been cleared.
        content = card.get_child()
        last = content.get_last_child()
        present = last is not None and last.has_css_class("workshop-card-keys")
        if caption and not present:
            content.append(catalog_copy(caption, "workshop-card-keys"))
        elif not caption and present:
            content.remove(last)
        elif caption:
            last.set_label(caption)

    def select(self):
        self.entry.grab_focus()
        self.entry.select_region(0, -1)

    def show_review(self, *_):
        if self.review is not None:
            self.review.set_visible(self.ten.get_active() and not self.entry.get_text().strip())

    def update(self, *_):
        query = self.entry.get_text()[:120].strip()
        candidates = [(card, index, skills) for _, _, rows in self.groups
                      for card, _, index, skills in rows if card.is_sensitive()]
        other, found = catalog_layout_lookup(query, self.keyboard, candidates)
        self.first = None
        count = 0
        for heading, grid, rows in self.groups:
            hits = 0
            for card, keys, _, _ in rows:
                skill = found.get(card)
                match = not query or skill is not None
                card.get_parent().set_visible(match)
                caption = " · ".join(filter(None, (skill, keys))) if match and query else ""
                self.show_shortcuts(card, caption)
                if match and card.is_sensitive():
                    hits += 1
                    if self.first is None:
                        self.first = card
            heading.set_visible(bool(hits or not query))
            grid.set_visible(bool(hits or not query))
            count += hits
        self.show_review()
        if self.archive is not None:
            self.archive.set_visible(not query)
        self.summary.set_visible(bool(query))
        label = f"В другой раскладке «{other}»" if other else "Найдено в разделе"
        self.summary.set_text(f"{label}  ·  {count}     Enter — к первой карточке     Esc — сбросить"
                              if count else "В этом разделе ничего не найдено. Esc — сбросить поиск.")


def make_terminal_catalog(host, content_root, course, search):
    """Two independent terminal paths, with the beginner path first."""
    choices = row(4, "terminal-course-tabs")
    choices.set_halign(Gtk.Align.CENTER)
    choices.set_accessible_role(Gtk.AccessibleRole.GROUP)
    bind_name(choices, "Раздел терминала")
    host.terminal_course_choices = {}
    section = box(Gtk.Orientation.VERTICAL, 12)
    initial = getattr(host, "terminal_course_tab", "basics")
    if initial not in ("basics", "practice"):
        initial = "basics"

    def show(tab):
        host.terminal_course_tab = tab
        for key, control in host.terminal_course_choices.items():
            if key == tab:
                control.add_css_class("selected")
            else:
                control.remove_css_class("selected")
        host.selection_training_cards = {}
        search.groups.clear()
        clear(section)
        basics = tab == "basics"
        items = course.get("terminalLessons" if basics else "assignments") or []
        completed = sum(bool(item.get("best")) for item in items)
        profile = host.lab_desktop_profile() if callable(getattr(host, "lab_desktop_profile", None)) else "ubuntu"
        shell = "PowerShell" if profile == "windows" else "Bash"
        introduction = (f"Начните без опыта: короткие уроки {shell} в учебных файлах."
                        if basics else f"Применяйте {shell} в заданиях с учебными файлами.")
        heading = add(row(12), expand(text(f"Тренировки  ·  {completed} / {len(items)}", "journey-section-title")),
                      text(shell, "workshop-intro"))
        section.append(heading)
        if not items:
            search.update()
            section.append(text("Уроки пока недоступны." if basics else "Задания пока недоступны.",
                                "workshop-intro", wrap=True))
            return
        grid = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                           min_children_per_line=1, max_children_per_line=3,
                           column_spacing=12, row_spacing=12)
        grid.set_valign(Gtk.Align.START)
        grid.set_hexpand(True)
        grid.add_css_class("workshop-grid")
        search.group(heading, grid)
        for number, item in enumerate(items, 1):
            ident = item.get("id", "")
            card = button("", lambda ident=ident: host.navigate("selection-live", selection_id=ident),
                          "reference-card", "training-card", "workshop-card", "field-assignment-card")
            content = box(Gtk.Orientation.VERTICAL, 7)
            kind = "УРОК" if basics else "МИССИЯ"
            steps = step_count(item["total"]) if item.get("total") else ""
            status = "  ·  ".join(part for part in (steps, "✓  ПРОЙДЕНО" if item.get("best") else "") if part)
            card_header = row(8)
            if item.get("icon"):
                card_header.append(MissionMark(item["icon"], 28))
            add(card_header, expand(text(f"{number:02d}", "workshop-number")),
                text(status, "workshop-card-tag"))
            content.append(card_header)
            content.append(catalog_copy(item.get("title", "Урок" if basics else "Задание"), "workshop-card-title", 30))
            description = catalog_copy(item.get("description", ""), "workshop-card-description")
            description.set_vexpand(True)
            content.append(description)
            if item.get("skill"):
                content.append(catalog_copy(item["skill"], "workshop-card-skill"))
            shortcuts = item.get("shortcuts", "")
            if isinstance(shortcuts, (list, tuple)):
                shortcuts = " · ".join(str(value) for value in shortcuts)
            best = item.get("best") or {}
            record = f"Рекорд  {format_accuracy(best.get('accuracy', 0))} · ошибок {best.get('errors', 0)}" if best else ""
            if record:
                content.append(catalog_copy(record, "workshop-card-detail"))
            card.set_child(content)
            card.set_sensitive(bool(item.get("available")))
            card.connect("notify::has-focus", reveal_catalog_card)
            accessible = catalog_description(f"{kind.title()} {number}", item.get("title", ""),
                                     item.get("description", ""), item.get("skill", ""), status, display_shortcut(shortcuts), record)
            bind_name(card, accessible)
            card.set_tooltip_text(accessible)
            host.selection_training_cards[ident] = card
            grid.insert(card, -1)
            card.get_parent().set_focusable(False)
            search.add(item, card, shortcuts)
        section.append(grid)
        search.update()

    for key, caption in (("basics", "С нуля"), ("practice", "Практика")):
        control = button(caption, lambda key=key: show(key), "terminal-course-tab")
        host.terminal_course_choices[key] = control
        choices.append(control)
    content_root.append(choices)
    content_root.append(section)
    show(initial)


def course_progress(course, selection):
    """Count completed public cards, keeping each path visible on the home page."""
    def tally(items):
        available = [item for item in items or () if item.get("available")]
        return f'{sum(bool(item.get("best")) for item in available)}/{len(available)}' if available else ""

    tasks = tally(course.get("assignments"))
    if course.get("id") == "terminal":
        basics = tally(course.get("terminalLessons"))
        if basics:
            return f"С нуля {basics} · Практика {tasks}" if tasks else f"С нуля {basics}"
    parts = [f"Тренировки {tasks}"] if tasks else []
    if course.get("id") == "code":
        skills = tally(selection.get("lessons"))
        if skills:
            parts.append(f"Навыки {skills}")
    return " · ".join(parts)


def make_catalog(host, catalog):
    """Present one focused exercise per card, with records close to each lesson."""
    selected = catalog.get("selection") or {}
    lessons = selected.get("lessons") or [{
        "id": "selection-tabs", "title": "Перенос фрагментов",
        "description": "Перенесите нужные фрагменты между файлами.",
        "shortcuts": "Выделение · копирование · вкладки", "available": selected.get("available", False),
        "best": selected.get("best"), "total": 20,
    }]
    host.selection_training_cards = {}
    content_root = box(Gtk.Orientation.VERTICAL, 10, "workshop-catalog")
    content_root.set_halign(Gtk.Align.FILL)
    content_root.set_hexpand(True)
    content_root.set_valign(Gtk.Align.START)
    content_root.set_vexpand(False)
    host.page.append(content_root)
    module = getattr(host, "selection_module", "code")
    course = next((item for item in catalog.get("classes", ()) if item.get("id") == module), {})
    title = course.get("title", "VS Code")
    search = host.catalog_search = CatalogSearch(title, catalog.get("practiceSkills"), host.library["keyboard"])
    header = catalog_heading(title, back=button("‹  Все среды", lambda: host.navigate("home"), "reference-quiet"))
    header.get_first_child().set_end_widget(search.entry)
    content_root.append(catalog_top_control(header))
    content_root.append(catalog_top_control(duration_switch(host)))
    add_catalog_review(host, content_root, module, course, selected)
    content_root.append(search.summary)
    if module == "terminal" and "terminalLessons" in course:
        make_terminal_catalog(host, content_root, course, search)
        return
    assignments = list(course.get("assignments") or [])
    mission = selected.get("mission") or {}
    if module == "code" and mission.get("id") == "night-express" and not any(item.get("id") == "night-express" for item in assignments):
        assignments.insert(0, mission)
    host.express_card = None
    if assignments:
        finished = sum(bool(item.get("best")) for item in assignments)
        heading = add(row(12), expand(text(f"Тренировки  ·  {finished} / {len(assignments)}", "journey-section-title")))
        content_root.append(heading)
        grid = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                           min_children_per_line=1, max_children_per_line=3,
                           column_spacing=12, row_spacing=12)
        grid.set_valign(Gtk.Align.START); grid.set_hexpand(True); grid.add_css_class("workshop-grid")
        search.group(heading, grid)
        for number, item in enumerate(assignments, 1):
            ident = item.get("id", "")
            if ident == "night-express" and mission:
                item = dict(mission, **item)
            card = button("", lambda ident=ident: host.navigate("selection-live", selection_id=ident),
                          "reference-card", "training-card", "workshop-card", "field-assignment-card")
            content = box(Gtk.Orientation.VERTICAL, 7)
            status = step_count(item.get("total", 0))
            if item.get("best"): status += "  ·  ✓ ПРОЙДЕНО"
            card_header = row(8)
            if item.get("icon"): card_header.append(MissionMark(item["icon"], 28))
            add(card_header, expand(text(f"{number:02d}", "workshop-number")), text(status, "workshop-card-tag"))
            content.append(card_header)
            content.append(catalog_copy(item.get("title", "Задание"), "workshop-card-title", 30))
            description = catalog_copy(item.get("description", ""), "workshop-card-description")
            description.set_vexpand(True); content.append(description)
            if item.get("skill"): content.append(catalog_copy(item["skill"], "workshop-card-skill"))
            shortcuts = item.get("shortcuts", "")
            if isinstance(shortcuts, (list, tuple)): shortcuts = " · ".join(str(value) for value in shortcuts)
            best = item.get("best") or {}
            detail = f"Рекорд  {format_accuracy(best.get('accuracy', 0))} · ошибок {best.get('errors', 0)}" if best else ""
            if detail: content.append(catalog_copy(detail, "workshop-card-detail"))
            card.set_child(content); card.set_sensitive(bool(item.get("available")))
            card.connect("notify::has-focus", reveal_catalog_card)
            accessible = catalog_description(f"Тренировка {number}", item.get("title", ""),
                                     item.get("description", ""), item.get("skill", ""), status, display_shortcut(shortcuts), detail)
            bind_name(card, accessible); card.set_tooltip_text(accessible)
            host.selection_training_cards[ident] = card
            if ident == "night-express": host.express_card = card
            grid.insert(card, -1); card.get_parent().set_focusable(False)
            search.add(item, card, shortcuts)
        content_root.append(grid)
        if module != "code":
            search.update()
            return
    completed = sum(1 for lesson in lessons if lesson.get("best"))
    heading = text(f"Отдельные навыки  ·  {completed} / {len(lessons)}", "journey-section-title")
    content_root.append(heading)
    grid = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                       min_children_per_line=1, max_children_per_line=3,
                       column_spacing=12, row_spacing=12)
    grid.set_valign(Gtk.Align.START)
    grid.set_vexpand(False)
    grid.set_halign(Gtk.Align.FILL)
    grid.set_hexpand(True)
    grid.add_css_class("workshop-grid")
    search.group(heading, grid)
    for number, lesson in enumerate(lessons, 1):
        lesson_id = lesson.get("id", "selection-tabs")
        allowed = lesson.get("available", False)
        card = button("", lambda ident=lesson_id: host.navigate("selection-live", selection_id=ident),
                      "reference-card", "training-card", "workshop-card")
        content = box(Gtk.Orientation.VERTICAL, 7)
        mark = MissionMark(lesson["icon"], 28) if lesson.get("icon") else skill_mark(lesson_id)
        status = step_count(lesson.get("total", 20))
        if lesson.get("best"):
            status += "  ·  ✓ ПРОЙДЕН"
        card_header = add(row(8), mark, expand(text(f"{number:02d}", "workshop-number")),
                          text(status, "workshop-card-tag"))
        card_header.set_size_request(-1, 36)
        content.append(card_header)
        title = catalog_copy(lesson.get("title", "Урок"), "workshop-card-title", 30)
        content.append(title)
        description = catalog_copy(lesson.get("description", ""), "workshop-card-description")
        description.set_vexpand(True)
        description.set_yalign(0)
        content.append(description)
        if lesson.get("skill"):
            content.append(catalog_copy(lesson["skill"], "workshop-card-skill"))
        shortcuts = display_shortcut(lesson.get("shortcuts", ""))
        best = lesson.get("best")
        detail = (f"Рекорд  {format_accuracy(best.get('accuracy', 0))} · ошибок {best.get('errors', 0)} · {best.get('seconds', 0):.0f} с"
                  if best else "")
        if detail:
            content.append(catalog_copy(detail, "workshop-card-detail"))
        earlier = earlier_drill_caption(lesson)
        if earlier:
            content.append(catalog_copy(earlier, "workshop-card-detail"))
        if not allowed:
            content.append(text("Скоро появится", "workshop-card-detail"))
        card.set_child(content)
        card.connect("notify::has-focus", reveal_catalog_card)
        card.set_sensitive(allowed)
        accessible = catalog_description(f"Урок {number}", lesson.get("title", ""),
                                 lesson.get("description", ""), lesson.get("skill", ""), shortcuts, detail, earlier)
        bind_name(card, accessible)
        card.set_tooltip_text(accessible)
        host.selection_training_cards[lesson_id] = card
        grid.insert(card, -1)
        card.get_parent().set_focusable(False)
        search.add(lesson, card, shortcuts)
    content_root.append(grid)
    missions = [m for m in catalog.get("missions", ()) if m.get("app") == "code" and m.get("title")]
    if missions:
        archive = Gtk.Expander(label="Другие тренировки · скоро")
        archive.add_css_class("workshop-archive")
        archive_box = box(Gtk.Orientation.VERTICAL, 6)
        seen = set()
        for mission in missions:
            title = mission["title"]
            if title in seen:
                continue
            seen.add(title)
            locked = button(title + "  ·  скоро", lambda: None, "reference-card", "selection-locked")
            locked.set_sensitive(False)
            host.selection_training_cards[mission.get("id", title)] = locked
            archive_box.append(locked)
        expander_content(archive, archive_box)
        content_root.append(archive)
        search.archive = archive
    search.update()


class SelectionNotebook(DesktopView):
    """The shared Field notebook renderer hosted in the workshop editor."""
    __gtype_name__ = "TouchTypingSelectionNotebook"

    def __init__(self, owner, *, demonstration=False):
        super().__init__(owner.view_signals)
        self.demonstration = demonstration
        self.lesson_state = None
        self.scene = {"fieldMission": True}
        self._preview_rendering = demonstration
        self.notebook_command = None if demonstration else owner.notebook_pointer
        self.set_can_target(not demonstration)
        self.set_focusable(not demonstration)

    def set_lesson_state(self, state):
        self.lesson_state = state
        self.queue_draw()

    def do_snapshot(self, snapshot):
        self.snapshot = snapshot
        self.light_theme = False  # The surrounding workshop is GitHub Dark.
        self.start_notebook_frame()
        state = self.lesson_state or {}
        files = state.get("files") or []
        index = state.get("active", 0)
        nb = state.get("notebook")
        if isinstance(nb, dict) and 0 <= index < len(files):
            path = str(files[index].get("name") or index)
            window = {"id": str(state.get("session") or "workshop"), "active": True, "focus": "body"}
            self.notebook_page(window, nb, path, 0, 0, self.get_width(), self.get_height(), True)
        self.snapshot = None


class SelectionLive(Gtk.Box):
    def __init__(self, host, lesson_id="selection-tabs"):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        self.host = host
        self.view_signals = ViewSignals()
        self.lesson_id = lesson_id or "selection-tabs"
        self.navigation_practice = self.lesson_id in ("navigation-text", "navigation-switch")
        self.navigation_layout = getattr(host, "navigation_practice_layout", None)
        if self.navigation_layout not in ("EN", "RU"):
            self.navigation_layout = host.practice_layout() if self.navigation_practice else None
        self.nav_actual_layout = None
        self.nav_focus_ticket = None
        self.nav_focus_timer = 0
        self.nav_visual_timer = 0
        self.nav_scroll_timer = 0
        self.nav_layout_size = None
        self.nav_switch_seen = False
        self.nav_switch_keys = set()
        self.nav_hint_signature = None
        self.nav_hint_revealed = False
        self.nav_ghost_labels = []
        self.nav_edit_before = ""
        self.nav_pause_controls = []
        self.desktop_profile = host.lab_desktop_profile() if hasattr(host, "lab_desktop_profile") else None
        selected = (getattr(host, "selection_catalog", {}) or {}).get("selection") or {}
        lesson = next((item for item in selected.get("lessons", ()) if item.get("id") == self.lesson_id), {})
        self.previous_best = lesson.get("best") or (selected.get("best") if self.lesson_id == "selection-tabs" else None)
        self.state = None
        self.pressed = set()
        self.ui_keys = set()
        self.leave_on_release = False
        self.editor_signature = None
        self.tab_signature = None
        self.switcher_signature = None
        self.panel_signature = None
        self.report_gallery = None
        self.report_list = None
        self.report_preview = None
        self.report_project_buttons = []
        self.last_practice_notice = ""
        self.practice_notice_timer = 0
        self.preview_signature = None
        self.layout_size = None
        self.layout_timer = None
        self.surface = None
        self.surface_handlers = []
        self.add_css_class("selection-live")
        self.task = text("", "selection-task", wrap=True)
        self.pause_button = self.view_signals.button("Пауза  Esc", self.pause, "workbench-pause")
        self.practice_status = text("", "live-practice-status")
        self.practice_status.set_visible(False)
        self.feedback = text("", "selection-feedback", wrap=True)
        self.hint = text("", "workbench-note", wrap=True)
        self.workspace = box(Gtk.Orientation.VERTICAL, 0, "selection-workspace")
        menu = text("  ◇   File   Edit   Selection   View   Go   Run   Terminal   Help", "selection-vscode-menu")
        self.window_title = text("VS Code", "selection-vscode-title")
        self.window_title.set_width_chars(1)
        self.window_title.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
        controls = row(0, "selection-vscode-controls")
        for label, callback, accessible, field in (("−", self.host.window.minimize, "Свернуть", "restrictMouseMinimize"),
                ("□", lambda: self.host.window.unmaximize() if self.host.window.is_maximized() else self.host.window.maximize(),
                 "Развернуть", "restrictMouseMaximize"),
                ("×", self.host.window.close, "Закрыть", "restrictMouseClose")):
            control = self.view_signals.button(label, callback)
            self.host.guard_mouse_button(controls, control, field)
            control.set_focusable(False)
            bind_name(control, accessible)
            controls.append(control)
        titlebar = add(row(8, "selection-vscode-titlebar"), expand(menu), self.window_title, controls)
        self.workspace.append(titlebar)
        activity = add(box(Gtk.Orientation.VERTICAL, 20, "selection-vscode-activity"),
                       *(ActivityMark(key) for key in ("files", "search", "branch", "run", "extensions")))
        self.explorer_files = box(Gtk.Orientation.VERTICAL, 0, "selection-vscode-files")
        explorer = add(box(Gtk.Orientation.VERTICAL, 0, "selection-vscode-explorer"),
                       text("ПРОВОДНИК", "selection-vscode-explorer-heading"),
                       text("⌄  ПРОЕКТ", "selection-vscode-project"), self.explorer_files)
        self.editor_stack = box(Gtk.Orientation.VERTICAL, 0, "selection-vscode-editor-stack")
        self.workbench_body = add(row(0, "selection-vscode-body"), activity, explorer, expand(self.editor_stack))
        self.workspace.append(expand(self.workbench_body, True))
        self.tabs = row(0, "selection-tabs")
        self.editor_stack.append(self.tabs)
        self.mixed_goal = box(Gtk.Orientation.VERTICAL, 3, "navigation-editor")
        self.mixed_phase = text("", "navigation-goal", wrap=True)
        self.mixed_instruction = text("", "selection-task", wrap=True)
        self.mixed_goal.append(self.mixed_phase)
        self.mixed_goal.append(self.mixed_instruction)
        self.mixed_goal.set_visible(False)
        self.editor_stack.append(self.mixed_goal)
        self.path = text("  PYTHON PROJECT  ›  main.py", "selection-path")
        self.path.set_width_chars(1)
        self.path.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
        self.editor_stack.append(self.path)
        self.editor = Gtk.TextView()
        self.editor.set_editable(False)
        self.editor.set_can_target(False)
        self.editor.set_cursor_visible(True)
        self.editor.set_monospace(True)
        self.editor.set_wrap_mode(Gtk.WrapMode.NONE)
        self.editor.set_left_margin(12)
        self.editor.set_right_margin(24)
        self.editor.set_top_margin(8)
        self.editor.set_bottom_margin(12)
        self.editor.add_css_class("selection-code")
        self.buffer = self.editor.get_buffer()
        for name, color in ((name, CODE_SYNTAX[name]) for name in ("keyword", "string", "comment", "number")):
            self.buffer.create_tag(name, foreground=color)
        # Assembly targets are a subtle underline; the learner's selection stays blue.
        amber = Gdk.RGBA()
        amber.parse("#d2a66f")
        self.buffer.create_tag("exercise-focus", underline=Pango.Underline.SINGLE, underline_rgba=amber)
        self.buffer.create_tag("navigation-target", background="#684b25", foreground="#fff4dd",
                               underline=Pango.Underline.DOUBLE, underline_rgba=amber)
        self.buffer.create_tag("exercise-selection", background="#264f78", foreground="#ffffff")
        self.buffer.create_tag("problem-context", background="#1c2936").set_priority(0)
        problem_red = Gdk.RGBA(); problem_red.parse("#f85149")
        self.buffer.create_tag("problem-marker", underline=Pango.Underline.ERROR, underline_rgba=problem_red)
        self.lines = text("", "selection-lines")
        self.lines.set_xalign(1)
        self.lines.set_valign(Gtk.Align.START)
        self.code_row = add(row(0), self.lines, expand(self.editor))
        self.scroller = Gtk.ScrolledWindow()
        self.scroller.set_policy(Gtk.PolicyType.AUTOMATIC, Gtk.PolicyType.AUTOMATIC)
        self.scroller.set_child(self.code_row)
        self.scroller.set_vexpand(True)
        self.editor_content = Gtk.Stack()
        self.editor_content.add_named(self.scroller, "code")
        self.notebook_surface = self.notebook_demo_surface = None
        if self.lesson_id == "run-cells":
            self.notebook_surface = SelectionNotebook(self)
            self.notebook_demo_surface = SelectionNotebook(self, demonstration=True)
            self.editor_content.add_named(self.notebook_surface, "notebook")
            self.editor_content.add_named(self.notebook_demo_surface, "notebook-demo")
        self.editor_content.set_visible_child_name("code")
        editor_overlay = Gtk.Overlay(child=self.editor_content)
        editor_overlay.set_vexpand(True)
        self.switcher = box(Gtk.Orientation.VERTICAL, 0, "selection-switcher")
        self.switcher.set_halign(Gtk.Align.CENTER)
        self.switcher.set_valign(Gtk.Align.CENTER)
        self.switcher.set_can_target(False)
        editor_overlay.add_overlay(self.switcher)
        self.picker = box(Gtk.Orientation.VERTICAL, 0, "selection-switcher", "workshop-picker")
        self.picker.set_halign(Gtk.Align.CENTER)
        self.picker.set_valign(Gtk.Align.START)
        self.picker.set_margin_top(20)
        self.picker.set_can_target(False)
        editor_overlay.add_overlay(self.picker)
        # Notebook output is a separate pane: it never covers editable code.
        self.chart_panel = box(Gtk.Orientation.VERTICAL, 8, "workshop-chart-panel")
        self.chart_panel.set_size_request(400, -1)
        self.chart_panel.set_hexpand(False)
        self.chart_panel.set_visible(self.lesson_id == "run-cells")
        self.chart_caption = text("", "workshop-chart-kicker")
        self.chart_caption.set_visible(False)
        self.chart_title = text("Данные появятся после запуска", "workshop-chart-title", wrap=True)
        self.chart_subtitle = text("Выполните первую ячейку", "workshop-chart-subtitle", wrap=True)
        self.chart = WorkshopChart(compact=True)
        self.chart.set_size_request(250, 145)
        self.chart.set_hexpand(True)
        self.chart.add_css_class("workshop-chart")
        self.chart_legend = row(12, "workshop-chart-legend")
        self.chart_legend_first = text("●  СЕРИЯ 1", "workshop-legend-first")
        self.chart_legend_second = text("●  СЕРИЯ 2", "workshop-legend-second")
        add(self.chart_legend, self.chart_legend_first, self.chart_legend_second)
        add(self.chart_panel, self.chart_caption, self.chart_title, self.chart_subtitle,
            self.chart, self.chart_legend)
        self.preview = box(Gtk.Orientation.VERTICAL, 0, "selection-preview")
        self.preview.set_size_request(320, -1)
        self.preview_title = text("", "selection-preview-title")
        self.preview.append(self.preview_title)
        self.preview_editor = Gtk.TextView()
        self.preview_editor.set_editable(False)
        self.preview_editor.set_cursor_visible(False)
        self.preview_editor.set_can_target(False)
        self.preview_editor.set_monospace(True)
        self.preview_editor.set_wrap_mode(Gtk.WrapMode.WORD_CHAR)
        self.preview_editor.set_left_margin(12)
        self.preview_editor.set_top_margin(10)
        self.preview_editor.add_css_class("selection-preview-code")
        self.preview_buffer = self.preview_editor.get_buffer()
        preview_amber = Gdk.RGBA()
        preview_amber.parse("#cba76c")
        self.preview_buffer.create_tag("target", background="#292620", underline=Pango.Underline.SINGLE,
                                       underline_rgba=preview_amber)
        self.preview_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER,
                                                 vscrollbar_policy=Gtk.PolicyType.AUTOMATIC)
        self.preview_scroll.set_child(self.preview_editor)
        self.preview_scroll.set_vexpand(True)
        self.preview.append(self.preview_scroll)
        self.preview.set_visible(False)
        # The result lives beside the editor on spacious screens and below it
        # on compact screens. It never covers text or the quick-open picker.
        self.terminal = box(Gtk.Orientation.VERTICAL, 0, "selection-terminal")
        self.terminal.set_can_target(False)
        self.terminal_title = text("РЕЗУЛЬТАТ ПРОЕКТА", "selection-terminal-title")
        self.artifact_name = text("", "workshop-live-title", wrap=True)
        self.artifact_name.set_max_width_chars(18)
        self.terminal_output = text("", "selection-terminal-output", wrap=True)
        self.terminal_output.set_max_width_chars(20)
        self.artifact_text = add(box(Gtk.Orientation.VERTICAL, 5), self.terminal_title,
                                 self.artifact_name, self.terminal_output)
        self.artifact_art = ArtifactArt()
        self.artifact_art.set_valign(Gtk.Align.CENTER)
        self.artifact_body = add(row(8), expand(self.artifact_text), self.artifact_art)
        self.terminal.append(self.artifact_body)
        self.terminal.set_visible(False)
        self.side_panel = box(Gtk.Orientation.VERTICAL, 0, "workshop-side-panel")
        self.side_panel.set_size_request(320, -1)
        self.side_panel.set_hexpand(False)
        self.side_panel.append(self.preview)
        self.side_panel.set_visible(False)
        self.editor_row = add(row(0), expand(editor_overlay), self.side_panel, self.chart_panel)
        self.editor_stack.append(self.editor_row)
        # Problems are a view of the engine's tree, never a parallel model.
        self.problems_panel = box(Gtk.Orientation.VERTICAL, 0, "selection-problems")
        self.problems_panel.set_can_target(False)
        self.problems_panel.set_vexpand(False)
        self.problems_panel.set_visible(False)
        self.problems_heading = text("ПРОБЛЕМЫ", "selection-problems-heading")
        self.problems_count = text("", "selection-problems-count")
        self.problems_bar = add(row(8, "selection-problems-bar"), self.problems_heading, self.problems_count)
        self.problems_rows = box(Gtk.Orientation.VERTICAL, 0, "selection-problems-rows")
        self.problems_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER,
                                                  vscrollbar_policy=Gtk.PolicyType.AUTOMATIC)
        self.problems_scroll.set_child(self.problems_rows)
        self.problems_scroll.set_vexpand(True)
        add(self.problems_panel, self.problems_bar, self.problems_scroll)
        self.editor_stack.append(self.problems_panel)
        self.problems_signature = None
        self.problems_theme = None
        self.problems_selected = None
        if self.lesson_id == "run-cells":
            self.terminal.set_valign(Gtk.Align.END)
            self.terminal.set_halign(Gtk.Align.FILL)
            editor_overlay.add_overlay(self.terminal)
        else:
            self.editor_stack.append(self.terminal)
        self.status = text("Python    UTF-8")
        self.editor_notice = text("", "selection-editor-notice", wrap=True)
        self.info_overlay = EditorStatus(self.task, (self.feedback, self.hint), self.status,
                                         self.practice_status, self.pause_button, notice=self.editor_notice)
        self.workspace.append(self.info_overlay)
        if self.navigation_practice:
            self.setup_navigation_view(titlebar, activity, explorer, editor_overlay)
        # F7 lives in the status bar. There is no second layer over the workbench.
        self.append(expand(self.workspace, True))
        self.panel = box(Gtk.Orientation.VERTICAL, 10, "selection-panel")
        self.panel.set_valign(Gtk.Align.START)
        self.panel_scroll = Gtk.ScrolledWindow(hscrollbar_policy=Gtk.PolicyType.NEVER)
        self.panel_scroll.set_child(self.panel)
        self.panel_scroll.set_vexpand(True)
        self.append(self.panel_scroll)
        self.view_signals.connect(self, "map", self.on_map)
        self.view_signals.connect(self, "unmap", self.on_unmap)
        self.demo_state = None
        self._rendering_demo = False
        self.demo = LiveDemonstration(self, self.info_overlay, self.workspace,
                                      self.show_demo_frame, self.restore_demo_frame, inline=True)
        self.demo_panel = self.demo.panel
        self.practice_poller = PracticePoller(self)
        self.render(self.start())

    def setup_navigation_view(self, titlebar, activity, explorer, editor_overlay):
        # The input/document/scoring surface is the existing selection editor;
        # only its presentation is replaced by the regular practice hierarchy.
        self.add_css_class("navigation-practice")
        self.add_css_class("lesson-page")
        self.workspace.add_css_class("navigation-practice-workspace")
        for chrome in (titlebar, activity, explorer, self.tabs, self.path):
            chrome.set_visible(False)
        self.workspace.set_valign(Gtk.Align.CENTER)
        self.workbench_body.set_vexpand(False)
        self.editor_stack.set_vexpand(False)
        editor_overlay.set_vexpand(False)
        editor_overlay.add_css_class("navigation-viewport")
        editor_overlay.set_overflow(Gtk.Overflow.HIDDEN)
        self.scroller.set_vexpand(False)
        self.scroller.set_min_content_height(224)
        self.scroller.set_max_content_height(224)
        self.scroller.set_propagate_natural_height(True)
        # Reserve real scroll space for the next (not-yet-entered) line.
        self.editor.set_bottom_margin(106 if self.lesson_id == "navigation-switch" else 12)
        # The overlay below is our sole, steady caret; GTK's blinking caret
        # would otherwise visually double it on every rendered frame.
        self.editor.set_cursor_visible(False)

        self.nav_heading = text("› Практика навигации_", "terminal-heading", "navigation-heading")
        self.nav_heading.set_halign(Gtk.Align.CENTER)
        self.nav_crumb = text("", "crumb", "navigation-crumb")
        self.nav_crumb.set_ellipsize(Pango.EllipsizeMode.END)
        self.nav_timer = text("00:00", "lesson-timer")
        self.nav_timer.set_halign(Gtk.Align.END)
        self.nav_layout_hint = text("", "typing-layout-hint", "navigation-layout-hint", wrap=True)
        self.nav_layout_hint.set_xalign(.5)
        self.nav_toolbar = row(10, "navigation-toolbar", "workout-controls")
        add(self.nav_toolbar, expand(self.nav_crumb), self.nav_timer)
        self.nav_exit = self.view_signals.button("В каталог", lambda: self.host.navigate(self.return_page()), "stop")
        self.nav_exit.set_tooltip_text("Выйти из незавершённой тренировки")
        old_parent = self.pause_button.get_parent()
        old_parent.remove(self.pause_button)
        self.pause_button.remove_css_class("workbench-pause")
        self.pause_button.add_css_class("mini")
        self.pause_button.set_label("Пауза")
        add(self.nav_toolbar, self.pause_button, self.nav_exit)
        self.workspace.prepend(self.nav_toolbar)
        self.workspace.prepend(self.nav_heading)
        self.workspace.insert_child_after(self.nav_layout_hint, self.nav_toolbar)

        self.mixed_goal.remove_css_class("navigation-editor")
        self.mixed_goal.add_css_class("navigation-goalbar")
        self.mixed_phase.remove_css_class("navigation-goal")
        self.mixed_phase.add_css_class("navigation-phase")
        self.mixed_instruction.remove_css_class("selection-task")
        self.mixed_instruction.add_css_class("navigation-goal-label")
        self.nav_progress = Gtk.ProgressBar()
        self.nav_progress.add_css_class("lesson-progress")
        self.nav_progress.add_css_class("navigation-progress")
        self.workspace.append(self.nav_progress)

        def move(widget, container):
            parent = widget.get_parent()
            if parent is not None:
                parent.remove(widget)
            container.append(widget)
        footer = row(12, "navigation-footer")
        self.status.remove_css_class("workbench-position")
        self.status.add_css_class("navigation-position")
        self.practice_status.remove_css_class("workbench-clock")
        self.practice_status.add_css_class("navigation-counts")
        move(self.status, footer)
        footer.append(expand(box()))
        move(self.practice_status, footer)
        self.workspace.append(footer)
        notes = box(gap=4)
        for widget in (self.editor_notice, self.feedback, self.hint):
            widget.add_css_class("navigation-note")
            move(widget, notes)
        self.nav_hint_prompt = text("F1 · подсказка", "navigation-note", "navigation-hint-prompt")
        notes.append(self.nav_hint_prompt)
        self.workspace.append(notes)

        # The document stays verbatim in GtkTextBuffer. Render the remaining
        # typing text and target caret on a non-interactive transparent layer,
        # anchored to the real buffer coordinates (not an optimistic document).
        self.nav_visual_overlay = Gtk.Fixed()
        self.nav_visual_overlay.set_halign(Gtk.Align.FILL)
        self.nav_visual_overlay.set_valign(Gtk.Align.FILL)
        self.nav_visual_overlay.set_can_target(False)
        self.nav_visual_overlay.set_focusable(False)
        editor_overlay.add_overlay(self.nav_visual_overlay)
        editor_overlay.set_measure_overlay(self.nav_visual_overlay, False)
        def marker(style):
            widget = Gtk.Box()
            widget.add_css_class(style)
            widget.set_can_target(False)
            widget.set_focusable(False)
            self.nav_visual_overlay.put(widget, 0, 0)
            widget.set_visible(False)
            return widget
        self.nav_target_marker = marker("navigation-target-caret")
        self.nav_caret_marker = marker("navigation-real-caret")
        self.nav_destination_marker = marker("navigation-destination-caret")
        for adjustment in (self.scroller.get_hadjustment(), self.scroller.get_vadjustment()):
            self.view_signals.connect(adjustment, "value-changed", self.schedule_navigation_visuals)
            # Gtk adjusts the viewport after resize/scale allocation.
            self.view_signals.connect(adjustment, "notify::page-size", self.schedule_navigation_context)

    def schedule_navigation_context(self, *_):
        if not self.nav_scroll_timer:
            self.nav_scroll_timer = GLib.timeout_add(40, self.refresh_navigation_context)

    def refresh_navigation_context(self):
        self.nav_scroll_timer = 0
        return self.scroll_to_caret()

    def refresh_navigation_layout(self, layout=None, *, read_native=False):
        if not self.navigation_practice:
            return
        if read_native:
            layout = self.host.native_layout()
        previous = self.nav_actual_layout
        if layout in ("EN", "RU"):
            self.nav_actual_layout = layout
            if self.host.layout != layout:
                self.host.layout = layout
                self.host.show_layout()
        target = (self.state or {}).get("navigationTarget") or {}
        wanted = target.get("inputLayout") or target.get("sessionLayout") or self.navigation_layout
        current = self.nav_actual_layout
        mismatch = current is None or current != wanted
        if mismatch:
            self.nav_layout_hint.add_css_class("switch-needed")
            self.nav_layout_hint.set_label(f"{current or '—'} → {wanted}  ·  Смените раскладку")
        else:
            self.nav_layout_hint.remove_css_class("switch-needed")
            self.nav_layout_hint.set_label(f"{wanted}  ·  {'Русская раскладка' if wanted == 'RU' else 'Английская раскладка'}")
        ticket = self.nav_focus_ticket
        if ticket and current in ("EN", "RU") and current != ticket[0] and self.host.window.is_active():
            self.finish_navigation_focus_return(ticket, delayed=False)
        elif previous and current and previous != current and self.nav_switch_seen and not (self.state or {}).get("paused"):
            # A compositor may consume releases while keeping the main window
            # active. Release only observed switching modifiers, never inject
            # typing or change the learning language.
            modifiers = self.pressed & {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper", "LShift", "RShift"}
            stale = modifiers | self.nav_switch_keys
            for key in tuple(modifiers):
                self.key_up(key)
            self.ui_keys.difference_update(self.nav_switch_keys)
            for keycode, key in tuple(self.host.physical_keyboard.down.items()):
                if key in stale:
                    self.host.physical_keyboard.down.pop(keycode, None)
                    getattr(self, "fallback_keycodes", {}).pop(keycode, None)
            self.nav_switch_keys.clear()
        if previous != current:
            self.nav_switch_seen = False

    def layout_switch_trigger(self, key):
        if key in ("LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper", "LShift", "RShift"):
            return False
        modifiers = {k[1:] for k in self.pressed if k in
            {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper", "LShift", "RShift"}}
        bindings = set(self.host.sources.bindings()) | {"Super+Space", "Super+Shift+Space"}
        return any(parts[-1] == key and set(parts[:-1]) == modifiers
                   for chord in bindings if chord for parts in (chord.split("+"),))

    def finish_navigation_focus_return(self, ticket, *, delayed=True):
        if delayed:
            self.nav_focus_timer = 0
        if ticket is not self.nav_focus_ticket:
            return GLib.SOURCE_REMOVE
        if not self.host.window.is_active():
            return GLib.SOURCE_REMOVE
        actual = self.host.native_layout() or self.nav_actual_layout
        # Only a verified language change during a focus-induced pause can
        # resume that same session. Ordinary/manual pauses stay paused.
        if (actual in ("EN", "RU") and ticket[0] in ("EN", "RU") and actual != ticket[0]
                and (self.state or {}).get("session") == ticket[1]
                and (self.state or {}).get("paused")):
            self.nav_focus_ticket = None
            if self.nav_focus_timer:
                GLib.source_remove(self.nav_focus_timer)
                self.nav_focus_timer = 0
            self.refresh_navigation_layout(actual)
            self.resume()
        elif delayed:
            self.nav_focus_ticket = None
            # The OS picker never changes the visible practice surface.
            # A real focus loss is classified here and gets the normal pause.
            self.render(self.state)
        return GLib.SOURCE_REMOVE

    def schedule_navigation_visuals(self, *_):
        if self.navigation_practice and not self.nav_visual_timer:
            self.nav_visual_timer = GLib.timeout_add(25, self.draw_navigation_visuals)

    def draw_navigation_visuals(self):
        self.nav_visual_timer = 0
        for label in self.nav_ghost_labels:
            label.set_visible(False)
        self.nav_target_marker.set_visible(False)
        self.nav_caret_marker.set_visible(False)
        self.nav_destination_marker.set_visible(False)
        state = self.state or {}
        if not self.get_mapped() or state.get("paused") or state.get("finished"):
            return GLib.SOURCE_REMOVE
        target = state.get("navigationTarget") or {}
        document = (state.get("files") or [{}])[state.get("active", 0)].get("text", "")
        def point(offset):
            iterator = self.buffer.get_iter_at_offset(max(0, min(len(document), offset)))
            rect = self.editor.get_iter_location(iterator)
            xx, yy = self.editor.buffer_to_window_coords(Gtk.TextWindowType.WIDGET, rect.x, rect.y)
            ok, position = self.editor.compute_point(self.nav_visual_overlay, Graphene.Point().init(xx, yy))
            return (position.x, position.y, rect.height) if ok else None
        def in_view(x, y):
            return 0 <= x < self.nav_visual_overlay.get_width() and 0 <= y < self.nav_visual_overlay.get_height()
        def show_marker(widget, position, width=2):
            if position and in_view(*position[:2]):
                x, y, line_height = position
                widget.set_size_request(width, max(4, line_height - 4))
                self.nav_visual_overlay.move(widget, max(0, x), y + 2)
                widget.set_visible(True)
        file=(state.get("files") or [{}])[state.get("active", 0)]
        actual_caret = point(file.get("caret", 0))
        kind = target.get("kind")
        if kind == "cursor":
            # Use the exact insertion offset, including a target at line end.
            show_marker(self.nav_target_marker, point(target.get("start", -1)), 4)
        elif kind == "typing":
            remaining = target.get("typingRemaining")
            if remaining is None:
                # Compatibility during integration: do not infer a future
                # navigation goal from the document or any hidden model state.
                match = re.search("«(.*?)»", state.get("task", ""), re.DOTALL)
                remaining = match.group(1) if match else ""
                if target.get("stage") == 0 and remaining.startswith(document):
                    remaining = remaining[len(document):]
            position, left = point(len(document)), point(0)
            if position and left and isinstance(remaining, str) and remaining:
                if file.get("caret", 0) != len(document) or file.get("anchor", 0) != len(document):
                    show_marker(self.nav_destination_marker, position, 3)
                fragments = remaining.split("\n")
                first_x, first_y, line_height = position
                for index, value in enumerate(fragments):
                    if index >= len(self.nav_ghost_labels):
                        label = text("", "navigation-ghost")
                        label.set_use_markup(True)
                        label.set_can_target(False)
                        label.set_xalign(0)
                        self.nav_visual_overlay.put(label, 0, 0)
                        self.nav_ghost_labels.append(label)
                    label = self.nav_ghost_labels[index]
                    if index < len(fragments)-1:
                        value += "↵"
                    if index == 0 and value:
                        lead = "␣" if value[0] == " " else value[0]
                        markup = '<span foreground="#d7f0f3">' + GLib.markup_escape_text(lead) + '</span>' + GLib.markup_escape_text(value[1:])
                    else:
                        markup = GLib.markup_escape_text(value)
                    label.set_markup(markup)
                    x = first_x if index == 0 else left[0]
                    y = first_y + index * line_height
                    self.nav_visual_overlay.move(label, max(0, x), max(0, y))
                    label.set_visible(in_view(x, y) and bool(value))
        # Added after markers so the actual caret stays visible on its own
        # insertion offset. It does not claim to be the OS text cursor.
        show_marker(self.nav_caret_marker, actual_caret)
        return GLib.SOURCE_REMOVE

    @property
    def demo_active(self):
        return bool(getattr(self, "demo", None) and self.demo.active)

    def set_demo_hud_visible(self, visible):
        self.info_overlay.demonstration(visible)

    def show_demo_frame(self, state):
        real = self.state
        saved_best = self.previous_best
        self.demo_state = state
        self.hint.set_visible(False)
        self._rendering_demo = True
        try:
            self.render(state)
        finally:
            self.state = real
            self.previous_best = saved_best
            self._rendering_demo = False

    def restore_demo_frame(self):
        self.demo_state = None
        if self.state:
            self.render(self.state)

    def start(self):
        payload = {"practiceSeconds": 0 if self.lesson_id in ("navigation-text", "navigation-switch") else getattr(self.host, "live_practice_seconds", 600)}
        if getattr(self.host, "live_recall_next", False): payload["recall"] = True
        if self.navigation_practice:
            payload["layout"] = self.navigation_layout
            self.nav_hint_signature = None
            self.nav_hint_revealed = False
            self.nav_focus_ticket = None
        if self.desktop_profile is not None:
            payload.update(id=self.lesson_id, desktopProfile=self.desktop_profile)
        return workspace_request(self, "selection-start", **payload)

    @staticmethod
    def update_chart(picture, values):
        picture.set_samples(values)

    def schedule_responsive_layout(self, *_):
        if self.layout_timer:
            GLib.source_remove(self.layout_timer)
        self.layout_timer = GLib.timeout_add(40, self.apply_responsive_layout)

    def apply_responsive_layout(self):
        self.layout_timer = None
        width, height = self.get_width(), self.get_height()
        if self.navigation_practice:
            self.nav_layout_size = (width, height)
            inset = max(18, (width - 1160) // 2)
            self.workspace.set_margin_start(inset)
            self.workspace.set_margin_end(inset)
            self.workspace.set_margin_top(12)
            self.workspace.set_margin_bottom(12)
            compact = height < 660
            (self.add_css_class if compact else self.remove_css_class)("navigation-compact")
            self.scroller.set_max_content_height(-1)
            # Show nearby lines, not merely the current word. Respect compact
            # windows and reserve room for the practice header and feedback.
            desired = max(174, min(420, height - (300 if compact else 330)))
            self.scroller.set_min_content_height(desired)
            self.scroller.set_max_content_height(desired)
            self.schedule_navigation_visuals()
            self.schedule_navigation_context()
        self.panel.set_spacing(6 if height < 650 else 10)
        # Preserve a usable editor while leaving enough room for several rows.
        self.problems_panel.set_size_request(-1, max(132, min(210, int(height * .30))))
        size = (width >= 1050, width >= 1000 and height >= 650)
        if self.lesson_id == "run-cells":
            compact = height < 650
            self.chart_panel.set_size_request(270 if width < 1050 else 340, -1)
            self.chart_panel.set_spacing(4 if compact else 8)
            self.chart.set_size_request(200 if compact else 250, 80 if compact else 145)
            if compact:
                self.chart_panel.add_css_class("workshop-chart-compact")
            else:
                self.chart_panel.remove_css_class("workshop-chart-compact")
        if self.report_gallery:
            self.panel.set_size_request(min(900, max(0, width - 40)), -1)
        if size != self.layout_size:
            self.layout_size = size
            self.preview.set_visible(False)
            if size[1]:
                self.add_css_class("selection-roomy")
            else:
                self.remove_css_class("selection-roomy")
        self.update_artifact_layout()
        GLib.idle_add(self.update_editor_width)
        GLib.idle_add(self.scroll_to_caret)
        GLib.timeout_add(50, self.scroll_preview_to_target)
        return GLib.SOURCE_REMOVE

    def update_artifact_layout(self):
        if self.navigation_practice:
            self.side_panel.set_visible(False)
            self.terminal.set_visible(False)
            return
        state = self.state or {}
        artifact = state.get("artifact")
        active = not state.get("paused") and not state.get("finished")
        complete = bool(state.get("stageComplete"))
        if self.lesson_id == "run-cells":
            self.side_panel.set_visible(False)
            self.terminal.set_visible(active and complete and not isinstance(state.get("notebook"), dict))
            self.terminal_title.set_label("РЕЗУЛЬТАТ ПРОЕКТА")
            self.artifact_name.set_visible(False)
            self.artifact_art.set_visible(False)
            self.terminal_output.set_label(str(state.get("output", "") or ""))
            return
        # Show actual changing output in a restrained editor footer, without
        # a permanently empty/decorative side panel.
        self.side_panel.set_visible(False)
        parent = self.terminal.get_parent()
        if parent is not self.editor_stack:
            if parent: parent.remove(self.terminal)
            self.editor_stack.insert_child_after(self.terminal, self.editor_row)
        if artifact:
            self.artifact_art.update(artifact)
        detail = str((artifact or {}).get("detail") or "")
        output = str(state.get("output") or "") if complete else detail
        show = active and bool(output) and (complete or int((artifact or {}).get("step") or 0) > 0) and not isinstance(state.get("problems"), dict)
        self.terminal.set_visible(show)
        self.terminal_title.set_label("РЕЗУЛЬТАТ")
        self.artifact_name.set_visible(False)
        self.artifact_art.set_visible(False)
        self.terminal_output.set_label(output)

    def on_map(self, *_):
        root = self.get_root()
        self.surface = root.get_surface() if root else None
        if self.surface:
            self.surface_handlers = [self.surface.connect("notify::width", self.schedule_responsive_layout),
                                     self.surface.connect("notify::height", self.schedule_responsive_layout)]
        self.schedule_responsive_layout()
        self.practice_poller.start()
        if self.navigation_practice:
            self.refresh_navigation_layout(read_native=True)
            self.schedule_navigation_visuals()
        GLib.idle_add(self.focus_editor)

    def on_unmap(self, *_):
        self.practice_poller.stop()
        clear_practice_notice(self)
        self.demo.stop(notify=False)
        for key in ("nav_focus_timer", "nav_visual_timer", "nav_scroll_timer"):
            timer = getattr(self, key, 0)
            if timer:
                GLib.source_remove(timer)
                setattr(self, key, 0)
        self.nav_focus_ticket = None
        if self.layout_timer:
            GLib.source_remove(self.layout_timer)
            self.layout_timer = None
        if self.surface:
            for handler in self.surface_handlers:
                self.surface.disconnect(handler)
        self.surface_handlers = []
        self.surface = None

    def input_widget(self):
        if self.notebook_surface and isinstance((self.state or {}).get("notebook"), dict):
            return self.notebook_surface
        return self.editor

    def focus_editor(self):
        if self.get_mapped() and self.state and not self.state.get("paused") and not self.state.get("finished"):
            self.input_widget().grab_focus()
            if self.input_widget() is self.editor:
                self.scroll_to_caret()
        return GLib.SOURCE_REMOVE

    def notebook_pointer(self, action, cell=-1, offset=-1, *, anchor=None, cell_id=""):
        if not self.state or self.state.get("paused") or self.state.get("finished") or self.demo_active:
            return
        payload = {"session": self.state.get("session", ""), "source": "notebook", "action": action}
        if cell >= 0:
            if not cell_id:
                return  # Concrete cell actions require a stable engine identity.
            payload.update(cell=cell, cellId=cell_id)
        if offset >= 0: payload["offset"] = offset
        if anchor is not None: payload["anchor"] = anchor
        self.send("selection-pointer", **payload)

    def return_page(self):
        if self.lesson_id in ("navigation-text", "navigation-switch"):
            return "plan" if getattr(self.host, "plan_pin", None) else "typing"
        return "selection-catalog"

    def send(self, operation, **payload):
        state = workspace_request(self, operation, **payload)
        if state:
            if (self.navigation_practice and operation == "selection-pause" and self.nav_focus_ticket
                    and not self.host.window.is_active()):
                # Pause the engine clock/repeats, not the visible workspace,
                # while the system layout picker temporarily owns focus.
                self.state = state
                return state
            # Release events and modifiers often change only the internal
            # keyboard state or clock. Neither needs a GTK reconstruction.
            if operation in ("selection-key", "selection-state") and same_except_clock(self.state, state):
                self.state = state
                self.update_practice_status(state)
            else:
                self.render(state)
        elif self.host.engine.disconnected:
            # Never replay a key or a save after a transport failure.
            self.host.navigate(self.return_page(), manual=False)
        return state

    def release_view(self):
        self.view_signals.close()
        if self.notebook_surface is not None:
            self.notebook_surface.clear_commands()
            self.notebook_demo_surface.clear_commands()

    def leave(self):
        if not getattr(self, "_live_discarded", False):
            if workspace_request(self, "selection-leave") is not True:
                return False
        self._workspace_closed = True
        self.practice_poller.stop()
        clear_practice_notice(self)
        self.demo.stop(notify=False, restore=False)
        self.pressed.clear()
        self.ui_keys.clear()
        return True

    def focus(self, active):
        if self.navigation_practice and active:
            ticket = self.nav_focus_ticket
            if ticket:
                self.finish_navigation_focus_return(ticket, delayed=False)
                if self.nav_focus_ticket is ticket:
                    if self.nav_focus_timer: GLib.source_remove(self.nav_focus_timer)
                    self.nav_focus_timer = GLib.timeout_add(1000, self.finish_navigation_focus_return, ticket)
            self.refresh_navigation_layout(read_native=True)
        if not active:
            if self.navigation_practice and self.state and not self.state.get("paused") and not self.state.get("finished"):
                self.nav_focus_ticket = (self.nav_actual_layout or self.host.native_layout(), self.state.get("session"))
            self.demo.stop(notify=False)
            # Releases may go to another application. Forget them at the focus
            # boundary so the next deliberate press cannot remain stuck.
            self.pressed.clear()
            self.ui_keys.clear()
            if self.navigation_practice:
                self.nav_switch_keys.clear()
            self.leave_on_release = False
            if self.state and not self.state.get("paused") and not self.state.get("finished"):
                self.send("selection-pause")

    def pause(self):
        self.demo.stop(notify=False)
        if self.state and not self.state.get("finished") and not self.state.get("paused"):
            self.send("selection-pause")

    def resume(self):
        self.nav_focus_ticket = None
        if self.nav_focus_timer:
            GLib.source_remove(self.nav_focus_timer)
            self.nav_focus_timer = 0
        self.nav_switch_seen = False
        self.nav_switch_keys.clear()
        self.send("selection-resume")
        self.input_widget().grab_focus()

    def restart(self):
        if self.host.live_save_blocked():
            self.host.confirm_live_discard(self.restart)
            return
        self._live_discarded = False
        self.demo.stop(notify=True, restore=False)
        state = self.start()
        if state:
            self.render(state)
        self.input_widget().grab_focus()

    def key_down(self, key, keyval=None):
        if not self.state:
            return True
        if self.navigation_practice:
            if key == "Esc" and self.nav_focus_ticket:
                # Escape from an OS layout picker is not a catalog command.
                self.ui_keys.add(key)
                return True
            if not self.state.get("paused") and not self.state.get("finished"):
                if key == "F1":
                    if key not in self.ui_keys and self.state.get("hint") and not (self.state.get("navigation") or {}).get("exam"):
                        self.nav_hint_revealed = not self.nav_hint_revealed
                        self.render(self.state)
                    self.ui_keys.add(key)
                    return True
                if self.layout_switch_trigger(key):
                    self.nav_switch_seen = True
                    self.nav_switch_keys.add(key)
                    self.ui_keys.add(key)
                    return True
        if key == "F7":
            if self.lesson_id in ("navigation-text", "navigation-switch"):
                return True
            if key not in self.ui_keys:
                self.ui_keys.add(key)
                self.demo.toggle()
            return True
        if self.demo.active:
            self.demo.stop(notify=True)
        else:
            self.demo.dismiss_notice()
        if key in self.ui_keys:
            return True
        if self.state.get("paused") or self.state.get("finished"):
            repeat = key in self.pressed
            if key:
                self.pressed.add(key)
            if (self.state.get("finished") and (self.state.get("practice") or {}).get("done")
                    and key == "Tab" and not repeat):
                cycle_practice_focus(self.practice_result_controls, self.get_root(),
                                     bool(self.pressed & {"LShift", "RShift"}))
                return True
            if self.navigation_practice and self.nav_pause_controls and key in ("Tab", "Left", "Right", "Up", "Down") and not repeat:
                cycle_practice_focus({str(i): control for i,control in enumerate(self.nav_pause_controls)}, self.get_root(),
                                     key in ("Left", "Up") or bool(self.pressed & {"LShift", "RShift"}))
                return True
            if key in ("Enter", "NumEnter") or self.navigation_practice and key == "Space":
                # Holding the last key in a project must not activate a newly
                # focused button. Respect tab navigation on both overlays.
                if repeat:
                    return True
                focused = self.get_root().get_focus() if self.get_root() else None
                if isinstance(focused, Gtk.Expander):
                    focused.set_expanded(not focused.get_expanded())
                    return True
                if isinstance(focused, Gtk.Button) or focused and focused.is_ancestor(self.panel):
                    return False
                # A focus-in event can arrive before GTK restores the default
                # button after switching back from another application.
                if self.state.get("paused"):
                    self.resume()
                elif self.host.live_save_blocked():
                    self.send("selection-result")
                elif (self.state.get("practice") or {}).get("done") and (self.state.get("practice") or {}).get("canExtend"):
                    self.extend_practice()
                else:
                    self.restart()
                return True
            if key == "Esc":
                if not repeat:
                    self.leave_on_release = True
                return True
            return False
        focused = self.get_root().get_focus() if self.get_root() else None
        modifiers = self.pressed & {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper", "LShift", "RShift"}
        if self.navigation_practice and key == "Tab" and not modifiers - {"LShift", "RShift"}:
            if key not in self.ui_keys:
                self.ui_keys.add(key)
                controls = (self.input_widget(), self.pause_button, self.nav_exit)
                i = controls.index(focused) if focused in controls else 0
                controls[(i + (-1 if modifiers else 1)) % len(controls)].grab_focus()
            return True
        if (key == "Tab" and not modifiers - {"LShift", "RShift"}
                and self.state.get("picker") is None and not self.state.get("switcher")
                and not ((self.state.get("notebook") or {}).get("editing"))
                and focused in (self.input_widget(), self.pause_button)):
            if key not in self.ui_keys:
                self.ui_keys.add(key)
                (self.pause_button if focused == self.input_widget() else self.input_widget()).grab_focus()
            return True
        navigation_controls = (self.pause_button, self.nav_exit) if self.navigation_practice else (self.pause_button,)
        if (focused in navigation_controls and key in ("Enter", "NumEnter", "Space") and not modifiers
                and self.state.get("picker") is None and not self.state.get("switcher")):
            self.ui_keys.add(key)
            return False
        # Any exercise action returns keyboard control to the editor. Modifier
        # presses alone must leave the pause button focused until the action.
        if (focused in navigation_controls and key and key not in
                {"LCtrl", "RCtrl", "LAlt", "RAlt", "LSuper", "RSuper", "LShift", "RShift"}):
            self.input_widget().grab_focus()
        notebook = self.state.get("notebook") or {}
        if self.notebook_surface and notebook and not modifiers - {"LShift", "RShift"}:
            shift = bool(modifiers & {"LShift", "RShift"})
            if self.notebook_surface.notebook_viewport_key(key, shift):
                self.ui_keys.add(key)
                return True
        repeat = key in self.pressed
        if key == "Esc":
            self.pressed.add(key)
            if self.state.get("picker") is not None or self.state.get("switcher") or self.state.get("consumesEscape"):
                self.send("selection-key", key=key, pressed=True, repeat=repeat)
            elif not repeat:
                self.pause()
            return True
        if key:
            self.pressed.add(key)
            # Only these two fields accept text. Ctrl shortcuts still use the
            # physical position even when the desktop has switched languages.
            if keyval is not None and (self.state.get("picker") is not None or
                                       self.state.get("lessonId") in ("diagnostics", "navigation-text", "navigation-switch") or
                                       isinstance(self.state.get("notebook"), dict)):
                code = Gdk.keyval_to_unicode(keyval)
                self.send("selection-key", key=key, pressed=True, repeat=repeat,
                          character=chr(code) if code else "")
            else:
                self.send("selection-key", key=key, pressed=True, repeat=repeat)
        return True

    def key_up(self, key):
        if key in self.ui_keys:
            self.ui_keys.discard(key)
            return
        if key in self.pressed:
            self.pressed.discard(key)
            if self.demo.active:
                self.demo.released_keys.append(key)
                return
            # Changing focus on key-down can lose the release and make the
            # next deliberate Escape look like an auto-repeat in the catalog.
            if key == "Esc" and self.leave_on_release:
                self.leave_on_release = False
                self.host.navigate(self.return_page())
                return
            if self.state and not self.state.get("paused") and not self.state.get("finished"):
                self.send("selection-key", key=key, pressed=False, repeat=False)

    def highlight(self, source):
        lines = source.splitlines(keepends=True)
        offsets = [0]
        for line in lines:
            offsets.append(offsets[-1] + len(line))
        try:
            tokens = tokenize.generate_tokens(io.StringIO(source).readline)
            for token in tokens:
                kind = ("keyword" if token.type == tokenize.NAME and keyword.iskeyword(token.string) else
                        "string" if token.type == tokenize.STRING else
                        "comment" if token.type == tokenize.COMMENT else
                        "number" if token.type == tokenize.NUMBER else None)
                if kind and token.start[0] <= len(offsets) and token.end[0] <= len(offsets):
                    start = offsets[token.start[0]-1] + token.start[1]
                    end = offsets[token.end[0]-1] + token.end[1]
                    self.buffer.apply_tag_by_name(kind, self.buffer.get_iter_at_offset(start), self.buffer.get_iter_at_offset(end))
        except (tokenize.TokenError, IndentationError):
            pass

    def update_practice_status(self, state):
        nav = state.get("navigation")
        if nav is not None:
            caption = (f'Задание {state["solved"] + 1}/{state["total"]} · '
                       f'Движений: {nav["actions"]} · Ошибок: {state["errors"]}' +
                       (' · Экзамен без подсказок' if nav["exam"] else ''))
            visible = not state.get("paused") and not state.get("finished")
        else:
            caption = editor_caption(state)
            visible = bool(caption) and not state.get("finished")
        if self.navigation_practice and nav is not None:
            caption = f'Движений: {nav["actions"]}  ·  Ошибок: {state["errors"]}'
            if nav.get("exam"): caption += "  ·  Экзамен без подсказок"
            self.nav_timer.set_label(self.host.clock_text(state.get("seconds", 0)))
            self.nav_progress.set_fraction(min(1.0, state.get("solved", 0) / max(1, state.get("total", 20))))
        self.practice_status.set_label(caption)
        self.practice_status.set_visible(visible)

    def render(self, state):
        if not state:
            return
        old_state = self.state
        if old_state and old_state.get("finished") and not state.get("finished"):
            old_report = old_state.get("report") or {}
            if old_report.get("saved") and old_report.get("best"):
                self.previous_best = old_report["best"]
        self.state = state
        if not getattr(self, "_rendering_demo", False):
            note_practice_episode(self, old_state, state)
            self.update_practice_status(state)
            if old_state and old_state.get("session") != state.get("session"):
                self.editor_signature = self.tab_signature = self.switcher_signature = self.preview_signature = None
                for scroller in (self.scroller, self.preview_scroll):
                    scroller.get_vadjustment().set_value(0); scroller.get_hadjustment().set_value(0)
        finished, paused = state.get("finished"), state.get("paused")
        complete = state.get("stageComplete", False)
        if not getattr(self, "_rendering_demo", False):
            task = str(state.get("task") or "")
            focus = str((state.get("cue") or {}).get("focus") or "")
            task = instruction_with_focus(task, focus)
            self.task.set_label(task)
            mixed = self.navigation_practice
            if mixed:
                target = state.get("navigationTarget") or {}
                stage, kind = target.get("stage", 0), target.get("kind")
                phase = ("ПЕЧАТЬ" if stage == 0 else "ПРОДОЛЖЕНИЕ") if kind == "typing" else {
                    "cursor": "НАВИГАЦИЯ", "selection": "ВЫДЕЛЕНИЕ", "text": "ПРАВКА"}.get(kind, "НАВИГАЦИЯ")
                mark = {"typing": "Aa", "cursor": "┃", "selection": "▰", "text": "↔"}.get(kind, "")
                self.mixed_phase.set_label(f'{phase}  {mark} · {min(state.get("solved", 0)+1, state.get("total",20))}/{state.get("total",20)}')
                replacement = target.get("replacementText")
                signature = state.get("session"), state.get("solved"), stage
                file = (state.get("files") or [{}])[state.get("active", 0)]
                document = file.get("text", "")
                start, end = target.get("start", -1), target.get("end", -1)
                if signature != self.nav_hint_signature:
                    self.nav_edit_before = document[start:end] if 0 <= start <= end <= len(document) else ""
                where = f" · Строка {document.count(chr(10), 0, start) + 1}" if start >= 0 else ""
                awaiting_end = (kind == "typing" and
                                (file.get("caret", 0) != len(document) or file.get("anchor", 0) != len(document)))
                if kind == "text":
                    if replacement is None:
                        # Old-engine fallback while integrating the new protocol.
                        self.mixed_instruction.set_label(str(state.get("task") or ""))
                    else:
                        original = target.get("targetText") or self.nav_edit_before
                        self.mixed_instruction.set_label(f'{original or "∅"} → {replacement or "∅"}{where}   ·   Enter — проверить')
                elif awaiting_end:
                    # An earlier edit can leave the learner several rows
                    # away from the append point. Indicate the destination
                    # without moving the caret or obscuring the real text.
                    self.mixed_instruction.set_label(f"↓ Конец текста · Строка {document.count(chr(10)) + 1}")
                else:
                    self.mixed_instruction.set_label(("┃  " + (state.get("task") or "Целевая позиция") + where) if kind == "cursor" else
                                                     ("▰  Целевой фрагмент" + where) if kind == "selection" else "")
                self.mixed_instruction.set_visible(kind != "typing" or awaiting_end)
                self.nav_crumb.set_label(f'{state.get("scriptTitle","")}  ·  {state.get("scriptNumber",1)}/{state.get("scriptCount",5)}' +
                                         ("  ·  Экзамен" if target.get("exam") else ""))
                if signature != self.nav_hint_signature:
                    self.nav_hint_signature = signature
                    self.nav_hint_revealed = False
                    if self.lesson_id == "navigation-switch":
                        GLib.idle_add(self.update_editor_width)
                self.refresh_navigation_layout()
                self.schedule_navigation_visuals()
            self.mixed_goal.set_visible(mixed and not paused and not finished)
            if state.get("wrong"):
                self.task.add_css_class("selection-wrong")
            else:
                self.task.remove_css_class("selection-wrong")
            self.terminal_output.set_label(str(state.get("output", "") or ""))
            correction = state.get("feedback", "") if state.get("wrong") else ""
            self.feedback.set_label(correction or "")
            self.feedback.add_css_class("wrong")
            show_correction = bool(correction) and not paused and not finished
            self.feedback.set_visible(show_correction)
            hint = display_shortcut(state.get("hint", ""))
            self.hint.set_label(hint)
            self.hint.set_visible(bool(hint) and not complete and not finished and not paused and
                                  (not mixed or self.nav_hint_revealed))
            if mixed:
                self.nav_hint_prompt.set_visible(bool(hint) and not complete and not finished and not paused and not self.nav_hint_revealed)
            self.workspace.set_visible(not paused and not finished)
            self.info_overlay.set_visible(not finished and not mixed)
            if finished:
                self.add_css_class("editor-completed")
            else:
                self.remove_css_class("editor-completed")
            self.task.set_visible(not paused and not finished and not mixed)
        # Update before the content/selection cache. Ctrl+C can have feedback
        # without moving the caret, changing the document or scoring a step.
        notice = "" if getattr(self, "_rendering_demo", False) else state.get("editorNotice", "")
        self.editor_notice.set_label(notice)
        self.editor_notice.set_visible(bool(notice))
        self.editor_notice.set_tooltip_text(notice or None)
        self.panel_scroll.set_visible(bool(paused or finished))
        panel_signature = ("paused" if paused else "finished" if finished else "active", repr(state.get("report")), str(state.get("saveError") or ""), repr(state.get("practice")) if finished else bool(state.get("practice")), state.get("session") if finished else None)
        if panel_signature != self.panel_signature:
            self.panel_signature = panel_signature
            clear(self.panel)
            self.report_gallery = self.report_list = self.report_preview = None
            self.report_project_buttons = []
            self.nav_pause_controls = []
            if paused and self.navigation_practice:
                self.panel.remove_css_class("workshop-results")
                self.panel.remove_css_class("reference-modal-panel")
                self.panel.set_halign(Gtk.Align.CENTER)
                self.panel.set_valign(Gtk.Align.CENTER)
                self.panel.set_size_request(-1, -1)
                resume = self.view_signals.button("Продолжить", self.resume, "reference-primary")
                restart = self.view_signals.button("Начать сначала", self.restart)
                catalog = self.view_signals.button("В каталог", lambda: self.host.navigate(self.return_page()))
                self.nav_pause_controls = [resume, restart, catalog]
                exam = (state.get("navigation") or {}).get("exam")
                self.panel.append(pause_panel(resume, "в каталог", restart, catalog,
                    hint_text=("Экзамен без подсказок\n" if exam else "") +
                              "Стрелки — выбор  ·  Enter или пробел — нажать\nEsc — в каталог"))
                resume.grab_focus()
            elif paused:
                self.panel.remove_css_class("workshop-results")
                self.panel.set_halign(Gtk.Align.FILL)
                self.panel.set_valign(Gtk.Align.START)
                self.panel.set_size_request(-1, -1)
                resume = self.view_signals.button("Продолжить", self.resume, "reference-primary")
                actions = add(row(8), resume)
                if state.get("practice"):
                    actions.append(self.view_signals.button("Завершить", lambda: self.send("selection-finish"), "workshop-repeat"))
                add(actions, self.view_signals.button("Начать сначала", self.restart))
                if self.lesson_id in ("navigation-text", "navigation-switch"):
                    help_text = ("Экзамен без подсказок" if (state.get("navigation") or {}).get("exam") else
                                 "Навигация и редактирование текста · F1 — подсказка, если доступна")
                else:
                    actions.append(self.view_signals.button("Архив · 1987", self.host.open_aircheck, "reference-quiet"))
                    help_text = "F1 — подсказка  ·  F7 — показать приём после продолжения"
                actions.append(self.view_signals.button("В каталог", lambda: self.host.navigate(self.return_page())))
                add(self.panel, text("Пауза", "selection-panel-title"), text(help_text, "selection-muted", wrap=True), actions)
                # Pick the default immediately, before the next physical key.
                # A late idle handler can steal focus from the user's Tab.
                resume.grab_focus()
            elif finished and self.navigation_practice:
                self.panel.remove_css_class("workshop-results")
                self.panel.add_css_class("reference-modal-panel")
                self.panel.set_halign(Gtk.Align.CENTER)
                self.panel.set_valign(Gtk.Align.CENTER)
                self.panel.set_size_request(-1, -1)
                self.render_navigation_report(state.get("report") or {}, state)
            elif finished:
                self.panel.add_css_class("workshop-results")
                self.panel.set_halign(Gtk.Align.CENTER)
                self.panel.set_valign(Gtk.Align.CENTER if (state.get("practice") or {}).get("done") else Gtk.Align.START)
                self.panel.set_size_request(min(900, max(0, self.get_width() - 40)), -1)
                if (state.get("practice") or {}).get("done"):
                    self.render_practice_report(state["practice"])
                else:
                    self.render_report(state.get("report") or {}, state)
        if paused or finished:
            if finished and self.navigation_practice:
                # The result replaces (and hides) the editor immediately.
                # Retain the final accepted document/caret nevertheless.
                # Do not call the editor rendering path: that would grab
                # focus away from the newly presented result controls.
                files = state.get("files") or []
                active = state.get("active", 0)
                if 0 <= active < len(files):
                    file = files[active]
                    source = file.get("text", "")
                    actual = self.buffer.get_text(self.buffer.get_start_iter(), self.buffer.get_end_iter(), True)
                    if source != actual:
                        self.buffer.set_text(source)
                    self.buffer.place_cursor(self.buffer.get_iter_at_offset(max(0, min(len(source), file.get("caret", 0)))))
            return
        self.render_problems(state)
        picker = state.get("picker")
        clear(self.picker)
        self.picker.set_visible(picker is not None)
        if picker is not None:
            self.picker.append(text("⌕  " + (picker.get("query") or "Поиск файла"), "workshop-picker-query"))
            items = picker.get("items") or []
            if not items:
                self.picker.append(text("Нет совпадений", "selection-switcher-row"))
            for index, item in enumerate(items):
                entry = text("◈   " + item, "selection-switcher-row")
                if index == picker.get("selected"):
                    entry.add_css_class("active")
                self.picker.append(entry)
        samples = state.get("chart") or []
        self.chart.set_visible(bool(samples))
        self.chart_panel.set_visible(self.lesson_id == "run-cells" and bool(samples))
        if samples:
            self.update_chart(self.chart, samples)
            self.chart_title.set_label("Результат запуска")
            objective = state.get("objective", "")
            unit = objective.rsplit(" · ", 1)[-1] if " · " in objective else "Значения"
            self.chart_subtitle.set_label(f"{unit}  ·  {len(samples)} из 10 точек")
            self.chart_legend.set_visible(True)
            self.chart_legend_second.set_label("●  СЕРИЯ 2" if len(samples) > 5 else "·  СЕРИЯ 2 ОЖИДАЕТСЯ")
            if len(samples) > 5:
                self.chart_legend_second.remove_css_class("pending")
            else:
                self.chart_legend_second.add_css_class("pending")
        else:
            self.chart_title.set_label("Здесь появится график")
            self.chart_subtitle.set_label("Запустите первую ячейку, чтобы добавить данные")
            self.chart_legend.set_visible(False)
        self.preview.set_visible(False)
        self.update_artifact_layout()
        files = state.get("files") or []
        active = state.get("active", 0)
        if not (0 <= active < len(files)):
            return
        names = tuple(item.get("name", "") for item in files)
        tab_signature = (names, active)
        if tab_signature != self.tab_signature:
            self.tab_signature = tab_signature
            clear(self.tabs)
            clear(self.explorer_files)
            display_names = short_tab_names(names)
            for i, filename in enumerate(names):
                file_label = text("  ◇  " + display_names[i], "selection-vscode-file")
                file_label.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
                file_label.set_tooltip_text(filename)
                bind_name(file_label, filename)
                if i == active: file_label.add_css_class("active")
                self.explorer_files.append(file_label)
            self.window_title.set_label(("Редактор" if self.lesson_id in ("navigation-text", "navigation-switch") else "VS Code") + "  ·  " + names[active])
            equal_tabs = len(names) >= 4
            self.tabs.set_homogeneous(equal_tabs)
            for index, name in enumerate(names):
                prefix = f"{index + 1}  ·  " if self.lesson_id == "run-cells" else "◈  "
                tab = text("  " + prefix + display_names[index] + "   ", "selection-tab")
                tab.set_tooltip_text(name)
                bind_name(tab, name)
                if self.lesson_id == "run-cells" and isinstance(state.get("notebook"), dict):
                    tab.set_cursor_from_name("pointer")
                    click = Gtk.GestureClick()
                    click.set_button(Gdk.BUTTON_PRIMARY)
                    self.view_signals.connect(click, "pressed", lambda _g, _n, _x, _y, i=index, cell_id=name:
                                  self.notebook_pointer("tab", i, cell_id=cell_id))
                    tab.add_controller(click)
                if equal_tabs:
                    tab.set_hexpand(True)
                    tab.set_width_chars(1)
                    tab.set_ellipsize(Pango.EllipsizeMode.END)
                if index == active:
                    tab.add_css_class("active")
                self.tabs.append(tab)
        switcher = state.get("switcher")
        switcher_signature = (names, repr(switcher))
        if switcher_signature != self.switcher_signature:
            self.switcher_signature = switcher_signature
            clear(self.switcher)
            self.switcher.set_visible(bool(switcher))
            if switcher:
                self.switcher.append(text("ОТКРЫТЫЕ РЕДАКТОРЫ", "selection-switcher-title"))
                for index in switcher.get("order", []):
                    if 0 <= index < len(files):
                        entry = text("◈   " + names[index], "selection-switcher-row")
                        if index == switcher.get("selected"):
                            entry.add_css_class("active")
                        self.switcher.append(entry)
        if self.lesson_id == "selection-tabs" and len(files) > 1:
            other = files[1 if active == 0 else 0]
            other_text = other.get("text", "")
            other_start, other_end = other.get("focusStart", -1), other.get("focusEnd", -1)
            preview_signature = (other.get("name", ""), other_text, other_start, other_end)
            if preview_signature != self.preview_signature:
                self.preview_signature = preview_signature
                self.preview_title.set_label("ОБЗОР  ·  " + other.get("name", ""))
                self.preview_buffer.set_text(other_text.replace("░░░░░", "[···]"))
                if (isinstance(other_start, int) and isinstance(other_end, int)
                        and 0 <= other_start < other_end <= len(other_text)):
                    target_iter = self.preview_buffer.get_iter_at_offset(other_start)
                    self.preview_buffer.apply_tag_by_name("target", target_iter,
                                                          self.preview_buffer.get_iter_at_offset(other_end))
                    self.preview_buffer.place_cursor(target_iter)
                    GLib.timeout_add(50, self.scroll_preview_to_target)
        file = files[active]
        nb = state.get("notebook")
        if self.lesson_id == "run-cells" and isinstance(nb, dict) and nb.get("cells"):
            surface = self.notebook_demo_surface if self._rendering_demo else self.notebook_surface
            surface.set_lesson_state(state)
            self.editor_content.set_visible_child_name("notebook-demo" if self._rendering_demo else "notebook")
            self.path.set_label("  ПРОЕКТ  ›  " + file.get("name", ""))
            self.status.set_label("  Блокнот  ·  Jupyter    UTF-8  ")
            if not self._rendering_demo and self.host.window.is_active() and not self.pause_button.has_focus():
                self.notebook_surface.grab_focus()
            return
        self.editor_content.set_visible_child_name("code")
        source = file.get("text", "")
        self.path.set_label("  ПРОЕКТ  ›  " + file.get("name", ""))
        end = len(source)
        caret = max(0, min(end, file.get("caret", 0)))
        anchor = max(0, min(end, file.get("anchor", caret)))
        focus_start = file.get("focusStart", -1)
        focus_end = file.get("focusEnd", -1)
        problems = state.get("problems") or {}
        panel_selection = (problems.get("focus"), problems.get("selected"))
        editor_signature = (active, source, caret, anchor, focus_start, focus_end, complete, panel_selection)
        if editor_signature == self.editor_signature:
            return
        previous = self.editor_signature
        self.editor_signature = editor_signature
        if self.lesson_id == "navigation-switch":
            # A continuous plain-text document should retain GTK's viewport.
            # Splice only the changed range rather than resetting all marks
            # and rebuilding the buffer on every typed character.
            for tag in ("exercise-selection", "exercise-focus", "navigation-target", "problem-marker", "problem-context"):
                self.buffer.remove_tag_by_name(tag, self.buffer.get_start_iter(), self.buffer.get_end_iter())
            old = self.buffer.get_text(self.buffer.get_start_iter(), self.buffer.get_end_iter(), True)
            if old != source:
                first = 0
                while first < min(len(old), end) and old[first] == source[first]:
                    first += 1
                last = 0
                while last < min(len(old)-first, end-first) and old[len(old)-1-last] == source[end-1-last]:
                    last += 1
                if first < len(old)-last:
                    self.buffer.delete(self.buffer.get_iter_at_offset(first), self.buffer.get_iter_at_offset(len(old)-last))
                if first < end-last:
                    self.buffer.insert(self.buffer.get_iter_at_offset(first), source[first:end-last])
                GLib.idle_add(self.update_editor_width)
        elif previous is None or previous[:2] != editor_signature[:2]:
            display_source = source.replace("░░░░░", "[···]") if self.lesson_id == "selection-tabs" else source
            self.buffer.set_text(display_source)
            self.highlight(source)
            GLib.idle_add(self.update_editor_width)
        else:
            self.buffer.remove_tag_by_name("exercise-selection", self.buffer.get_start_iter(), self.buffer.get_end_iter())
            self.buffer.remove_tag_by_name("exercise-focus", self.buffer.get_start_iter(), self.buffer.get_end_iter())
            self.buffer.remove_tag_by_name("navigation-target", self.buffer.get_start_iter(), self.buffer.get_end_iter())
            self.buffer.remove_tag_by_name("problem-marker", self.buffer.get_start_iter(), self.buffer.get_end_iter())
            self.buffer.remove_tag_by_name("problem-context", self.buffer.get_start_iter(), self.buffer.get_end_iter())
        if isinstance(focus_start, int) and isinstance(focus_end, int) and 0 <= focus_start < focus_end <= end:
            tag = "navigation-target" if self.lesson_id in ("navigation-text", "navigation-switch") else "exercise-focus"
            self.buffer.apply_tag_by_name(tag, self.buffer.get_iter_at_offset(focus_start),
                                          self.buffer.get_iter_at_offset(focus_end))
        # Paint the engine selection ourselves: GtkTextBuffer's selection would
        # publish it to the desktop primary clipboard on some platforms.
        self.buffer.place_cursor(self.buffer.get_iter_at_offset(caret))
        if anchor != caret:
            self.buffer.apply_tag_by_name("exercise-selection", self.buffer.get_iter_at_offset(min(anchor, caret)),
                                          self.buffer.get_iter_at_offset(max(anchor, caret)))
        line = source.count("\n", 0, caret) + 1
        col = caret - source.rfind("\n", 0, caret)
        panel_row = self.mark_problem_context(problems, source, active)
        if panel_row:
            line, col = panel_row.get("line", line), panel_row.get("column", col)
        self.lines.set_markup("\n".join(f'<span foreground="#e6e6e6">{i}</span>' if i == line else str(i)
                                        for i in range(1, source.count("\n") + 2)))
        target = "Готово" if complete else "Редактор"
        name = file.get("name", "")
        language = "Markdown" if name.endswith(".md") else "Jupyter" if name.endswith(".ipynb") else "JSON" if name.endswith(".json") else "Текст" if name.endswith(".txt") else "Python"
        if self.navigation_practice:
            self.status.set_label(f"Строка {line}  ·  Позиция {col}")
            self.schedule_navigation_visuals()
        else:
            self.status.set_label(f"{target}  ·  {language}    UTF-8    Ln {line}, Col {col}")
        GLib.idle_add(self.scroll_to_caret)
        if not getattr(self, "_rendering_demo", False) and self.host.window.is_active() and not self.pause_button.has_focus() and not (
                self.navigation_practice and self.nav_exit.has_focus()):
            self.editor.grab_focus()

    def mark_problem_context(self, problems, source, active):
        """Underline known insertion positions and show the selected line, not a fake caret."""
        lines = source.splitlines(keepends=True)
        starts = []
        offset = 0
        for value in lines:
            starts.append(offset)
            offset += len(value)
        selected = None
        for item in problems.get("rows") or []:
            if not isinstance(item, dict) or item.get("kind") != "problem" or item.get("fileIndex") != active:
                continue
            number, column = item.get("line"), item.get("column")
            if not isinstance(number, int) or not isinstance(column, int) or not 1 <= number <= len(lines):
                continue
            content = lines[number - 1].rstrip("\r\n")
            start = starts[number - 1]
            # Protocol columns are UTF-16 units; GTK offsets are Unicode characters.
            units, position = 0, 0
            for character in content:
                if units >= column - 1:
                    break
                units += len(character.encode("utf-16-le")) // 2
                position += 1
            if content:
                mark = min(position, len(content) - 1)
                self.buffer.apply_tag_by_name("problem-marker", self.buffer.get_iter_at_offset(start + mark),
                                              self.buffer.get_iter_at_offset(start + mark + 1))
            if problems.get("focus") == "problems" and problems.get("selected") == item.get("id"):
                selected = item
                if content:
                    self.buffer.apply_tag_by_name("problem-context", self.buffer.get_iter_at_offset(start),
                                                  self.buffer.get_iter_at_offset(start + len(content)))
        return selected

    def render_problems(self, state):
        problems = state.get("problems")
        valid = isinstance(problems, dict)
        if self.problems_theme != valid:
            self.problems_theme = valid
            colors = {name: CODE_SYNTAX[name] for name in ("keyword", "string", "comment", "number")}
            for name, color in colors.items():
                self.buffer.get_tag_table().lookup(name).set_property("foreground", color)
        if valid:
            self.add_css_class("problems-mode")
        else:
            self.remove_css_class("problems-mode")
        opened = valid and bool(problems.get("open"))
        self.problems_panel.set_visible(opened)
        panel_focus = opened and problems.get("focus") == "problems"
        self.editor.set_cursor_visible(not self.navigation_practice and not panel_focus)
        if not opened:
            self.problems_signature = None
            return
        rows = problems.get("rows") or []
        selected = problems.get("selected")
        errors = max(0, int(problems.get("errors") or 0))
        self.problems_count.set_label(str(errors))
        signature = (repr(rows), selected, panel_focus, errors)
        if signature == self.problems_signature:
            return
        self.problems_signature = signature
        clear(self.problems_rows)
        self.problems_selected = None
        if not rows:
            self.problems_rows.append(text("Проблем не найдено", "selection-problems-empty"))
        for entry in rows:
            if not isinstance(entry, dict):
                continue
            ident = entry.get("id")
            selected_row = ident is not None and ident == selected
            if entry.get("kind") == "file":
                arrow = "▾" if entry.get("expanded") else "▸"
                name = text(str(entry.get("file") or ""), "selection-problems-file-name")
                name.set_ellipsize(Pango.EllipsizeMode.MIDDLE)
                name.set_width_chars(1)
                item = add(row(5, "selection-problems-row", "selection-problems-file"),
                           text(arrow, "selection-problems-chevron"), expand(name))
            else:
                message = text(str(entry.get("message") or ""), "selection-problems-message")
                message.set_ellipsize(Pango.EllipsizeMode.END)
                message.set_max_width_chars(55)
                loc = "стр. {}, стлб. {}".format(entry.get("line", ""), entry.get("column", ""))
                item = add(row(8, "selection-problems-row", "selection-problems-error"),
                           text("×", "selection-problems-severity"), message,
                           text(loc, "selection-problems-location"), expand(box(Gtk.Orientation.HORIZONTAL, 0)))
            item.set_can_target(False)
            if selected_row:
                item.add_css_class("selected")
                if panel_focus:
                    item.add_css_class("keyboard-focus")
                self.problems_selected = item
            self.problems_rows.append(item)
        if self.problems_selected and panel_focus:
            GLib.idle_add(self.scroll_to_problem)

    def scroll_to_problem(self):
        item = self.problems_selected
        if not item or not self.problems_panel.get_visible() or not item.get_parent():
            return GLib.SOURCE_REMOVE
        ok, bounds = item.compute_bounds(self.problems_rows)
        if ok:
            adjustment = self.problems_scroll.get_vadjustment()
            value, page = adjustment.get_value(), adjustment.get_page_size()
            if page > 0:
                if bounds.get_y() < value:
                    value = bounds.get_y()
                elif bounds.get_y() + bounds.get_height() > value + page:
                    value = bounds.get_y() + bounds.get_height() - page
                adjustment.set_value(max(adjustment.get_lower(), min(value, adjustment.get_upper() - page)))
        return GLib.SOURCE_REMOVE

    def update_editor_width(self):
        state = self.demo_state or self.state
        if not state or not state.get("files"):
            return GLib.SOURCE_REMOVE
        active = state.get("active", 0)
        files = state["files"]
        if not 0 <= active < len(files):
            return GLib.SOURCE_REMOVE
        layout = self.editor.create_pango_layout("")
        width = 0
        source = files[active].get("text", "")
        if self.lesson_id == "navigation-switch":
            expected = (state.get("navigationTarget") or {}).get("typingDocument") or ""
            if expected.startswith(source):
                source = expected
        for line in source.split("\n"):
            layout.set_text(line, -1)
            width = max(width, layout.get_pixel_size()[0])
        requested = width + self.editor.get_left_margin() + self.editor.get_right_margin() + 8
        if self.editor.get_size_request()[0] != requested:
            self.editor.set_size_request(requested, -1)
            # The viewport adjustments are updated after the next allocation.
            GLib.timeout_add(50, self.scroll_to_caret)
        return GLib.SOURCE_REMOVE

    def scroll_preview_to_target(self):
        if self.preview.get_visible() and self.state and not self.state.get("paused") and not self.state.get("finished"):
            caret = self.preview_buffer.get_iter_at_mark(self.preview_buffer.get_insert())
            rect = self.preview_editor.get_iter_location(caret)
            x, y = self.preview_editor.buffer_to_window_coords(Gtk.TextWindowType.WIDGET, rect.x, rect.y)
            for adjustment, offset, extent in ((self.preview_scroll.get_hadjustment(), x, max(2, rect.width)),
                                               (self.preview_scroll.get_vadjustment(), y, rect.height)):
                page, value = adjustment.get_page_size(), adjustment.get_value()
                if page <= 0:
                    continue
                if offset < 0:
                    value += offset
                elif offset + extent > page:
                    value += offset + extent - page
                adjustment.set_value(max(adjustment.get_lower(), min(value, adjustment.get_upper() - page)))
        return GLib.SOURCE_REMOVE

    def scroll_navigation_context(self):
        # Keep the actual caret, relevant target and append destination in
        # the same view whenever they fit. Moving the caret should never
        # yank the viewport past a still-reachable adjacent target.
        state = self.state or {}
        target = state.get("navigationTarget") or {}
        kind = target.get("kind")
        source = self.buffer.get_text(self.buffer.get_start_iter(), self.buffer.get_end_iter(), True)
        def rect_at(offset):
            it = self.buffer.get_iter_at_offset(max(0, min(len(source), offset)))
            rect = self.editor.get_iter_location(it)
            x, y = self.editor.buffer_to_window_coords(Gtk.TextWindowType.WIDGET, rect.x, rect.y)
            ok, point = self.editor.compute_point(self.code_row, Graphene.Point().init(x, y))
            return (point.x, point.y, max(2, rect.width), max(1, rect.height)) if ok else None
        caret = self.buffer.get_iter_at_mark(self.buffer.get_insert()).get_offset()
        primary = rect_at(caret)
        if primary is None:
            return GLib.SOURCE_REMOVE
        spans = [primary]
        if kind == "typing":
            end = rect_at(len(source))
            if end:
                rows = (target.get("typingRemaining") or "").count("\n")
                # Bottom scroll reserve covers the next ghost line(s).
                spans.append((end[0], end[1], end[2], end[3] * (1 + rows)))
        elif kind in ("cursor", "selection", "text"):
            for offset in (target.get("start", -1), target.get("end", -1)):
                if 0 <= offset <= len(source):
                    result = rect_at(offset)
                    if result:
                        spans.append(result)
        for adjustment, coordinate, extent in (
            (self.scroller.get_hadjustment(), 0, 2), (self.scroller.get_vadjustment(), 1, 3)):
            page = adjustment.get_page_size()
            if page <= 0:
                continue
            margin = min(12, page / 8)
            start = min(rect[coordinate] for rect in spans)
            end = max(rect[coordinate] + rect[extent] for rect in spans)
            if end-start+2*margin > page:
                # The learner can deliberately navigate away from the goal;
                # retain a visible actual caret rather than fight that input.
                start = primary[coordinate]
                end = start + primary[extent]
            elif coordinate == 1:
                margin = min(page/8, primary[3], (page-(end-start))/2)
            value = adjustment.get_value()
            if start < value + margin:
                value = start - margin
            elif end > value + page - margin:
                value = end + margin - page
            adjustment.set_value(max(adjustment.get_lower(), min(value, adjustment.get_upper()-page)))
        self.schedule_navigation_visuals()
        return GLib.SOURCE_REMOVE

    def scroll_to_caret(self):
        if self.get_root() and self.state and not self.state.get("paused") and not self.state.get("finished"):
            if self.navigation_practice:
                return self.scroll_navigation_context()
            caret = self.buffer.get_iter_at_mark(self.buffer.get_insert())
            rect = self.editor.get_iter_location(caret)
            x, y = self.editor.buffer_to_window_coords(Gtk.TextWindowType.WIDGET, rect.x, rect.y)
            ok, point = self.editor.compute_point(self.code_row, Graphene.Point().init(x, y))
            if ok:
                for adjustment, start, extent, obscured in (
                    (self.scroller.get_hadjustment(), point.x, max(2, rect.width), 0),
                    (self.scroller.get_vadjustment(), point.y, rect.height,
                     self.terminal.get_height() if self.lesson_id == "run-cells" and self.terminal.get_visible() else 0),
                ):
                    page = adjustment.get_page_size()
                    if page <= 0:
                        continue
                    visible = max(1, page - obscured)
                    margin = min(8, visible / 4)
                    value = adjustment.get_value()
                    if start < value + margin:
                        value = start - margin
                    elif start + extent > value + visible - margin:
                        value = start + extent + margin - visible
                    adjustment.set_value(max(adjustment.get_lower(),
                                             min(value, adjustment.get_upper() - page)))
        return GLib.SOURCE_REMOVE

    def show_project(self, projects, index):
        if not self.report_preview or not 0 <= index < len(projects):
            return
        for i, choice in enumerate(self.report_project_buttons):
            if i == index:
                choice.add_css_class("active")
            else:
                choice.remove_css_class("active")
        project = projects[index]
        clear(self.report_preview)
        self.report_preview.append(text(project.get("title") or f"Проект {index + 1}",
                                        "workshop-report-project-title", wrap=True))
        errors = project.get("errors", 0)
        seconds = f"{project.get('seconds', 0):.1f}".replace(".", ",")
        status = f"Ошибок {errors}" if errors else "Без ошибок"
        self.report_preview.append(text(f"{status}  ·  {seconds} с", "workshop-report-project-status"))
        artifact = project.get("artifact") or {}
        artifact_title = artifact.get("title") or ""
        if artifact_title and artifact_title != project.get("title"):
            self.report_preview.append(text(artifact_title, "workshop-report-project-subtitle", wrap=True))
        result = project.get("output") or artifact.get("detail") or ""
        if result:
            self.report_preview.append(text(str(result), "selection-project-result", wrap=True))
        if artifact or project.get("code") or project.get("chart") or project.get("fileName"):
            details = Gtk.Expander(label="Код и детали")
            details.add_css_class("workshop-report-details")
            content = box(Gtk.Orientation.VERTICAL, 8)
            if artifact or project.get("fileName"):
                info = box(Gtk.Orientation.VERTICAL, 4)
                if project.get("fileName"):
                    info.append(catalog_copy(str(project["fileName"]), "workshop-section"))
                if artifact.get("caption"):
                    info.append(catalog_copy(str(artifact["caption"]), "workshop-report-project-subtitle"))
                metadata = row(12)
                if artifact:
                    miniature = ArtifactArt()
                    miniature.update(artifact)
                    miniature.set_valign(Gtk.Align.CENTER)
                    metadata.append(miniature)
                metadata.append(expand(info))
                content.append(metadata)
            if project.get("chart"):
                files = project.get("files") or []
                first_line = str((files[0] if files else {}).get("text") or "").split("\n", 1)[0]
                unit = first_line.partition(" · ")[2].strip()
                if not unit and " · " in str(result):
                    label, separator, _values = str(result).rsplit(" · ", 1)[-1].partition(":")
                    unit = label.strip() if separator else ""
                caption = (unit + "  ·  " if unit else "") + f"{len(project['chart'])} точек"
                content.append(text(caption, "workshop-chart-subtitle", wrap=True))
                chart = WorkshopChart()
                chart.set_size_request(240, 150)
                chart.add_css_class("workshop-chart")
                self.update_chart(chart, project["chart"])
                content.append(chart)
            if project.get("code"):
                code = text(str(project["code"]), "workshop-result-code", wrap=True)
                code.set_width_chars(1)
                code.set_max_width_chars(65)
                code.set_selectable(True)
                content.append(code)
            details.set_child(content)
            self.report_preview.append(details)

    def extend_practice(self):
        session = (self.state or {}).get("session")
        if not session: return
        state = self.send("selection-extend", session=session)
        if state and not state.get("finished"):
            self.input_widget().grab_focus()

    def recommend_practice(self, ident):
        start_recall(self.host, ident)

    def render_practice_report(self, practice):
        content, self.practice_result_controls = practice_result_widget(
            practice, make_button=self.view_signals.button, repeat=self.restart, catalog=lambda: self.host.navigate("selection-catalog"),
            extend=self.extend_practice, recommend=self.recommend_practice,
            save=lambda: self.send("selection-result"),
            discard=lambda: self.host.confirm_live_discard(lambda: self.host.navigate("selection-catalog")),
            save_error=(self.state or {}).get("saveError", ""),
            session=(self.state or {}).get("session", ""),
            lesson_title=(self.state or {}).get("lessonTitle") or (self.state or {}).get("title") or "")
        self.panel.append(content)
        controls = self.practice_result_controls
        target = controls.get("save") or (controls.get("extend") if controls.get("extend") and controls["extend"].has_css_class("live-practice-primary") else controls["repeat"])
        target.grab_focus()


    def render_navigation_report(self, report, state):
        nav = report.get("navigation") or {}
        title = text("Результат тренировки", "reference-modal-title", "navigation-result-title")
        title.set_halign(Gtk.Align.CENTER)
        self.panel.append(title)
        caption = text(f'{state.get("lessonTitle","Навигация")} · {self.navigation_layout}', "reference-modal-subtitle", wrap=True)
        caption.set_halign(Gtk.Align.CENTER)
        self.panel.append(caption)
        accuracy = float(report.get("accuracy", 0) or 0)
        accuracy_label = "< 100%" if report.get("errors", 0) and accuracy >= 99.95 else format_accuracy(accuracy)
        stats = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True,
                            min_children_per_line=2, max_children_per_line=4, column_spacing=8, row_spacing=8)
        average = nav.get("switchAverageMs")
        for name, value, tone, icon in (
            ("Время", self.host.clock_text(report.get("seconds", 0)), "time", ""),
            ("Задания", f'{state.get("solved",0)}/{state.get("total",20)}', "count", ""),
            ("Реакция" if average is not None else "Движения", f'{average/1000:.2f} с' if average is not None else nav.get("actions", 0), "speed", ""),
            ("Точность", accuracy_label, "accuracy", "%")):
            stats.insert(result_stat(name, value, tone, icon), -1)
        self.panel.append(stats)
        details = [f'Ошибок: {report.get("errors",0)} · Движений: {nav.get("actions",0)}',
                   f'Перемещение: {nav.get("movementErrors",0)} ошибок · Выделение: {nav.get("selectionErrors",0)}',
                   f'Правки: {nav.get("edits",0)} · Ошибок: {nav.get("editingErrors",0)}']
        if nav.get("switches"):
            details.append(f'Переключений: {nav.get("switches",0)} · Символов правок и дополнений: {nav.get("typedCharacters",0)} · Ошибок набора: {nav.get("typingErrors",0)}')
        if nav.get("editAccuracy") is not None:
            details.append(f'Точность правки: {nav["editAccuracy"]:.0f}%')
        self.panel.append(text("\n".join(details), "navigation-result-facts", wrap=True))
        if report.get("newRecord") and report.get("saved"):
            self.panel.append(text("Новый рекорд", "workshop-report-record"))
        elif report.get("best"):
            best = report["best"]
            self.panel.append(text(f'Рекорд: {format_accuracy(best.get("accuracy",0))} · {best.get("seconds",0):.1f} с', "workshop-report-record", wrap=True))
        repeat = self.view_signals.button("Повторить", self.restart, "reference-primary")
        catalog = self.view_signals.button("В каталог", lambda: self.host.navigate(self.return_page()), "reference-quiet")
        actions = add(row(8), repeat, catalog)
        actions.set_halign(Gtk.Align.CENTER)
        self.panel.append(actions)
        self.nav_pause_controls = [repeat, catalog]
        summary = box(gap=5)
        for i, project in enumerate(report.get("projects") or (), 1):
            summary.append(text(f'{i}. {project.get("title","")} · ошибок {project.get("errors",0)} · {project.get("seconds",0):.1f} с', "navigation-result-facts", wrap=True))
        if summary.get_first_child():
            detail = Gtk.Expander(label="Результаты по этапам")
            detail.set_child(summary)
            self.panel.append(detail)
        error = state.get("saveError") or report.get("saveError")
        if error:
            self.panel.append(text(error, "selection-hint", wrap=True))
            retry = self.view_signals.button("Повторить сохранение", lambda: self.send("selection-result"))
            self.panel.append(retry)
            self.panel.append(self.view_signals.button("Выйти без сохранения", lambda: self.host.confirm_live_discard(
                lambda: self.host.navigate(self.return_page()))))
            retry.grab_focus()
        else:
            repeat.grab_focus()
        GLib.idle_add(lambda: (self.panel_scroll.get_vadjustment().set_value(0), GLib.SOURCE_REMOVE)[1])

    def render_report(self, report, state):
        projects = report.get("projects") or []
        clean = sum(1 for project in projects if project.get("errors", 0) == 0)
        title = report.get("headline") or "Тренировка завершена"
        lesson = state.get("lessonTitle") or "Тренировка"
        self.panel.append(text(f"{lesson}  ·  ЗАВЕРШЕНО", "workshop-report-eyebrow", wrap=True))
        self.panel.append(text(str(title), "workshop-report-headline", wrap=True))
        if report.get("outcome"):
            self.panel.append(text(str(report["outcome"]), "workshop-report-outcome", wrap=True))
        if projects:
            self.panel.append(text(f"Без ошибок: {clean} из {len(projects)} проектов",
                                   "workshop-report-achievement", wrap=True))
        metrics = row(28, "workshop-report-metrics")
        accuracy = float(report.get("accuracy", 0) or 0)
        errors = int(report.get("errors", 0) or 0)
        shown_accuracy = "< 100%" if errors and accuracy >= 99.95 else format_accuracy(accuracy)
        accuracy_box = box(Gtk.Orientation.VERTICAL, 0)
        accuracy_box.append(text(shown_accuracy, "live-practice-accuracy"))
        accuracy_box.append(text("Точность выполнения", "live-practice-metric-label"))
        facts = box(Gtk.Orientation.VERTICAL, 4, "live-practice-facts")
        if errors: facts.append(text(f"Ошибок: {errors}", "live-practice-result-copy"))
        if report.get("seconds"):
            facts.append(text("Время: " + f"{report['seconds']:.1f}".replace(".", ",") + " с", "live-practice-result-copy"))
        nav = report.get("navigation")
        if nav:
            facts.append(text(f'Навигационных действий: {nav["actions"]}', "live-practice-result-copy"))
            facts.append(text(f'Ошибки перемещения: {nav["movementErrors"]} · выделения: {nav["selectionErrors"]}', "live-practice-result-copy"))
            facts.append(text(f'Правок: {nav["edits"]} · ошибок: {nav["editingErrors"]}', "live-practice-result-copy"))
            if nav.get("switches"):
                facts.append(text(f'Переключений: {nav["switches"]} · Набрано: {nav["typedCharacters"]} · Ошибок набора: {nav["typingErrors"]}', "live-practice-result-copy"))
                if nav.get("switchAverageMs") is not None:
                    facts.append(text(f'Реакция на смену: {nav["switchAverageMs"] / 1000:.2f} с', "live-practice-result-copy"))
            if nav.get("editAccuracy") is not None:
                facts.append(text(f'Точность отправленных правок: {nav["editAccuracy"]:.0f}%', "live-practice-result-copy"))
        metrics.append(accuracy_box); metrics.append(facts)
        self.panel.append(metrics)
        actions = row(8, "workshop-report-actions")
        next_lesson = state.get("nextLesson")
        if next_lesson:
            next_button = self.view_signals.button("Следующий урок", lambda: self.host.navigate(
                "selection-live", selection_id=next_lesson["id"]), "reference-primary")
            next_name = f"Следующий урок · {next_lesson.get('title', '')}"
            next_button.set_tooltip_text(next_name)
            bind_name(next_button, next_name)
            actions.append(next_button)
        actions.append(self.view_signals.button("Повторить", self.restart, *(("workshop-repeat",) if next_lesson else ("reference-primary",))))
        actions.append(self.view_signals.button("В каталог", lambda: self.host.navigate(self.return_page()), "workshop-repeat"))
        self.panel.append(actions)
        if projects:
            self.panel.append(text("ПРОЕКТЫ", "workshop-section"))
            self.report_gallery = box(Gtk.Orientation.VERTICAL, 10, "workshop-gallery")
            self.report_list = row(6, "workshop-project-list")
            self.report_list.set_homogeneous(False)
            self.report_list.set_valign(Gtk.Align.START)
            self.report_preview = box(Gtk.Orientation.VERTICAL, 6, "workshop-report-preview")
            for index, project in enumerate(projects):
                errors = project.get("errors", 0)
                project_label = f"{index + 1:02d} !" if errors else f"{index + 1:02d}"
                project_button = self.view_signals.button(project_label, lambda i=index: self.show_project(projects, i),
                                        "workshop-project-choice")
                if errors:
                    project_button.add_css_class("has-errors")
                duration = f"{project.get('seconds', 0):.1f}".replace(".", ",")
                name = f"Проект {index + 1}. {project.get('title', '')}. Ошибок: {errors}. {duration} с."
                project_button.set_tooltip_text(name)
                bind_name(project_button, name)
                self.report_project_buttons.append(project_button)
                self.report_list.append(project_button)
            add(self.report_gallery, self.report_list, self.report_preview)
            self.panel.append(self.report_gallery)
            self.show_project(projects, len(projects) - 1)
        best = report.get("best")
        is_new = bool(report.get("saved") and report.get("newRecord"))
        if is_new:
            self.panel.insert_child_after(text("Новый рекорд", "workshop-report-record"), metrics)
        elif not report.get("saved"):
            self.panel.insert_child_after(text("Результат пока не сохранён", "selection-muted"), metrics)
        elif best:
            previous_time = f"{best.get('seconds', 0):.1f}".replace(".", ",")
            record = f"Рекорд: {format_accuracy(best.get('accuracy', 0))} · ошибок {best.get('errors', 0)} · {previous_time} с"
            self.panel.insert_child_after(text(record, "workshop-report-record", wrap=True), metrics)

        def differs(record, attempt):
            return (record and (record.get("errors") != attempt.get("errors") or
                    abs(record.get("seconds", 0) - attempt.get("seconds", 0)) > .0005 or
                    abs(record.get("accuracy", 0) - attempt.get("accuracy", 0)) > .0005))

        def record_text(title, record):
            seconds = f"{record.get('seconds', 0):.1f}".replace(".", ",")
            return f"{title}: {format_accuracy(record.get('accuracy', 0))} · ошибок {record.get('errors', 0)} · {seconds} с"

        record_details = []
        if best and differs(best, report):
            record_details.append(record_text("Рекорд", best))
        if is_new and self.previous_best and differs(self.previous_best, best or report):
            record_details.append(record_text("Прежний рекорд", self.previous_best))
        if report.get("advice"):
            self.panel.append(text(report["advice"], "selection-hint", wrap=True))
        details_list = box(Gtk.Orientation.VERTICAL, 9, "selection-report-table")
        for item in report.get("byShortcut", []):
            shortcut = display_shortcut(item.get("label", ""))
            title = item.get("title", "")
            heading = "  ·  ".join(part for part in (shortcut, title) if part)
            if heading:
                details_list.append(catalog_copy(heading, "selection-report-head", 48))
            duration = f"{item.get('averageSeconds', 0):.1f}".replace(".", ",")
            values = (f"Попыток {item.get('tasks', 0)}  ·  Ошибок {item.get('errors', 0)}"
                      f"  ·  Точность {format_accuracy(item.get('accuracy', 0))}  ·  В среднем {duration} с")
            details_list.append(catalog_copy(values, "selection-report-row", 60))
        statistics = Gtk.Expander(label="Статистика по действиям")
        statistics.add_css_class("workshop-project")
        average = f"{report.get('averageSeconds', 0):.1f}".replace(".", ",")
        summary = (f"В среднем {average} с на шаг"
                   f"  ·  Лучшая серия: {report.get('bestStreak', 0)}")
        statistics_content = add(box(Gtk.Orientation.VERTICAL, 8), text(summary, "selection-muted", wrap=True))
        for detail in record_details:
            statistics_content.append(text(detail, "selection-muted", wrap=True))
        statistics_content.append(details_list)
        statistics.set_child(statistics_content)
        self.panel.append(statistics)
        error = state.get("saveError") or report.get("saveError")
        if error:
            self.panel.append(text(error, "selection-hint", wrap=True))
            retry = self.view_signals.button("Повторить сохранение", lambda: self.send("selection-result"))
            self.panel.append(retry)
            self.panel.append(self.view_signals.button("Выйти без сохранения", lambda: self.host.confirm_live_discard(
                lambda: self.host.navigate("selection-catalog"))))
            retry.grab_focus()
        # Do not focus the bottom button: GTK would scroll past the results.
        GLib.idle_add(lambda: (self.panel_scroll.get_vadjustment().set_value(0), GLib.SOURCE_REMOVE)[1])
