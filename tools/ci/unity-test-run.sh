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
# The longest a request is waited for, whatever the polls take: what the
# tests themselves allow, plus five minutes. A request runs with
# `--timeout 3600`; a named test is waited for as long as the slowest one
# allows itself, the parity check's [Timeout] of 2 hours (the full rebake
# allows 30 minutes). The 12-07 logs show 759 s for the parity check and
# 276 s for the slowest group. These only catch an Editor that lives on and
# does not answer: one that has exited ends the wait at once. A request
# still running then fails the check with the last status, as before.
UNITY_TEST_TIMEOUT="${UNITY_TEST_TIMEOUT:-3900}"
UNITY_NAMED_TEST_TIMEOUT="${UNITY_NAMED_TEST_TIMEOUT:-7500}"
UNITY_STOP_POLL_SECONDS="${UNITY_STOP_POLL_SECONDS:-5}"
UNITY_STOP_POLL_LIMIT="${UNITY_STOP_POLL_LIMIT:-12}"
# stop_editor_work runs in the exit handler, which holds the lock for the
# next check: it gives up after this long, and none of its CLI calls runs
# past that (each one gets at most UNITY_STOP_CALL_SECONDS).
UNITY_STOP_TIMEOUT="${UNITY_STOP_TIMEOUT:-60}"
UNITY_STOP_CALL_SECONDS="${UNITY_STOP_CALL_SECONDS:-20}"
# One status request; the Editor answers it from a file, in well under a
# second.
UNITY_POLL_CALL_SECONDS="${UNITY_POLL_CALL_SECONDS:-60}"
unity_test_run_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

holds_editor_lock() {
    python3 -I "$unity_test_run_dir/editor_lock.py" --check 2>/dev/null
}

# Runs "$@" in the background and waits for it. Bash runs a trap only once
# the foreground command returns, but a `wait` returns as soon as a trapped
# signal arrives: a check that is told to stop does so at once, not after the
# command (a recompile may take half an hour). The exit handler ends what is
# left behind (end_descendants). A background command reads no stdin.
interruptibly() {
    "$@" &
    wait "$!"
}

# Sleeps $1 seconds, interruptibly.
nap() {
    interruptibly sleep "$1" || true
}

# Runs the unity CLI and ends it (SIGALRM) after $1 seconds, whatever it
# waits for: an Editor that hangs cannot hang the check. Interruptibly.
unity_within() {
    local seconds="$1"
    shift
    # shellcheck disable=SC2016 # Perl's variables, not the shell's
    interruptibly perl -e 'alarm shift; exec @ARGV or die "exec $ARGV[0]: $!\n"' "$seconds" unity "$@"
}

# unity_within, with what the CLI prints in unity_output instead of on
# stdout; with --errors first, what it prints on stderr too. A $(...) would
# run it in a subshell that the check waits for in the foreground, which a
# signal cannot interrupt: the output goes through a file instead, in a
# folder of the check's own (unity_read_dir, removed by end_unity_reads).
# The scripts run under macOS's bash 3.2: no $BASHPID or `wait -n`.
unity_output=""
unity_read_dir=""
unity_read() {
    local status=0 file
    start_unity_reads
    file="$(mktemp "$unity_read_dir/output.XXXXXX")"
    if [[ "$1" == --errors ]]; then
        shift
        unity_within "$@" >"$file" 2>&1 || status=$?
    else
        unity_within "$@" >"$file" 2>/dev/null || status=$?
    fi
    unity_output="$(<"$file")"
    rm -f "$file"
    return "$status"
}

# Makes the folder now. A background subshell (run_interruptibly) that made
# it itself would leave it behind: call this before starting one.
start_unity_reads() {
    [[ -n "$unity_read_dir" ]] || unity_read_dir="$(mktemp -d "${TMPDIR:-/tmp}/rs-unity-read.XXXXXX")"
}

end_unity_reads() {
    [[ -z "$unity_read_dir" ]] || rm -rf "$unity_read_dir"
}

# How long a call may take that must end by the deadline $2: $1 seconds, or
# less when less is left (at least one second).
seconds_before() {
    local left=$(($2 - SECONDS))
    [[ "$left" -ge 1 ]] || left=1
    [[ "$left" -lt "$1" ]] || left="$1"
    echo "$left"
}

# The PIDs of every process below $1, parents before their children.
descendants() {
    local child
    for child in $(pgrep -P "$1" 2>/dev/null); do
        echo "$child"
        descendants "$child"
    done
}

# Sends signal $1 to every process this shell started that still runs: a
# unity call or a sleep a signal cut short, and what they started. Nothing of
# the check may outlive it: editor_lock.py gives the lock to the next holder
# as soon as the check exits, and an Editor command still running then would
# overlap with that holder's work.
end_descendants() {
    local pids
    pids="$(descendants "$$")"
    if [[ -n "$pids" ]]; then
        # shellcheck disable=SC2086 # one PID per word
        kill "-$1" $pids 2>/dev/null || true
    fi
}

# Succeeds once no Editor has $project open any more: it crashed or was
# killed (editor_reset.py --alive, which does not count its import workers).
# The CLI cannot tell: it answers `test status` from the last run's file,
# which says "running" for ever after a crash (12-07: a check polled a dead
# Editor for 1 h 50 min), and it refuses connections for a while during
# every domain reload. When that cannot be told (the process list could not
# be read, or a process may or may not have the project open), the Editor
# counts as alive: only a sure answer ends a wait.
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
# ends the script at once with that signal's code. The handler's waits are
# bounded, but a person who signals twice wants it gone now; the next lock
# holder resets the Editor and the worktree anyway.
second_signal_exits() {
    trap 'interrupted_exit 129' HUP
    trap 'interrupted_exit 130' INT
    trap 'interrupted_exit 142' ALRM
    trap 'interrupted_exit 143' TERM
}

# Kills everything the check still runs (a cleanup request to the Editor
# included, and the CLI calls nested in it) before it exits and the lock is
# given back.
interrupted_exit() {
    echo "Second signal: exiting without waiting for the Editor or putting the worktree back" >&2
    end_descendants KILL
    end_unity_reads
    trap - EXIT
    exit "$1"
}

# Runs "$@" interruptibly, so the traps set by second_signal_exits run as
# soon as a signal arrives.
run_interruptibly() {
    interruptibly "$@"
}

# Best effort, for a check that ends early (a timeout, a signal): cancels a
# test run, leaves Play mode, and waits up to UNITY_STOP_POLL_LIMIT polls
# for the Editor to say neither runs, before the check puts its worktree
# back. No call runs past UNITY_STOP_TIMEOUT seconds. An Editor that has
# exited has nothing to stop. Nothing more is promised on the way out: the
# next lock holder makes sure the Editor is idle before it uses it
# (tools/ci/editor_reset.py).
stop_editor_work() {
    local state mode deadline=$((SECONDS + UNITY_STOP_TIMEOUT))
    if editor_gone; then
        echo "The Editor has exited: nothing to stop" >&2
        return 0
    fi
    unity_read "$(seconds_before "$UNITY_STOP_CALL_SECONDS" "$deadline")" command test status "${target[@]}" --format json || true
    state="$(jq -r '.status // empty' <<<"$unity_output" 2>/dev/null || true)"
    if [[ "$state" == running && "$SECONDS" -lt "$deadline" ]]; then
        unity_within "$(seconds_before "$UNITY_STOP_CALL_SECONDS" "$deadline")" command test cancel "${target[@]}" >/dev/null 2>&1 || true
    fi
    if [[ "$SECONDS" -lt "$deadline" ]]; then
        unity_within "$(seconds_before "$UNITY_STOP_CALL_SECONDS" "$deadline")" command editor.playmode stop "${target[@]}" >/dev/null 2>&1 || true
    fi
    for _ in $(seq 1 "$UNITY_STOP_POLL_LIMIT"); do
        [[ "$SECONDS" -lt "$deadline" ]] || break
        unity_read "$(seconds_before "$UNITY_STOP_CALL_SECONDS" "$deadline")" command test status "${target[@]}" --format json || true
        state="$(jq -r '.status // empty' <<<"$unity_output" 2>/dev/null || true)"
        [[ "$SECONDS" -lt "$deadline" ]] || break
        unity_read "$(seconds_before "$UNITY_STOP_CALL_SECONDS" "$deadline")" command editor status "${target[@]}" --format json || true
        mode="$(jq -r '.playMode // empty' <<<"$unity_output" 2>/dev/null || true)"
        [[ "$state" != running && "$mode" == stopped ]] && return 0
        if editor_gone; then
            echo "The Editor has exited: nothing to stop" >&2
            return 0
        fi
        [[ "$SECONDS" -lt "$deadline" ]] || break
        nap "$(seconds_before "$UNITY_STOP_POLL_SECONDS" "$deadline")"
    done
    echo "The Editor did not say it stopped; the next lock holder resets it" >&2
}

# Sets test_state to the "not started" status a request gets when it
# cannot be made.
not_started() {
    test_state="$(jq -cn --arg output "$1" '{status: "not started", output: $output}')"
}

# Waits for the request made just now, for at most $2 seconds; sets
# test_state to the final status JSON. Stops at "completed", and at once at
# "error" or "cancelled": those are final. Stops with {"status":"editor
# exited"} as soon as no Editor has the project open (editor_gone), and with
# the last poll's status after UNITY_TEST_POLL_LIMIT polls or $2 seconds. The
# polls run in the caller's shell, interruptibly, so a signal to the check
# is handled at once.
wait_for_tests() {
    local detail="$1" poll=0 deadline=$((SECONDS + $2))
    test_state=""
    for _ in $(seq 1 $((UNITY_TEST_FAST_POLLS + UNITY_TEST_POLL_LIMIT))); do
        poll=$((poll + 1))
        if [[ "$poll" -le "$UNITY_TEST_FAST_POLLS" ]]; then
            nap "$UNITY_TEST_FAST_POLL_SECONDS"
        else
            nap "$UNITY_TEST_POLL_SECONDS"
        fi
        unity_read "$(seconds_before "$UNITY_POLL_CALL_SECONDS" "$deadline")" command test status --detail "$detail" "${target[@]}" --format json || true
        test_state="$unity_output"
        case "$(jq -r '.status // empty' <<<"$test_state" 2>/dev/null)" in
            completed | error | cancelled) return 0 ;;
        esac
        if editor_gone; then
            test_state="$(jq -cn --arg output "no Editor has $project open any more" '{status: "editor exited", output: $output}')"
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
    if ! unity_read --errors 300 command test run "$@" --timeout 3600 --async-tests true "${target[@]}"; then
        not_started "$unity_output"
        return
    fi
    wait_for_tests full "$UNITY_TEST_TIMEOUT"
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
    if ! unity_read --errors 300 command test run --mode editor --filter "$name" --include-explicit true --timeout 3600 --async-tests true "${target[@]}"; then
        not_started "$unity_output"
        return
    fi
    wait_for_tests full "$UNITY_NAMED_TEST_TIMEOUT"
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
