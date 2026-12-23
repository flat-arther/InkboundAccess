"""Compare measured pointer submissions against the original two deadlines."""
import csv
from itertools import groupby
from pathlib import Path
from statistics import median
from struct import pack, unpack
import sys


def single(value):
    return unpack("f", pack("f", value))[0]


def replay(rows, gate):
    # Recover Unity float times from the truncated microseconds in this capture.
    sample = pulse = 0
    for row in rows:
        now = single((row["unity_us"] + .5) / 1_000_000)
        if gate and now < sample:
            continue
        sample = single(now + single(.05))
        if now >= pulse:
            yield row["us"]
            pulse = single(now + single(.2))


def report(name, times):
    gaps = [(b - a) / 1000 for a, b in zip(times, times[1:])]
    print(f"{name}: {len(gaps)} gaps, median {median(gaps):.2f} ms, "
          f"max {max(gaps):.2f} ms, {sum(g > 225 for g in gaps)} over 225 ms")


def main(path):
    with path.open(encoding="utf-8-sig", newline="") as source:
        for trial, group in groupby(csv.DictReader(source), lambda row: row["trial"]):
            rows = [{k: int(v) for k, v in row.items() if k != "trial"} for row in group]
            print(trial, len(rows), "frames")
            report("Old scan gate (model)", list(replay(rows, True)))
            report("Frame check (model)", list(replay(rows, False)))
            report("Installed (measured)", [r["play_us"] for r in rows if r["play_us"]])


if __name__ == "__main__":
    default = Path(__file__).resolve().parents[1] / "docs/data/hazard-pointer-2026-12-22.csv"
    main(Path(sys.argv[1]) if len(sys.argv) > 1 else default)
