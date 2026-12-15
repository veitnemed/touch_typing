"""Compare a full Ubuntu replay with the measured 3.1.10 course.

The two ordinary passes measure ten simulated minutes and the minimum
length respectively. The third pass plays through the five connected
chapters. The runner uses a disposable local profile and visible prompts.
Wall time is retained in the report, never compared as course content.
"""
import argparse
import csv
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

from catalog_expectations import CODE_CARDS, PUBLIC_COUNT

ROOT = Path(__file__).resolve().parents[3]
GOLD = ROOT / "app/qa/precision"
COUNTERS = ("steps", "rounds", "inputs", "hints", "independent", "contexts", "prompts", "activeVirtualSec")
CREDITS = ("solved", "independent", "assisted", "transfer", "returning", "withHint",
           "guided", "withDemo", "withPointer", "corrected", "errors")
SEEDS = (417, 1176)
PASSES = {
    "ordinary": ("measure_live_precision.py", "--paced"),
    "length": ("measure_live_precision.py", "--minimum", "30"),
    "campaign": ("measure_broadcast.py",),
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def routes():
    cards = list(CODE_CARDS)
    for module in ("ubuntu", "chrome", "basics", "terminal", "workday", "circle"):
        cards.extend(f"field-{module}-{i:02d}" for i in range(1, 11))
    require(len(set(cards)) == PUBLIC_COUNT, "Duplicate entry in the expected Ubuntu catalog")
    return {(mode, key, seed) for mode in ("ordinary", "length") for key in cards for seed in SEEDS} | {
        ("campaign", f"field-night-{chapter:02d}", seed) for chapter in range(1, 6) for seed in SEEDS}


def skill_rows(key, record):
    require(record["skills"], f"{key} has no credit")
    for skill, row in sorted(record["skills"].items()):
        where = f"{key} {skill}"
        require(skill and row["title"].strip(), f"{where} has no title")
        require(all(type(row[k]) is int and row[k] >= 0 for k in CREDITS), f"{where} invalid counters")
        require(row["solved"] == row["independent"] + row["assisted"], f"{where} independence")
        require(row["assisted"] == sum(row[k] for k in ("guided", "withHint", "withDemo", "withPointer")),
                f"{where} assistance")
        require(row["transfer"] <= row["independent"] and row["errors"] == 0, f"{where} transfer or errors")
        yield (*key, skill, row["title"], *(row[k] for k in CREDITS))


def fingerprint(value):
    encoded = json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode()
    return hashlib.sha256(encoded).hexdigest()


def folder_rows(key, saved):
    _, name, seed = key
    stage = int(name[-2:])
    chapters, folder = saved["chapters"], saved["folder"]
    require(len(chapters) == 5 and len(folder["items"]) == 6, f"{key} incomplete archive")
    require(saved["finished"] == bool(folder["correction"]) == (stage == 5), f"{key} closing correction")
    for i, chapter in enumerate(chapters, 1):
        require(chapter["id"] == f"field-night-{i:02d}" and chapter["complete"] == (i <= stage)
                and chapter["required"] == 6 and chapter["collected"] == (6 if i <= stage else 0),
                f"{key} chapter {i} progress")
        yield (name, seed, "chapter", i, fingerprint(chapter))
    seen = set()
    for i, item in enumerate(folder["items"], 1):
        require(item["tag"] and item["tag"] not in seen, f"{key} duplicate source")
        seen.add(item["tag"])
        for field, since in (("voice", 1), ("document", 2), ("proof", 2), ("held", 3), ("caption", 4), ("sent", 5)):
            require(bool(item[field]) == (stage >= since), f"{key} source {i} {field}")
        yield (name, seed, "source", i, fingerprint([item, folder["correction"]]))


def collect(output):
    tables = {
        "course": [("mode", "id", "seed", *COUNTERS, "wallSec")],
        "skills": [("mode", "id", "seed", "skill", "title", *CREDITS)],
        "archive": [("chapter", "seed", "kind", "index", "sha256")],
    }
    seen = set()
    for mode in PASSES:
        with (output / f"{mode}.jsonl").open(encoding="utf-8") as source:
            for line in source:
                record = json.loads(line)
                key = (mode, record["id"], record["seed"])
                require(record["desktop"] == "ubuntu" and "error" not in record, f"{key} replay failed")
                require(key not in seen, f"{key} repeated")
                seen.add(key)
                tables["course"].append((*key, *(record[k] for k in COUNTERS), record["wallSec"]))
                tables["skills"].extend(skill_rows(key, record))
                if mode == "campaign":
                    tables["archive"].extend(folder_rows(key, record["archive"]))
    require(seen == routes(), f"Unexpected or missing routes {seen ^ routes()}")
    return tables


def write(tables, output):
    for name, rows in tables.items():
        with (output / f"{name}.csv").open("w", encoding="utf-8", newline="") as stream:
            csv.writer(stream, lineterminator="\n").writerows(rows)


def indexed(path, columns, key_size):
    with path.open(encoding="utf-8", newline="") as stream:
        reader = csv.reader(stream)
        require(tuple(next(reader)) == columns, f"Changed columns in {path.name}")
        result = {}
        for row in reader:
            key = tuple(row[:key_size])
            require(len(row) == len(columns) and key not in result, f"Malformed or duplicate {path.name} {key}")
            result[key] = row[key_size:-1] if columns[-1] == "wallSec" else row[key_size:]
        return result


def compare(tables, output, gold=GOLD):
    report = {}
    changed = []
    for name, key_size in (("course", 3), ("skills", 4), ("archive", 4)):
        reference = indexed(gold / f"{name}-3.1.10.csv", tables[name][0], key_size)
        measured = indexed(output / f"{name}.csv", tables[name][0], key_size)
        differences = sorted(key for key in reference.keys() | measured.keys()
                             if reference.get(key) != measured.get(key))
        changed.extend((name, key) for key in differences)
        report[name] = dict(expected=len(reference), measured=len(measured), differences=differences)
    credits = tables["skills"]
    report["abilities"] = len({row[3] for row in credits[1:]})
    report["credits"] = {key: sum(row[credits[0].index(key)] for row in credits[1:]) for key in CREDITS}
    (output / "comparison.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    require(not changed, f"{len(changed)} course differences, starting with {changed[:5]}")
    print("PASS", report, flush=True)


def replay(output):
    engine = Path(os.environ["TOUCH_TYPING_ENGINE"]).resolve(strict=True)
    require(engine.is_file(), "Use the extracted Linux engine")
    for mode, (script, *args) in PASSES.items():
        path = output / f"{mode}.jsonl"
        with (output / f"{mode}.log").open("w", encoding="utf-8") as log:
            result = subprocess.run([sys.executable, "-B", str(Path(__file__).with_name(script)),
                                     str(path), "--desktop", "ubuntu", *args], stdout=log, stderr=subprocess.STDOUT,
                                    cwd=ROOT, timeout=900)
        if result.returncode:
            print((output / f"{mode}.log").read_text()[-1200:], file=sys.stderr)
            result.check_returncode()
        print("Completed", mode, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--compare-only", action="store_true", help="Use previously captured JSONL files")
    args = parser.parse_args()
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    if not args.compare_only:
        replay(output)
    tables = collect(output)
    write(tables, output)
    compare(tables, output)
