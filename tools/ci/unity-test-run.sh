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
# lock (tools/ci/editor_lock.py, held by an ancestor), whose holder has made
# sure the Editor was idle first (tools/ci/editor_reset.py).

UNITY_TEST_POLL_SECONDS="${UNITY_TEST_POLL_SECONDS:-10}"
UNITY_TEST_POLL_LIMIT="${UNITY_TEST_POLL_LIMIT:-720}"
# A request that takes seconds would otherwise wait for the first 10-second
# poll: the first polls come sooner. They are not counted in the limit.
UNITY_TEST_FAST_POLLS="${UNITY_TEST_FAST_POLLS:-10}"
UNITY_TEST_FAST_POLL_SECONDS="${UNITY_TEST_FAST_POLL_SECONDS:-1}"
# The longest a request is waited for, whatever the polls take: three times
# the slowest request in the 12-07 logs (the parity check, 759 s; the rest
# of the Edit Mode tests 276 s). A request still running then fails the
# check with the last status, as before.
UNITY_TEST_TIMEOUT="${UNITY_TEST_TIMEOUT:-2400}"
UNITY_STOP_POLL_SECONDS="${UNITY_STOP_POLL_SECONDS:-5}"
UNITY_STOP_POLL_LIMIT="${UNITY_STOP_POLL_LIMIT:-12}"
# stop_editor_work runs in the exit handler, which holds the lock for the
# next check: it gives up after this long, and each of its CLI calls after
# UNITY_STOP_CALL_SECONDS.
UNITY_STOP_TIMEOUT="${UNITY_STOP_TIMEOUT:-60}"
UNITY_STOP_CALL_SECONDS="${UNITY_STOP_CALL_SECONDS:-20}"
# One status request; the Editor answers it from a file, in well under a
# second.
UNITY_POLL_CALL_SECONDS="${UNITY_POLL_CALL_SECONDS:-60}"
unity_test_run_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

holds_editor_lock() {
    python3 -I "$unity_test_run_dir/editor_lock.py" --check 2>/dev/null
}

# Runs the unity CLI and ends it (SIGALRM) after $1 seconds, whatever it
# waits for: an Editor that hangs cannot hang the check.
unity_within() {
    local seconds="$1"
    shift
    perl -e 'alarm shift; exec @ARGV or die "exec $ARGV[0]: $!\n"' "$seconds" unity "$@"
}

# Sleeps $1 seconds. Bash runs a trap only once the foreground command
# returns, but a `wait` returns as soon as a trapped signal arrives: a
# check that is told to stop does so at once, not after the sleep. The
# exit handler ends the sleep left behind (stop_nap): it would keep the
# check's output open, and editor_lock.py holds the lock until the check's
# whole process group has exited.
nap_pid=""
nap() {
    sleep "$1" &
    nap_pid=$!
    wait "$nap_pid" || true
    nap_pid=""
}

stop_nap() {
    [[ -z "$nap_pid" ]] || kill "$nap_pid" 2>/dev/null || true
}

# Succeeds once no process has $project open any more: the Editor crashed or
# was killed (editor_reset.py --alive). The CLI cannot tell: it answers
# `test status` from the last run's file, which says "running" for ever after
# a crash (12-07: a check polled a dead Editor for 1 h 50 min), and it refuses
# connections for a while during every domain reload. A process that may or
# may not have the project open counts as alive: only a sure answer ends a wait.
editor_gone() {
    local status=0
    [[ -n "${project:-}" ]] || return 1
    python3 -I "$unity_test_run_dir/editor_reset.py" --alive "$project" >/dev/null 2>&1 || status=$?
    [[ "$status" == 1 ]]
}

# The Editor's log, which says what it did last (editor_reset.py writes it).
editor_log="${RS_EDITOR_LOG:-$HOME/rs-logs/int-editor.log}"

# The message for an Editor that exited during $1, and the exit code that
# says so: not the PR's result, but the machine's, so the caller runs the
# check again (~/rs-logs/queue.sh does, once) and nothing is posted.
# shellcheck disable=SC2034 # read by local-unity-check.sh
EDITOR_EXITED=4
editor_exited_message() {
    printf 'Unity Editor exited during %s (see %s)\n' "$1" "$editor_log"
}

# For an exit handler: after the first TERM, INT, HUP or ALRM, a second one
# ends the script at once with that signal's code, and a command started with
# run_interruptibly is stopped. The handler's waits are bounded, but a person
# who signals twice wants it gone now; the next lock holder resets the Editor
# and the worktree anyway.
second_signal_exits() {
    trap 'interrupted_exit 129' HUP
    trap 'interrupted_exit 130' INT
    trap 'interrupted_exit 142' ALRM
    trap 'interrupted_exit 143' TERM
}

interruptible_pid=""
interrupted_exit() {
    echo "Second signal: exiting without waiting for the Editor or putting the worktree back" >&2
    stop_nap
    if [[ -n "$interruptible_pid" ]]; then
        pkill -TERM -P "$interruptible_pid" 2>/dev/null || true
        kill -TERM "$interruptible_pid" 2>/dev/null || true
    fi
    trap - EXIT
    exit "$1"
}

# Runs "$@" in the background and waits for it, so the traps set by
# second_signal_exits run as soon as a signal arrives.
run_interruptibly() {
    local status=0
    "$@" &
    interruptible_pid=$!
    wait "$interruptible_pid" || status=$?
    interruptible_pid=""
    return "$status"
}

# Best effort, for a check that ends early (a timeout, a signal): cancels a
# test run, leaves Play mode, and waits up to UNITY_STOP_POLL_LIMIT polls,
# and no longer than UNITY_STOP_TIMEOUT seconds, for the Editor to say
# neither runs, before the check puts its worktree back. An Editor that has
# exited has nothing to stop. Nothing more is promised on the way out: the
# next lock holder makes sure the Editor is idle before it uses it
# (tools/ci/editor_reset.py).
stop_editor_work() {
    local state mode deadline=$((SECONDS + UNITY_STOP_TIMEOUT))
    if editor_gone; then
        echo "The Editor has exited: nothing to stop" >&2
        return 0
    fi
    state="$(unity_within "$UNITY_STOP_CALL_SECONDS" command test status "${target[@]}" --format json 2>/dev/null | jq -r '.status // empty' 2>/dev/null || true)"
    if [[ "$state" == running ]]; then
        unity_within "$UNITY_STOP_CALL_SECONDS" command test cancel "${target[@]}" >/dev/null 2>&1 || true
    fi
    unity_within "$UNITY_STOP_CALL_SECONDS" command editor.playmode stop "${target[@]}" >/dev/null 2>&1 || true
    for _ in $(seq 1 "$UNITY_STOP_POLL_LIMIT"); do
        state="$(unity_within "$UNITY_STOP_CALL_SECONDS" command test status "${target[@]}" --format json 2>/dev/null | jq -r '.status // empty' 2>/dev/null || true)"
        mode="$(unity_within "$UNITY_STOP_CALL_SECONDS" command editor status "${target[@]}" --format json 2>/dev/null | jq -r '.playMode // empty' 2>/dev/null || true)"
        [[ "$state" != running && "$mode" == stopped ]] && return 0
        if editor_gone; then
            echo "The Editor has exited: nothing to stop" >&2
            return 0
        fi
        [[ "$SECONDS" -lt "$deadline" ]] || break
        nap "$UNITY_STOP_POLL_SECONDS"
    done
    echo "The Editor did not say it stopped; the next lock holder resets it" >&2
}

# Sets test_state to the "not started" status a request gets when it
# cannot be made.
not_started() {
    test_state="$(jq -cn --arg output "$1" '{status: "not started", output: $output}')"
}

# Waits for the request made just now; sets test_state to the final status
# JSON. Stops at "completed", and at once at "error" or "cancelled": those
# are final. Stops with {"status":"editor exited"} as soon as no process has
# the project open (editor_gone), and with the last poll's status after
# UNITY_TEST_POLL_LIMIT polls or UNITY_TEST_TIMEOUT seconds. The polls run in
# the caller's shell, not in a $(...), so a signal to the check is handled
# within one status request.
wait_for_tests() {
    local detail="$1" poll=0 deadline=$((SECONDS + UNITY_TEST_TIMEOUT))
    test_state=""
    for _ in $(seq 1 $((UNITY_TEST_FAST_POLLS + UNITY_TEST_POLL_LIMIT))); do
        poll=$((poll + 1))
        if [[ "$poll" -le "$UNITY_TEST_FAST_POLLS" ]]; then
            nap "$UNITY_TEST_FAST_POLL_SECONDS"
        else
            nap "$UNITY_TEST_POLL_SECONDS"
        fi
        test_state="$(unity_within "$UNITY_POLL_CALL_SECONDS" command test status --detail "$detail" "${target[@]}" --format json 2>/dev/null || true)"
        case "$(jq -r '.status // empty' <<<"$test_state" 2>/dev/null)" in
            completed | error | cancelled) return 0 ;;
        esac
        if editor_gone; then
            test_state="$(jq -cn --arg output "no process has $project open any more" '{status: "editor exited", output: $output}')"
            return 0
        fi
        [[ "$SECONDS" -lt "$deadline" ]] || break
    done
    [[ -n "$test_state" ]] || test_state='{"status":"no status"}'
}

# Runs one test request and waits for it; sets test_state to the final
# status JSON: the Editor's, with every test's result and duration, or
# {"status":"not started"}, {"status":"editor exited"} or the last poll's
# when it never finished.
run_tests() {
    if ! holds_editor_lock; then
        not_started "this check does not run under the integration Editor's lock (tools/ci/editor_lock.py)"
        return
    fi
    rm -f "$project/Temp/pipeline_test_status.json"
    local started
    if ! started="$(unity_within 300 command test run "$@" --timeout 3600 --async-tests true "${target[@]}" 2>&1)"; then
        not_started "$started"
        return
    fi
    wait_for_tests full
}

# Runs one test by its full name, [Explicit] ones included, and sets
# test_state to the final status JSON with every test's result.
run_named_test() {
    local name="$1"
    if ! holds_editor_lock; then
        not_started "this check does not run under the integration Editor's lock (tools/ci/editor_lock.py)"
        return
    fi
    rm -f "$project/Temp/pipeline_test_status.json"
    local started
    if ! started="$(unity_within 300 command test run --mode editor --filter "$name" --include-explicit true --timeout 3600 --async-tests true "${target[@]}" 2>&1)"; then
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
