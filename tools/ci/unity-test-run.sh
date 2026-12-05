# Test requests to a resident Editor, sourced by tools/ci/local-unity-check.sh
# (its unit tests: test_unity_test_run.py). Needs $project (the Editor's
# project folder) and the target array (--project-path ... --no-banner).
#
# The Editor answers `unity command test status` from the status file of the
# last run, Temp/pipeline_test_status.json, and deletes it only once a new
# request has started. A request that never starts (refused, Editor gone,
# bad arguments) would leave the last run's "completed" there for the next
# poll to read as this run's result. So every request starts by deleting
# the file, a refused request reports "not started", and a named test is
# only accepted when the status names that test and it passed.
#
# The status carries no run ID (the pipeline keeps one only in its request
# file and never reports it), so a status cannot be claimed by its request:
# two checks sharing the Editor could each read the other's result, and a
# request for the same test would pass on the other check's run. So no
# request is made unless this process runs under the integration Editor's
# lock (tools/ci/editor_lock.py, held by an ancestor).

UNITY_TEST_POLL_SECONDS="${UNITY_TEST_POLL_SECONDS:-10}"
UNITY_TEST_POLL_LIMIT="${UNITY_TEST_POLL_LIMIT:-720}"
UNITY_STOP_POLL_SECONDS="${UNITY_STOP_POLL_SECONDS:-5}"
UNITY_STOP_POLL_LIMIT="${UNITY_STOP_POLL_LIMIT:-60}"
UNITY_KILL_WAIT_SECONDS="${UNITY_KILL_WAIT_SECONDS:-60}"
unity_test_run_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

holds_editor_lock() {
    python3 -I "$unity_test_run_dir/editor_lock.py" --check 2>/dev/null
}

# Whether the Editor says, in so many words, that nothing runs: both status
# requests answer with JSON, the test status is a finished run ("completed"
# or "error") or no run at all, and the Editor is "ready" with Play mode
# "stopped". No answer, an empty answer, a running test and a "cancelled"
# one (the status is written when the cancel is asked for, not when the run
# has unwound) are not idle.
editor_is_idle() {
    local test editor
    test="$(unity command test status "${target[@]}" --format json 2>/dev/null)" || return 1
    editor="$(unity command editor status "${target[@]}" --format json 2>/dev/null)" || return 1
    [[ -n "$test" && -n "$editor" ]] || return 1
    jq -e '(. // {}) | type == "object" and ((.status // "none") | IN("completed", "error", "none"))' <<<"$test" >/dev/null 2>&1 || return 1
    jq -e '.status == "ready" and .playMode == "stopped"' <<<"$editor" >/dev/null 2>&1
}

# Stops what a check left running in the Editor (a test run, Play mode)
# before the check puts its worktree back: a check that ends early (a
# timeout, a signal) must not change the files a test still reads. When the
# Editor does not say it is idle (editor_is_idle) within
# UNITY_STOP_POLL_LIMIT polls after the cancel, the integration Editor
# process ($project's) is terminated (TERM, then KILL), and run-check.sh
# starts a new one before the next check. Fails only when that process
# cannot be stopped either.
stop_editor_work() {
    editor_is_idle && return 0
    local state mode
    state="$(unity command test status "${target[@]}" --format json 2>/dev/null || true)"
    if [[ "$(jq -r '.status // empty' <<<"$state" 2>/dev/null)" == running ]]; then
        unity command test cancel "${target[@]}" >/dev/null 2>&1 || true
    fi
    mode="$(unity command editor status "${target[@]}" --format json 2>/dev/null | jq -r '.playMode // empty' 2>/dev/null || true)"
    if [[ "$mode" != stopped ]]; then
        unity command editor.playmode stop "${target[@]}" >/dev/null 2>&1 || true
    fi
    for _ in $(seq 1 "$UNITY_STOP_POLL_LIMIT"); do
        editor_is_idle && return 0
        sleep "$UNITY_STOP_POLL_SECONDS"
    done
    echo "The Editor does not say it is idle after it was asked to stop: terminating it" >&2
    stop_editor_process
}

# Terminates the Editor that has $project open: TERM, up to
# UNITY_KILL_WAIT_SECONDS for it to exit, then KILL.
stop_editor_process() {
    local pids
    pids="$(pgrep -f -- "-projectPath ${project}( |\$)" || true)"
    [[ -n "$pids" ]] || return 0
    # shellcheck disable=SC2086 # One PID per word.
    kill -TERM $pids 2>/dev/null || true
    for _ in $(seq 1 "$UNITY_KILL_WAIT_SECONDS"); do
        pids="$(pgrep -f -- "-projectPath ${project}( |\$)" || true)"
        [[ -n "$pids" ]] || return 0
        sleep 1
    done
    # shellcheck disable=SC2086
    kill -KILL $pids 2>/dev/null || true
    sleep 1
    pids="$(pgrep -f -- "-projectPath ${project}( |\$)" || true)"
    [[ -z "$pids" ]] || { echo "The Editor ($pids) did not exit" >&2; return 1; }
}

# Prints the "not started" status a request gets when it cannot be made.
not_started() {
    jq -cn --arg output "$1" '{status: "not started", output: $output}'
}

# Waits for the request made just now; prints the final status JSON. Stops
# at "completed", and at once at "error" or "cancelled": those are final.
wait_for_tests() {
    local detail="$1" state=""
    for _ in $(seq 1 "$UNITY_TEST_POLL_LIMIT"); do
        sleep "$UNITY_TEST_POLL_SECONDS"
        state="$(unity command test status --detail "$detail" "${target[@]}" --format json 2>/dev/null || true)"
        case "$(jq -r '.status // empty' <<<"$state" 2>/dev/null)" in
            completed | error | cancelled) break ;;
        esac
    done
    printf '%s\n' "${state:-"{\"status\":\"no status\"}"}"
}

# Runs one test request and waits for it; prints the final status JSON:
# the Editor's, or {"status":"not started"} or the last poll's when it
# never finished.
run_tests() {
    if ! holds_editor_lock; then
        not_started "this check does not run under the integration Editor's lock (tools/ci/editor_lock.py)"
        return
    fi
    rm -f "$project/Temp/pipeline_test_status.json"
    local started
    if ! started="$(unity command test run "$@" --timeout 3600 --async-tests true "${target[@]}" 2>&1)"; then
        not_started "$started"
        return
    fi
    wait_for_tests failures
}

# Runs one test by its full name, [Explicit] ones included, and prints the
# final status JSON with every test's result.
run_named_test() {
    local name="$1"
    if ! holds_editor_lock; then
        not_started "this check does not run under the integration Editor's lock (tools/ci/editor_lock.py)"
        return
    fi
    rm -f "$project/Temp/pipeline_test_status.json"
    local started
    if ! started="$(unity command test run --mode editor --filter "$name" --include-explicit true --timeout 3600 --async-tests true "${target[@]}" 2>&1)"; then
        not_started "$started"
        return
    fi
    wait_for_tests full
}

# Succeeds only when a run_named_test status is a finished run of exactly
# that one test, and it passed. Prints why not otherwise.
named_test_passed() {
    local state="$1" name="$2"
    jq -e --arg name "$name" '
        .status == "completed" and .summary.total == 1 and .summary.passed == 1 and
        ((.results // []) | length == 1 and .[0].fullName == $name and .[0].status == "Passed")' <<<"$state" >/dev/null 2>&1 && return 0
    jq -r --arg name "$name" '
        if .status != "completed" then "the run of \($name) did not finish: \(.status // "no status")\(if .output then " (\(.output))" elif .message then " (\(.message))" else "" end)"
        else "the run was not one passing \($name): \(.summary.total // 0) tests, \(.summary.passed // 0) passed, results \([(.results // [])[] | "\(.fullName) \(.status)"] | join(", "))"
        end' <<<"$state" 2>/dev/null || echo "the run of $name left no readable status"
    return 1
}
