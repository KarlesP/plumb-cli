#!/usr/bin/env bash
#
# Smoke tests: run the built binary and check what it actually does.
#
# The unit tests cover logic in isolation. These cover the things only a real
# process can show — exit codes, which stream output went to, whether a failure
# prints a message or a stack trace, and whether the pipeline from argument to
# HTTP request to rendered row holds together.
#
# Usage:  tests/smoke/run.sh <path-to-plumb-binary>

set -uo pipefail

PLUMB="${1:?usage: run.sh <path-to-plumb>}"
PYTHON="${PYTHON:-python}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

pass=0
fail=0

ok()   { printf '  ok    %s\n' "$1"; pass=$((pass + 1)); }
bad()  { printf '  FAIL  %s\n' "$1"; printf '        %s\n' "$2"; fail=$((fail + 1)); }

# Asserts on a command's exit code and combined output.
check() {
    local name="$1" want_code="$2" want_text="$3"; shift 3
    local out code
    out=$("$@" 2>&1); code=$?

    if [ "$code" != "$want_code" ]; then
        bad "$name" "expected exit $want_code, got $code: ${out:0:160}"
        return
    fi
    if [ -n "$want_text" ] && ! grep -qF -- "$want_text" <<<"$out"; then
        bad "$name" "output did not contain '$want_text': ${out:0:160}"
        return
    fi
    ok "$name"
}

echo "smoke: $PLUMB"
"$PLUMB" --version >/dev/null 2>&1 || { echo "cannot run $PLUMB"; exit 1; }

# ---------------------------------------------------------------- no server --
echo
echo "argument handling"

check "--version prints a version" 0 "." \
    "$PLUMB" --version

check "--help lists the variable command" 0 "variable" \
    "$PLUMB" --help

# There is no default server on purpose: a built-in address turns a typo into a
# silent query against somebody else's server.
env -u PLUMB_DEVOPS -u PLUMB_COLLECTION \
    bash -c "'$PLUMB' variable search x 2>&1"  >/tmp/smoke-nodevops.txt; code=$?
if [ "$code" = 1 ] && grep -q -- "--devops" /tmp/smoke-nodevops.txt \
                   && grep -q "PLUMB_DEVOPS" /tmp/smoke-nodevops.txt; then
    ok "missing --devops names both the flag and the variable"
else
    bad "missing --devops names both the flag and the variable" "$(head -2 /tmp/smoke-nodevops.txt)"
fi

check "--auth pat without a token is refused" 1 "PLUMB_PAT" \
    env PLUMB_DEVOPS=http://127.0.0.1:1 PLUMB_COLLECTION=c PLUMB_PAT= \
    "$PLUMB" variable search x --auth pat

check "an unreachable server is an error, not a stack trace" 1 "plumb:" \
    env PLUMB_DEVOPS=http://127.0.0.1:1 PLUMB_COLLECTION=c PLUMB_PAT=t \
    "$PLUMB" variable search x --auth pat

# A replace with nothing to confirm at and no --yes must refuse before issuing a
# single request. This is the guard between a query and a bulk write.
out=$(env PLUMB_DEVOPS=http://127.0.0.1:1 PLUMB_COLLECTION=c PLUMB_PAT=t \
      "$PLUMB" variable replace x -n y --auth pat </dev/null 2>&1); code=$?
if [ "$code" = 1 ] && grep -q "refusing to replace" <<<"$out"; then
    ok "replace refuses without a tty and without --yes"
else
    bad "replace refuses without a tty and without --yes" "exit $code: ${out:0:160}"
fi

# ------------------------------------------------------------- with server --
echo
echo "against a mock server"

"$PYTHON" "$HERE/mock_server.py" > /tmp/smoke-port.txt 2>/tmp/smoke-mock.log &
MOCK_PID=$!
trap 'kill $MOCK_PID 2>/dev/null' EXIT

for _ in $(seq 1 50); do
    PORT=$(head -1 /tmp/smoke-port.txt 2>/dev/null || true)
    [ -n "${PORT:-}" ] && break
    sleep 0.1
done
[ -n "${PORT:-}" ] || { echo "mock server did not start"; cat /tmp/smoke-mock.log; exit 1; }
echo "  mock on 127.0.0.1:$PORT"

export PLUMB_DEVOPS="http://127.0.0.1:$PORT"
export PLUMB_COLLECTION="DefaultCollection"
export PLUMB_PAT="smoke-token"

check "search returns rows from the server" 0 "Payments_DEV_web01" \
    "$PLUMB" variable search AiTags --auth pat --format table

check "the api-version is reported" 0 "variablegroups.list" \
    "$PLUMB" variable search AiTags --auth pat --show-api-version --format table

check "an explicit --api-version reaches the wire" 0 "5.1-preview.1" \
    "$PLUMB" variable search AiTags --auth pat --api-version 5.1-preview.1 --show-api-version

check "csv has a header row" 0 "project,group,key,value" \
    "$PLUMB" variable search AiTags --auth pat --format csv

# Piped output must be JSON without being asked: a padded table is not what a
# pipe wants, and a TUI must never open.
out=$("$PLUMB" variable search AiTags --auth pat)
if head -c1 <<<"$out" | grep -q '\['; then
    ok "piped output defaults to json"
else
    bad "piped output defaults to json" "${out:0:80}"
fi

# doctor: probes, reports, and caches. Given its own cache directory so the run
# cannot read or clobber a real one.
export APPDATA="$(mktemp -d)"
export XDG_CONFIG_HOME="$APPDATA"

check "doctor reports an endpoint" 0 "variablegroups.list"     "$PLUMB" doctor --auth pat --format table

check "doctor reports the version it will use" 0 "7.1"     "$PLUMB" doctor --auth pat --format table

check "doctor emits json on request" 0 '"status": "Ok"'     "$PLUMB" doctor --auth pat --format json

# A pin must survive the probe: this endpoint is ordered with an older version
# first because the newer one rejects our request shape.
check "doctor keeps a pinned version" 0 "5.1-preview.1"     "$PLUMB" doctor --auth pat --format table

check "doctor clears its cache" 0 ""     "$PLUMB" doctor --clear-cache --auth pat

# --deep issues the real calls. Reads needing an identifier are skipped rather
# than guessed at, because a 404 from a made-up id looks exactly like an absent
# endpoint.
check "deep probe issues real reads" 0 "projects.list"     "$PLUMB" doctor --deep --project Test --auth pat --format table --no-cache

check "deep probe skips what it cannot address" 0 "cannot invent"     "$PLUMB" doctor --deep --project Test --auth pat --format table --no-cache

check "deep probe needs a project" 1 "--project"     "$PLUMB" doctor --deep --auth pat

# Probing a write performs one. One flag is easy to add to a script and forget;
# the second forces the caller to name where the damage would go.
check "write probing refuses one flag alone" 1 "--scratch-project"     "$PLUMB" doctor --include-writes --auth pat

# repo init writes files and contacts nothing, so it works with no server at all
# and must not demand --devops.
SCAFFOLD="$(mktemp -d)"

check "repo init needs no server" 0 "GitVersion.yml"     env -u PLUMB_DEVOPS -u PLUMB_COLLECTION     "$PLUMB" repo init --strategy trunk --provider github --into "$SCAFFOLD" --dry-run

# A dry run that writes anything is worse than no dry run at all.
if [ -z "$(ls -A "$SCAFFOLD")" ]; then
    ok "a dry run writes nothing"
else
    bad "a dry run writes nothing" "$(ls -A "$SCAFFOLD" | tr '
' ' ')"
fi

check "repo init writes the files" 0 "created"     "$PLUMB" repo init --strategy trunk --provider github --into "$SCAFFOLD"

check "re-running changes nothing" 0 "unchanged"     "$PLUMB" repo init --strategy trunk --provider github --into "$SCAFFOLD"

echo "# hand edited" >> "$SCAFFOLD/GitVersion.yml"
check "an edited file is not silently replaced" 1 "refusing to overwrite"     "$PLUMB" repo init --strategy trunk --provider github --into "$SCAFFOLD"

if grep -q "hand edited" "$SCAFFOLD/GitVersion.yml"; then
    ok "the edited file survived the refusal"
else
    bad "the edited file survived the refusal" "it was overwritten"
fi

check "--yes replaces it" 0 "overwritten"     "$PLUMB" repo init --strategy trunk --provider github --into "$SCAFFOLD" --yes

check "monorepo needs components" 1 "needs --components"     "$PLUMB" repo init --strategy monorepo --provider github --into "$SCAFFOLD" --dry-run

# A TUI where nothing can read it hangs forever. These run piped, so if --tui is
# ever honoured here the smoke run blocks until CI kills it.
check "doctor --tui piped stays headless" 0 "variablegroups.list"     "$PLUMB" doctor --tui --auth pat --format json --no-cache

check "search --tui piped stays headless" 0 "Payments_DEV_web01"     "$PLUMB" variable search AiTags --tui --auth pat

# What plumb emits has to be valid, not merely present. A scaffolder whose YAML
# does not parse is worse than no scaffolder: the failure surfaces later, in
# someone else's CI, with no obvious cause.
DOGFOOD="$(mktemp -d)"
for provider in github gitlab azdo; do
    "$PLUMB" repo init --strategy gitflow --provider "$provider" --into "$DOGFOOD/$provider" >/dev/null 2>&1
done

if "$PYTHON" - "$DOGFOOD" <<'PYEOF'
import pathlib, sys
try:
    import yaml
except ImportError:
    print("pyyaml not available, skipping the parse check")
    sys.exit(0)

bad = []
for path in pathlib.Path(sys.argv[1]).rglob("*.yml"):
    try:
        yaml.safe_load(path.read_text(encoding="utf-8"))
    except Exception as e:
        bad.append(f"{path.name}: {e}")

for b in bad:
    print(b)
sys.exit(1 if bad else 0)
PYEOF
then
    ok "every emitted yaml parses"
else
    bad "every emitted yaml parses" "see above"
fi

# GitVersion cannot compute anything from a shallow clone, and every host
# shallow-clones by default. Omitting this is the most common way a correct
# pipeline fails, so it is checked rather than trusted.
for pair in "github:fetch-depth: 0" "gitlab:GIT_DEPTH: 0" "azdo:fetchDepth: 0"; do
    provider="${pair%%:*}"; needle="${pair#*:}"
    if grep -rqF -- "$needle" "$DOGFOOD/$provider"; then
        ok "$provider pipeline asks for full history"
    else
        bad "$provider pipeline asks for full history" "no '$needle'"
    fi
done

# The one that matters most: a secret value must not appear in any renderer.
for fmt in table json csv; do
    out=$("$PLUMB" variable search ApiKey --auth pat --format "$fmt" 2>&1)
    if grep -q "must-never-be-printed" <<<"$out"; then
        bad "secret is masked in $fmt" "the secret value was printed"
    elif grep -q "secret" <<<"$out"; then
        ok "secret is masked in $fmt"
    else
        bad "secret is masked in $fmt" "no row found at all: ${out:0:120}"
    fi
done

echo
echo "passed $pass, failed $fail"
[ "$fail" -eq 0 ]
