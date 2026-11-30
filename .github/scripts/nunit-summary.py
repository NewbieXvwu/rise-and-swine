"""Summarize a Unity Test Framework (NUnit 3) result file for GitHub Actions.

Usage: python3 -I nunit-summary.py <results.xml> <title>

Prints one ::error:: annotation per failed test, appends a table row and the
failures to $GITHUB_STEP_SUMMARY, and exits non-zero when the file is missing,
holds no test cases, or any test failed.
"""

import os
import sys
import xml.etree.ElementTree as ET


def summary(text):
    path = os.environ.get("GITHUB_STEP_SUMMARY")
    if path:
        with open(path, "a", encoding="utf-8") as f:
            f.write(text + "\n")


def annotation(text):
    # Workflow commands end at a newline; keep the first lines of a message.
    return " ".join(text.strip().splitlines()[:3]).replace("%", "%25")[:500]


def main():
    path, title = sys.argv[1], sys.argv[2]
    if not os.path.isfile(path):
        print(f"::error::{title}: Unity wrote no test results to {path} (see the log).")
        summary(f"**{title}**: no test results (the Editor did not finish the run).")
        return 1

    root = ET.parse(path).getroot()
    cases = list(root.iter("test-case"))
    counts = {"Passed": 0, "Failed": 0, "Skipped": 0, "Inconclusive": 0}
    failures = []
    for case in cases:
        result = case.get("result", "")
        counts[result] = counts.get(result, 0) + 1
        if result == "Failed":
            message = case.findtext("failure/message") or case.get("label") or "failed"
            failures.append((case.get("fullname", case.get("name", "?")), message))

    duration = float(root.get("duration", "0") or 0)
    summary(f"**{title}**: {counts['Passed']} passed, {counts['Failed']} failed, "
            f"{counts['Skipped'] + counts['Inconclusive']} skipped, {duration / 60:.1f} min")
    for name, message in failures:
        print(f"::error title={title}::{name}: {annotation(message)}")
        summary(f"- `{name}`: {annotation(message)}")

    if not cases:
        print(f"::error::{title}: the run selected no tests.")
        return 1
    if not failures and root.get("result", "").startswith("Failed"):
        # A failure outside any test case, such as a fixture's setup.
        message = root.findtext(".//failure/message") or root.get("label") or "failed"
        print(f"::error title={title}::{annotation(message)}")
        return 1
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
