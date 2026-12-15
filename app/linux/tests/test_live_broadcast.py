"""Follow the five connected local workspaces through the public controller."""
import ast
import re
from xml.etree import ElementTree as ET

import test_field_assignments as boards
import test_field_previews as preview
import measure_live_precision as measure
from platform_linux import EngineError
from test_selection_live import EditorCase


class NightShift(EditorCase):
    enter = measure.Replay.enter
    terminal = measure.Replay.terminal
    gesture = boards.FieldAssignments.gesture
    exercise = preview.PreviewTests.exercise

    def serial(self, desktop="ubuntu", engine=None):
        return (engine or self.engine).call("lab-catalog", desktopProfile=desktop, menuOnly=True)["serial"]

    def start_chapter(self, n, seed=13, desktop="ubuntu", duration=0):
        return self.engine.call("selection-start", id=f"field-night-{n:02}", desktopProfile=desktop,
                                practiceSeconds=duration, seed=seed, verifyClock=True)

    def complete(self, s, *, show=False, before_submit=False):
        first, step = s["session"], -1
        for _ in range(130):
            if s["finished"] or s["session"] != first:
                break
            if before_submit and s["solved"] == s["total"] - 1 and s["active"] == 0:
                return s
            if show and step != s["solved"]:
                step = s["solved"]
                frames = self.exercise(s)
                if s["app"] != "terminal":
                    self.assertEqual(step+1, frames[-1]["state"]["solved"])
                for frame in frames:
                    self.assertEqual(s["story"]["time"], frame["state"]["story"]["time"])
                    self.assertEqual(s["story"]["date"], frame["state"]["story"]["date"])
                self.assertEqual(s["story"], frames[0]["state"]["story"])
            self.advance(5)
            if s["app"] == "terminal":
                s = self.terminal(s)
            else:
                for combo in boards.guided(s):
                    s = self.gesture(combo)
            self.assertFalse(s["failed"] or s["errors"], (s["task"], s["feedback"]))
        else:
            self.fail((s["task"], s["hint"]))
        return s

    def test_home_card_uses_committed_materials_and_the_next_chapter_after_restart(self):
        detail = "Чикаго, 1984 · Вымышленная история"
        title = "Второе включение · Глава 1 из 5"
        self.assertEqual({"title": title, "detail": detail}, self.serial()["entry"])
        state = self.start_chapter(1)
        self.exercise(state)
        self.assertEqual(detail, self.serial()["entry"]["detail"])
        for i in range(6):
            self.complete(state)
            saved = self.serial(engine=self.open())
            number = 1 if i < 5 else 2
            self.assertEqual(f"Второе включение · Глава {number} из 5", saved["entry"]["title"])
            self.assertEqual(detail + f" · Собрано {(i+1) % 6}/6", saved["entry"]["detail"])
            self.assertEqual(f"field-night-{number:02}", saved["current"])
            state = self.start_chapter(1, seed=100+i)
        self.complete(state)
        self.assertEqual(saved["entry"], self.serial()["entry"])

    def test_entry_is_independent_locked_attempt_does_not_replace_editor(self):
        for desktop in ("ubuntu", "windows"):
            catalog = self.engine.call("lab-catalog", desktopProfile=desktop)
            self.assertEqual(catalog["serial"], self.serial(desktop))
            self.assertEqual("Чикаго, 18 октября 1984", catalog["serial"]["dateline"])
            self.assertEqual(["21:06","21:24","21:48","22:12","22:46"],
                             [chapter["time"] for chapter in catalog["serial"]["chapters"]])
            decks = catalog["serial"]["chapters"]
            self.assertEqual([True, False, False, False, False], [row["available"] for row in decks])
            self.assertEqual(["chrome", desktop, "terminal", "code", "workday"], [row["app"] for row in decks])
            self.assertEqual(len(set(row["icon"] for row in decks)), 5)
            self.assertTrue(all(row["icon"].startswith("M") for row in decks))
            self.assertFalse(any(c["id"].startswith("field-night-") for menu in catalog["classes"]
                                 for c in menu["assignments"]))
            ordinary = self.engine.call("selection-start", id="field-code-09", desktopProfile=desktop)
            self.assertFalse(ordinary.get("story"))
            original = self.tap("LCtrl", "P")
            for n in (0, 2, 3, 5, 6, 50):
                with self.assertRaises(EngineError):
                    self.start_chapter(n)
                self.assertEqual(original["session"], self.engine.call("selection-state")["session"])
                self.assertEqual("quick", self.engine.call("selection-state")["field"])

    def test_continuous_replay_can_end_early_extend_and_open_next_on_another_desktop(self):
        s = self.start_chapter(1, duration=600)
        self.assertEqual(0, self.advance(700000)["practice"]["seconds"])
        self.assertEqual(0, self.serial()["chapters"][0]["collected"])
        first = s["heading"]
        for i in range(6):
            s = self.complete(s)
            self.assertFalse(s["finished"] or s["paused"])
            self.assertEqual(i+1, s["practice"]["completed"])
            self.assertEqual(i+1, s["story"]["collected"])
            self.assertEqual(i==5, s["story"]["complete"])
            self.assertFalse(s["story"]["replay"])
            self.assertEqual(i==5, self.serial()["chapters"][1]["available"])
            self.assertEqual(s["story"]["receipt"], self.serial()["chapters"][0]["receipt"])
            self.assertTrue(s["story"]["receipt"])
        self.assertEqual("field-night-02", s["story"]["nextId"])
        original = self.tap("LCtrl", "2")
        end = self.engine.call("selection-finish")
        self.assertTrue(end["practice"]["done"])
        self.assertTrue(end["story"]["complete"])
        self.assertFalse(end["story"]["replay"])
        resumed = self.engine.call("selection-extend", session=end["session"])
        for key in ("session", "story", "active", "task", "solved", "cursor"):
            self.assertEqual(original[key], resumed[key])
        self.assertTrue(self.engine.call("selection-leave"))
        reopened = self.open()
        self.assertEqual("field-night-02", self.serial("windows", reopened)["current"])
        another = reopened.call("selection-start", id="field-night-02", desktopProfile="windows")
        self.assertIn(re.search(r"\d+", first)[0], another["task"])
        self.assertEqual(6, len(ET.parse(self.path).findall(".//BroadcastFile")))
        self.complete(self.start_chapter(1))
        self.assertEqual(self.serial("windows", reopened), self.serial("windows"))

    def test_first_completion_stays_visible_until_a_new_entry_including_preview(self):
        for slot in range(5):
            self.complete(self.start_chapter(1, seed=201+slot))
        first = self.start_chapter(1, seed=31, desktop="windows", duration=600)
        self.assertFalse(first["story"]["replay"])
        self.assertEqual(5, first["story"]["collected"])
        sixth = self.complete(first, show=True)
        for i in range(2):
            self.assertTrue(sixth["story"]["complete"])
            self.assertFalse(sixth["story"]["replay"])
            for frame in self.exercise(sixth):
                self.assertFalse(frame["state"]["story"]["replay"])
            sixth = self.complete(sixth)
        saved = self.advance(600000)
        self.assertTrue(saved["practice"]["done"])
        self.assertEqual("time", saved["practice"]["endReason"])
        self.assertFalse(saved["story"]["replay"])
        self.assertTrue(self.engine.call("selection-leave"))
        replay = self.start_chapter(1, seed=32, duration=600)
        self.assertTrue(replay["story"]["replay"])
        self.assertTrue(all(f["state"]["story"]["replay"] for f in self.exercise(replay)))
        self.complete(replay)
        end = self.engine.call("selection-finish")
        self.assertEqual("user", end["practice"]["endReason"])
        self.assertTrue(end["story"]["replay"])
        self.assertTrue(end["story"]["complete"])
        self.assertTrue(self.engine.call("selection-leave"))
        self.assertFalse(self.start_chapter(2, seed=32, duration=600)["story"]["replay"])

    def test_repeat_visits_change_the_work_not_only_the_order_of_the_tabs(self):
        state = self.start_chapter(1, duration=600)
        visits = {}
        for i in range(24):
            number = re.search(r"\d+", state["heading"])[0]
            task = state["task"]
            kind = "restore" if "закрытую" in task else "history" if "истории" in task else "address"
            if i >= 6:
                visits.setdefault(number, set()).add(kind)
            state = self.complete(state)
        self.assertEqual(6, len(visits))
        for paths in visits.values():
            self.assertEqual({"restore", "history", "address"}, paths)
        self.assertEqual([6,0,0,0,0], [c["collected"] for c in self.serial()["chapters"]])
        self.assertEqual(6, len(ET.parse(self.path).findall(".//BroadcastFile")))

    def test_pending_delivery_is_not_an_unlock_and_saving_twice_is_idempotent(self):
        state = self.start_chapter(1)
        self.complete(state, before_submit=True)
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        failed = self.tap("Enter")
        self.assertTrue(failed["finished"] and failed["saveError"])
        self.assertEqual(0, failed["story"]["collected"])
        self.assertEqual({"items": [], "correction": ""}, self.serial()["folder"])
        self.assertEqual(0, self.serial()["chapters"][0]["collected"])
        with self.assertRaises(EngineError):
            self.start_chapter(1)
        self.path.rmdir()
        retry = self.engine.call("selection-result")
        self.assertTrue(retry["saved"])
        self.assertEqual(1, retry["story"]["collected"])
        folder = self.serial()["folder"]
        self.assertEqual(1, len(folder["items"]))
        self.assertFalse(folder["correction"])
        self.assertEqual(folder, self.serial(engine=self.open())["folder"])
        self.assertEqual(retry, self.engine.call("selection-result"))
        self.assertEqual(1, len(ET.parse(self.path).findall(".//BroadcastFile")))

    def test_stale_chapter_duplicate_does_not_switch_ticket_or_skip_next(self):
        self.start_chapter(1, seed=13)
        first = self.engine
        stale = self.open()
        later = stale.call("selection-start", id="field-night-01", seed=77, verifyClock=True)
        self.complete(self.engine.call("selection-state"))
        before = ET.parse(self.path).find(".//BroadcastFile").attrib
        self.engine = stale
        self.complete(later)
        self.engine = first
        self.assertEqual([before], [r.attrib for r in ET.parse(self.path).findall(".//BroadcastFile")])
        self.assertEqual(1, self.serial()["chapters"][0]["collected"])

    def test_old_profile_and_untrusted_gaps_leave_later_chapters_locked(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        for data in ("", '<BroadcastFile Slot="1" Chapter="4" Ticket="300"/>',
                     '<BroadcastFile Slot="0" Chapter="8" Ticket="200"/>',
                     '<BroadcastFile Slot="0" Chapter="5" Ticket="-1"/>'):
            self.path.write_text("<StudioProfile><NightFiles>"+data+"</NightFiles></StudioProfile>")
            self.assertEqual("field-night-01", self.serial(engine=self.open())["current"])
        self.path.write_text('<StudioProfile><NightFiles>' +
                             '<BroadcastFile Slot="0" Chapter="4" Ticket="150"/>' * 8 +
                             '</NightFiles></StudioProfile>')
        self.assertEqual([1, 0, 0, 0, 0], [c["collected"] for c in self.serial(engine=self.open())["chapters"]])

    def test_the_same_intake_book_survives_replay_across_desktops_and_new_routes(self):
        for slot in range(6):
            self.complete(self.start_chapter(1, seed=201+slot))
        observed = {}
        for step in range(9):  # all originals plus a new edition after the first six
            desktop = "windows" if step % 2 else "ubuntu"
            if step == 4:
                self.engine = self.open()
            s = self.start_chapter(2, 514+step, desktop)
            pages = set()
            for _ in range(45):
                if s["finished"]:
                    break
                for chord in boards.guided(s):
                    s = self.gesture(chord)
                    if not s["rows"]:
                        continue
                    title = s["tabs"][s["active"]]["title"]
                    if title not in ("Вахта", "Курьер"):
                        continue
                    contents = sorted(tuple(row) for row in s["rows"])
                    pages.add(title)
                    self.assertEqual(observed.setdefault(title, contents), contents)
                    for name, date, _ in contents:
                        self.assertEqual("1984-10-18", date.split()[0])
                        self.assertLess(date.split()[1], s["story"]["time"])
            self.assertTrue(s["finished"] and s["saved"])
            self.assertEqual({"Вахта","Курьер"}, pages)
        self.assertEqual(12, len(observed["Вахта"]))
        for case in ET.parse(self.path).findall(".//BroadcastFile"):
            ticket = case.findtext("Ticket") or case.get("Ticket")
            self.assertIsNotNone(ticket)
            self.assertIn("scan-"+ticket+"-02.jpg", [r[0] for r in observed["Курьер"]])

    def test_receipt_page_distinguishes_the_courier_scan_from_the_signed_pdf(self):
        for desktop in ("ubuntu", "windows"):
            for seed in (417, 1176):
                with self.subTest(desktop=desktop, seed=seed):
                    state = self.start_chapter(1, seed=seed, desktop=desktop)

                    def page(s):
                        return next(w for w in s["scene"]["windows"] if w["active"])

                    index = next(i for i, t in enumerate(page(state)["tabs"], 1)
                                 if t["title"] == "Приёмная")
                    listing = self.gesture(f"LCtrl+{index}")
                    pair = [item for item in page(listing)["fieldPage"]["web"]["items"]
                            if item["name"] == "Шестой этаж"]
                    self.assertEqual(2, len(pair))
                    document = next(i for i in pair if i["value"].endswith("принято"))
                    draft = next(i for i in pair if i["value"].endswith("черновик"))

                    def open_document(row):
                        self.gesture("Home")
                        for _ in range(row["index"]):
                            self.gesture("Down")
                        selected = self.gesture("Enter")
                        self.assertEqual((listing["solved"], 0), (selected["solved"], selected["errors"]))
                        details = page(selected)["fieldPage"]
                        self.assertTrue(details["detail"])
                        [item] = details["web"]["items"]
                        self.assertEqual(row["code"], item["code"])
                        return item["text"]

                    text = open_document(document)
                    self.assertIn(f"скан второго листа в {document['value'][:5]}", text)
                    self.assertIn("подписанный PDF в 20:04", text)
                    self.gesture("LAlt+Left")
                    self.assertNotIn("скан второго листа", open_document(draft))

    def test_return_call_is_visible_as_a_distinct_record_with_the_first_call_still_required(self):
        for desktop in ("ubuntu", "windows"):
            s = self.start_chapter(1, seed=911, desktop=desktop)
            window = next(w for w in s["scene"]["windows"] if w["active"])
            index = next(i for i, t in enumerate(window["tabs"], 1) if t["title"] == "Телефон")
            self.assertIn("20:04", s["task"])
            for chord in (f"LCtrl+{index}", "LCtrl+F", *boards.labels("21:06"), "Esc", "Enter"):
                s = self.gesture(chord)
            page = next(w for w in s["scene"]["windows"] if w["active"])["fieldPage"]
            followup = next(item for item in page["web"]["items"] if item["code"] == "ST-002")
            self.assertTrue(page["detail"])
            self.assertEqual("21:06 · повторный", followup["value"])
            self.assertIn(followup["note"], self.serial(desktop)["lead"])
            self.assertIn("20:04", followup["text"])
            self.assertEqual((0, 0), (s["solved"], s["errors"]))

    def test_wrong_rescan_never_certifies_the_signature_and_can_be_replaced(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        for ticket in (246, 247):  # unsigned copy made before or after the signed receipt
            self.path.write_text('<StudioProfile><NightFiles>' + ''.join(
                f'<BroadcastFile Slot="{i}" Chapter="1" Ticket="{number + ticket - 246}"/>'
                for i, number in enumerate((246, 283, 455, 627, 664, 836))) + '</NightFiles></StudioProfile>')
            self.engine = self.open()
            s = self.start_chapter(2, seed=911)
            for _ in range(24):
                if "подписанный PDF" in s["task"] and s["tabs"][s["active"]]["title"] == "Вахта":
                    break
                for stroke in boards.guided(s):
                    s = self.gesture(stroke)
            else:
                self.fail(s["task"])
            self.assertIn(f"№{ticket} в 20:04", s["task"])
            copies = [(i, date.split()[1]) for i, (name, date, _) in enumerate(s["rows"])
                      if f"-{ticket}-" in name]
            self.assertEqual(len(copies), 2)
            wrong, stamp = next((i, t) for i, t in copies if t != "20:04")
            self.assertEqual("16:04" if ticket == 246 else "21:11", stamp)
            before = s["solved"]
            for chord in ("Home", *(["Down"] * wrong), "LCtrl+C"):
                s = self.gesture(chord)
            for chord in (*boards.file_page_keys(s, 1), "LCtrl+V"):
                s = self.gesture(chord)
            self.assertEqual((before, 1), (s["solved"], s["errors"]))
            self.assertIn("20:04", s["feedback"])
            self.assertFalse(any(row[0].endswith(".pdf") for row in s["rows"]))
            for _ in range(24):
                if s["finished"]:
                    break
                for stroke in boards.guided(s):
                    s = self.gesture(stroke)
            self.assertTrue(s["finished"] and s["saved"])
            self.assertTrue(any(r[0] == f"signed-{ticket}.pdf" and "20:04" in r[1] for r in s["rows"]))

    def test_from_the_first_call_to_the_air_on_both_profiles(self):
        for desktop in ("ubuntu", "windows"):
            if desktop == "windows":
                self.path.unlink()
                self.engine = self.open()
            ticket, times, captions, reports, cues = [], [], [], [], []
            for n in range(1, 6):
                seen = set()
                for i in range(6):
                    with self.subTest(desktop=desktop, chapter=n, slot=i):
                        s = self.start_chapter(n, (417 if desktop == "ubuntu" else 1176) + i, desktop)
                        story = s["story"]
                        self.assertEqual(i, story["collected"])
                        self.assertEqual(n, story["index"])
                        self.assertFalse(story["complete"])
                        self.assertEqual("1984-10-18", story["date"])
                        clock = (21*60+6,21*60+24,21*60+48,22*60+12,22*60+46)[n-1] + 2*i
                        self.assertEqual(f"{clock//60:02}:{clock%60:02}", story["time"])
                        times.append(story["time"])
                        seen.add(s["task"])
                        if n == 1:
                            ticket.append(re.search(r"\d+", s["heading"])[0])
                            cover = next(w for w in s["scene"]["windows"] if w["active"])["fieldPage"]["dossier"]
                            self.assertEqual("night", cover["kind"])
                            self.assertIn("WP-" + ticket[i], cover["issue"])
                            reports.append(cover["note"].split("«")[1].rstrip("»"))
                        else:
                            self.assertIn(ticket[i], str(s["scene"]) + s["task"])
                        if n == 5:
                            # Reopen the local reading copy, not a second uncensored draft.
                            target = next(w["id"] for w in s["scene"]["windows"] if w["app"] == "code")
                            self.key("LAlt")
                            for _ in s["scene"]["windows"]:
                                if self.tap("Tab")["scene"]["switchTarget"] == target:
                                    break
                            self.key("LAlt", False)
                            for key in ("LCtrl+P", *boards.labels(f"cue-{ticket[i]}.py"), "Enter"):
                                s = self.gesture(key)
                            code = next(w for w in s["scene"]["windows"] if w["active"])
                            self.assertEqual("code", code["app"])
                            self.assertEqual(cues[i], code["body"])
                            self.assertEqual((0, 0), (s["solved"], s["errors"]))
                            s = self.gesture("LAlt+Tab")
                        s = self.complete(s, show=desktop=="ubuntu")
                        self.assertTrue(s["finished"] and s["saved"])
                        self.assertEqual(i+1, s["story"]["collected"])
                        self.assertEqual(i==5, s["story"]["complete"])
                        self.assertTrue(s["story"]["receipt"])
                        catalog = self.serial(desktop)
                        self.assertEqual(s["story"]["receipt"], catalog["chapters"][n - 1]["receipt"])
                        folder = catalog["folder"]
                        self.assertEqual(len(ticket), len(folder["items"]))
                        self.assertEqual(n == 5 and i == 5, bool(folder["correction"]))
                        for k, item in enumerate(folder["items"]):
                            level = n if k <= i else n - 1
                            self.assertEqual("WP-" + ticket[k], item["tag"])
                            self.assertNotRegex(item["voice"], r"Перезвонить|Квартира|@")
                            self.assertTrue(item["voice"].startswith("«"))
                            self.assertNotIn(".»", item["voice"])
                            self.assertEqual(level >= 2, bool(item["document"]))
                            self.assertEqual(level >= 2, bool(item["proof"]))
                            if level >= 2:
                                self.assertIn(f"signed-{ticket[k]}.pdf", item["document"])
                            self.assertEqual(f"20:{53+k}" if level >= 3 else "", item["held"])
                            self.assertEqual(f"voice-{ticket[k]}.txt" if level >= 4 else "", item["caption"])
                            self.assertEqual(level >= 5, item["sent"])
                        entry = folder["items"][i]
                        if n == 4:
                            editor = next(w for w in s["scene"]["windows"] if w["active"])
                            script = next(t for t in editor["tabs"] if t["title"].endswith(".py"))
                            ast.parse(script["savedBody"])
                            cues.append(script["savedBody"])
                            self.assertIn(f"voice-{ticket[i]}.txt", cues[i])
                            self.assertIn("# print('Выпуск в записи')\nprint('Прямая линия')", cues[i])
                            caption = next(t for t in editor["tabs"] if t["title"] == "voice-"+ticket[i]+".txt")
                            self.assertIn("Уэст-Пайк", caption["savedBody"])
                            self.assertNotRegex(caption["savedBody"], "Перезвонить|Квартира|только сводка")
                            self.assertEqual(2, len(caption["savedBody"].splitlines()))
                            captions.append(caption["savedBody"])
                        if n == 5:
                            mail = next(w for w in s["scene"]["windows"] if w["active"])["fieldPage"]["mail"]
                            self.assertIn("voice-"+ticket[i]+".txt", mail["attachments"])
                            self.assertNotRegex(str(mail["attachments"]), "signed-|draft|scan-")
                            workspace = next(w for w in s["scene"]["windows"] if w["app"] == "code")
                            documents = {t["title"]: t["savedBody"] for t in workspace["tabs"]}
                            self.assertEqual(captions[i], documents["voice-"+ticket[i]+".txt"])
                            self.assertIn(reports[i], documents["news-2100.md"])
                            self.assertIn(entry["report"], documents["news-2100.md"])
                            self.assertIn(entry["voice"], captions[i])
                            transcript = documents["wp-"+ticket[i]+".txt"].splitlines()
                            self.assertEqual(["CALL", "RECEIVED", "HOLD"], [row.split()[2] for row in transcript])
                            self.assertEqual(["WP-"+ticket[i]] * 3, [row.split()[1] for row in transcript])
                            clock = [line[:5] for line in transcript]
                            self.assertEqual(clock, sorted(clock))
                            self.assertLess(clock[-1], "21:00")
                            self.assertEqual("20:51", clock[1])
                            self.assertEqual([entry["call"], "20:51", entry["held"]], clock)
                            self.assertEqual("scan-"+ticket[i]+"-02.jpg", transcript[1].split()[-1])
                            self.assertEqual(f"20:{53+i}", clock[2])
                            self.assertNotIn("signed-", transcript[1], "the copy was renamed after intake")
                self.assertGreaterEqual(len(seen), 3)
                after = self.serial(desktop, self.open())
                self.assertEqual(n == 5, after["finished"])
                self.assertEqual(f"field-night-{min(5, n + 1):02}", after["current"])
            self.assertEqual(sorted(set(times)), times)
            before = self.path.read_bytes()
            self.assertEqual(folder, self.serial("windows" if desktop == "ubuntu" else "ubuntu", self.open())["folder"])
            self.assertIn("20:51", folder["correction"])
            self.assertNotIn("1987", folder["correction"])
            self.assertEqual(before, self.path.read_bytes())
            self.assertTrue(times[-1] < "22:58")
            self.assertIn("22:58", self.serial()["summary"])
            self.assertEqual({"title": "Второе включение · Пройдено 5/5",
                              "detail": "Чикаго, 1984 · Вымышленная история"}, after["entry"])
            self.assertEqual(len(set(ticket)), 6)
            self.assertEqual(6, len(ET.parse(self.path).findall(".//BroadcastFile")))
