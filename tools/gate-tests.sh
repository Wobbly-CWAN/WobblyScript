#!/usr/bin/env bash
# Builds the offline gate suite and runs every case in its own process, on .NET 6 and on the system Mono. On CoreCLR a
# real stack overflow kills the process, so one process per case names the case that crashed.
# Usage: tools/gate-tests.sh [output folder]
set -u
cd "$(dirname "$0")/.." || exit 2
out=${1:-WobblyScript.GateTests/bin/gates}
mkdir -p "$out"
dotnet build WobblyScript.GateTests -c Release -m:2 || exit 2

bin=WobblyScript.GateTests/bin/Release
status=0
run_suite() {   # name, command...
    local name=$1; shift
    local file=$out/gates-$name.txt pass=0 fail=0 crash=0 c line rc
    if [ -f "$file" ]; then cp "$file" "$file.bak-$(date +%Y%m%d-%H%M%S)"; fi
    : > "$file"
    local cases
    cases=$("$@" --list | tr -d '\r')
    [ -n "$cases" ] || { echo "$name: no cases listed" >&2; status=1; return; }
    for c in $cases; do
        line=$(timeout 120 "$@" --case "$c" 2>"$out/$name-$c.err")
        rc=$?
        case "$rc:$line" in
            "0:PASS "*) pass=$((pass + 1)); echo "$line" >> "$file" ;;
            "1:FAIL "*) fail=$((fail + 1)); echo "$line" >> "$file" ;;
            *) crash=$((crash + 1)); echo "CRASH $c rc=$rc" >> "$file" ;;
        esac
        [ -s "$out/$name-$c.err" ] || rm -f "$out/$name-$c.err"
    done
    echo "RESULT $name pass=$pass fail=$fail crash=$crash" | tee -a "$file"
    [ "$fail" -eq 0 ] && [ "$crash" -eq 0 ] || status=1
}

run_suite net6.0 dotnet "$bin/net6.0/WobblyScript.GateTests.dll"
run_suite net48 mono "$bin/net48/WobblyScript.GateTests.exe"
exit $status
