"""Whether two screenshot runs were taken the same way (compare.py).

Kept apart from compare.py, which needs numpy and Pillow, so that check.py
can test it with the standard library alone (test_run_settings.py).
"""

# Run settings that must match for two runs to be comparable.
RUN_SETTINGS = ("mode", "size", "graphicsDevice", "options")

# Options that ScreenshotCapture records since it could set them, and the
# value a run taken before then had: text sharpening is on by default, and
# the captures ran in English.
OPTION_DEFAULTS = {"sharpText": True, "locale": "en-EN"}


def options(info):
    """A run's options, with the defaults filled in for what it does not
    record. None when the run records no options at all."""
    recorded = info.get("options")
    if recorded is None:
        return None
    return dict(OPTION_DEFAULTS, **recorded)


def settings_mismatch(baseline_info, candidate_info):
    mismatch = []
    for key in RUN_SETTINGS:
        if key == "options":
            baseline, candidate = options(baseline_info), options(candidate_info)
        else:
            baseline, candidate = baseline_info.get(key), candidate_info.get(key)
        if baseline != candidate:
            mismatch.append("%s: %r vs %r" % (key, baseline, candidate))
    return mismatch
