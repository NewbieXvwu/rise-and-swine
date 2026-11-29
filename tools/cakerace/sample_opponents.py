#!/usr/bin/env python3
"""Collect read-only cake race opponents from PlayFab for the offline baseline.

Only these client endpoints are used:

* ``/Client/LoginWithCustomID`` with ``CreateAccount: true`` and a fresh random
  ``CustomId`` (no shared account, nothing is written to the game's data);
* ``/Client/ExecuteCloudScript`` ``fetchCakeRaceWeek``;
* ``/Client/ExecuteCloudScript`` ``fetchOpponentReplay``.

No write endpoint is called. The run is limited to ``--max-requests``
(default 200) and waits at least 0.5 s between requests.

Player names and PlayFab IDs are deliberately not written: the output only
contains the level identifier, the opponent level and the collect times.
``build_offline_baseline.py`` turns this file into the runtime baseline.

Examples::

    python3 tools/cakerace/sample_opponents.py
    python3 tools/cakerace/sample_opponents.py --from-json /tmp/samples.json
"""
import argparse
import datetime
import json
import os
import statistics
import sys
import time
import urllib.error
import urllib.request
import uuid

TITLE_ID = "27DC"
BASE_URL = "https://" + TITLE_ID + ".playfabapi.com"
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUTPUT = os.path.join(ROOT, "tools", "cakerace", "sampled_opponents.json")
MIN_INTERVAL = 0.55


def parse_range(value):
    """Parse "0-6" or "0,2,4" into a list of ints."""
    if "," in value:
        return [int(part) for part in value.split(",") if part]
    if "-" in value:
        start, end = value.split("-", 1)
        return list(range(int(start), int(end) + 1))
    return [int(value)]


def percentile(values, fraction):
    """Nearest-rank percentile, so it also works for a single sample."""
    ordered = sorted(values)
    if not ordered:
        return None
    index = int(round((len(ordered) - 1) * fraction))
    return ordered[index]


def summarize(samples, week=None, days_left=None, requests=0, empty=0):
    levels = {}
    for sample in samples:
        unique = sample.get("uniqueIdentifier")
        if not unique:
            continue
        entry = levels.setdefault(unique, {"samples": 0, "playerLevels": [], "collectTimes": {}})
        entry["samples"] += 1
        entry["playerLevels"].append(sample.get("playerLevel", 0))
        for key, value in sample.get("collectTimes", {}).items():
            bucket = entry["collectTimes"].setdefault(str(key), [])
            bucket.append(int(value))

    for entry in levels.values():
        entry["playerLevels"] = sorted(set(entry["playerLevels"]))
        times = {}
        for key, values in entry["collectTimes"].items():
            times[key] = {
                "count": len(values),
                "min": min(values),
                "p25": percentile(values, 0.25),
                "median": int(statistics.median(values)),
                "p75": percentile(values, 0.75),
                "max": max(values),
            }
        entry["collectTimes"] = times

    result = {
        "titleId": TITLE_ID,
        "requests": requests,
        "emptyResponses": empty,
        "samples": samples,
        "levels": levels,
    }
    if week is not None:
        result["week"] = week
    if days_left is not None:
        result["daysLeft"] = days_left
    return result


class Client:
    def __init__(self, max_requests):
        self.max_requests = max_requests
        self.requests = 0
        self.last_request = 0.0
        self.ticket = None

    def post(self, path, body):
        if self.requests >= self.max_requests:
            raise RuntimeError("request budget exhausted")
        wait = self.last_request + MIN_INTERVAL - time.monotonic()
        if wait > 0:
            time.sleep(wait)
        data = json.dumps(body).encode("utf-8")
        request = urllib.request.Request(
            BASE_URL + path,
            data=data,
            headers={"Content-Type": "application/json"},
        )
        if self.ticket:
            request.add_header("X-Authorization", self.ticket)
        self.requests += 1
        self.last_request = time.monotonic()
        try:
            with urllib.request.urlopen(request, timeout=20) as response:
                payload = json.loads(response.read().decode("utf-8"))
        except urllib.error.HTTPError as error:
            try:
                payload = json.loads(error.read().decode("utf-8"))
            except ValueError:
                raise RuntimeError("PlayFab request failed with HTTP %d" % error.code)
        except (urllib.error.URLError, ValueError) as error:
            raise RuntimeError("PlayFab request failed: %s" % error)
        if payload.get("code") != 200:
            message = payload.get("errorMessage") or payload.get("status") or "unknown error"
            raise RuntimeError("PlayFab error: %s" % message)
        return payload["data"]

    def login(self):
        custom_id = "offline-cake-race-" + uuid.uuid4().hex
        data = self.post(
            "/Client/LoginWithCustomID",
            {"TitleId": TITLE_ID, "CustomId": custom_id, "CreateAccount": True},
        )
        self.ticket = data["SessionTicket"]

    def cloud_script(self, function_name, parameters=None):
        body = {"FunctionName": function_name}
        if parameters is not None:
            body["FunctionParameter"] = parameters
        data = self.post("/Client/ExecuteCloudScript", body)
        error = data.get("Error")
        if error:
            message = error.get("Message") if isinstance(error, dict) else str(error)
            raise RuntimeError("cloud script %s failed: %s" % (function_name, message))
        return data.get("FunctionResult") or {}

    def fetch_week(self):
        result = self.cloud_script("fetchCakeRaceWeek")
        return result.get("week"), result.get("daysleft")

    def fetch_replay(self, track_index, player_level, handicap):
        result = self.cloud_script(
            "fetchOpponentReplay",
            {"trackIndex": track_index, "playerLevel": player_level, "handicap": handicap},
        )
        replay_value = (result.get("replay") or {}).get("Value") or ""
        if not replay_value:
            return None
        replay = json.loads(replay_value)
        return {
            "uniqueIdentifier": replay.get("uniqueIdentifier"),
            "playerLevel": int(replay.get("playerLevel") or 0),
            "collectTimes": {
                int(key): int(value) for key, value in (replay.get("collectTimes") or {}).items()
            },
        }


def collect(args):
    handles = [handicap for handicap in range(args.handicap_start, args.handicap_end + 1, args.handicap_step)]
    combinations = [(track, handicap) for track in args.tracks for handicap in handles]
    budget = max(0, args.max_requests - 2)
    combinations = combinations[:budget]

    client = Client(args.max_requests)
    client.login()
    week, days_left = client.fetch_week()
    samples = []
    empty = 0
    for track, handicap in combinations:
        try:
            replay = client.fetch_replay(track, args.player_level, handicap)
        except RuntimeError as error:
            print("Skipping track %d handicap %d: %s" % (track, handicap, error), file=sys.stderr)
            continue
        if replay is None:
            empty += 1
            continue
        samples.append(
            {
                "trackIndex": track,
                "handicap": handicap,
                "uniqueIdentifier": replay["uniqueIdentifier"],
                "playerLevel": replay["playerLevel"],
                "collectTimes": replay["collectTimes"],
            }
        )

    result = summarize(samples, week=week, days_left=days_left, requests=client.requests, empty=empty)
    result["sampledAt"] = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--out", default=OUTPUT)
    parser.add_argument("--max-requests", type=int, default=200)
    parser.add_argument("--tracks", type=parse_range, default=parse_range("0-6"))
    parser.add_argument("--handicap-start", type=int, default=-18)
    parser.add_argument("--handicap-end", type=int, default=18)
    parser.add_argument("--handicap-step", type=int, default=3)
    parser.add_argument("--player-level", type=int, default=15)
    parser.add_argument("--from-json", help="summarize an existing raw sample file instead of using the network")
    args = parser.parse_args()

    if args.from_json:
        with open(args.from_json, encoding="utf-8") as handle:
            raw = json.load(handle)
        result = summarize(
            raw.get("samples", []),
            week=raw.get("week"),
            days_left=raw.get("daysLeft"),
            requests=raw.get("requests", 0),
            empty=raw.get("emptyResponses", 0),
        )
        result["sampledAt"] = raw.get("sampledAt") or datetime.datetime.now(datetime.timezone.utc).strftime(
            "%Y-%m-%dT%H:%M:%SZ"
        )
    else:
        try:
            result = collect(args)
        except RuntimeError as error:
            print(error, file=sys.stderr)
            return 1

    with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(result, handle, indent=2, sort_keys=True)
        handle.write("\n")
    print("Wrote %s (%d samples, %d requests)." % (args.out, len(result["samples"]), result["requests"]))
    return 0


if __name__ == "__main__":
    sys.exit(main())
