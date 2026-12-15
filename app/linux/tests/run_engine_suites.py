"""Keep successful runs compact, but name every omitted check."""
import os
import sys
import unittest


def run(suite, *, strict, stream):
    result = unittest.TextTestRunner(stream=stream, verbosity=0).run(suite)
    for case, reason in result.skipped:
        print(f"SKIP {case.id()} — {reason}", file=stream)
    if not result.testsRun:
        print("Нет выполненных проверок.", file=stream)
        return False
    if strict and result.skipped:
        print("В приёмочной сборке есть пропуски.", file=stream)
        return False
    return result.wasSuccessful()


if __name__ == "__main__":
    tests = unittest.defaultTestLoader.loadTestsFromNames(sys.argv[1:])
    required = os.environ.get("TOUCH_TYPING_REQUIRE_FULL_SUITE") == "1"
    sys.exit(0 if run(tests, strict=required, stream=sys.stderr) else 1)
