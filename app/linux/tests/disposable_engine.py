"""Create Linux-only throwaway copies to exercise extensions without changing a release."""
from pathlib import Path
import shutil
import subprocess


ROOT = Path(__file__).resolve().parents[3]
PROJECT = Path("app/linux/engine/TouchTyping.Engine.csproj")


def build_copy(destination, customize):
    project = destination / PROJECT
    project.parent.mkdir(parents=True)
    shutil.copy(ROOT / "VERSION", destination)
    for path in (ROOT / PROJECT.parent).iterdir():
        if path.suffix in {".cs", ".csproj", ".json"}:
            shutil.copy(path, project.parent)
    for path in (ROOT / "app").glob("*.cs"):
        shutil.copy(path, destination / "app")
    customize(project.parent)
    target = destination / "bin"
    subprocess.run(["dotnet", "build", project, "-c", "Release", "-o", target, "--verbosity", "quiet"],
                   cwd=destination, check=True)
    return target / "TouchTyping.Engine"


def replace(path, anchor, new):
    contents = path.read_text()
    if contents.count(anchor) != 1:
        raise ValueError(f"Update example for {path.name} near {anchor[:40]}")
    path.write_text(contents.replace(anchor, new))
