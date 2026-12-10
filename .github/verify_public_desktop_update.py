"""Upgrade an original Windows desktop package against the public latest release."""

import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from urllib.request import build_opener

from fetch_desktop_baselines import HISTORICAL_SNAPSHOT, ROOT, REPOSITORY, ReleaseRedirect, digest, stable_version
from run import extract_verified

# GitHub release asset digest for v2.8.1, which predates the CI baseline set.
EXTRA_DIGESTS = {
    "touch-typing-v2.8.1-windows-x64.zip": "12493ee6bac863a3cd030d24ada26d6ef623add0755ea52be385456960db0849",
}
REPOSITORY_ARCHIVES = {"2.8.0", "2.8.2", "2.8.3"}


def require(condition, detail):
    if not condition:
        raise RuntimeError(detail)


def ci_archive(version, directory, source_sha):
    name = f"touch-typing-v{version}-windows-x64.zip"
    require(re.fullmatch(r"[0-9a-f]{40}", source_sha) is not None, "Expected a full archived source SHA")
    recorded = (directory / "SOURCE-SHA.txt").read_text(encoding="utf-8-sig").strip()
    require(recorded == source_sha, f"Unexpected archived source for {version}: {recorded}")
    checksums = (directory / "SHA256SUMS.txt").read_text(encoding="utf-8-sig")
    match = re.findall(rf"^([0-9a-f]{{64}}) +\*?{re.escape(name)}$", checksums, re.M)
    require(len(match) == 1, f"Expected exactly one checksum for {name}")
    archive = directory / name
    require(digest(archive) == match[0], f"Wrong SHA-256 for {name}")
    return archive


def baseline_archive(version, work):
    name = f"touch-typing-v{version}-windows-x64.zip"
    known = EXTRA_DIGESTS.copy()
    for path in (".github/desktop-baselines.sha256", "app/docs/historical-archives.sha256"):
        for line in (ROOT / path).read_text(encoding="utf-8").splitlines():
            if line.strip():
                sha256, filename = line.split()
                known[filename] = sha256
    require(name in known, f"No pinned original archive for Windows {version}")
    if version in REPOSITORY_ARCHIVES:
        url = f"https://raw.githubusercontent.com/{REPOSITORY}/{HISTORICAL_SNAPSHOT}/app/packages/{name}"
    else:
        url = f"https://github.com/{REPOSITORY}/releases/download/v{version}/{name}"
    archive = work / name
    with build_opener(ReleaseRedirect()).open(url, timeout=60) as response, archive.open("wb") as stream:
        shutil.copyfileobj(response, stream)
    require(digest(archive) == known[name], f"Wrong SHA-256 for {name}")
    return archive


def execute(exe, arguments, env, timeout=60):
    return subprocess.run(
        [str(exe), *arguments], cwd=exe.parent, env=env, stdin=subprocess.DEVNULL,
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8",
        timeout=timeout, check=False,
    )


def update(engine, env, *arguments, timeout=60):
    result = execute(engine, ["--app-update", *arguments], env, timeout)
    require(result.returncode == 0, f"{arguments}: {result.stdout}\n{result.stderr}")
    events = [json.loads(line) for line in result.stdout.splitlines() if line.strip()]
    require(bool(events), f"{arguments}: updater emitted no events")
    final = events[-1]
    print(f"{arguments[0]} returned {final}", flush=True)
    return final


def probe(executable, env, version=None):
    result = execute(executable, ["--app-update-probe"], env)
    require(result.returncode == 0, f"Could not run {executable.name}: {result.stdout}\n{result.stderr}")
    if version is not None:
        require(result.stdout.strip() == version, f"{executable.name} returned the wrong version: {result.stdout!r}")


def verify(baseline, target, work, ui_runner, archive_dir, source_sha):
    print(f"Testing original Windows {baseline} → public {target}", flush=True)
    for name in (
        "NABIRASHKA_UPDATE_OFFLINE", "NABIRASHKA_QA_NO_HANDOFF", "NABIRASHKA_DEV_PROFILE",
        "TOUCH_TYPING_QA_DATA_ROOT",
    ):
        require(not os.environ.get(name), f"{name} must be unset for a production proof")
    profile = (work / "local-app-data").resolve()
    profile.mkdir()
    env = dict(os.environ, LOCALAPPDATA=str(profile))
    archive = ci_archive(baseline, archive_dir, source_sha) if archive_dir else baseline_archive(baseline, work)
    with archive.open("rb") as stream:
        folder = extract_verified(stream, "windows-x64.zip", work)
    if source_sha:
        archived_build_sha = (folder / "BUILD_SHA").read_text(encoding="utf-8-sig").strip()
        require(archived_build_sha == source_sha, f"Unexpected SHA stamped by the archived build: {archived_build_sha}")
    engine = folder / "engine" / "TouchTyping.Engine.exe"
    probe(engine, env, baseline)
    probe(folder / f"Nabirashka-{baseline}.exe", env)
    before = update(engine, env, "resolve", baseline)
    require(before == {"state": "current", "version": baseline}, f"Profile not empty: {before}")
    available = update(engine, env, "check", baseline)
    require(available == {"state": "available", "version": target}, f"Unexpected public latest: {available}")
    installed = update(engine, env, "download", baseline, target, timeout=540)
    require(installed.get("state") == "ready" and installed.get("version") == target, installed)
    resolved = update(engine, env, "resolve", baseline)
    require(resolved == installed, f"Installed and resolved builds differ: {installed} vs {resolved}")
    entry = Path(resolved["entry"]).resolve(strict=True)
    require(entry.is_relative_to(profile / "Nabirashka" / "updates"), f"Unexpected managed path: {entry}")
    require(entry.name == f"Nabirashka-{target}.exe", f"Unexpected executable: {entry}")
    probe(entry, env)
    target_engine = entry.parent / "engine" / "TouchTyping.Engine.exe"
    probe(target_engine, env, target)
    current = update(target_engine, env, "check", target)
    require(current == {"state": "current", "version": target}, f"Upgrade still offered after install: {current}")
    print(f"PASS: Windows {baseline} → {target} through production updater and installed application probe", flush=True)
    if ui_runner is not None:
        ui_profile = (work / "wpf-local-app-data").resolve()
        ui_profile.mkdir()
        result = subprocess.run(
            [str(ui_runner.resolve(strict=True)), str(folder / f"Nabirashka-{baseline}.exe"), target],
            env=dict(env, LOCALAPPDATA=str(ui_profile)), timeout=810, check=False,
        )
        require(result.returncode == 0, "Graphical updater verification failed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline")
    parser.add_argument("target_tag")
    parser.add_argument("--ui-runner", type=Path)
    parser.add_argument("--archive", type=Path, help="Local CI artifact directory with the Windows archive and manifests")
    parser.add_argument("--source-sha", help="Expected source commit of the local CI artifact")
    args = parser.parse_args()
    require(bool(args.archive) == bool(args.source_sha), "--archive and --source-sha must be provided together")
    require(os.name == "nt", "Run on Windows to exercise the Windows update path")
    require(args.target_tag.startswith("v"), "Expected the published release tag starting with v")
    target = args.target_tag[1:]
    require(stable_version(args.baseline) < stable_version(target), "Baseline must be older than target")
    with tempfile.TemporaryDirectory(prefix="nabirashka-public-update-") as directory:
        verify(args.baseline, target, Path(directory), args.ui_runner, args.archive, args.source_sha)
