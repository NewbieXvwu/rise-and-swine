#!/usr/bin/env python3
"""Compares two screenshot runs of tools/screenshots/capture.py.

Usage:
  python3 -I tools/screenshots/compare.py <baseline-dir> <candidate-dir> <report-dir>
      [--pixel-threshold 24] [--max-mean 1.0] [--max-percent 0.5] [--filter REGEX]
      [--noise <metrics.json> ... | --noise-runs <run-dir> ... [--max-mask-percent 2.0] [--envelope REGEX]]
      [--allow-settings-mismatch]

Both directories hold the PNGs and capture.json written by one capture run
(one window size). For every image present in either run it computes:

- mean: mean absolute difference over all pixels and RGB channels (0-255);
- percent: share of pixels whose largest channel difference is above
  --pixel-threshold;
- max: the largest channel difference of any pixel.

An image fails when mean > --max-mean or percent > --max-percent. A shot
also fails when either run was asked for it (capture.json "expected") but has
no image, including when both runs lack it; the report gives the stage each
run stopped at ("failed"). A pair whose level wait timed out in either run, or
whose scene or level state differs, is not comparable and fails too.

The two runs must have been taken the same way: same capture mode (screen or
offscreen), window size, graphics device and graphics options. Otherwise the
comparison stops (exit code 2) unless --allow-settings-mismatch is given.

--noise takes the metrics.json of comparisons between two runs of the same
build (the run-to-run noise: animations driven by real time, chaotic
physics in the run frames); with several, the largest value per image
counts. An image that differed there may differ by up to twice that much
plus a small margin; it is then reported as "ok (noise)" instead of
failing. A noise report computed with another --pixel-threshold is
refused.

--noise-runs takes, instead, the directories of more runs of the baseline's
build (one window size each, taken the same way as the baseline) and
compares per pixel: a pixel of a shot is noise when it differs, by any
amount, between the baseline and any of those runs, and the noise pixels of
a shot are its noise mask. A pair then passes only when every pixel that
differs between baseline and candidate, by any amount, is in the mask; the
mean and percent thresholds do not apply. Where two runs of the baseline
agree, the candidate must be exactly equal. A pair that differs also fails
when its mask covers more than --max-mask-percent of the image (too much is
hidden for the pair to count as checked; look at it) or when a noise run
cannot give a mask for it (no image, failed, timed out, another scene or
level state). The masks are written to mask/ in the report directory.
Take at least four noise runs (README.md, "Per-pixel noise mask").

--envelope REGEX (with --noise-runs) judges the shots it matches by the run
envelope instead of the mask: for shots that no number of runs makes
repeatable, such as the /run frames, whose contraption's first physics step
depends on the order earlier work left the engine's objects in (README.md,
"Run frames"). Each noise run is left out in turn and compared with the
baseline under the mask of the others. The candidate passes when it leaves
no more pixels outside the mask of all the noise runs than the second
largest of those left-out counts, and its mean difference is no larger than
the second largest between two runs of the baseline's build (the baseline
and the noise runs; noise_mask.envelope_status). The mask size limit does
not apply to these shots. It needs at least six noise runs, and a regex that
matches at least one shot. It is lenient by nature: a change smaller than
what the shot's own runs do among themselves passes.

The report directory gets report.md, report.html (baseline, candidate and
diff side by side, worst first), metrics.json and one diff image per
compared pair. The exit code is 1 if any image failed.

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

# -I leaves the script's directory off the path.
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from noise_mask import MAX_MASK_PERCENT, envelope_status, mask_status, noise_run_problem, second_largest  # noqa: E402
from run_settings import settings_mismatch  # noqa: E402


def frame_times(info):
    """{id: mean real milliseconds per frame} recorded by the capture."""
    return {c["id"]: c["frameMs"] for c in info.get("captures", []) if c.get("frameMs")}


def median(values):
    values = sorted(values)
    return values[len(values) // 2] if values else None


def load_captures(directory):
    """Returns ({id: capture entry}, run info) from capture.json, or the PNGs
    on disk when there is no capture.json."""
    path = os.path.join(directory, "capture.json")
    if os.path.exists(path):
        with open(path, encoding="utf-8") as stream:
            data = json.load(stream)
        return {entry["id"]: entry for entry in data["captures"]}, data
    captures = {}
    for root, _, files in os.walk(directory):
        for name in files:
            if name.endswith(".png"):
                file = os.path.relpath(os.path.join(root, name), directory)
                captures[file[:-4]] = {"id": file[:-4], "file": file}
    return captures, {}


def failures(info):
    """{shot id: "stage: reason"} from a run's "failed" list. Older runs
    stored bare ids."""
    result = {}
    for entry in info.get("failed", []):
        if isinstance(entry, str):
            result[entry] = "failed"
        else:
            result[entry["id"]] = "%s: %s" % (entry.get("stage", "?"), entry.get("reason", "failed"))
    return result




def read_rgb(path):
    with Image.open(path) as image:
        return numpy.asarray(image.convert("RGB"), dtype=numpy.int16)


def diff_image(difference, path, mask=None):
    """Writes a heat map: black where equal, brighter and redder where the
    largest channel difference is larger (x4, so small differences show).
    With a noise mask, the mask is dark blue, differences inside it are blue
    and differences outside it are at least half bright, so that a
    difference of one level still shows, and ringed in red, so that a single
    pixel still shows in a scaled-down view."""
    peak = difference.max(axis=2)
    amplified = numpy.clip(peak.astype(numpy.int32) * 4, 0, 255).astype(numpy.uint8)
    if mask is None:
        rgb = numpy.stack([amplified, (amplified // 3), numpy.zeros_like(amplified)], axis=2)
    else:
        outside = (peak > 0) & ~mask
        red = numpy.where(outside, numpy.maximum(amplified, 128), 0).astype(numpy.uint8)
        green = numpy.where(outside, red // 3, numpy.where(mask, amplified // 2, 0)).astype(numpy.uint8)
        blue = numpy.where(mask, numpy.maximum(amplified, 48), 0).astype(numpy.uint8)
        rgb = numpy.stack([red, green, blue], axis=2)
        ring = grow(outside, 12) & ~grow(outside, 9)
        rgb[ring & (peak == 0)] = (255, 0, 0)
    Image.fromarray(rgb, "RGB").save(path, optimize=False, compress_level=3)


def grow(mask, radius):
    """The mask grown by radius pixels in every direction (a square)."""
    grown = mask.copy()
    for axis in (0, 1):
        source = grown.copy()
        for shift in range(1, radius + 1):
            if axis == 0:
                grown[shift:] |= source[:-shift]
                grown[:-shift] |= source[shift:]
            else:
                grown[:, shift:] |= source[:, :-shift]
                grown[:, :-shift] |= source[:, shift:]
    return grown


def load_noise_runs(paths, baseline_info):
    """[(directory, {id: capture entry}, {id: failure})] of the noise runs,
    each checked to have been taken the same way as the baseline."""
    runs = []
    for path in paths or []:
        captures, info = load_captures(path)
        mismatch = settings_mismatch(baseline_info, info)
        if mismatch:
            raise SystemExit("Noise run %s was not taken the same way as the baseline: %s" % (path, "; ".join(mismatch)))
        runs.append((path, captures, failures(info)))
    return runs


def noise_differences(capture_id, baseline_entry, baseline_rgb, runs):
    """([(differs, image)] per noise run: where it differs from the baseline,
    by any amount, and its pixels), None; or (None, why there are none)."""
    differences = []
    for directory, captures, failed in runs:
        entry = captures.get(capture_id)
        problem = noise_run_problem(capture_id, baseline_entry, entry, failed)
        if problem is None:
            noise = read_rgb(os.path.join(directory, entry["file"]))
            if noise.shape != baseline_rgb.shape:
                problem = "size %dx%d" % (noise.shape[1], noise.shape[0])
        if problem:
            return None, "%s: %s" % (directory, problem)
        differences.append(((noise != baseline_rgb).any(axis=2), noise))
    return differences, None


def run_envelope(baseline_rgb, differences):
    """Each noise run left out in turn: how many of its differing pixels lie
    outside the mask of the other noise runs; and the mean absolute
    difference of every pair of runs of the baseline's build (the baseline
    and the noise runs)."""
    noise_outside = []
    for k, (differs, _) in enumerate(differences):
        others = numpy.zeros(differs.shape, dtype=bool)
        for j, (other, _) in enumerate(differences):
            if j != k:
                others |= other
        noise_outside.append(int((differs & ~others).sum()))
    runs = [baseline_rgb] + [image for _, image in differences]
    pair_means = [float(numpy.abs(runs[i] - runs[j]).mean()) for i in range(len(runs)) for j in range(i + 1, len(runs))]
    return noise_outside, pair_means


def load_noise(paths, pixel_threshold):
    noise = {}
    for path in paths or []:
        with open(path, encoding="utf-8") as stream:
            data = json.load(stream)
        threshold = data.get("settings", {}).get("pixelThreshold")
        if threshold != pixel_threshold:
            raise SystemExit(
                "%s was computed with --pixel-threshold %s, not %s; its percentages do not apply"
                % (path, threshold, pixel_threshold)
            )
        for r in data["results"]:
            if not r.get("mean"):
                continue
            known = noise.get(r["id"])
            noise[r["id"]] = {
                "mean": max(r["mean"], known["mean"]) if known else r["mean"],
                "percent": max(r["percent"], known["percent"]) if known else r["percent"],
            }
    return noise


def compare(baseline_dir, candidate_dir, report_dir, pixel_threshold, max_mean, max_percent, pattern,
            noise_paths=None, allow_settings_mismatch=False, noise_run_paths=None, max_mask_percent=MAX_MASK_PERCENT,
            envelope=None):
    if noise_paths and noise_run_paths:
        raise SystemExit("--noise and --noise-runs do not go together: a pair is judged by one of them")
    if envelope is not None:
        if not noise_run_paths:
            raise SystemExit("--envelope needs --noise-runs")
        try:
            envelope_pattern = re.compile(envelope)
        except re.error as error:
            raise SystemExit("--envelope %r is not a regular expression: %s" % (envelope, error))
    else:
        envelope_pattern = None
    noise = load_noise(noise_paths, pixel_threshold)
    baseline, baseline_info = load_captures(baseline_dir)
    candidate, candidate_info = load_captures(candidate_dir)
    mismatch = settings_mismatch(baseline_info, candidate_info)
    if mismatch and not allow_settings_mismatch:
        raise SystemExit("The runs were not taken the same way: " + "; ".join(mismatch))
    # Without capture.json a run records neither how it was taken nor its
    # frame states, so nothing would show that a noise run is one of the
    # baseline's build taken the same way.
    if noise_run_paths and not baseline_info:
        raise SystemExit("--noise-runs needs a baseline with capture.json")
    noise_runs = load_noise_runs(noise_run_paths, baseline_info)
    expected = set(baseline_info.get("expected", [])) | set(candidate_info.get("expected", []))
    failed_a = failures(baseline_info)
    failed_b = failures(candidate_info)
    ids = sorted(set(baseline) | set(candidate) | expected | set(failed_a) | set(failed_b))
    if pattern:
        ids = [i for i in ids if re.search(pattern, i)]
    if envelope_pattern and not any(envelope_pattern.search(i) for i in ids):
        raise SystemExit("--envelope %r matches no shot" % envelope)
    os.makedirs(os.path.join(report_dir, "diff"), exist_ok=True)
    if noise_runs:
        os.makedirs(os.path.join(report_dir, "mask"), exist_ok=True)
    results = []
    for capture_id in ids:
        result = {"id": capture_id, "status": "ok"}
        if capture_id not in baseline or capture_id not in candidate:
            sides = [side for side, shots in (("baseline", baseline), ("candidate", candidate)) if capture_id not in shots]
            why = [
                "%s %s" % (side, failed.get(capture_id, "no record"))
                for side, shots, failed in (("baseline", baseline, failed_a), ("candidate", candidate, failed_b))
                if capture_id not in shots
            ]
            result["status"] = "missing in %s (%s)" % (" and ".join(sides) if len(sides) == 1 else "both", "; ".join(why))
            result.update(mean=None, percent=None, max=None)
            results.append(result)
            continue
        why = [f"{side} {failed[capture_id]}" for side, failed in (("baseline", failed_a), ("candidate", failed_b))
               if capture_id in failed]
        if why:
            result.update(status="capture failed (" + "; ".join(why) + ")", mean=None, percent=None, max=None)
            results.append(result)
            continue
        entry_a = baseline[capture_id]
        entry_b = candidate[capture_id]
        a_path = os.path.join(baseline_dir, entry_a["file"])
        b_path = os.path.join(candidate_dir, entry_b["file"])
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
        mask = mask_problem = None
        in_envelope = bool(envelope_pattern and envelope_pattern.search(capture_id))
        if in_envelope:
            result["envelopeShot"] = True
        if noise_runs:
            differences, mask_problem = noise_differences(capture_id, entry_a, a, noise_runs)
            if differences is not None:
                mask = numpy.zeros(peak.shape, dtype=bool)
                for differs, _ in differences:
                    mask |= differs
            differing = peak > 0
            result["differing"] = int(differing.sum())
            if in_envelope and differences is not None:
                noise_outside, pair_means = run_envelope(a, differences)
                result["envelope"] = {
                    "noiseOutside": noise_outside,
                    "pairMeans": pair_means,
                    "limit": second_largest(noise_outside) if noise_outside else None,
                    "meanLimit": second_largest(pair_means) if pair_means else None,
                }
            if mask is not None:
                result["maskPercent"] = float(mask.mean() * 100.0)
                result["outside"] = int((differing & ~mask).sum())
                Image.fromarray(mask).save(os.path.join(report_dir, "mask", diff_name), optimize=False, compress_level=3)
                result["mask"] = os.path.join("mask", diff_name)
        diff_image(difference, os.path.join(report_dir, "diff", diff_name), mask)
        result["diff"] = os.path.join("diff", diff_name)
        not_comparable = [
            "%s timed out" % side for side, entry in (("baseline", entry_a), ("candidate", entry_b)) if entry.get("timedOut")
        ] + [
            "%s %r vs %r" % (key, entry_a.get(key), entry_b.get(key))
            for key in ("scene", "levelState")
            if entry_a.get(key) != entry_b.get(key)
        ]
        if not_comparable:
            result["status"] = "not comparable (%s)" % "; ".join(not_comparable)
        elif in_envelope:
            envelope_result = result.get("envelope") or {}
            result["status"] = envelope_status(
                result["differing"], result.get("outside", 0), result["mean"],
                envelope_result.get("noiseOutside", []), envelope_result.get("pairMeans", []), mask_problem,
            )
        elif noise_runs:
            result["status"] = mask_status(
                result["differing"], result.get("outside", 0), int(mask.sum()) if mask is not None else 0,
                peak.size, max_mask_percent, mask_problem,
            )
        elif result["mean"] > max_mean or result["percent"] > max_percent:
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
        "settingsMismatch": mismatch,
        "noise": [os.path.abspath(p) for p in noise_paths] if noise_paths else None,
        "noiseRuns": [os.path.abspath(p) for p in noise_run_paths] if noise_run_paths else None,
        "maxMaskPercent": max_mask_percent if noise_run_paths else None,
        "envelope": envelope,
    }
    with open(os.path.join(report_dir, "metrics.json"), "w", encoding="utf-8") as stream:
        json.dump({"settings": settings, "results": results}, stream, indent=1)
    write_markdown(report_dir, settings, results)
    write_html(report_dir, settings, results)
    failed = [r for r in results if not r["status"].startswith("ok")]
    return results, failed


def fmt(value, digits):
    return "-" if value is None else ("%." + str(digits) + "f") % value


def run_summary(run):
    # The shot lists are in metrics.json; the header only says how the run was taken.
    summary = {k: v for k, v in run.items() if k not in ("expected", "failed")}
    summary["failed"] = len(run.get("failed", []))
    return summary


def write_markdown(report_dir, settings, results):
    failed = [r for r in results if not r["status"].startswith("ok")]
    compared = [r for r in results if r["mean"] is not None]
    masked = bool(settings.get("noiseRuns"))
    lines = [
        "# Screenshot comparison",
        "",
        "- Baseline: `%s` (%s)" % (settings["baseline"], json.dumps(run_summary(settings["baselineRun"]))),
        "- Candidate: `%s` (%s)" % (settings["candidate"], json.dumps(run_summary(settings["candidateRun"]))),
    ]
    if masked:
        lines.append(
            "- Noise mask from %s: a pixel that differs outside the mask fails, and so does a differing image whose"
            " mask covers more than %s%% of it" % (", ".join("`%s`" % p for p in settings["noiseRuns"]), settings["maxMaskPercent"])
        )
        if settings.get("envelope"):
            lines.append(
                "- Shots matching `%s` are judged by the run envelope instead: with each noise run left out in turn,"
                " the candidate may leave no more pixels outside the mask than the second largest count a noise run leaves"
                " outside the mask of the others (Limit), and its mean difference may be no larger than the second largest"
                " between two runs of the baseline's build" % settings["envelope"]
            )
    else:
        lines.append(
            "- Thresholds: mean abs diff > %s or > %s%% of pixels differing by more than %d fails"
            % (settings["maxMean"], settings["maxPercent"], settings["pixelThreshold"])
            + ("; noise floor from %s" % ", ".join("`%s`" % p for p in settings["noise"]) if settings["noise"] else "")
        )
    if settings.get("settingsMismatch"):
        lines.append("- **Taken differently** (--allow-settings-mismatch): " + "; ".join(settings["settingsMismatch"]))
    lines += [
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
    if masked:
        noisy = sorted((r for r in compared if r.get("maskPercent")), key=lambda r: r["maskPercent"], reverse=True)
        lines.append(
            "- Images with a noise mask: %d; largest masks: %s"
            % (len(noisy), ", ".join("`%s` %.3f%%" % (r["id"], r["maskPercent"]) for r in noisy[:5]) or "none")
        )
    header = "| Status | Image | Mean abs diff | % pixels over | Max |"
    lines += ["", header + (" Mask % | Differing px | Outside mask | Limit |" if masked else ""),
              "|---|---|---:|---:|---:|" + ("---:|---:|---:|---:|" if masked else "")]
    for r in results:
        row = "| %s | `%s` | %s | %s | %s |" % (
            r["status"], r["id"], fmt(r["mean"], 3), fmt(r["percent"], 3), "-" if r["max"] is None else r["max"])
        if masked:
            limit = (r.get("envelope") or {}).get("limit")
            row += " %s | %s | %s | %s |" % (fmt(r.get("maskPercent"), 3), r.get("differing", "-"), r.get("outside", "-"),
                                             "-" if limit is None else limit)
        lines.append(row)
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

        mask = ""
        if "maskPercent" in r:
            mask = ", mask %s%%, %d px outside it" % (fmt(r["maskPercent"], 3), r["outside"])
        rows.append(
            "<tr class='%s'><th colspan=3>%s: %s &mdash; mean %s, %s%% over, max %s%s</th></tr><tr>%s%s%s</tr>"
            % (
                "ok" if r["status"].startswith("ok") else "bad",
                html.escape(r["id"]),
                html.escape(r["status"]),
                fmt(r["mean"], 3),
                fmt(r["percent"], 3),
                "-" if r["max"] is None else r["max"],
                html.escape(mask),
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
Columns: baseline, candidate, difference (x4; with a noise mask: mask dark blue, differences in it blue,
differences outside it red). Worst first.</p>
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
    parser.add_argument("--noise-runs", nargs="+", default=None)
    parser.add_argument("--max-mask-percent", type=float, default=MAX_MASK_PERCENT)
    parser.add_argument("--envelope", default=None)
    parser.add_argument("--allow-settings-mismatch", action="store_true")
    args = parser.parse_args()
    try:
        results, failed = compare(
            args.baseline, args.candidate, args.report, args.pixel_threshold, args.max_mean, args.max_percent,
            args.filter, args.noise, args.allow_settings_mismatch, args.noise_runs, args.max_mask_percent,
            args.envelope,
        )
    except SystemExit as error:
        print(error, file=sys.stderr)
        return 2
    print("%d images, %d failed; report: %s" % (len(results), len(failed), os.path.join(args.report, "report.md")))
    for r in failed[:20]:
        print("  %s: %s (mean %s, %s%% over)" % (r["id"], r["status"], fmt(r["mean"], 3), fmt(r["percent"], 3)))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
