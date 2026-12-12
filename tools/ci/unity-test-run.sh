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
# `--timeout 3600`; a named test is waited for up to a [Timeout] of 2 hours.
# That was the level parity check's, the slowest test a check ran by name;
# I3 step (d) deleted it with the binary level data, and no check runs a test
# by name now (Statistical, 12 hours, is run by hand). The 12-07 logs show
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
#
# editor_lock.py signals the check's whole process group, so the command can
# die of the same TERM (or HUP, INT) before the signal reaches this shell:
# the kernel hands it to the group's processes one at a time, and the sender
# can be preempted in between. bash 3.2's `wait` then returns the command's
# 143 with no trap pending, and the check would carry on as if the command
# had failed (post a status, run its next step) until the signal lands after
# that step. 12-09, under load: about 2% of group signals, the shell's own
# signal at most 10 ms behind. So after a command dies of such a signal this
# waits, interruptibly, up to UNITY_SIGNAL_GRACE_SECONDS for the shell's own,
# and the trap runs then; the exit handler ends that sleep (end_descendants).
# A command killed alone (nothing in the check does that) only costs the
# wait. SIGALRM is the watchdog's (unity_within), and
# editor_lock.py passes one on to the group as SIGTERM.
UNITY_SIGNAL_GRACE_SECONDS="${UNITY_SIGNAL_GRACE_SECONDS:-2}"
interruptibly() {
    local status=0
    "$@" &
    wait "$!" || status=$?
    case "$status" in
        129 | 130 | 143)
            sleep "$UNITY_SIGNAL_GRACE_SECONDS" </dev/null >/dev/null 2>&1 &
            wait "$!" || true
            ;;
    esac
    return "$status"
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
    local status=0
    if [[ "$1" == --errors ]]; then
        shift
        read_output --errors unity_within "$@" || status=$?
    else
        read_output unity_within "$@" || status=$?
    fi
    unity_output="$command_output"
    return "$status"
}

# Runs "$@" interruptibly with what it prints in command_output, through a
# file as unity_read does: for git and gh, whose calls can stall on the
# network as well (GPT's review of #352). With --errors first, stderr goes
# into command_output too; otherwise it stays on the caller's stderr.
command_output=""
read_output() {
    local status=0 file
    start_unity_reads
    file="$(mktemp "$unity_read_dir/output.XXXXXX")"
    if [[ "$1" == --errors ]]; then
        shift
        interruptibly "$@" >"$file" 2>&1 || status=$?
    else
        interruptibly "$@" >"$file" || status=$?
    fi
    command_output="$(<"$file")"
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

# Sleeps $1 seconds, or until the deadline $2 when that comes first: a wait
# does not sleep past its own time limit. Sleeps not at all once it is past.
nap_before() {
    local left=$(($2 - SECONDS))
    [[ "$left" -gt 0 ]] || return 0
    if [[ "$1" =~ ^[0-9]+$ && "$1" -gt "$left" ]]; then
        nap "$left"
    else
        nap "$1"
    fi
}

# The PIDs of every process below $1, parents before their children.
# A process that end_descendants leaves alone, with what it started: the
# second integration worktree's half (local-unity-check.sh), which gets one
# signal of its own and is waited for (a second signal would end its exit
# handler before it put its worktree back).
spared_descendant=""
descendants() {
    local child
    for child in $(pgrep -P "$1" 2>/dev/null); do
        [[ "$child" != "$spared_descendant" ]] || continue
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
    # The second worktree's half too (DeepSeek's review of #509): left alone it
    # would hold that worktree's lock and could still write its result.
    spared_descendant=""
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
# exited"} as soon as no Editor has the project open (editor_gone), with
# {"status":"timed out"} once $2 seconds have passed, and with the last
# poll's status after UNITY_TEST_POLL_LIMIT polls. No poll starts once the
# time is up, and an answer that comes back after it is not taken, a passing
# one included (GPT's review of #352). The polls run in the caller's shell,
# interruptibly, so a signal to the check is handled at once.
wait_for_tests() {
    local detail="$1" poll=0 deadline=$((SECONDS + $2))
    test_state=""
    for _ in $(seq 1 $((UNITY_TEST_FAST_POLLS + UNITY_TEST_POLL_LIMIT))); do
        poll=$((poll + 1))
        if [[ "$poll" -le "$UNITY_TEST_FAST_POLLS" ]]; then
            nap_before "$UNITY_TEST_FAST_POLL_SECONDS" "$deadline"
        else
            nap_before "$UNITY_TEST_POLL_SECONDS" "$deadline"
        fi
        if [[ "$SECONDS" -ge "$deadline" ]]; then
            tests_timed_out "$2"
            return 0
        fi
        unity_read "$(seconds_before "$UNITY_POLL_CALL_SECONDS" "$deadline")" command test status --detail "$detail" "${target[@]}" --format json || true
        if [[ "$SECONDS" -gt "$deadline" ]]; then
            tests_timed_out "$2"
            return 0
        fi
        test_state="$unity_output"
        case "$(jq -r '.status // empty' <<<"$test_state" 2>/dev/null)" in
            completed | error | cancelled) return 0 ;;
        esac
        if editor_gone; then
            test_state="$(jq -cn --arg output "no Editor has $project open any more" '{status: "editor exited", output: $output}')"
            return 0
        fi
    done
    [[ -n "$test_state" ]] || test_state='{"status":"no status"}'
}

# Sets test_state to the status of a wait that ran out of its $1 seconds,
# naming the last status it read.
tests_timed_out() {
    local last
    last="$(jq -r '.status // empty' <<<"$test_state" 2>/dev/null || true)"
    test_state="$(jq -cn --arg output "no final status within $1 s; the last poll said ${last:-nothing}" '{status: "timed out", output: $output}')"
}

# Runs one test request and waits for it; sets test_state to the final
# status JSON: the Editor's, with every test's result and duration, or
# {"status":"not started"}, {"status":"editor exited"} or the last poll's
# when it never finished. Runs it once more when it failed only because
# com.unity.pipeline logged an error during a domain reload
# (with_one_reload_retry).
run_tests() {
    with_one_reload_retry run_tests_once "$@"
}

run_tests_once() {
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
# test_state to the final status JSON with every test's result. Retried as
# run_tests is.
run_named_test() {
    with_one_reload_retry run_named_test_once "$@"
}

run_named_test_once() {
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

# How many requests with_one_reload_retry ran a second time, and which
# tests made it, for the check's summary; and whether the latest request
# was (true), or was to be but the second request did not finish (not
# started, timed out or the Editor exited: not-finished), so its failure says which.
reload_retries=0
# shellcheck disable=SC2034 # read by local-unity-check.sh
reload_retried=""
request_retried=false

# Runs the request "$@" (run_tests_once or run_named_test_once), and once
# more when its test failed only with the Test Framework's "Errors occurred
# during domain reload." and the Editor log shows, in the window of the
# reload that failed it, com.unity.pipeline's server stop error and nothing
# but lines every reload logs: Unity's pipeline server logs a
# ThreadAbortException or ObjectDisposedException when a Play mode reload
# stops it (once in the 200 reloads of the 12-11 logs; a check makes 70 to
# 125), and the test that entered Play mode then fails (12-07 to 12-11, five
# checks; reload_flake.py has the allowlist, and says when the reload is not
# known for sure). Said loudly on stderr, with
# what failed the first time. The second run's status is the result, so a
# failure of the test's own fails it again; there is no third run.
with_one_reload_retry() {
    local log_mark file why status=0
    request_retried=false
    # Which file the log is and how long, before the request: what the
    # request logs comes after, in the same file unless the Editor was
    # replaced in between.
    log_mark="$(python3 -I "$unity_test_run_dir/reload_flake.py" mark "$editor_log")" || log_mark=none
    "$@"
    start_unity_reads
    file="$(mktemp "$unity_read_dir/status.XXXXXX")"
    printf '%s\n' "$test_state" >"$file"
    read_output python3 -I "$unity_test_run_dir/reload_flake.py" judge "$editor_log" "$log_mark" "$file" || status=$?
    why="$command_output"
    rm -f "$file"
    if [[ "$status" != 0 ]]; then
        [[ -z "$why" ]] || echo "Domain reload failure $why" >&2
        return 0
    fi
    echo "RETRY: $why. Running the same request once more; the first run's failed tests:" >&2
    jq '[.results[]? | select(.status == "Failed")]' <<<"$test_state" >&2 || true
    reload_retries=$((reload_retries + 1))
    reload_retried="${reload_retried:+$reload_retried, }$(jq -r '[.results[]? | select(.status == "Failed") | .fullName] | join(", ")' <<<"$test_state" 2>/dev/null || true)"
    request_retried=true
    "$@"
    case "$(jq -r '.status // empty' <<<"$test_state" 2>/dev/null)" in
        "not started" | "timed out" | "editor exited") request_retried=not-finished ;;
    esac
}

# What a check's status description starts with when some request ran
# twice, where the 140 characters keep it; nothing when none did.
reload_retry_note() {
    [[ "$reload_retries" == 0 ]] ||
        echo "$reload_retries request(s) retried once after Unity's pipeline reload error"
}

# The failure $1 of the latest request, which says first that it failed
# again when the request ran twice, or that the second request did not
# start.
retried_failure() {
    case "$request_retried" in
        true) echo "Failed again after one retry for Unity's pipeline reload error: $1" ;;
        not-finished) echo "The retry for Unity's pipeline reload error did not finish: $1" ;;
        *) echo "$1" ;;
    esac
}

# Succeeds, and says so, when the final status of a test group ($1) shows
# that it ran no test; fails silently when it ran some. A run that matched no
# test completes with no failure, which read as a pass (GPT's review of #352:
# "0 playmode tests passed" and a success status). Pipeline answers that
# when its filter selects nothing, and listing and running tell [Explicit]
# tests apart differently, so a group that runs nothing is refused here and
# what ran is checked against the list afterwards (unity_test_plan.py
# --verify).
group_ran_nothing() {
    jq -e '(.summary.total // 0) > 0 and ((.results // []) | length) > 0' <<<"$1" >/dev/null 2>&1 && return 1
    jq -r '"it ran no test: \(.summary // {} | tostring)"' <<<"$1" 2>/dev/null || echo "it ran no test"
    return 0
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
