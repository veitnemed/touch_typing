"""Direct launch from an edited set via the Ubuntu desktop UI, without a test engine."""
from pathlib import Path
import os
import sys
from tempfile import TemporaryDirectory
from xml.etree import ElementTree as ET

from Xlib import display
from check_installed_launch import install, installed_home, launch, picture, press, wait_for
from check_public_handoff import accessible, name_present
from check_installed_classic import next_char, reach, stream
from check_known_lesson import write, check_editor


def focus(name):
    wait_for(lambda: any(active and n == name for n, active in accessible()), "No focus on " + name)


def run(archive, proof):
    original = "desk line " * 39 + "last line"
    changed = original + "x"
    assert len(original) == 399 and len(changed) == 400
    server = display.Display()
    with TemporaryDirectory(prefix="Правка в наборе ") as root:
        home = Path(root) / "profile"
        env = installed_home(home)
        env["GTK_A11Y"] = "atspi"
        app, menu, desktop = install(archive, home, env)
        assert (app.parent / "BUILD_SHA").read_bytes() == (proof / "SOURCE-SHA.txt").read_bytes()
        path = home / "data/TouchTypingStudio/progress.xml"

        def confirm_text(expected, rejected):
            profile = ET.parse(path)
            lines = [element.text for element in profile.iter() if element.text]
            assert expected in lines and rejected not in lines, "profile should contain the saved text"
            assert not profile.findtext("ClassicTypingDraft")
            return profile.findall("Results/TypingResult")

        with launch(server, menu, env, app) as window:
            reach(server, "Редактор упражнений")
            press(server, "Return")
            reach(server, "Тексты и символы")
            press(server, "Return")
            reach(server, "Название набора печати")
            write(server, "direct")
            reach(server, "Содержимое набора печати")
            write(server, original)
            press(server, "Control_L", "s")
            focus("Начать печать")
            window.configure(width=960, height=600)
            server.sync()
            wait_for(lambda: window.get_geometry().width == 960, "compact editor missing")
            check_editor(window)
            picture(window, proof / "01-saved.png")
            assert not confirm_text(original, changed)
            for _ in range(2):
                press(server, "Shift_L", "Tab")
            focus("Содержимое набора печати")
            press(server, "Control_L", "End")
            write(server, "x")
            press(server, "Control_L", "Tab")
            focus("Сохранить набор")
            for count, label in enumerate(("Начать печать", "Объём и таймер", "True Type"), 1):
                for _ in range(count):
                    press(server, "Tab")
                focus(label)
                press(server, "Return")
                focus("Сохранить набор")
                check_editor(window)
                picture(window, proof / f"02-unsaved-{count}.png")
                assert name_present("Набор изменён")
                assert not confirm_text(original, changed)
                print("PASS old copy blocked", label, flush=True)
            press(server, "Control_L", "s")
            focus("Начать печать")
            check_editor(window)
            assert not name_present("Набор изменён")
            assert not confirm_text(changed, original)
            picture(window, proof / "03-committed.png")
            press(server, "Return")
            first = wait_for(stream, "immediate launch failed")
            assert first[:3] == (0, 400, "d"), first
            picture(window, proof / "04-immediate.png")
            for i, char in enumerate(changed):
                if i == 399:
                    wait_for(lambda: stream() and stream()[:3] == (399, 400, "x"), "last edit is missing")
                    picture(window, proof / "05-last.png")
                assert next_char(server, i, 400, text=changed) == char
            wait_for(lambda: name_present("Результат"), "no result")
            picture(window, proof / "06-result.png")
        with launch(server, desktop, env, app) as reopened:
            picture(reopened, proof / "07-reopened.png")
            result, = confirm_text(changed, original)
            assert [result.findtext(k) for k in ("Count", "Errors", "Completed")] == ["400", "0", "true"]
        print("PASS Ctrl+S and Enter launched the edited 400 characters, including the final x, one result", flush=True)
    server.close()


if __name__ == "__main__":
    assert Path(os.environ["XAUTHORITY"]).parent.name.startswith("xvfb-run.")
    run(Path(sys.argv[1]), Path(sys.argv[2]))
