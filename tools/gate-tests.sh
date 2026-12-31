#!/usr/bin/env bash
# Builds the offline gate suite and runs every case in its own process, on .NET 6 and on the system Mono. On CoreCLR a
# real stack overflow kills the process, so one process per case names the case that crashed.
# Set WINE to a wine binary to run them on Windows .NET 6 too, the Game Pass runtime: only there does an error crossing
# nested calls pile up stack (B12, B25). A crash there can hang under Wine; the timeout counts it as one.
# Usage: [WINE=/path/to/wine WINEPREFIX=/a/scratch/prefix] tools/gate-tests.sh [output folder]
set -u
cd "$(dirname "$0")/.." || exit 2
out=${1:-WobblyScript.GateTests/bin/gates}
mkdir -p "$out"
# CALLS3 and LUA2 compare with a copy of the last release's files. Where its tag is at hand, the copy has to be the tag's.
check_baseline() {
    local copy=WobblyScript.GateTests/baseline/script-calls.md version names
    version=$(head -n 1 "$copy" | tr -d '\r' | awk '{ print $NF }')
    names=$(head -n 1 WobblyScript.GateTests/baseline/lua-names.txt | tr -d '\r')
    [ "$names" = "$version" ] || { echo "baseline: lua-names.txt is $names, script-calls.md is $version" >&2; exit 1; }
    if ! git rev-parse -q --verify "v$version^{commit}" >/dev/null 2>&1; then
        echo "baseline: not compared with a tag (no git here)"
    elif git cat-file -e "v$version:docs/script-calls.md" 2>/dev/null; then
        git show "v$version:docs/script-calls.md" | diff - "$copy" || { echo "baseline: not the file of v$version" >&2; exit 1; }
        echo "baseline $version: the same as at its tag"
    elif [ "$version" = 1.0.0 ]; then
        echo "baseline 1.0.0: written after the release from the 1.0.0 code"
    else
        echo "baseline: v$version has no docs/script-calls.md" >&2; exit 1
    fi
}
check_baseline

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
# A mod's test project built from testing/ alone: it proves the props file is all that's needed.
dotnet build testing/check -c Release -m:2 || exit 2
check=testing/check/bin/Release
dotnet "$check/net6.0/WobblyScript.TestingCheck.dll" | tee "$out/testing-net6.0.txt"
[ "${PIPESTATUS[0]}" -eq 0 ] || status=1
mono "$check/net472/WobblyScript.TestingCheck.exe" | tee "$out/testing-net472.txt"
[ "${PIPESTATUS[0]}" -eq 0 ] || status=1
if dotnet --list-runtimes | grep -q '^Microsoft\.NETCore\.App 10\.'; then
    dotnet "$check/net10.0/WobblyScript.TestingCheck.dll" | tee "$out/testing-net10.0.txt"
    [ "${PIPESTATUS[0]}" -eq 0 ] || status=1
fi
# The checks on the built DLL itself (WobblyScript.ApiCheck): it takes both editions, which this script doesn't build.
api=WobblyScript.ApiCheck/bin/Release
if [ -f WobblyScript/bin/Release/net472/WobblyScript.dll ] && [ -f WobblyScript/bin/Release/net6.0/WobblyScript.dll ]; then
    dotnet build WobblyScript.ApiCheck -c Release -m:2 || exit 2
    dotnet "$api/net6.0/WobblyScript.ApiCheck.dll" | tee "$out/apicheck-net6.0.txt"
    [ "${PIPESTATUS[0]}" -eq 0 ] || status=1
    mono "$api/net48/WobblyScript.ApiCheck.exe" | tee "$out/apicheck-net48.txt"
    [ "${PIPESTATUS[0]}" -eq 0 ] || status=1
else
    echo "apicheck: skipped (build both editions of WobblyScript first: dotnet build WobblyScript -c Release)"
fi
if [ -n "${WINE:-}" ]; then
    # 6.0.7 is what BepInEx be.794 ships. The Wine build may lack the ICU that .NET wants.
    dotnet publish WobblyScript.GateTests -c Release -f net6.0 -r win-x64 --self-contained true \
        -p:RuntimeFrameworkVersion=6.0.7 -m:2 -o "$bin/win-x64" || exit 2
    export WINEDEBUG=-all DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
    run_suite win-x64 "$WINE" "$bin/win-x64/WobblyScript.GateTests.exe"
else
    echo "win-x64: skipped (WINE isn't set)"
fi
exit $status
