"""Replay the public 3.4.0 acceptance evidence offline. Requires Python 3.10+ and Pillow.

The saved observations can be checked after publication. For the installed
keyboard paths and GitHub update see app/docs/acceptance/public-3.4.0.md.
"""
from collections import Counter, defaultdict
import csv
from hashlib import sha256
import json
from pathlib import Path
import re

from PIL import Image, ImageChops


HERE = Path(__file__).resolve().parent
VERSION = "v3.4.0"
COMMIT = "23f2c2d59c21170ebbcd4d70c8bb34a7079d37f1"


def read_json(name):
    return json.loads((HERE / name).read_bytes())


def read_csv(name):
    with (HERE / name).open(encoding="utf-8", newline="") as fp:
        return list(csv.DictReader(fp))


def check_publication():
    release, = [r for r in read_csv("../releases-3.4.0.csv") if r["version"] == VERSION]
    assert release["commit"] == COMMIT
    assert release["windows_runtime"] == "skipped"
    assert sha256((COMMIT + "\n").encode()).hexdigest() == release["source_file_sha256"]
    names = {"ubuntu": f"touch-typing-{VERSION}-linux-x64.tar.gz",
             "windows": f"touch-typing-{VERSION}-windows-x64.zip"}
    sums = "".join(release[os + "_sha256"] + "  " + path + "\n" for os, path in names.items())
    assert sha256(sums.encode()).hexdigest() == release["checksums_sha256"]
    manifest = HERE / "update.json"
    assert sha256(manifest.read_bytes()).hexdigest() == release["manifest_sha256"]
    data = read_json("update.json")
    assert data["repository"] == "veitnemed/touch_typing" and "v" + data["version"] == VERSION
    assets = {a["name"]: (a["size"], a["sha256"]) for a in data["assets"]}
    expected = {name: (int(release[os + "_bytes"]), release[os + "_sha256"]) for os, name in names.items()}
    expected["SHA256SUMS.txt"] = (len(sums), release["checksums_sha256"])
    assert len(data["assets"]) == 3 and assets == expected
    print("PASS pinned source, checksums and manifest for both archives")
    return release["ubuntu_sha256"]


def check_inputs(ubuntu):
    pins = (HERE.parents[3] / ".github/desktop-baselines.sha256").read_text().splitlines()
    prior = {line.split()[1]: line.split()[0] for line in pins if line.strip()}
    v336, = [r for r in read_csv("../releases-3.4.0.csv") if r["version"] == "v3.3.6"]
    prior["touch-typing-v3.3.6-linux-x64.tar.gz"] = v336["ubuntu_sha256"]
    pairs = {"handoff": "3.3.15", "carry": "3.3.15", "records": "3.3.15", "profile": "3.3.14"}
    for version in ("2.6.0", "2.8.14", "2.9.0", "3.1.10", "3.3.6"):
        pairs["from-" + version] = version
    routes = read_csv("routes.csv")
    expected = {"clock", "russian", "classic", "known", "edited", "journal", "files", "tour", "direct", "pairs", "catalog"}
    assert {r["route"] for r in routes} == set(pairs) | expected
    assert len(routes) == len({r["check"] for r in routes}) == 20
    assert len({r["artifact_id"] for r in routes}) == len(routes)
    for r in routes:
        assert re.fullmatch(r"https://github\.com/veitnemed/touch_typing/actions/runs/\d+/job/\d+", r["check"])
        version = pairs.get(r["route"], "")
        assert r["ubuntu_sha256"] == ubuntu and r["from_version"] == version
        assert r["from_sha256"] == (prior[f"touch-typing-v{version}-linux-x64.tar.gz"] if version else "")
        assert re.fullmatch(r"[0-9a-f]{40}", r["check_sha"])
        assert re.fullmatch(r"[0-9a-f]{64}", r["artifact_sha256"])
        assert r["artifact_id"].isdecimal()
        legacy_tabs = {"2.6.0": "9", "3.3.14": "0", "3.3.15": "0"}
        assert r["restart_tabs"] == (legacy_tabs.get(version, "8") if version else "")
    print("PASS public Ubuntu digest for all 20 routes and seven pinned baselines")


def check_settings():
    report = read_json("settings.json")
    body = "desk line " * 39 + "first page"
    assert report["previous"] == "3.3.14" and "v" + report["target"] == VERSION
    assert report["setIdentityPreserved"] and report["originalLaunchers"] and report["showKeys"]
    assert (report["completed"], report["errors"], report["results"]) == (len(body), 0, 1)
    assert sha256(body.encode()).hexdigest() == report["textSha256"]
    print("PASS original launchers, keyboard setting and personal text")

    record = read_json("records.json")
    assert record["previous"] == "3.3.15" and record["target"] == "3.4.0" and record["originalLaunchers"]
    assert record["completed"] == [1, 1, 2] and record["catalog"] == 11
    assert record["correct"] == [3, 7] and record["errors"] == [0, 0]
    assert record["journalBefore"] == record["journalAfter"] != record["workbook"]
    assert all(re.fullmatch(r"[0-9a-f]{64}", record[k]) for k in ("workbook", "journalBefore"))
    frames = []
    for name in ("before-update", "after-update", "both-after-update"):
        with Image.open(HERE / f"{name}.png") as frame:
            assert frame.size == (1140, 710)
            frames.append(frame.convert("RGB"))
    header = ImageChops.difference(frames[0], frames[1]).getbbox()
    score = ImageChops.difference(frames[1], frames[2]).getbbox()
    assert header and header[3] < 80
    assert score and score[0] > 750 and score[1] > 190 and score[3] < 391
    print("PASS original journal record, new notebook result and 2 of 11 after upgrade")


def visible_hash(path, boxes):
    """Hash the X11 rectangles with their original coordinates and opaque BGRA pixels."""
    digest = sha256()
    with Image.open(path) as frame:
        for key in ("line", "bar"):
            rect = tuple(boxes[key])
            x, y, w, h = rect
            assert 0 <= x and x + w <= frame.width and w >= frame.width // 2
            assert 0 <= y and y + h <= frame.height and h > 0
            area = frame.crop((x, y, x + w, y + h)).convert("RGBA")
            digest.update(str(rect).encode())
            digest.update(area.tobytes("raw", "BGRA"))
    return digest.hexdigest()


def check_lesson(name, regions):
    record = read_json(name + ".json")
    a, b = record["cycles"]
    assert a + b == record["total"] and record["position"] == 7
    assert a + 7 == record["done"] and b - 7 == record["remaining"]
    assert record["results"] == 1
    for key in ("tapeSha256", "textSha256", "remainingSha256"):
        assert re.fullmatch(r"[0-9a-f]{64}", record[key])
    assert record["knownSource"] == (name in {"known", "edited"})
    if name == "classic":
        assert record["replacementRetried"] and record["discardConfirmed"]
    elif name == "carry":
        assert record["transferred"]
    else:
        passages = {400: "desk line " * 39 + "first page", 500: "next part " * 49 + "final page"}
        assert record["knownSource"] and {a, b} == set(passages)
        original = passages[a] + passages[b]
        assert sha256(original.encode()).hexdigest() == record["textSha256"]
        assert sha256(original[a + 7:].encode()).hexdigest() == record["remainingSha256"]
        if name == "edited":
            assert record["libraryEditPreserved"]
    for moment in ("before", "continued"):
        path = HERE / f"{name}-{moment}.png"
        assert visible_hash(path, regions[name]) == record["tapeSha256"], path
    print("PASS", name, record["done"], "of", record["total"], "remaining", record["remaining"])


def check_russian():
    record = read_json("russian.json")
    fragments = read_json("passages.json")
    a, b = fragments["passages"]
    assert [len(a), len(b)] == record["cycles"]
    assert all(350 <= len(t) <= 550 and set(t) <= set("ваол ") for t in (a, b))
    assert record["position"] == 7 and record["done"] == len(a) + 7
    assert record["total"] == len(a + b) and record["remaining"] == len(b) - 7
    assert record["mode"] == "lesson:stamina-ru-1" and record["results"] == 1
    assert record["errors"] == [1, 1] and record["resultErrors"] == sum(record["errors"])
    assert sha256((a + b).encode()).hexdigest() == record["textSha256"]
    assert sha256(b[7:].encode()).hexdigest() == record["remainingSha256"]
    for name in ("before", "continued"):
        path = HERE / f"russian-{name}.png"
        with Image.open(path) as frame:
            assert frame.size == (960, 600)
        assert visible_hash(path, fragments["regions"]) == record["tapeSha256"]
    print("PASS two Russian cycles, two errors and one result at 960 by 600")


def check_catalog():
    normal = read_csv("installed.csv")
    compact = read_csv("compact.csv")
    assert len(normal) == len(compact) == len({r["title"] for r in normal}) == 77
    assert normal == compact and all(r["returned"] == "True" for r in compact)
    assert sum(int(r["actions"]) for r in compact) == 464
    assert sum(int(r["tabs"]) for r in compact) == 79
    code = [r for r in compact if r["module"] == "VS Code"]
    assert [r["section"] for r in code] == ["Тренировка"] * 11 + ["Урок"] * 6
    assert code[0]["title"] == "Ночной экспресс" and code[10]["title"] == "Выписка из двух журналов"
    for name in ("journal-compact", "catalog-compact", "unsaved"):
        with Image.open(HERE / f"{name}.png") as image:
            assert image.size == (960, 600)
            image.verify()
    # GTK's canvas pause menu does not expose individual controls through AT-SPI.
    # Check that Tab moved the highlight, and Shift+Tab restored the first frame.
    positions = []
    highlight = bytes.fromhex("244768")
    for name in ("first", "second", "restored"):
        with Image.open(HERE / f"pause-{name}.png") as image:
            assert image.size == (960, 600)
            pixels = image.convert("RGB").tobytes()
            xs = [i // 3 % image.width for i in range(0, len(pixels), 3)
                  if pixels[i:i + 3] == highlight]
            assert len(xs) > 1500
            positions.append((min(xs), max(xs)))
    first, second, restored = positions
    assert first[1] < second[0] and first == restored
    assert (HERE / "pause-first.png").read_bytes() == (HERE / "pause-restored.png").read_bytes()
    print("PASS same 77 cards and focus returns at both sizes, compact pause selection")


def check_course(ubuntu):
    replay = read_json("replay.json")
    assert replay["source"] == COMMIT and replay["archive"] == ubuntu
    report = replay["report"]
    for name, path, count in (("course", "course.csv", 318),
                              ("skills", "../skills-3.1.10.csv", 1849),
                              ("archive", "../archive-3.1.10.csv", 110)):
        assert sha256((HERE / path).read_bytes()).hexdigest() == replay["files"][name]
        assert len(read_csv(path)) == count
        assert report[name] == {"expected": count, "measured": count, "differences": []}

    stage = read_csv("course.csv")
    for a, b in zip(stage, read_csv("../course-3.1.10.csv"), strict=True):
        assert float(a.pop("wallSec")) > 0 and float(b.pop("wallSec")) > 0
        assert a == b
    assert sum(int(r["steps"]) for r in stage) == 13515
    assert {r["seed"] for r in stage} == {"417", "1176"}
    assert Counter(r["mode"] for r in stage) == {"ordinary": 154, "length": 154, "campaign": 10}
    assert all(int(r["activeVirtualSec"]) == 600 for r in stage if r["mode"] == "ordinary")
    assert all(int(r["steps"]) >= 30 for r in stage if r["mode"] == "length")

    totals = defaultdict(Counter)
    for r in read_csv("../skills-3.1.10.csv"):
        counts = {key: int(r[key]) for key in report["credits"]}
        assert counts["independent"] + counts["assisted"] == counts["solved"]
        assert counts["assisted"] == sum(counts[k] for k in ("withHint", "guided", "withDemo", "withPointer"))
        totals[(r["skill"], r["title"])].update(counts)
    rows = read_csv("skill-totals.csv")
    assert len(totals) == len(rows) == report["abilities"] == 54
    assert sum(bool(r["independent"]) for r in totals.values()) == 18
    for r, (key, counts) in zip(rows, sorted(totals.items()), strict=True):
        assert (r.pop("skill"), r.pop("title")) == key
        assert {k: int(v) for k, v in r.items()} == dict(counts)
    assert {k: sum(r[k] for r in totals.values()) for k in report["credits"]} == report["credits"]
    print("PASS 318 course replays, 1849 skill observations and 110 archive fingerprints")


def check_guidance():
    info = read_json("guidance.json")
    packages = info["packages"]
    assert set(packages) == {"3.1.10", "3.4.0"}
    script = HERE.parents[2] / "linux/tests/measure_ubuntu_guidance.py"
    assert sha256(script.read_bytes()).hexdigest() == info["script"]
    digest = sha256((HERE / "guidance.csv").read_bytes()).hexdigest()
    for version, observed in packages.items():
        release, = [r for r in read_csv("../releases-3.4.0.csv") if r["version"] == "v" + version]
        assert observed == {"commit": release["commit"], "archive": release["ubuntu_sha256"],
                            "observations": digest}
    baseline = {(r["id"], r["seed"]) for r in read_csv("course.csv") if r["mode"] == "ordinary"}
    skills = {r["skill"] for r in read_csv("skill-totals.csv")}
    assert len(baseline) == 154 and len(skills) == 54
    data = read_csv("guidance.csv")
    for number in ("1", "2"):
        counts, seen = {}, set()
        guided, clean, extra = Counter(), Counter(), Counter()
        for r in data:
            assert r["round"] in {"1", "2"}
            if r["round"] != number:
                continue
            key = r["lesson"], r["seed"]
            skill = r["skill"]
            assert skill in skills and (key, skill) not in seen
            seen.add((key, skill))
            workload = tuple(int(r[k]) for k in ("actions", "keys", "f1"))
            actions, presses, hints = workload
            assert actions > 0 and presses >= actions and hints >= 0
            assert counts.setdefault(key, workload) == workload
            total, free, asked, shown, copy, example = (int(r[k]) for k in (
                "credits", "independent", "withHint", "guided", "noF1Independent", "noF1Guided"))
            assert total > 0 and min(free, asked, shown, copy, example) >= 0
            assert total == free + asked + shown == copy + example
            assert copy >= free and (hints or (copy == free and asked == 0))
            if number == "2":
                assert shown == example == 0
            guided[skill] += free
            clean[skill] += copy
            extra[skill] += total
        assert set(counts) == baseline and set(extra) == skills
        assert sum(v > 0 for v in clean.values()) == (42 if number == "1" else 54)
        assert 0 < sum(guided.values()) < sum(clean.values()) <= sum(extra.values())
        print("PASS guidance round", number, len(counts), "pairs,", sum(extra.values()), "credits,",
              sum(clean.values()), "classified independent without F1")


def check_retries():
    terminal = read_csv("terminal-retry.csv")
    diagnostics = read_csv("diagnostic-retry.csv")
    old = [r for r in read_csv("../terminal-retry-2.9.30.csv") if r["desktop"] == "ubuntu"]
    assert len(terminal) == len(old) == 24
    for row, reference in zip(terminal, old, strict=True):
        assert row == {key: reference[key] for key in row}
    old = [r for r in read_csv("../diagnostic-retry-2.9.46.csv") if r["version"] == "2.9.46"]
    assert len(diagnostics) == len(old) == 16
    for row, reference in zip(diagnostics, old, strict=True):
        assert row == dict(reference, version="3.4.0")
    for rows, before, after, earlier in ((terminal, "cleanFirstChanged", "errorFirstChanged", 7),
                                         (diagnostics, "ordinary_step", "after_error_step", 10)):
        gains = [int(r[before]) - int(r[after]) for r in rows]
        assert min(gains) == 0 and sum(n > 0 for n in gains) == earlier
    print("PASS 24 simulated Ubuntu searches and 16 editor comparisons")


def check_time():
    ui = read_json("clock-gtk.json")
    final = ui["checkpoints"][-1]
    assert (final["active_s"], final["solved"], final["rounds"]) == (600, 120, 6)
    assert all(not r["pending"] and not r["errors"] for r in ui["checkpoints"])
    assert ui["replies"]["key"]["count"] == final["events"]
    assert ui["replies"]["timer"]["count"] == final["polls"]
    assert final["wall_s"] >= 600
    visit = ui["catalog"][-1]
    assert visit["cycle"] == visit["inputs"] == 12
    assert all(not v["pending"] and not any(v["retired"].values()) for v in ui["catalog"])
    assert visit["retired"] and ui["transitions"]["selection-catalog"]["count"] == 24
    records = read_csv("timed.csv")
    assert len(records) == 21 and all(int(r["errors"]) == 0 for r in records)
    assert float(records[-1]["wall_s"]) >= 1800
    for key in ("active_s", "actions", "rounds", "key_events", "polls"):
        values = [int(r[key]) for r in records]
        assert values == sorted(values) and values[0] > 0
    for i in range(1, 4):
        item = records[i * 7 - 1]
        assert tuple(int(item[k]) for k in ("active_s", "actions", "rounds")) == (600 * i, 120 * i, 6 * i)
    print("PASS GTK 600 seconds, catalog returns and engine 1800 seconds")


def check_load_runs():
    index = read_json("memory.json")
    assert set(index["jobs"]) == {"burst", "hour"}
    assert len({r["job"] for r in index["jobs"].values()}) == 2
    assert set(index["input"]) == {"3.3.2", "3.4.0"}
    for version, product in index["input"].items():
        release, = [r for r in read_csv("../releases-3.4.0.csv") if r["version"] == "v" + version]
        assert product == {"commit": release["commit"], "archive": release["ubuntu_sha256"]}
        for kind, check in index["jobs"].items():
            assert re.fullmatch(r"[0-9a-f]{64}", check["artifact_sha256"])
            data = (HERE / f"{kind}-{version}.csv").read_bytes()
            assert sha256(data).hexdigest() == check["csv"][version]
        burst = read_csv(f"burst-{version}.csv")
        assert len(burst) == 180
        for i, row in enumerate(burst, 1):
            assert row["version"] == version and row["errors"] == row["pending"] == "0"
            assert int(row["actions"]) == i * 120
            assert int(row["rounds"]) == i * 6 and int(row["polls"]) == i * 600
            assert int(row["rss_kib"]) == sum(int(row[k]) for k in ("anonymous_kib", "file_kib", "shared_kib"))
        tail = [int(r["rss_kib"]) for r in burst[59:]]
        assert max(tail) - min(tail) == 64
        for column in ("wall_s", "key_events"):
            values = [float(row[column]) for row in burst]
            assert values == sorted(set(values)) and values[0] > 0
        timed = read_csv(f"hour-{version}.csv")
        assert len(timed) == 42 and all(r["errors"] == "0" and r["minutes"] == "60" for r in timed)
        assert float(timed[-1]["wall_s"]) >= 3600
        for column in ("wall_s", "active_s", "rounds", "actions", "key_events", "polls"):
            values = [float(row[column]) for row in timed]
            assert values == sorted(values) and values[0] > 0
        for index_in_run, row in enumerate(timed):
            period, point = divmod(index_in_run, 7)
            rounds = period * 6 + min(point + 1, 6)
            assert (int(row["rounds"]), int(row["actions"])) == (rounds, 20 * rounds)
            assert float(row["p99_key_ms"]) >= float(row["p95_key_ms"]) >= float(row["p50_key_ms"]) > 0
            assert int(row["rss_kib"]) > 0 and int(row["profile_bytes"]) > 0
        for i, row in enumerate(timed[6::7], 1):
            assert (int(row["active_s"]), int(row["actions"]), int(row["rounds"])) == (600 * i, 120 * i, 6 * i)
        print("PASS", version, "21600 rapid actions and an independent 3600 s run with 720 actions")


def check_cadence():
    info = read_json("memory.json")["schedules"]
    script = HERE.parents[2] / "linux/tests/measure_ubuntu_cadence.py"
    assert sha256(script.read_bytes()).hexdigest() == info["script"]
    assert re.fullmatch(r"[0-9a-f]{64}", info["artifact_sha256"])
    assert info["source"] == COMMIT and len(info["csv"]) == 4
    for action in (1, 10):
        for timer in (1, 10):
            name = f"rate-{action}-{timer}.csv"
            assert sha256((HERE / name).read_bytes()).hexdigest() == info["csv"][name]
            samples = read_csv(name)
            assert len(samples) == 122 and float(samples[-1]["wall_s"]) >= 1200
            for column in ("wall_s", "active_s", "events", "actions", "polls"):
                values = [float(row[column]) for row in samples]
                assert values == sorted(values)
            for index, row in enumerate(samples):
                assert (int(row["action_rate"]), int(row["timer_rate"])) == (action, timer)
                assert row["errors"] == row["pending"] == "0"
                period, tick = divmod(index, 61)
                # At tick zero the first step and first poll have already occurred.
                actions = period * 120 * action + min(120 * action, 2 * action * tick + 1)
                polls = period * (600 * timer + 1) + tick * 10 * timer + 1
                assert (int(row["actions"]), int(row["rounds"]), int(row["polls"])) == (actions, actions // 20, polls)
                assert int(row["events"]) >= actions * 2 and int(row["threads"]) > 0
                assert int(row["rss_kib"]) == sum(int(row[k]) for k in ("anonymous_kib", "file_kib", "shared_kib"))
                assert int(row["peak_kib"]) >= int(row["rss_kib"])
                if tick == 60:
                    assert int(row["active_s"]) == 600 * (period + 1)
    print("PASS four real 1200 s schedules, separate keyboard and poll rates, 488 samples")


def main():
    if not __debug__:
        raise SystemExit("Run without -O so that all assertions are enabled.")
    ubuntu = check_publication()
    check_inputs(ubuntu)
    check_course(ubuntu)
    check_settings()
    regions = read_json("regions.json")
    assert set(regions) == {"classic", "carry", "known", "edited"}
    for name in sorted(regions):
        check_lesson(name, regions)
    check_russian()
    check_catalog()
    check_guidance()
    check_retries()
    check_time()
    check_load_runs()
    check_cadence()


if __name__ == "__main__":
    main()
