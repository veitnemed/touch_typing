#!/usr/bin/env bash
# Work only with the Ubuntu tarball from this run. No network during the course.
set -euo pipefail

artifacts="$RUNNER_TEMP/desktop-archives"
proof="$RUNNER_TEMP/desktop-course-proof"
mkdir -p "$proof"
test "$(git rev-parse HEAD)" = "$PRODUCT_SHA"
test "$(cat "$artifacts/SOURCE-SHA.txt")" = "$PRODUCT_SHA"
version="$(cat "$artifacts/VERSION")"
name="touch-typing-v$version-linux-x64.tar.gz"
(cd "$artifacts" && grep -F "  $name" SHA256SUMS.txt | sha256sum -c -)
archive="$artifacts/$name"
tar -xzf "$archive" -C "$RUNNER_TEMP"
root="$RUNNER_TEMP/touch-typing-linux-x64"
test "$(cat "$root/BUILD_SHA")" = "$PRODUCT_SHA"
test "$(cat "$root/VERSION")" = "$version"
cp "$artifacts"/{SOURCE-SHA.txt,SHA256SUMS.txt} "$proof/"
export PYTHONPATH="$root:$PWD/app/linux/tests:$PWD" PYTHONSAFEPATH=1 PYTHONNOUSERSITE=1
export TOUCH_TYPING_ENGINE="$root/engine/TouchTyping.Engine" NABIRASHKA_UPDATE_OFFLINE=1

for check in installed_files known_lesson edited_start; do
    mkdir -p "$proof/$check"
    cp "$proof/SOURCE-SHA.txt" "$proof/$check/"
    xvfb-run -a -s "-screen 0 1440x900x24 -nolisten tcp" dbus-run-session -- \
        /usr/bin/python3 -B "app/linux/tests/check_$check.py" "$archive" "$proof/$check"
done

/usr/bin/python3 -B - "$root" "$proof" <<'PY'
import os
from pathlib import Path
import sys

from app import check

bundle, proof = map(Path, sys.argv[1:])
for width, height in ((1140, 710), (720, 600)):
    os.environ.update(COURSE_QA_WIDTH=str(width), COURSE_QA_HEIGHT=str(height))
    check.check_gtk(bundle, proof / str(width), ("capture_reader",), str(width))
os.environ.pop("COURSE_QA_WIDTH")
os.environ.pop("COURSE_QA_HEIGHT")
for scale in ("compact", "100", "125"):
    os.environ["TT_COURSE_SCALE"] = scale
    check.check_gtk(bundle, proof / scale, ("test_course_route_x11",), scale)
PY
/usr/bin/python3 -B app/linux/tests/check_course_continuity.py "$proof/replay"
