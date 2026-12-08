"""The verdict of compare.py's per-pixel noise mask (--noise-runs).

A noise run is another run of the baseline's build, taken the same way. A
pixel of a shot is noise when it differs, by any amount, between the
baseline and any noise run; every other pixel is deterministic and must be
exactly equal in the candidate. Kept apart from compare.py, which needs
numpy and Pillow, so that check.py can test it with the standard library
alone (test_noise_mask.py).
"""

# A mask may cover at most this share of a shot's pixels (in percent). Over
# it the mask hides too much for the pair to count as checked: the reviewer
# looks at the pair, or raises the limit for the run on purpose.
MAX_MASK_PERCENT = 2.0

# The fewest noise runs a run envelope (compare.py --envelope) is drawn
# from: with fewer, the worst noise run is too likely to be a quiet one.
MIN_ENVELOPE_RUNS = 4

# Capture entry fields that must match for a noise run's image to describe the
# same frame as the baseline's.
FRAME_KEYS = ("scene", "levelState")


def noise_run_problem(capture_id, baseline_entry, entry, failed):
    """Why a noise run's shot cannot give a mask for the baseline's, or None."""
    if capture_id in failed:
        return "capture failed (%s)" % failed[capture_id]
    if entry is None:
        return "no image"
    if entry.get("timedOut"):
        return "timed out"
    for key in FRAME_KEYS:
        if entry.get(key) != baseline_entry.get(key):
            return "%s %r vs %r" % (key, baseline_entry.get(key), entry.get(key))
    return None


def mask_status(differing, outside, mask_pixels, total, max_mask_percent=MAX_MASK_PERCENT, mask_problem=None):
    """The status of a pair compared under a noise mask.

    differing: pixels that differ between baseline and candidate (any channel,
    any amount); outside: how many of them are not in the mask; mask_pixels:
    pixels in the mask; total: pixels in the image; mask_problem: why there is
    no mask (then mask_pixels and outside are ignored).
    """
    if differing == 0:
        return "ok"
    if mask_problem:
        return "no noise mask (%s)" % mask_problem
    if outside:
        return "%d pixels differ outside the noise mask" % outside
    percent = mask_pixels * 100.0 / total
    if percent > max_mask_percent:
        return "noise mask too large (%.3f%% of the pixels, limit %s%%)" % (percent, max_mask_percent)
    return "ok (noise mask)"


def envelope_status(differing, candidate_outside, candidate_mean, noise_outside, pair_means, problem=None):
    """The status of a pair judged by the run envelope (--envelope).

    Each noise run k is left out in turn, and the other noise runs give the
    mask: noise_outside[k] is how many of run k's pixels differ from the
    baseline outside that mask, candidate_outside[k] how many of the
    candidate's do, under the same mask. candidate_mean is the candidate's
    mean absolute difference from the baseline, pair_means those between
    every two runs of the baseline's build (the baseline and the noise runs).
    The candidate passes when, under every one of those masks, it leaves no
    more pixels outside than the worst noise run left under its own, and its
    mean difference is no larger than the largest between two runs of the
    baseline's build: measured this way, it cannot be told apart from another
    run of that build. differing: pixels that differ
    between baseline and candidate; problem: why there is no envelope.
    """
    if differing == 0:
        return "ok"
    if problem:
        return "no run envelope (%s)" % problem
    if len(noise_outside) < MIN_ENVELOPE_RUNS:
        return "no run envelope (%d noise runs, need %d)" % (len(noise_outside), MIN_ENVELOPE_RUNS)
    limit = max(noise_outside)
    worst = max(candidate_outside)
    if worst > limit:
        return "%d pixels outside the run envelope (the noise runs leave up to %d)" % (worst, limit)
    if candidate_mean > max(pair_means):
        return "mean difference %.4f over the run envelope's %.4f" % (candidate_mean, max(pair_means))
    return "ok (run envelope)"
