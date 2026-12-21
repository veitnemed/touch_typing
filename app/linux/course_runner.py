"""Run course submissions in a WASI sandbox. Never run learner code natively."""
import json
import os
from pathlib import Path
import subprocess
import sys

from course_data import MAX_CODE

TIME_LIMIT = 7
MAX_OUTPUT = 12_288
WORKER = Path(__file__).with_name("course_worker.py")
RUNTIME = Path(__file__).with_name("course-runtime")


def runtime_ready(runtime=RUNTIME):
    runtime = Path(runtime)
    libraries = runtime / "pywasmtime" / "wasmtime"
    return (runtime / "python.wasm").is_file() and (libraries / "__init__.py").is_file()


def run_code(source, checks=None, *, runtime=RUNTIME, timeout=TIME_LIMIT):
    if not source.strip():
        return {"status": "empty", "detail": "Введите код перед запуском."}
    if len(source.encode("utf-8")) > MAX_CODE:
        return {"status": "too_long", "detail": "Код не должен превышать 16 КиБ."}
    if not runtime_ready(runtime):
        return {"status": "unavailable", "detail": "Проверка кода недоступна: в этой сборке нет изолированного Python."}
    message = json.dumps({"source": source, "checks": checks}, ensure_ascii=False)
    args = [sys.executable, "-IB", str(WORKER), str(Path(runtime).resolve())]
    env = {"LANG": "C.UTF-8"}
    flags = 0
    if sys.platform == "win32":
        env = {key: os.environ[key] for key in ("SystemRoot", "TEMP", "TMP") if key in os.environ}
        args[:1] = [str(Path(sys.executable).with_name("python.exe")), "-X", "utf8"]
        flags = subprocess.CREATE_NO_WINDOW
    # The worker process does not need the desktop session, login credentials,
    # proxies, project PATH or settings. WASI additionally sees an empty env.
    try:
        completed = subprocess.run(
            args, input=message, encoding="utf-8", errors="replace", timeout=timeout,
            capture_output=True, check=False, env=env, creationflags=flags,
        )
    except subprocess.TimeoutExpired:
        return {"status": "timeout", "detail": "Превышено время выполнения. Проверьте, завершается ли программа."}
    except OSError:
        return {"status": "unavailable", "detail": "Не удалось запустить изолированный Python."}
    if completed.returncode != 0:
        return {"status": "unavailable", "detail": "Изолированный Python завершился нештатно. Код не исполнялся вне него."}
    try:
        result = json.loads(completed.stdout)
        if not isinstance(result, dict) or result.get("status") not in {
            "ran", "accepted", "failed", "error", "timeout", "output_limit", "unavailable",
        }:
            raise ValueError("Неверный ответ исполнителя.")
        return result
    except ValueError:
        return {"status": "unavailable", "detail": "Изолированный Python не вернул результат."}
