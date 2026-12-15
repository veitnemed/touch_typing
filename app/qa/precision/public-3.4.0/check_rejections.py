"""Confirm the public evidence checks reject altered observations in memory.

Run beside verify.py as a separate script. Only the return values of its
CSV and JSON readers are replaced, for one assertion at a time. No profiles,
files or application state are changed.
"""
from contextlib import redirect_stdout
from copy import deepcopy
from io import StringIO
from unittest.mock import patch

import verify


def reject(check, path, change, *args):
    reader = verify.read_csv if path.endswith(".csv") else verify.read_json
    original = reader(path)
    altered = deepcopy(original)
    change(altered)
    assert original != altered, (check.__name__, path, "not a mutation")

    def read(name):
        return altered if name == path else reader(name)

    with patch.object(verify, reader.__name__, side_effect=read) as replaced, redirect_stdout(StringIO()):
        try:
            check(*args)
        except AssertionError:
            assert any(call.args == (path,) for call in replaced.call_args_list)
            return 1
    raise AssertionError(f"{check.__name__} accepted a damaged {path}")


def replace_fields(check, path, fields, *args):
    return sum(reject(check, path, lambda item: item.update({key: value}), *args)
               for key, value in fields.items())


def change_first_text(record):
    text = record["passages"][0]
    record["passages"][0] = ("о" if text[0] == "в" else "в") + text[1:]


def move_bar(record):
    record["regions"]["bar"][0] = 12


def main():
    # Each unmodified check must succeed before a failure can be meaningful.
    verify.main()
    with redirect_stdout(StringIO()):
        digest = verify.check_publication()
    regions = verify.read_json("regions.json")
    count = replace_fields(verify.check_lesson, "known.json", {
        "done": 508, "total": 901, "position": 8, "remaining": 394, "cycles": [400, 500],
        "textSha256": "0" * 64, "remainingSha256": "0" * 64, "tapeSha256": "0" * 64, "results": 2,
    }, "known", regions)
    for case, key in (("classic", "discardConfirmed"), ("classic", "replacementRetried"),
                      ("carry", "transferred"), ("edited", "libraryEditPreserved")):
        count += replace_fields(verify.check_lesson, f"{case}.json", {key: False}, case, regions)
    count += replace_fields(verify.check_russian, "russian.json", {
        "mode": "lesson:other", "position": 8, "done": 0, "resultErrors": 1, "errors": [0, 2],
        "results": 2, "remainingSha256": "f" * 64, "tapeSha256": "e" * 64,
    })
    count += reject(verify.check_russian, "passages.json", change_first_text)
    count += reject(verify.check_russian, "passages.json", move_bar)

    count += replace_fields(verify.check_settings, "settings.json", {
        "originalLaunchers": False, "setIdentityPreserved": False, "showKeys": False,
    })
    count += replace_fields(verify.check_settings, "records.json", {
        "journalAfter": "0" * 64, "completed": [1, 2, 2],
    })
    count += reject(verify.check_publication, "update.json", lambda r: r["assets"][0].update(size=9))
    count += reject(verify.check_inputs, "routes.csv", lambda r: r[0].update(ubuntu_sha256="0" * 64), digest)
    count += reject(verify.check_inputs, "routes.csv", lambda r: r.pop(1), digest)
    count += reject(verify.check_course, "skill-totals.csv", lambda r: r[0].update(solved="0"), digest)
    count += reject(verify.check_catalog, "compact.csv", lambda r: r.pop(30))
    count += reject(verify.check_catalog, "compact.csv", lambda r: r[0].update(returned="False"))
    count += reject(verify.check_retries, "terminal-retry.csv", lambda r: r[0].update(errorFirstChanged="9"))

    for key, value in (("credits", "0"), ("guided", "-1"), ("noF1Independent", "-1"),
                       ("actions", "0"), ("round", "3"), ("f1", "-1")):
        count += reject(verify.check_guidance, "guidance.csv", lambda r: r[0].update({key: value}))
    count += reject(verify.check_guidance, "guidance.csv", lambda r: r.append(r[0]))
    count += replace_fields(verify.check_guidance, "guidance.json", {"script": "0" * 64})

    count += reject(verify.check_time, "timed.csv", lambda r: r[-1].update(active_s="1799"))
    count += reject(verify.check_time, "timed.csv", lambda r: r[-1].update(actions="359"))
    count += reject(verify.check_time, "clock-gtk.json", lambda r: r["checkpoints"][-1].update(pending=1))
    count += reject(verify.check_time, "clock-gtk.json", lambda r: r["catalog"][-1]["retired"].update(catalog=1))
    count += reject(verify.check_load_runs, "hour-3.4.0.csv", lambda r: r.pop())
    count += reject(verify.check_load_runs, "hour-3.4.0.csv", lambda r: r[-1].update(wall_s="3599"))
    count += reject(verify.check_load_runs, "hour-3.3.2.csv", lambda r: r[10].update(actions="0"))
    count += reject(verify.check_load_runs, "hour-3.4.0.csv", lambda r: r[12].update(polls="1"))
    count += reject(verify.check_load_runs, "memory.json", lambda r: r["input"]["3.3.2"].update(commit="0" * 40))
    for key, value in (("errors", "1"), ("rounds", "0"), ("pending", "1"), ("rss_kib", "0"), ("polls", "1234")):
        count += reject(verify.check_load_runs, "burst-3.4.0.csv", lambda r: r[1].update({key: value}))
    for key, value in (("action_rate", "10"), ("timer_rate", "10"), ("active_s", "0"), ("polls", "0"),
                       ("actions", "0"), ("pending", "1"), ("rss_kib", "0")):
        count += reject(verify.check_cadence, "rate-1-1.csv", lambda r: r[-1].update({key: value}))
    print("PASS rejected", count, "changed observations in memory")


if __name__ == "__main__":
    main()
