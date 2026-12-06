#!/usr/bin/env bash
# Prints run=true or run=false for a scheduled Unity workflow: true when the
# given paths changed since the commit of that workflow's last finished run
# (success or failure) on main, or when there is no such run. Other events
# (a manual run) always run. A skipped scheduled run counts as finished; its
# commit had the same Unity inputs as the run before it, so the comparison
# still starts from the last real build. Only scheduled runs count: a manual
# run may have built or tested only part of it (linux-unity.yml with only
# level_parity, say), and taking its commit would let the next scheduled run
# skip what that run left out.
#
# Usage: unity-inputs-changed.sh <workflow file name> <path>...
set -euo pipefail

workflow="$1"
shift

if [[ "${GITHUB_EVENT_NAME:-}" != schedule ]]; then
	echo "run=true"
	exit 0
fi

last="$(gh api "repos/$GITHUB_REPOSITORY/actions/workflows/$workflow/runs?branch=main&event=schedule&status=completed&per_page=30" \
	--jq '[.workflow_runs[] | select(.conclusion == "success" or .conclusion == "failure")][0].head_sha // empty')"

if [[ -z "$last" ]] || ! git cat-file -e "$last^{commit}" 2>/dev/null; then
	echo "No finished run of $workflow on main to compare with; running." >&2
	echo "run=true"
elif [[ -n "$(git diff --name-only "$last" HEAD -- "$@")" ]]; then
	echo "Unity inputs changed since $last; running." >&2
	echo "run=true"
else
	echo "No Unity input changed since $last; skipping." >&2
	echo "run=false"
fi
