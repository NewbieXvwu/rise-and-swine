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
# request is made unless this process holds the integration Editor's lock,
# /tmp/rs-local-check.lock: ~/rs-logs/run-check.sh takes it for the check it
# starts, and local-unity-check.sh takes it when it was started otherwise.

UNITY_TEST_POLL_SECONDS="${UNITY_TEST_POLL_SECONDS:-10}"
UNITY_TEST_POLL_LIMIT="${UNITY_TEST_POLL_LIMIT:-720}"
LOCAL_CHECK_LOCK="${LOCAL_CHECK_LOCK:-/tmp/rs-local-check.lock}"
LOCAL_CHECK_LOCK_WAIT="${LOCAL_CHECK_LOCK_WAIT:-20}"

# Succeeds when the lock's owner (the PID in it) is this process or one of
# its ancestors.
holds_editor_lock() {
    local owner pid
    owner="$(cat "$LOCAL_CHECK_LOCK/pid" 2>/dev/null)" || return 1
    [[ "$owner" =~ ^[0-9]+$ ]] || return 1
    pid=$$
    while [[ "$pid" =~ ^[0-9]+$ && "$pid" -gt 1 ]]; do
        [[ "$pid" == "$owner" ]] && return 0
        pid="$(ps -o ppid= -p "$pid" 2>/dev/null | tr -d ' ')"
    done
    return 1
}

# Takes the lock unless an ancestor holds it, as run-check.sh does: waits
# while a live process owns it and takes over one whose owner has died. A
# lock with no PID yet is being taken; it counts as stale only if it still
# has none a moment later.
take_editor_lock() {
    holds_editor_lock && return 0
    local owner
    until mkdir "$LOCAL_CHECK_LOCK" 2>/dev/null; do
        owner="$(cat "$LOCAL_CHECK_LOCK/pid" 2>/dev/null || true)"
        if [[ -z "$owner" ]]; then
            sleep 2
            owner="$(cat "$LOCAL_CHECK_LOCK/pid" 2>/dev/null || true)"
        fi
        if [[ -z "$owner" ]] || ! kill -0 "$owner" 2>/dev/null; then
            rm -rf "$LOCAL_CHECK_LOCK"
            continue
        fi
        sleep "$LOCAL_CHECK_LOCK_WAIT"
    done
    echo $$ >"$LOCAL_CHECK_LOCK/pid"
    LOCAL_CHECK_LOCK_TAKEN=1
}

# Gives the lock back if take_editor_lock took it.
release_editor_lock() {
    if [[ "${LOCAL_CHECK_LOCK_TAKEN:-}" == 1 ]]; then
        rm -rf "$LOCAL_CHECK_LOCK"
        LOCAL_CHECK_LOCK_TAKEN=""
    fi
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
        not_started "this check does not hold the integration Editor's lock $LOCAL_CHECK_LOCK"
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
        not_started "this check does not hold the integration Editor's lock $LOCAL_CHECK_LOCK"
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
