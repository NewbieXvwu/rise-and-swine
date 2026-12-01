#!/usr/bin/env python3
"""Cuts the world-text samples out of two screenshot runs and compares them.

Usage:
  python3 -I tools/screenshots/text_pairs.py <before-dir> <after-dir> <report-dir>
      [--margin 16] [--pixel-threshold 24]

Both directories hold one capture run (one locale, one window size) with the
text-samples.json that ScreenshotCapture writes: the screen rectangle of
every converted text in every capture. A sample is matched by capture id and
hierarchy path; its crop is the union of its rectangles in the two runs plus
--margin pixels, so a text that moved or changed size is inside the crop on
both sides.

Per sample:
- mean, percent (share of pixels whose largest channel difference is above
  --pixel-threshold) and max, as compare.py computes them;
- shift: the translation that best aligns the two crops (phase correlation,
  refined to a tenth of a pixel). A layout difference shows up here; edge
  rendering does not move the text;
- flat: the share of pixels that differ above the threshold although both
  images are flat there (no edge within a pixel). Glyph edges are where SDF
  and bitmap text may differ; a different tint, a missing glyph or a
  clipped region differs on flat pixels too;
- bounds: the largest difference, in pixels, between the two runs' screen
  rectangles of the text's renderer bounds (what hit tests and sorting by
  distance see).

The report directory gets report.md, metrics.json and, per sample, a PNG
with before, after and the difference amplified 4x, side by side.

Needs Pillow and numpy.
"""
import argparse
import json
import os
import sys

import numpy
from PIL import Image


def load_samples(directory):
    """{(capture, path): [entries]}; several objects can share a path (the
    part buttons of one list)."""
    path = os.path.join(directory, "text-samples.json")
    with open(path, encoding="utf-8") as stream:
        entries = json.load(stream)
    samples = {}
    for entry in entries:
        samples.setdefault((entry["capture"], entry["path"]), []).append(entry)
    return samples


def match(before, after):
    """Pairs the entries of one path in the two runs, nearest centre first."""
    def centre(entry):
        return (entry["x"] + entry["width"] / 2, entry["y"] + entry["height"] / 2)

    pairs = []
    remaining = list(after)
    for entry in sorted(before, key=centre):
        if not remaining:
            break
        x, y = centre(entry)
        nearest = min(remaining, key=lambda other: (centre(other)[0] - x) ** 2 + (centre(other)[1] - y) ** 2)
        remaining.remove(nearest)
        pairs.append((entry, nearest))
    return pairs


def load_image(directory, capture):
    return numpy.asarray(Image.open(os.path.join(directory, capture + ".png")).convert("RGB")).astype(numpy.int16)


def union(a, b, margin, width, height):
    left = min(a["x"], b["x"]) - margin
    top = min(a["y"], b["y"]) - margin
    right = max(a["x"] + a["width"], b["x"] + b["width"]) + margin
    bottom = max(a["y"] + a["height"], b["y"] + b["height"]) + margin
    left, top = max(0, int(left)), max(0, int(top))
    right, bottom = min(width, int(right + 0.999)), min(height, int(bottom + 0.999))
    return left, top, right, bottom


def phase_shift(a, b):
    """The (dx, dy) that moves b onto a, to a tenth of a pixel."""
    a = a - a.mean()
    b = b - b.mean()
    window = numpy.outer(numpy.hanning(a.shape[0]), numpy.hanning(a.shape[1]))
    fa = numpy.fft.fft2(a * window)
    fb = numpy.fft.fft2(b * window)
    cross = fa * numpy.conj(fb)
    cross /= numpy.maximum(numpy.abs(cross), 1e-9)
    correlation = numpy.real(numpy.fft.ifft2(cross))
    peak = numpy.unravel_index(numpy.argmax(correlation), correlation.shape)
    shift = []
    for axis, size in ((1, correlation.shape[1]), (0, correlation.shape[0])):
        index = peak[axis]
        before = list(peak)
        after = list(peak)
        before[axis] = (index - 1) % size
        after[axis] = (index + 1) % size
        c0, c1, c2 = correlation[tuple(before)], correlation[peak], correlation[tuple(after)]
        denominator = c0 - 2 * c1 + c2
        fraction = 0.5 * (c0 - c2) / denominator if denominator != 0 else 0.0
        value = index + fraction
        if value > size / 2:
            value -= size
        shift.append(round(float(value), 1))
    return shift[0], shift[1]


def flat_mask(image):
    """Pixels whose 3x3 neighbourhood varies by at most 16 levels."""
    gray = image.max(axis=2)
    padded = numpy.pad(gray, 1, mode="edge")
    neighbourhood = numpy.stack([padded[y:y + gray.shape[0], x:x + gray.shape[1]] for y in range(3) for x in range(3)])
    return (neighbourhood.max(axis=0) - neighbourhood.min(axis=0)) <= 16


def compare(before_dir, after_dir, report_dir, margin, threshold):
    before = load_samples(before_dir)
    after = load_samples(after_dir)
    os.makedirs(report_dir, exist_ok=True)
    results = []
    images = {}
    work = []
    for key in sorted(set(before) | set(after)):
        capture, path = key
        if key not in before or key not in after or len(before[key]) != len(after[key]):
            results.append({"capture": capture, "path": path, "status": "only in " + ("after" if key not in before else "before") if key not in before or key not in after else "different counts"})
            continue
        for index, (entry_before, entry_after) in enumerate(match(before[key], after[key])):
            work.append((capture, path if len(before[key]) == 1 else "%s #%d" % (path, index + 1), entry_before, entry_after))
    for capture, path, entry_before, entry_after in work:
        if capture not in images:
            images[capture] = (load_image(before_dir, capture), load_image(after_dir, capture))
        image_before, image_after = images[capture]
        height, width = image_before.shape[:2]
        left, top, right, bottom = union(entry_before, entry_after, margin, width, height)
        if right - left < 4 or bottom - top < 4:
            # Scrolled out of view in both runs: nothing to compare.
            continue
        crop_before = image_before[top:bottom, left:right]
        crop_after = image_after[top:bottom, left:right]
        difference = numpy.abs(crop_before - crop_after)
        largest = difference.max(axis=2)
        over = largest > threshold
        flat = flat_mask(crop_before) & flat_mask(crop_after)
        dx, dy = phase_shift(crop_before.max(axis=2).astype(float), crop_after.max(axis=2).astype(float))
        name = (capture + "/" + path).replace("/", "__").replace(" #", "__")
        strip = numpy.concatenate([crop_before, crop_after, numpy.minimum(difference * 4, 255)], axis=1).astype(numpy.uint8)
        scale = max(1, 300 // max(1, bottom - top))
        picture = Image.fromarray(strip)
        if scale > 1:
            picture = picture.resize((picture.width * scale, picture.height * scale), Image.NEAREST)
        picture.save(os.path.join(report_dir, name + ".png"))
        results.append({
            "capture": capture,
            "path": path,
            "rect": [left, top, right - left, bottom - top],
            "mean": round(float(difference.mean()), 3),
            "percent": round(100.0 * float(over.mean()), 3),
            "max": int(largest.max()),
            "flat": round(100.0 * float((over & flat).mean()), 3),
            "shift": [dx, dy],
            "bounds": round(max(abs(entry_before[k] - entry_after[k]) for k in ("x", "y", "width", "height")), 2),
            "image": name + ".png",
            "status": "compared",
        })
    with open(os.path.join(report_dir, "metrics.json"), "w", encoding="utf-8") as stream:
        json.dump(results, stream, indent=1)
    lines = [
        "# World text pairs",
        "",
        "- Before: `%s`" % before_dir,
        "- After: `%s`" % after_dir,
        "- Pixel threshold %d, margin %d px" % (threshold, margin),
        "",
        "| Capture | Text | Mean | % over | Max | % flat | Shift (px) | Bounds (px) | Image |",
        "|---|---|---|---|---|---|---|---|---|",
    ]
    for result in results:
        if result["status"] != "compared":
            lines.append("| %s | %s | %s | | | | | | |" % (result["capture"], result["path"], result["status"]))
            continue
        lines.append("| %s | %s | %.3f | %.3f | %d | %.3f | %.1f, %.1f | %.2f | %s |" % (
            result["capture"], result["path"], result["mean"], result["percent"], result["max"], result["flat"],
            result["shift"][0], result["shift"][1], result["bounds"], result["image"]))
    with open(os.path.join(report_dir, "report.md"), "w", encoding="utf-8") as stream:
        stream.write("\n".join(lines) + "\n")
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("before")
    parser.add_argument("after")
    parser.add_argument("report")
    parser.add_argument("--margin", type=int, default=16)
    parser.add_argument("--pixel-threshold", type=int, default=24)
    arguments = parser.parse_args()
    results = compare(arguments.before, arguments.after, arguments.report, arguments.margin, arguments.pixel_threshold)
    compared = [r for r in results if r["status"] == "compared"]
    print("%d samples compared, %d not (see %s)" % (len(compared), len(results) - len(compared), os.path.join(arguments.report, "report.md")))
    return 0 if len(compared) == len(results) else 1


if __name__ == "__main__":
    sys.exit(main())
