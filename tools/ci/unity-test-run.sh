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

UNITY_TEST_POLL_SECONDS="${UNITY_TEST_POLL_SECONDS:-10}"
UNITY_TEST_POLL_LIMIT="${UNITY_TEST_POLL_LIMIT:-720}"

# Prints the "not started" status a request gets when it cannot be made.
not_started() {
    jq -cn --arg output "$1" '{status: "not started", output: $output}'
}

# Waits for the request made just now; prints the final status JSON. Stops
# at "completed", and at once at "error" or "cancelled": those end the run,
# and neither counts as a pass.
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
