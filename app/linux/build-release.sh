#!/usr/bin/env bash
set -euo pipefail

source_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
if [[ $# != 1 ]]; then
    echo "Использование: $0 ПАПКА_СБОРКИ" >&2
    exit 2
fi
target=$(realpath -m -- "$1")
if [[ -e "$target" ]]; then
    echo "Укажите новую папку сборки." >&2
    exit 2
fi

runtime=${TOUCH_TYPING_RUNTIME:-linux-x64}
dotnet_exe=${TOUCH_TYPING_DOTNET:-dotnet}
python_exe=${TOUCH_TYPING_PYTHON:-python3}
mkdir -p -- "$target"
"$dotnet_exe" publish "$source_dir/engine/TouchTyping.Engine.csproj" -c Release -r "$runtime" \
    --self-contained -p:DebugType=none -p:DebugSymbols=false -o "$target/engine"
runtime_version=$("$python_exe" - "$target/engine/TouchTyping.Engine.deps.json" "$runtime" <<'PY'
import json
import sys
with open(sys.argv[1], encoding="utf-8") as file:
    libraries = json.load(file)["libraries"]
prefix = "runtimepack.Microsoft.NETCore.App.Runtime." + sys.argv[2] + "/"
print(next(name.removeprefix(prefix) for name in libraries if name.startswith(prefix)))
PY
)
packages=${NUGET_PACKAGES:-"$HOME/.nuget/packages"}
runtime_package="$packages/microsoft.netcore.app.runtime.$runtime/$runtime_version"
cp -- "$runtime_package/LICENSE.TXT" "$runtime_package/THIRD-PARTY-NOTICES.TXT" "$target/engine/"
install -m 755 -- "$source_dir/install.sh" "$target/"
install -m 644 -- "$source_dir/../../VERSION" "$source_dir/runtime-files.txt" "$target/"
while read -r mode file; do
    install -m "$mode" -- "$source_dir/$file" "$target/$file"
done < "$source_dir/runtime-files.txt"
git -C "$source_dir" rev-parse HEAD > "$target/BUILD_SHA"
"$python_exe" "$source_dir/prepare_course_runtime.py" "$target/course-runtime" "$runtime"
install -m 644 -- "$source_dir"/result-*.png "$target/"
install -d -- "$target/arcade"
install -m 644 -- "$source_dir/../assets/arcade/"*.png "$source_dir/../assets/arcade/desk-references.txt" "$target/arcade/"
install -d -- "$target/sound"
install -d -- "$target/web"
install -m 644 -- "$source_dir/../assets/web/"{cinema,lake,night}.jpg "$target/web/"
install -d -- "$target/aircheck"
install -m 644 -- "$source_dir/../assets/aircheck/"{wgn09.air,README.md,chronicle.json} "$target/aircheck/"
install -m 644 -- "$source_dir/../assets/sound/"{*.wav,*.txt,README.md} "$target/sound/"
install -d -- "$target/fonts"
font_assets="$source_dir/../assets/fonts"
install -m 644 -- "$font_assets"/Roboto-{Regular,Medium,Bold}.ttf "$font_assets/OFL.txt" "$font_assets/ROBOTO-SOURCE.txt" "$target/fonts/"
install -m 644 -- "$font_assets"/PixelifySans{.ttf,-OFL.txt} "$target/fonts/"
install -m 644 -- "$font_assets"/DejaVuSansMono{.ttf,-LICENSE.txt} "$target/fonts/"

mkdir -p -- "$target/qa/fixtures"
install -m 644 -- "$source_dir/tests/test_terminal_practical.py" "$source_dir/tests/test_terminal_powershell.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/fixtures/preview9-original-terminal-course.xml.gz" "$target/qa/fixtures/"
install -m 644 -- "$source_dir/tests/fixtures/preview7-original-csv-context.xml.gz" "$target/qa/fixtures/"
install -m 644 -- "$source_dir/tests/fixtures/preview7-original-quick-open-typo.xml.gz" "$target/qa/fixtures/"
install -m 644 -- "$source_dir/tests/test_live_missions.py" "$source_dir/tests/test_practice.py" "$source_dir/tests/test_lab_window.py" "$source_dir/tests/test_source_note_window.py" "$source_dir/tests/test_wayland_window.py" "$source_dir/tests/test_ui_controls.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/test_live_options_wayland.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/test_selection_live.py" "$source_dir/tests/catalog_expectations.py" "$source_dir/tests/check_current_course.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/test_editor_workshop.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/test_chrome_tab_search.py" "$source_dir/tests/test_terminal_disk_space.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/test_editor_course.py" "$source_dir/tests/test_editor_notebooks.py" "$source_dir/tests/test_editor_guide_note.py" \
    "$source_dir/tests/test_notebook_advanced_routes.py" "$source_dir/tests/test_python_editor.py" "$source_dir/tests/test_project_file_practice.py" "$source_dir/tests/test_source_handoff.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/capture_home_reference.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/record_terminal_window.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/test_native_selection_render.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/test_debug_day.py" "$source_dir/tests/test_live_entry_preferences.py" "$source_dir/tests/test_live_capture_generation.py" "$target/qa/"
install -m 644 -- "$source_dir/tests/fixtures/v1.7.0-workday-report.xml.gz" "$source_dir/tests/fixtures/preview7-original-guide.xml.gz" "$target/qa/fixtures/"

# Linux launches the executable scripts through their shebangs even when the
# archive is assembled from a Windows checkout.
find "$target" -type f \( -name '*.sh' -o -name '*.py' \) -exec sed -i 's/\r$//' {} +
sed -i 's/\r$//' "$target/VERSION"
