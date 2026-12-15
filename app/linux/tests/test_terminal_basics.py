"""Beginner and practice sessions through the public keyboard protocol."""
from platform_linux import EngineError
from test_field_terminal import SHIFTED_KEYS
from test_selection_live import EditorCase


DESKTOPS = ("ubuntu", "windows")


class BasicsTests(EditorCase):
    def begin(self, number, desktop="ubuntu", *, seed=13, group="basics"):
        opts = {} if seed is None else {"seed": seed}
        self.state = self.engine.call("selection-start", id=f"field-{group}-{number:02}",
                                      desktopProfile=desktop, verifyClock=True, **opts)
        return self.state

    def cards(self, desktop):
        menu = self.engine.call("lab-catalog", desktopProfile=desktop, menuOnly=True)
        return next(row for row in menu["classes"] if row["id"] == "terminal")

    def enter(self, text):
        for char in text:
            key = "Space" if char == " " else SHIFTED_KEYS.get(char, char.upper())
            self.engine.call("selection-key", key=key, character=char, pressed=True, repeat=False)
            self.state = self.key(key, False)
        return self.state

    def send(self, line, *, fail=False):
        self.assertEqual("", self.state["input"])
        self.assertEqual(line, self.enter(line)["input"])
        self.state = self.tap("Enter")
        self.assertEqual(fail, self.state["failed"], (line, self.state["feedback"], self.state["history"][-2:]))
        return self.state

    def clue(self):
        coach = self.state["coach"]
        if not coach["command"]:
            self.assertTrue(coach["recall"])
            self.state = self.tap("F1")
            coach = self.state["coach"]
            self.assertTrue(coach["help"])
        self.assertTrue(coach["command"] and coach["guided"] and coach["explanation"])
        return coach["command"]

    def solve_step(self):
        before = self.state["solved"]
        line = self.clue()
        self.advance(500)
        self.send(line)
        self.assertEqual(before+1, self.state["solved"], line)
        self.assertTrue(self.state["feedback"])
        self.assertFalse(self.state["coach"]["help"])

    def test_all_twenty_lessons_only_from_visible_instructions(self):
        for desktop in DESKTOPS:
            menu = self.cards(desktop)
            self.assertEqual(10, len(menu["terminalLessons"]))
            self.assertEqual(10, len(menu["assignments"]))
            for number, card in enumerate(menu["terminalLessons"], 1):
                with self.subTest(desktop=desktop, lesson=number):
                    self.begin(number, desktop, seed=number*81)
                    s = self.state
                    self.assertEqual((card["id"], card["title"], card["total"]),
                                     (s["lessonId"], s["lessonTitle"], s["total"]))
                    self.assertEqual("PowerShell" if desktop == "windows" else "Bash", s["coach"]["shell"])
                    self.assertEqual(number, s["coach"]["number"])
                    self.assertTrue(card["available"] and card["description"] and not card["best"])
                    self.assertTrue(s["waitingForInput"] and not s["input"] and not s["solved"])
                    self.assertTrue(4 <= s["total"] <= 7)
                    recall = 0
                    for _ in range(s["total"]):
                        coach = self.state["coach"]
                        if coach["recall"]:
                            recall += 1
                            self.assertFalse(coach["command"] or coach["entryCue"])
                        else:
                            self.assertTrue(coach["command"])
                            self.assertIn(coach["command"], coach["entryCue"])
                            self.assertIn("Enter", coach["entryCue"])
                            self.assertEqual(self.state["solved"] == 0, "F7" in coach["entryCue"])
                        self.solve_step()
                    self.assertGreaterEqual(recall, 1)
                    self.assertTrue(self.state["finished"] and self.state["saved"])
                    self.assertEqual(self.state["errors"], 0)
                    self.assertGreater(self.state["seconds"], 0)
                    done = self.state["coach"]
                    if number == 3:
                        self.assertRegex(done["keys"], r'"[^"\n]* [^"\n]*[.]txt"')
                    else:
                        self.assertEqual(card["shortcuts"], done["keys"])
                    self.assertTrue(done["summary"])
                    self.assertFalse(done["command"] or done["entryCue"] or done["recall"] or done["guided"])
                    self.assertEqual("" if number == 10 else f"field-basics-{number+1:02d}", done["nextId"])
                    self.assertEqual(self.state, self.tap("Enter"))
                    self.assertEqual({}, self.engine.call("selection-demo"))
            self.assertTrue(all(c["best"] for c in self.cards(desktop)["terminalLessons"]))
            self.assertFalse(any(c["best"] for c in self.cards(desktop)["assignments"]))

    def test_first_command_guide_does_not_type_or_submit_and_yields_to_help(self):
        for desktop in DESKTOPS:
            with self.subTest(desktop=desktop):
                initial = self.begin(1, desktop)
                cue = initial["coach"]["entryCue"]
                for key in ("pwd", "Enter", "F1", "F7"):
                    self.assertIn(key, cue)
                self.assertEqual(("", 0, True), (initial["input"], initial["solved"], initial["waitingForInput"]))
                self.assertEqual("", initial["hint"])
                first = self.enter("p")
                help_state = self.tap("F1")
                self.assertEqual("", help_state["coach"]["entryCue"])
                self.assertIn("pwd", help_state["hint"])
                self.assertIn("Enter", help_state["hint"])
                self.assertEqual(first["input"], help_state["input"])
                resumed = self.tap("F1")
                self.assertEqual(cue, resumed["coach"]["entryCue"])
                self.assertEqual("", resumed["hint"])
                self.assertEqual(0, resumed["solved"])
                self.assertEqual("pwd", self.enter("wd")["input"])
                done = self.tap("Enter")
                self.assertEqual(1, done["solved"])
                self.assertIn("dir" if desktop == "windows" else "ls", done["coach"]["entryCue"])
                self.assertNotIn("pwd", done["coach"]["entryCue"])

    def test_timed_repeat_hides_examples_and_tracks_help(self):
        for desktop in DESKTOPS:
            with self.subTest(desktop=desktop):
                self.state = self.engine.call("selection-start", id="field-basics-01",
                                              desktopProfile=desktop, verifyClock=True, seed=13,
                                              practiceSeconds=600)
                list_files = "dir" if desktop == "windows" else "ls"
                read = "type" if desktop == "windows" else "cat"
                help_command = "Get-Help" if desktop == "windows" else "help"
                attempts = (
                    (False, 0),   # baseline
                    (False, 1),   # independent transfer
                    (True, 1),    # command-line help
                )
                for completed, (help_requested, independent) in enumerate(attempts, 1):
                    session = self.state["session"]
                    if completed > 1:
                        self.assertTrue(self.state["coach"]["recall"])
                        self.assertEqual("", self.state["coach"]["command"])
                        self.assertEqual("", self.state["coach"]["entryCue"])
                    if help_requested:
                        self.send(help_command)
                        self.assertEqual("pwd", self.state["coach"]["command"])
                        self.assertEqual("", self.state["coach"]["entryCue"])
                        self.assertEqual(0, self.state["errors"])
                    self.send("pwd")
                    self.send(list_files)
                    note = self.state["cue"]["focus"]
                    self.send(f"{read} {note}")
                    self.send(f"{read} followup.txt")
                    self.assertNotEqual(session, self.state["session"])
                    self.assertEqual(completed, self.state["practice"]["completed"])
                    self.assertEqual(independent, self.state["practice"]["independent"])
                    self.assertEqual(0, self.state["solved"])

    def test_fast_terminal_word_survives_overlapping_presses_and_replay(self):
        for desktop, word in (("windows", "type"), ("ubuntu", "cat")):
            with self.subTest(desktop=desktop):
                self.begin(1, desktop)
                self.solve_step()
                self.solve_step()
                command = self.clue()
                self.assertTrue(command.startswith(word + " "))
                for offset, char in enumerate(word, start=1):
                    state = self.engine.call("selection-key", key=char.upper(), character=char,
                                             pressed=True, repeat=False)
                    self.assertEqual(command[:offset], state["scene"]["terminalInput"])
                    self.assertEqual(state["input"], state["scene"]["terminalInput"])
                for char in word:
                    self.state = self.key(char.upper(), False)
                self.assertEqual(word, self.state["input"])
                self.engine.call("selection-demo")
                self.assertEqual(self.state, self.engine.call("selection-demo-end", session=state["session"]))
                self.enter(command[len(word):])
                self.assertEqual(command, self.state["scene"]["terminalInput"])
                self.state = self.tap("Enter")
                self.assertEqual((3, 0, ""), (self.state["solved"], self.state["errors"], self.state["input"]))
                self.assertIn("followup.txt", self.state["task"])

    def test_change_directory_help_names_the_requested_folder(self):
        for desktop in DESKTOPS:
            for lesson, folder in ((2, "Downloads"), (4, "Documents"), (6, "Downloads")):
                with self.subTest(desktop=desktop, lesson=lesson):
                    self.begin(lesson, desktop, seed=14)
                    state = self.tap("F1")
                    self.assertEqual("cd " + folder, state["coach"]["command"])
                    self.assertIn(folder, state["coach"]["help"])
                    self.assertTrue(state["waitingForInput"])

    def test_no_credit_for_other_location_or_read_or_reformatted_answer(self):
        for desktop in DESKTOPS:
            self.begin(1, desktop)
            self.send("pwd | wc -l" if desktop == "ubuntu" else "pwd | Select-Object -First 0", fail=True)
            self.assertEqual(0, self.state["solved"])
            self.send("Get-Location" if desktop == "windows" else "  pwd   ")
            self.send("ls followup.txt", fail=True)
            self.assertEqual(1, self.state["solved"])
            self.send("Get-ChildItem ." if desktop == "windows" else "ls -l")
            self.send("cat followup.txt", fail=True)
            self.assertEqual(2, self.state["solved"])
            self.solve_step()
            self.assertFalse(self.state["coach"]["command"])
            self.send("cat missing.txt", fail=True)
            self.assertIn("followup.txt", self.state["coach"]["command"])
            self.send("Get-Content .\\followup.txt" if desktop == "windows" else "cat ./followup.txt")
            self.assertTrue(self.state["finished"])
            self.assertEqual(4, self.state["errors"])

    def test_cd_keeps_the_original_prompt_in_the_demo_and_history(self):
        for desktop in DESKTOPS:
            with self.subTest(desktop=desktop):
                home = self.begin(2, desktop, seed=14)
                command = "cd Downloads"
                demo = self.engine.call("selection-demo")["steps"][-1]["state"]
                self.assertEqual(home, self.engine.call("selection-demo-end", session=home["session"]))
                actual = self.send(command)
                for state in (demo, actual):
                    self.assertEqual(home["prompt"] + command, state["history"][-1])
                    self.assertIn("Downloads", state["prompt"])
                self.assertEqual(command, self.tap("Up")["input"])

    def test_unrelated_navigation_and_mistaken_file_changes_are_not_committed(self):
        for desktop in DESKTOPS:
            self.begin(2, desktop, seed=14)
            prompt = self.state["prompt"]
            self.send("cd Documents", fail=True)
            self.assertEqual(prompt, self.state["prompt"])
            self.send("mkdir wrong", fail=True)
            self.send("ls")
            self.assertFalse(any(x.startswith("wrong") for x in self.state["history"]))
            self.assertEqual((0, 2), (self.state["solved"], self.state["errors"]))
            self.send("cd Downloads")
            self.assertNotEqual(prompt, self.state["prompt"])
            self.begin(8, desktop)
            self.solve_step()
            name = "PICKUP-CLOSED"
            self.solve_step()
            self.send("Set-Content handoff.txt ORIGINAL-SAVED" if desktop == "windows" else "echo ORIGINAL-SAVED > handoff.txt",
                      fail=True)
            self.assertIn("первая отметка", self.state["feedback"])
            self.send("cat handoff.txt")
            self.assertEqual(name, self.state["history"][-1])
            self.assertEqual(2, self.state["solved"])
            self.solve_step()
            self.solve_step()
            self.assertEqual([name, "ORIGINAL-SAVED"], self.state["history"][-2:])

    def test_handoff_alternates_replacement_and_preserving_an_existing_line(self):
        for desktop in DESKTOPS:
            covered = set()
            for seed in range(50):
                s = self.begin(8, desktop, seed=seed)
                path = s["cue"]["focus"]
                if path in covered:
                    continue
                covered.add(path)
                self.solve_step()
                original = self.state["history"][-1]
                self.solve_step()
                self.solve_step()
                self.solve_step()
                tail = self.state["history"][-3:]
                if original == "TEST":
                    self.assertNotIn("TEST", tail)
                else:
                    self.assertTrue(original.startswith("OPEN-"), original)
                    self.assertEqual(original, tail[0])
                self.assertEqual(0, self.state["errors"])
                self.assertTrue(self.state["saved"])
                if len(covered) == 6:
                    break
            self.assertEqual(6, len(covered))

    def test_no_start_for_help_key_unrelated_modifiers_or_blank_lines_and_no_held_enter(self):
        for desktop in DESKTOPS:
            self.begin(1, desktop)
            for key in ("F1", "LCtrl", "LAlt", "RShift", "Right", "Enter", "Space", "Enter"):
                s = self.tap(key)
                self.assertTrue(s["waitingForInput"], key)
                self.assertEqual(0, s["errors"])
                self.assertEqual(0, self.advance(1000)["seconds"])
            self.enter("pwz")
            self.assertFalse(self.state["waitingForInput"])
            self.advance(250)
            self.assertTrue(self.key("Enter")["failed"])
            for _ in range(3):
                self.assertEqual(1, self.key("Enter", repeat=True)["errors"])
            self.key("Enter", False)
            self.assertEqual("pwz", self.tap("Up")["input"])
            self.assertEqual("pw", self.tap("Backspace")["input"])
            self.assertTrue(self.engine.call("selection-pause")["paused"])
            self.advance(10000)
            self.assertEqual("pw", self.tap("D")["input"])
            self.engine.call("selection-resume")
            self.advance(750)
            self.tap("D")
            done = self.tap("Enter")
            self.assertEqual((1, 1, 1.0), (done["solved"], done["errors"], done["seconds"]))

    def test_spaces_quotes_tab_completion_history_and_help(self):
        for desktop in DESKTOPS:
            self.begin(3, desktop, seed=1)
            self.solve_step()
            line = self.clue()
            self.send(line.replace('"', ''), fail=True)
            self.assertIn("кавычки", self.state["feedback"])
            prefix, location = line.split('"', 1)
            separator = "\\" if desktop == "windows" else "/"
            folder, filename = location.split(separator, 1)
            self.enter(prefix + folder + separator + filename.split(" ")[0])
            completed = self.tap("Tab")
            self.assertIn(filename.split(" ")[0], completed["input"])
            self.assertIn(".txt", completed["input"])
            self.state = self.tap("Enter")
            self.assertEqual(2, self.state["solved"], completed["input"])
            self.send("Get-Help" if desktop == "windows" else "help")
            self.assertIn("check time", self.state["coach"]["command"])
            self.assertEqual(1, self.state["errors"])
            self.solve_step()
            self.solve_step()
            self.assertEqual(1, self.state["errors"])

    def test_bash_case_and_windows_aliases_and_paths(self):
        self.begin(4)
        self.send("CD Documents", fail=True)
        self.assertIn("регистр", self.state["feedback"])
        self.send("cd documents", fail=True)
        self.send("cd Documents")
        self.assertEqual(1, self.state["solved"])
        self.begin(4, "windows")
        self.send("Set-Location documents")
        folder = self.clue().split()[-1]
        self.send("New-Item -ItemType Directory -Name " + folder.upper())
        self.send("GCI")
        self.send("cd " + folder)
        self.send("md " + self.clue().split()[-1])
        self.assertFalse(self.state["finished"])
        self.solve_step()
        self.assertTrue(self.state["finished"])

    def test_strict_scope_per_platform_and_retry_after_failed_save(self):
        for bogus in ("field-basics-00", "field-basics-11", "field-basics-1", "field-basics-01-windows"):
            with self.assertRaises(EngineError):
                self.engine.call("selection-start", id=bogus)
        self.begin(1)
        for _ in range(3):
            self.solve_step()
        self.path.parent.mkdir(exist_ok=True)
        self.path.mkdir()
        self.solve_step()
        self.assertTrue(self.state["finished"] and self.state["saveError"])
        self.assertFalse(self.state["saved"])
        self.path.rmdir()
        after = self.engine.call("selection-result")
        self.assertTrue(after["saved"] and after["newRecord"])
        self.assertEqual(after, self.engine.call("selection-result"))
        self.assertTrue(self.cards("ubuntu")["terminalLessons"][0]["best"])
        self.assertIsNone(self.cards("windows")["terminalLessons"][0]["best"])
        self.assertIsNone(self.cards("ubuntu")["assignments"][0]["best"])

    def test_each_restart_has_fresh_data_and_the_course_is_replayable(self):
        # The second step in this lesson always names the generated file.
        for desktop in DESKTOPS:
            previous = ""
            for _ in range(12):
                self.begin(3, desktop, seed=None)
                self.solve_step()
                current = self.state["coach"]["command"]
                self.assertNotEqual(previous, current)
                previous = current
            self.begin(3, desktop, seed=-2147483648)
            self.solve_step()
            line = self.clue()
            self.begin(3, desktop, seed=-2147483648)
            self.solve_step()
            self.assertEqual(line, self.clue())

    def test_repeated_lessons_change_review_order_and_log_extent(self):
        for desktop in DESKTOPS:
            for number in (5, 6, 9):
                with self.subTest(desktop=desktop, lesson=number):
                    actions = set()
                    for seed in (0, 1):
                        self.begin(number, desktop, seed=seed)
                        plan = []
                        while not self.state["finished"]:
                            command = self.clue()
                            if number == 9:
                                plan.append(tuple(part for part in command.split() if part.isdigit()))
                            else:
                                plan.append(command.split()[0])
                            self.solve_step()
                        self.assertTrue(self.state["saved"])
                        actions.add(tuple(plan))
                    self.assertEqual(2, len(actions))

    def shown_command(self, command):
        live = self.state
        frames = self.engine.call("selection-demo")["steps"]
        self.assertEqual("", frames[0]["state"]["input"])
        shown = next(s["state"]["input"] for s in frames if s["keys"] == "Enter")
        if live["lessonId"] == "field-basics-03" and any(s["keys"] in ("Tab", "Ctrl + Space") for s in frames):
            # The same path is escaped by Readline or quoted by PSReadLine.
            verb, path = command.split(" ", 1)
            self.assertTrue(path.startswith('"') and path.endswith('"'))
            completed = ("'" + path[1:-1] + "'" if verb == "type"
                         else path[1:-1].replace(" ", "\\ ") + " ")
            self.assertEqual(f"{verb} {completed}", shown)
        else:
            self.assertEqual(command, shown)
        self.assertFalse(frames[-1]["state"]["failed"] or frames[-1]["state"]["saved"])
        self.assertEqual(live, self.engine.call("selection-demo-end", session=live["session"]))
        return frames[-1]["state"]

    def test_practice_examples_and_f1_lead_through_all_missions(self):
        for desktop in DESKTOPS:
            for number in range(1, 11):
                for seed in range(3):
                    with self.subTest(desktop=desktop, mission=number, material=seed):
                        self.begin(number, desktop, group="terminal", seed=seed)
                        self.assertIsNone(self.state["coach"])
                        self.assertNotIn("↵", self.state["hint"])
                        for _ in range(25):
                            if self.state["finished"]:
                                break
                            if self.state["following"]:
                                before = self.state
                                frames = self.engine.call("selection-demo")["steps"]
                                self.assertTrue(any(frame["keys"] == "Ctrl + C" for frame in frames))
                                self.assertTrue(any("23:04 READY" in row for row in frames[-1]["state"]["history"]))
                                self.assertEqual(before, self.engine.call("selection-demo-end", session=before["session"]))
                                self.state = self.advance(1600)
                                self.state = self.tap("LCtrl", "C")
                                self.assertEqual(frames[-1]["state"]["solved"], self.state["solved"])
                                continue
                            self.enter("not-a-command")
                            self.state = self.tap("LShift", "Left")
                            draft = (self.state["input"], self.state["caret"], self.state["inputAnchor"])
                            if "↵" not in self.state["hint"]:
                                self.state = self.tap("F1")
                            self.assertEqual(draft, (self.state["input"], self.state["caret"], self.state["inputAnchor"]))
                            command, explanation = self.state["hint"].split("  ↵  ·  ")
                            self.assertTrue(command and explanation)
                            shown = self.shown_command(command)
                            self.state = self.tap("Esc")
                            self.send(command)
                            self.assertEqual(shown["solved"], self.state["solved"])
                            self.assertEqual(shown["task"], self.state["task"])
                        self.assertTrue(self.state["saved"], (number, self.state["task"], self.state["hint"]))
                        self.assertEqual(0, self.state["errors"])

    def test_lessons_show_the_active_step_with_a_partial_input_or_error(self):
        for desktop in DESKTOPS:
            for number in range(1, 11):
                with self.subTest(desktop=desktop, lesson=number):
                    self.begin(number, desktop, seed=number + 210)
                    for step in range(self.state["total"]):
                        if step == 1:
                            self.send("unknown-command", fail=True)
                        self.enter("pw")
                        self.state = self.tap("LShift", "Left")
                        command = self.clue()
                        self.assertEqual("pw", self.state["input"])
                        self.assertEqual(step + 1, self.shown_command(command)["solved"])
                        self.state = self.tap("Esc")
                        self.send(command)
                    self.assertTrue(self.state["finished"] and self.state["saved"])
                    self.assertEqual(1, self.state["errors"])

    def test_examples_follow_away_folders_and_equivalent_quoted_commands(self):
        for desktop in DESKTOPS:
            home = self.begin(1, desktop, group="terminal")["prompt"]
            self.send("cd inventory")
            self.assertNotEqual(home, self.state["prompt"])
            demo = self.engine.call("selection-demo")["steps"]
            self.assertEqual(self.state["prompt"], demo[0]["state"]["prompt"])
            self.assertEqual(home, demo[-1]["state"]["prompt"])
            self.assertEqual(self.state, self.engine.call("selection-demo-end", session=self.state["session"]))
            self.send(demo[-2]["state"]["input"])
            self.assertEqual(home, self.state["prompt"])

            self.send('cat "intake.tsv"')
            self.send("mkdir review")
            self.state = self.tap("F1")
            command = self.state["hint"].split("  ↵")[0]
            self.assertIn("review/intake.txt", command)
            self.assertEqual(2, self.shown_command(command)["solved"])
            self.send(command)
            self.assertEqual(2, self.state["solved"])

    def test_final_demo_shows_result_but_does_not_save_or_expose_partial_input(self):
        for desktop in DESKTOPS:
            self.begin(1, desktop)
            for _ in range(3):
                self.solve_step()
            self.enter("ca")
            demo = self.engine.call("selection-demo")["steps"]
            self.assertEqual("", demo[0]["state"]["input"])
            self.assertEqual("Enter", demo[-2]["keys"])
            final = demo[-1]["state"]
            self.assertIn("Downloads", final["history"][-1])
            self.assertFalse(final["finished"] or final["saved"] or final["failed"])
            self.assertEqual(self.state, self.engine.call("selection-demo-end", session=self.state["session"]))
            self.assertFalse(self.cards(desktop)["terminalLessons"][0]["best"])

    def test_copy_and_rename_paths_match_the_active_lesson_and_not_the_catalog_sample(self):
        for desktop in DESKTOPS:
            for seed in (14, 1, 5, 13, 0, 6):
                self.begin(3, desktop, seed=seed)
                read = "type " if desktop == "windows" else "cat "
                paths = []
                for _ in range(4):
                    actual = self.clue()
                    if actual.startswith(read + '"'):
                        paths.append(actual)
                    self.solve_step()
                self.assertTrue(any(actual in self.state["coach"]["keys"] for actual in paths), paths)
