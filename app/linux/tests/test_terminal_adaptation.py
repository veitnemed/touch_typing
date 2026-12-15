"""Material selection after a real shell command. No authoring hints for independent trials."""
import test_terminal_basics as course
import test_live_adaptation as other
from test_selection_live import EditorCase


class TerminalAdaptationTests(EditorCase):
    enter = course.BasicsTests.enter
    send = course.BasicsTests.send
    rows = other.LiveAdaptationTests.rows

    def begin(self, seed=1, desktop="ubuntu", *, number=7, practice=True, recall=True, section="basics"):
        self.state = self.engine.call("selection-start", id=f"field-{section}-{number:02}",
                                      verifyClock=True, desktopProfile=desktop, seed=seed,
                                      practiceSeconds=600 if practice else 0, recall=recall)
        return self.state

    def search(self, profile):
        if profile == "windows":
            return ("Select-String -Path guest-list.txt -Pattern STAFF",
                    "Select-String -Path guest-list.txt -Pattern PENDING",
                    r"Select-String -Path ..\Downloads\front-desk.log -Pattern 'GUIDE ARRIVES' -SimpleMatch",
                    r"Select-String -Path 'visitor cards\issued.txt' -Pattern 'MAP [B]' -SimpleMatch")
        return ("grep -i STAFF guest-list.txt", "grep PENDING guest-list.txt",
                "grep -F 'GUIDE ARRIVES' ../Downloads/front-desk.log",
                "grep -F 'MAP [B]' 'visitor cards/issued.txt'")

    def test_change_only_the_next_material_after_error_in_the_second_lookup(self):
        for profile in ("ubuntu", "windows"):
            for mistake in (False, True):
                with self.subTest(profile=profile, wrong=mistake):
                    self.assertIn("STAFF", self.begin(desktop=profile)["task"])
                    for i, line in enumerate(self.search(profile)):
                        if mistake and i == 1:
                            task = self.state["task"]
                            self.send("badcmd", fail=True)
                            self.assertEqual(task, self.state["task"])
                        self.advance(800)
                        self.send(line)
                    self.assertIn("RETURNED" if mistake else "SPARE", self.state["task"])
                    result = self.engine.call("selection-finish")["practice"]
                    self.assertEqual((4, int(mistake), int(not mistake)),
                                     (result["solved"], result["errors"], result["independent"]))
            self.assertEqual("2", self.rows()[profile + "/field-basics-07/grep"]["Priority"])

    def test_profile_stores_shapes_not_input_and_keeps_each_desktop_isolated(self):
        self.assertIn("SPARE", self.begin(seed=5)["task"])
        self.send("grep SPARE 'service intake.txt'")
        for _ in range(2):
            self.send("badcmd private.path", fail=True)
        self.engine.call("selection-leave")
        key = "ubuntu/field-basics-07/grep-literal"
        row = self.rows()[key]
        self.assertEqual(("2", "2"), (row["Material"], row["Priority"]))
        for text in ("private", "service", "intake", "shift.log", "badcmd", "repair"):
            self.assertNotIn(text, str(row))
        self.engine = self.open()
        self.begin(desktop="windows")
        for line in self.search("windows"):
            self.send(line)
        self.engine.call("selection-finish")
        self.assertEqual({key: row}, self.rows())
        # Two ordinary word lookups on a different material do not
        # lower the priority of a failed phrase lookup.
        self.begin(seed=14)
        self.send("grep FREE slots.txt")
        self.send("grep RESERVED slots.txt")
        self.engine.call("selection-finish")
        self.assertEqual({key: row}, self.rows())
        # Same shape and new data are not sufficient either.
        self.begin(seed=1)
        for line in self.search("ubuntu")[:3]:
            self.send(line)
        self.engine.call("selection-finish")
        self.assertEqual({key: row}, self.rows())
        # A different situation, reached without opening help.
        self.begin(seed=14)
        self.send("grep FREE slots.txt")
        self.send("grep RESERVED slots.txt")
        self.send("grep -F 'CHECK IN' '../Documents/counter logs/pickup.log'")
        self.engine.call("selection-finish")
        self.assertEqual("1", self.rows()[key]["Priority"])

    def test_guided_single_and_unfinished_demo_do_not_create_error_signals(self):
        self.begin(practice=False)
        self.send("badcmd", fail=True)
        self.engine.call("selection-leave")
        self.assertFalse(self.rows())
        self.begin(recall=False)
        self.send(self.search("ubuntu")[0])
        self.engine.call("selection-leave")
        self.assertFalse(self.rows())
        self.begin()
        token = self.state["session"]
        preview = self.engine.call("selection-demo", session=token)
        self.assertTrue(preview["steps"])
        self.engine.call("selection-demo-end", session=token)
        self.engine.call("selection-leave")
        self.assertFalse(self.rows())

    def test_print_location_and_list_contents_are_separate_operations(self):
        self.begin(seed=14, number=1)
        self.send("pwd")
        self.send("badcmd", fail=True)
        self.send("ls")
        self.engine.call("selection-leave")
        key = "ubuntu/field-basics-01/location-list"
        self.assertEqual("2", self.rows()[key]["Priority"])
        self.assertNotIn("ubuntu/field-basics-01/location-where", self.rows())

    def test_skip_optional_reads_and_recover_at_the_visible_filter(self):
        for profile in ("ubuntu", "windows"):
            win = profile == "windows"
            wrong = ("Select-String -Pattern '[' -Path registrations.log | Set-Content attendance/active.txt"
                     if win else "grep -E '[' registrations.log > attendance/active.txt")
            right = ("Get-Content registrations.log | Select-String -SimpleMatch 'ACTIVE ' | Set-Content attendance/active.txt"
                     if win else "grep -F 'ACTIVE ' registrations.log > attendance/active.txt")
            for inspect in (False, True):
                with self.subTest(profile=profile, inspect=inspect):
                    self.begin(seed=0, desktop=profile, section="terminal", number=5)
                    self.assertIn("ACTIVE", self.state["task"])
                    if inspect:
                        for path in ("desk/conditions.txt", "registrations.log"):
                            self.send(("Get-Content " if win else "cat ") + path)
                    self.send(wrong, fail=True)
                    self.assertEqual(0, self.state["solved"])
                    self.assertEqual(1, self.send(right)["solved"])
                    result = self.engine.call("selection-finish")["practice"]
                    faults = {r["id"]: r["errors"] for r in result["skills"] if r["errors"]}
                    self.assertEqual({"grep": 1}, faults)
                    keys = {key for key in self.rows() if key.startswith(profile + "/")}
                    self.assertEqual({profile + "/field-terminal-05/grep-literal"}, keys)

    def test_empty_pipeline_neither_moves_receipt_nor_practices_a_search(self):
        self.begin(seed=2, desktop="windows", section="terminal", number=8)
        for command in ("Get-Content desk/instructions.txt",
                        "New-Item -ItemType Directory -Path DEPOT-793",
                        "Get-Content parts/header.txt,parts/cargo.txt | Set-Content DEPOT-793/manifest.txt",
                        "Get-Content DEPOT-793/manifest.txt | Measure-Object -Line | "
                        "Select-Object -ExpandProperty Lines | Set-Content DEPOT-793/count.txt"):
            self.send(command)
        self.assertIn("STAMP", self.state["task"])
        self.assertEqual(3, self.state["solved"])
        self.send("New-Item empty.txt")
        move = "Move-Item -Force desk/STUB-463.txt DEPOT-793/receipt.txt"
        self.send("Get-Content empty.txt | Select-String -Path vault/stub.txt -Pattern 'STAMP ' | " + move)
        self.assertEqual(3, self.state["solved"])
        self.assertEqual(4, self.send(move)["solved"])
        self.assertIn("STAMP", self.state["task"])
        skills = self.engine.call("selection-finish")["practice"]["skills"]
        self.assertEqual(0, sum(r["solved"] for r in skills if r["id"] == "grep"))
        self.assertEqual(1, sum(r["solved"] for r in skills if r["id"] == "mv"))
        self.assertFalse(self.rows())
