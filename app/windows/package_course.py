"""Package the offline reader, a private Tk host and the isolated Windows WASI runner."""
from hashlib import sha256
from io import BytesIO
from pathlib import Path
import shutil
import sys
import tarfile

APP = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(APP / "linux"))
from prepare_course_runtime import get, main as prepare_runtime

HOST = ("https://github.com/astral-sh/python-build-standalone/releases/download/20261215/"
        "cpython-3.13.18%2B20261215-x86_64-pc-windows-msvc-install_only_stripped.tar.gz")
DIGEST = "8eeb270d51cc9cd544cb6c314719f170b251859b61016ec7915494d016ef5932"


def package(target):
    target.mkdir()
    data = get(HOST, sha256, bytes.fromhex(DIGEST))
    with tarfile.open(fileobj=BytesIO(data), mode="r:gz") as archive:
        for item in archive:
            if item.name.startswith(("python/Lib/site-packages/", "python/Scripts/",
                                     "python/Lib/ensurepip/", "python/Lib/venv/")):
                continue
            if item.isfile() and not item.name.endswith(".pyc"):
                archive.extract(item, target, filter="data")
                # Keep empty stdlib package markers importable in a stage
                # whose contract requires every file to be nonempty.
                if not item.size and item.name.endswith(".py"):
                    (target / item.name).write_bytes(b"\n")
    (target / "HOST.txt").write_text(HOST + "\n" + DIGEST + "\n", encoding="ascii")
    prepare_runtime(target / "course-runtime", "windows-x64")
    for name in ("dataclasses_course.json", "course_worker.py", "course_runner.py", "course_data.py"):
        shutil.copyfile(APP / "linux" / name, target / name)
    shutil.copyfile(APP / "windows/course_reader.py", target / "reader.py")
    for name in ("python/pythonw.exe", "python/python.exe", "python/LICENSE.txt",
                 "python/DLLs/_tkinter.pyd", "python/tcl/tcl8.6/init.tcl", "python/tcl/tk8.6/tk.tcl",
                 "course-runtime/pywasmtime/wasmtime/win32-x86_64/_wasmtime.dll"):
        if not (target / name).is_file():
            raise ValueError(f"Missing Windows course dependency: {name}")


if __name__ == "__main__":
    package(Path(sys.argv[1]).resolve())
