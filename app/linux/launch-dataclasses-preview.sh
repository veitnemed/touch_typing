#!/usr/bin/env bash
# Portable experimental release: no installation, automatic update or old-profile changes.
set -euo pipefail
bundle=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
data_home=${XDG_DATA_HOME:-"$HOME/.local/share"}
export NABIRASHKA_DEV_PROFILE="$data_home/TouchTypingStudio/dataclasses-preview"
export XDG_DATA_HOME="$NABIRASHKA_DEV_PROFILE"
export NABIRASHKA_UPDATE_OFFLINE=1
export NABIRASHKA_COURSE_PREVIEW=1
export TOUCH_TYPING_ENGINE="$bundle/engine/TouchTyping.Engine"
exec /usr/bin/python3 -B "$bundle/touch_typing.py" "$@"
