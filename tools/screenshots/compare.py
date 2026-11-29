#!/usr/bin/env python3
"""Compares two screenshot runs of tools/screenshots/capture.py.

Usage:
  python3 -I tools/screenshots/compare.py <baseline-dir> <candidate-dir> <report-dir>
      [--pixel-threshold 24] [--max-mean 1.0] [--max-percent 0.5] [--filter REGEX]
      [--noise <metrics.json> ...]

Both directories hold the PNGs and capture.json written by one capture run
(one window size). For every image present in either run it computes:

- mean: mean absolute difference over all pixels and RGB channels (0-255);
- percent: share of pixels whose largest channel difference is above
  --pixel-threshold;
- max: the largest channel difference of any pixel.

An image fails when mean > --max-mean or percent > --max-percent, or when it
is missing from one run.

--noise takes the metrics.json of comparisons between two runs of the same
build (the run-to-run noise: animations driven by real time, chaotic
physics in the run frames); with several, the largest value per image
counts. An image that differed there may differ by up to twice that much
plus a small margin; it is then reported as "ok (noise)" instead of
failing. The report directory gets report.md, report.html
(baseline, candidate and diff side by side, worst first), metrics.json and
one diff image per compared pair. The exit code is 1 if any image failed.

Needs Pillow and numpy.
"""
import argparse
import html
import json
import os
import re
import sys

import numpy
from PIL import Image


def frame_times(info):
    """{id: mean real milliseconds per frame} recorded by the capture."""
    return {c["id"]: c["frameMs"] for c in info.get("captures", []) if c.get("frameMs")}


def median(values):
    values = sorted(values)
    return values[len(values) // 2] if values else None


def load_captures(directory):
    """Returns {id: file} from capture.json, or from the PNGs on disk."""
    path = os.path.join(directory, "capture.json")
    if os.path.exists(path):
        with open(path, encoding="utf-8") as stream:
            data = json.load(stream)
        return {entry["id"]: entry["file"] for entry in data["captures"]}, data
    captures = {}
    for root, _, files in os.walk(directory):
        for name in files:
            if name.endswith(".png"):
                file = os.path.relpath(os.path.join(root, name), directory)
                captures[file[:-4]] = file
    return captures, {}


def read_rgb(path):
    with Image.open(path) as image:
        return numpy.asarray(image.convert("RGB"), dtype=numpy.int16)


def diff_image(difference, path):
    """Writes a heat map: black where equal, brighter and redder where the
    largest channel difference is larger (x4, so small differences show)."""
    peak = difference.max(axis=2)
    amplified = numpy.clip(peak.astype(numpy.int32) * 4, 0, 255).astype(numpy.uint8)
    rgb = numpy.stack([amplified, (amplified // 3), numpy.zeros_like(amplified)], axis=2)
    Image.fromarray(rgb, "RGB").save(path, optimize=False, compress_level=3)


def load_noise(paths):
    noise = {}
    for path in paths or []:
        with open(path, encoding="utf-8") as stream:
            data = json.load(stream)
        for r in data["results"]:
            if not r.get("mean"):
                continue
            known = noise.get(r["id"])
            noise[r["id"]] = {
                "mean": max(r["mean"], known["mean"]) if known else r["mean"],
                "percent": max(r["percent"], known["percent"]) if known else r["percent"],
            }
    return noise


def compare(baseline_dir, candidate_dir, report_dir, pixel_threshold, max_mean, max_percent, pattern, noise_paths=None):
    noise = load_noise(noise_paths)
    baseline, baseline_info = load_captures(baseline_dir)
    candidate, candidate_info = load_captures(candidate_dir)
    ids = sorted(set(baseline) | set(candidate))
    if pattern:
        ids = [i for i in ids if re.search(pattern, i)]
    os.makedirs(os.path.join(report_dir, "diff"), exist_ok=True)
    results = []
    for capture_id in ids:
        result = {"id": capture_id, "status": "ok"}
        if capture_id not in baseline or capture_id not in candidate:
            result["status"] = "missing in " + ("baseline" if capture_id not in baseline else "candidate")
            result.update(mean=None, percent=None, max=None)
            results.append(result)
            continue
        a_path = os.path.join(baseline_dir, baseline[capture_id])
        b_path = os.path.join(candidate_dir, candidate[capture_id])
        result["baseline"] = os.path.abspath(a_path)
        result["candidate"] = os.path.abspath(b_path)
        a = read_rgb(a_path)
        b = read_rgb(b_path)
        if a.shape != b.shape:
            result["status"] = "size %dx%d vs %dx%d" % (a.shape[1], a.shape[0], b.shape[1], b.shape[0])
            result.update(mean=None, percent=None, max=None)
            results.append(result)
            continue
        difference = numpy.abs(a - b)
        peak = difference.max(axis=2)
        result["mean"] = float(difference.mean())
        result["percent"] = float((peak > pixel_threshold).mean() * 100.0)
        result["max"] = int(peak.max())
        diff_name = capture_id.replace("/", "__") + ".png"
        diff_image(difference, os.path.join(report_dir, "diff", diff_name))
        result["diff"] = os.path.join("diff", diff_name)
        if result["mean"] > max_mean or result["percent"] > max_percent:
            floor = noise.get(capture_id)
            if floor and result["mean"] <= 2 * floor["mean"] + 0.1 and result["percent"] <= 2 * floor["percent"] + 0.1:
                result["status"] = "ok (noise)"
            else:
                result["status"] = "over threshold"
        if capture_id in noise:
            result["noiseMean"] = noise[capture_id]["mean"]
        results.append(result)

    def badness(item):
        if item["mean"] is None:
            return (2, 0.0, item["id"])
        return (1 if not item["status"].startswith("ok") else 0, item["mean"], item["id"])

    results.sort(key=badness, reverse=True)
    times_a = frame_times(baseline_info)
    times_b = frame_times(candidate_info)
    common = [i for i in ids if i in times_a and i in times_b]
    timing = None
    if common:
        timing = {
            "images": len(common),
            "baselineMedianMs": median(times_a[i] for i in common),
            "candidateMedianMs": median(times_b[i] for i in common),
            "medianRatio": median(times_b[i] / times_a[i] for i in common),
        }
    settings = {
        "timing": timing,
        "baseline": os.path.abspath(baseline_dir),
        "candidate": os.path.abspath(candidate_dir),
        "baselineRun": {k: v for k, v in baseline_info.items() if k != "captures"},
        "candidateRun": {k: v for k, v in candidate_info.items() if k != "captures"},
        "pixelThreshold": pixel_threshold,
        "maxMean": max_mean,
        "maxPercent": max_percent,
        "noise": [os.path.abspath(p) for p in noise_paths] if noise_paths else None,
    }
    with open(os.path.join(report_dir, "metrics.json"), "w", encoding="utf-8") as stream:
        json.dump({"settings": settings, "results": results}, stream, indent=1)
    write_markdown(report_dir, settings, results)
    write_html(report_dir, settings, results)
    failed = [r for r in results if not r["status"].startswith("ok")]
    return results, failed


def fmt(value, digits):
    return "-" if value is None else ("%." + str(digits) + "f") % value


def write_markdown(report_dir, settings, results):
    failed = [r for r in results if not r["status"].startswith("ok")]
    compared = [r for r in results if r["mean"] is not None]
    lines = [
        "# Screenshot comparison",
        "",
        "- Baseline: `%s` (%s)" % (settings["baseline"], json.dumps(settings["baselineRun"])),
        "- Candidate: `%s` (%s)" % (settings["candidate"], json.dumps(settings["candidateRun"])),
        "- Thresholds: mean abs diff > %s or > %s%% of pixels differing by more than %d fails"
        % (settings["maxMean"], settings["maxPercent"], settings["pixelThreshold"])
        + ("; noise floor from %s" % ", ".join("`%s`" % p for p in settings["noise"]) if settings["noise"] else ""),
        "- %d images, %d compared, %d failed" % (len(results), len(compared), len(failed)),
    ]
    if settings.get("timing"):
        t = settings["timing"]
        lines.append(
            "- Real frame time while the targets settled (median over %d images): baseline %.2f ms, candidate %.2f ms,"
            " median per-image ratio %.2f" % (t["images"], t["baselineMedianMs"], t["candidateMedianMs"], t["medianRatio"])
        )
    if compared:
        means = sorted(r["mean"] for r in compared)
        lines.append(
            "- Mean abs diff: median %.3f, worst %.3f; identical images: %d"
            % (means[len(means) // 2], means[-1], sum(1 for r in compared if r["max"] == 0))
        )
    lines += ["", "| Status | Image | Mean abs diff | % pixels over | Max |", "|---|---|---:|---:|---:|"]
    for r in results:
        lines.append(
            "| %s | `%s` | %s | %s | %s |"
            % (r["status"], r["id"], fmt(r["mean"], 3), fmt(r["percent"], 3), "-" if r["max"] is None else r["max"])
        )
    with open(os.path.join(report_dir, "report.md"), "w", encoding="utf-8") as stream:
        stream.write("\n".join(lines) + "\n")


def write_html(report_dir, settings, results):
    rows = []
    for r in results:
        def image(path):
            if not path:
                return "<td>-</td>"
            src = html.escape(os.path.relpath(path, report_dir) if os.path.isabs(path) else path)
            return '<td><a href="%s"><img src="%s" loading="lazy"></a></td>' % (src, src)

        rows.append(
            "<tr class='%s'><th colspan=3>%s: %s &mdash; mean %s, %s%% over, max %s</th></tr><tr>%s%s%s</tr>"
            % (
                "ok" if r["status"].startswith("ok") else "bad",
                html.escape(r["id"]),
                html.escape(r["status"]),
                fmt(r["mean"], 3),
                fmt(r["percent"], 3),
                "-" if r["max"] is None else r["max"],
                image(r.get("baseline")),
                image(r.get("candidate")),
                image(r.get("diff")),
            )
        )
    page = """<!doctype html><meta charset="utf-8"><title>Screenshot comparison</title>
<style>body{font:14px system-ui;margin:16px}table{border-collapse:collapse;width:100%%}
th{text-align:left;padding:8px 4px 2px}td{width:33%%;padding:2px}img{width:100%%;display:block}
tr.bad th{color:#b00}</style>
<h1>Screenshot comparison</h1><p>Baseline <code>%s</code><br>Candidate <code>%s</code><br>
Columns: baseline, candidate, difference (x4). Worst first.</p>
<table>%s</table>""" % (html.escape(settings["baseline"]), html.escape(settings["candidate"]), "".join(rows))
    with open(os.path.join(report_dir, "report.html"), "w", encoding="utf-8") as stream:
        stream.write(page)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("baseline")
    parser.add_argument("candidate")
    parser.add_argument("report")
    parser.add_argument("--pixel-threshold", type=int, default=24)
    parser.add_argument("--max-mean", type=float, default=1.0)
    parser.add_argument("--max-percent", type=float, default=0.5)
    parser.add_argument("--filter", default=None)
    parser.add_argument("--noise", nargs="+", default=None)
    args = parser.parse_args()
    results, failed = compare(
        args.baseline, args.candidate, args.report, args.pixel_threshold, args.max_mean, args.max_percent, args.filter,
        args.noise,
    )
    print("%d images, %d failed; report: %s" % (len(results), len(failed), os.path.join(args.report, "report.md")))
    for r in failed[:20]:
        print("  %s: %s (mean %s, %s%% over)" % (r["id"], r["status"], fmt(r["mean"], 3), fmt(r["percent"], 3)))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
