"""A separate process hosting CPython WebAssembly.

Only the input stream and bounded output streams are passed through to WASI.
There are no preopened directories (not even the course's own directory),
environment variables, sockets, or inherited descriptors. CPython's library
is built into the pinned Wasm module. Failure is closed, with no native fallback.
"""
import hashlib
import json
import math
from pathlib import Path
import signal
import sys
import tempfile

if sys.platform != "win32":
    import resource

WASM_SHA256 = "e5dc5a398b07b54ea8fdb503bf68fb583d533f10ec3f930963e02b9505f7a763"
LIMIT = 12_288
FUEL = 2_000_000_000
MEMORY = 96 * 1024 * 1024
RECORD = "__NABIRASHKA_RESULT__="

GUEST_CHECK = '''
import contextlib, io, json, traceback, types, sys

class LimitedText(io.TextIOBase):
    def __init__(self):
        self.size = 0

    def write(self, text):
        self.size += len(text)
        if self.size > 12288:
            raise ValueError("Слишком много вывода")
        return len(text)

def lesson_expect_error(name, function):
    try:
        function()
    except Exception as exc:
        return any(cls.__name__ == name for cls in type(exc).__mro__)
    return False

def run_checks(source, checks):
    code = compile(source, "<решение>", "exec")
    results = []
    for check in checks:
        # A real module makes dataclasses with postponed annotations work.
        module = types.ModuleType("learner_solution")
        sys.modules[module.__name__] = module
        ns = module.__dict__
        ns["lesson_expect_error"] = lesson_expect_error
        with contextlib.redirect_stdout(LimitedText()):
            exec(code, ns)
            value = eval(check, ns)
            # Convert within the guest. The host compares these to the answer key.
            value = json.loads(json.dumps(value, allow_nan=False))
        results.append(value)
    return results

try:
    verdict = {"values": run_checks(SOURCE, EXPRESSIONS)}
except Exception as exc:
    frames = [frame for frame in traceback.extract_tb(exc.__traceback__) if frame.filename == "<решение>"]
    error = "".join(traceback.format_exception_only(type(exc), exc)).strip()
    verdict = {"error": error, "trace": "".join(traceback.format_list(frames)) + error}
print("__NABIRASHKA_RESULT__=" + json.dumps(verdict, ensure_ascii=False, allow_nan=False))
'''


def equal(left, right):
    if type(left) in {int, float} and type(right) in {int, float}:
        return left == right or (float in (type(left), type(right)) and math.isclose(left, right, rel_tol=1e-8, abs_tol=1e-10))
    if type(left) is not type(right):
        return False
    if isinstance(right, list):
        return len(left) == len(right) and all(equal(a, b) for a, b in zip(left, right))
    if isinstance(right, dict):
        return left.keys() == right.keys() and all(equal(left[k], right[k]) for k in right)
    return left == right


def sample_result(stdout, stderr, code):
    if code != 0 or stderr:
        return {"status": "error", "detail": (stderr or "Программа завершилась с ошибкой.").strip(),
                "output": stdout}
    return {"status": "ran", "output": stdout}


def grade_result(stdout, stderr, code, checks):
    line = stdout.splitlines()[-1] if stdout.splitlines() else ""
    if code or not line.startswith(RECORD):
        return {"status": "error", "detail": (stderr or "Решение не вернуло результат проверки.").strip()}
    result = json.loads(line[len(RECORD):])
    if not isinstance(result, dict):
        raise ValueError("Неверный результат")
    if result.get("error"):
        return {"status": "error", "detail": str(result.get("trace") or result["error"])}
    values = result.get("values")
    if not isinstance(values, list) or len(values) != len(checks):
        raise ValueError("Не получены все результаты")
    cases = [{"label": check["label"], "passed": equal(value, check["expected"])}
             for value, check in zip(values, checks)]
    for case, value, check in zip(cases, values, checks):
        if not case["passed"]:
            def short(item):
                value_text = json.dumps(item, ensure_ascii=False)
                return value_text if len(value_text) <= 165 else value_text[:162] + "…"
            return {"status": "failed", "cases": cases,
                    "detail": f"Первое расхождение: {case['label']}",
                    "comparison": f"Получено:  {short(value)}\nОжидалось: {short(check['expected'])}"}
    return {"status": "accepted", "cases": cases}


def invoke(runtime, source, checks):
    sys.path.insert(0, str(runtime / "pywasmtime"))
    import wasmtime as w

    wasm = runtime / "python.wasm"
    if wasm.stat().st_size != 26_267_204 or hashlib.sha256(wasm.read_bytes()).hexdigest() != WASM_SHA256:
        return {"status": "unavailable", "detail": "Учебный Python не прошёл проверку целостности."}
    config = w.Config()
    config.consume_fuel = True
    with w.Engine(config) as engine, w.Module.from_file(engine, wasm) as module, w.Linker(engine) as linker:
        linker.define_wasi()
        program = source
        if checks is not None:
            expressions = [check["expression"] for check in checks]
            program = f"SOURCE = {source!r}\nEXPRESSIONS = {expressions!r}\n{GUEST_CHECK}"

        # Unix uses RLIMIT_FSIZE, Windows uses bounded in-memory sinks.
        timed_out = False
        trapped = False
        with tempfile.TemporaryDirectory(prefix="nabirashka-course-") as directory:
            # stdin_file is a single read-only descriptor, not a preopened path.
            path = Path(directory) / "stdin"
            # The input is populated before enforcing the output limit; the
            # 16 KiB solution and instructor harness can be larger than a log.
            path.write_text(program, encoding="utf-8", newline="\n")
            output_file, error_file = Path(directory) / "stdout", Path(directory) / "stderr"
            wasi = w.WasiConfig()
            wasi.argv = ["python", "-I", "-S", "-u", "-"]
            wasi.env = []
            wasi.stdin_file = path
            if sys.platform == "win32":
                out, err = bytearray(), bytearray()

                def receive(target, data):
                    target.extend(data[:LIMIT - len(target)])
                    return len(data)

                wasi.stdout_custom = lambda data: receive(out, data)
                wasi.stderr_custom = lambda data: receive(err, data)
            else:
                wasi.stdout_file = output_file
                wasi.stderr_file = error_file
            with w.Store(engine) as store:
                store.set_limits(memory_size=MEMORY, table_elements=100_000, instances=1, tables=4, memories=1)
                store.set_fuel(FUEL)
                store.set_wasi(wasi)
                exit_code = 0
                try:
                    # Wasmtime first maps CPython's fixed initial pages; set
                    # the file limit just before the guest reads source.
                    instance = linker.instantiate(store, module)
                    if sys.platform != "win32":
                        resource.setrlimit(resource.RLIMIT_FSIZE, (LIMIT, LIMIT))
                        signal.signal(signal.SIGXFSZ, signal.SIG_IGN)
                    instance.exports(store)["_start"](store)
                except w.ExitTrap as exit_trap:
                    exit_code = exit_trap.code
                except w.Trap:
                    timed_out = store.get_fuel() == 0
                    trapped = not timed_out
            if sys.platform == "win32":
                stdout, stderr = bytes(out), bytes(err)
            else:
                stdout = output_file.read_bytes()
                stderr = error_file.read_bytes()
        if len(stdout) >= LIMIT or len(stderr) >= LIMIT or len(stdout) + len(stderr) > LIMIT:
            return {"status": "output_limit", "detail": "Слишком много вывода. Сократите объём печати.",
                    "output": stdout.decode("utf-8", errors="replace")}
        if timed_out:
            return {"status": "timeout", "detail": "Превышен лимит выполнения. Проверьте, завершается ли программа."}
        if trapped:
            return {"status": "error", "detail": "Выполнение прервано пределом песочницы."}
        stdout = stdout.decode("utf-8", errors="replace")
        stderr = stderr.decode("utf-8", errors="replace")
        if checks is None:
            return sample_result(stdout, stderr, exit_code)
        return grade_result(stdout, stderr, exit_code, checks)


def main():
    try:
        line = sys.stdin.read(196_608)
        request = json.loads(line)
        result = invoke(Path(sys.argv[1]), request["source"], request["checks"])
    except (OSError, ImportError, ValueError, TypeError, KeyError, RuntimeError):
        result = {"status": "unavailable", "detail": "Не удалось получить результат изолированного Python."}
    json.dump(result, sys.stdout, ensure_ascii=False)


if __name__ == "__main__":
    main()
