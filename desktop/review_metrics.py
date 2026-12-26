"""Summarize observed v2 review intervals locally, in seconds. Read only."""
import argparse
from contextlib import closing
from datetime import datetime
import json
from pathlib import Path
import sqlite3
from statistics import median

import review


SEGMENTS = ("submittedToQueued", "queuedToClaimed", "claimedToResult")


def observations(root):
    path = root / "reviews.sqlite3"
    if not path.is_file():
        return
    if path.is_symlink():
        raise ValueError("Unexpected database path")
    with closing(sqlite3.connect(path.resolve().as_uri() + "?mode=ro", uri=True, timeout=5)) as db:
        if not db.execute("SELECT 1 FROM sqlite_master WHERE type='table' AND name='phase_times'").fetchone():
            return
        # Only the channel and first observed times cross the SQL boundary.
        yield from db.execute("""
            SELECT s.channel,
                   min(CASE WHEN t.phase='submitted' THEN t.first_at END),
                   min(CASE WHEN t.phase='queued' THEN t.first_at END),
                   min(CASE WHEN t.phase='claimed' THEN t.first_at END),
                   min(CASE WHEN t.phase IN ('review','done','delivered') THEN t.first_at END)
              FROM phase_times t JOIN submissions s USING(id,revision)
             WHERE s.competing=0 AND s.channel IN ('atlas','chat')
             GROUP BY t.id,t.revision""")


def summarize(root):
    samples = {channel: {name: [] for name in SEGMENTS} for channel in ("atlas", "chat")}
    for channel, *times in observations(root):
        for name, start, end in zip(SEGMENTS, times[:-1], times[1:]):
            if start is None or end is None:
                continue
            elapsed = (datetime.fromisoformat(end) - datetime.fromisoformat(start)).total_seconds()
            if elapsed >= 0:  # Ignore backwards clock adjustments.
                samples[channel][name].append(elapsed)
    return {channel: {
        name: dict(count=len(values), medianSeconds=round(median(values), 4) if values else None,
                   maxSeconds=max(values, default=None))
        for name, values in groups.items()
    } for channel, groups in samples.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--root", type=Path, default=review.ROOT)
    args = parser.parse_args()
    try:
        print(json.dumps(summarize(args.root), indent=2))
        return 0
    except (OSError, sqlite3.Error, ValueError, TypeError):
        print(json.dumps({"error": "Cannot read local v2 review timings"}))
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
