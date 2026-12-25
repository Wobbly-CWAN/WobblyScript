#!/usr/bin/env bash
# Rebuilds lib/MoonSharp.Interpreter.dll from the commit in PIN. Run from the repo root.
set -eu
[ -f tools/moonsharp/PIN ] || { echo "run from the repo root" >&2; exit 1; }
repo=$(sed -n 's/^repo=//p' tools/moonsharp/PIN)
commit=$(sed -n 's/^commit=//p' tools/moonsharp/PIN)
version=$(sed -n 's/^version=//p' tools/moonsharp/PIN)

# 1. Fetch the pinned commit.
W=tools/moonsharp/work
rm -rf "$W"
mkdir -p "$W/src"
git -C "$W/src" init -q
git -C "$W/src" fetch -q --depth 1 "$repo" "$commit"
git -C "$W/src" checkout -q FETCH_HEAD
[ "$(git -C "$W/src" rev-parse HEAD)" = "$commit" ] || { echo "HEAD isn't the pinned commit" >&2; exit 1; }

# 2. The source must be unmodified.
[ -z "$(git -C "$W/src" status --porcelain)" ] || { echo "source tree is modified" >&2; exit 1; }

# 3. Build. MinVer needs tags, which a shallow fetch doesn't bring.
# Strong-name signing is RSA/SHA-1, which some distros (Fedora, RHEL) refuse by default. This allows it for this
# build only; the variable is ignored elsewhere. No compiler server, so the compiler inherits it.
export OPENSSL_ENABLE_SHA1_SIGNATURES=1
dotnet build "$W/src/src/MoonSharp.Interpreter/MoonSharp.Interpreter.csproj" -c Release -f netstandard2.0 -m:2 \
  -p:MinVerSkip=true -p:Version="$version" -p:AssemblyVersion=3.0.0.0 -p:FileVersion=3.0.0.0 \
  -p:ContinuousIntegrationBuild=true -p:Deterministic=true -p:UseSharedCompilation=false

# 4. Copy the outputs, keeping the old ones.
out=$W/src/src/MoonSharp.Interpreter/bin/Release/netstandard2.0
stamp=$(date +%Y%m%d-%H%M%S)
mkdir -p lib
for f in MoonSharp.Interpreter.dll MoonSharp.Interpreter.xml; do
  if [ -f "lib/$f" ]; then cp "lib/$f" "lib/$f.bak-$stamp"; fi
  cp "$out/$f" "lib/$f"
done
(cd lib && sha256sum MoonSharp.Interpreter.dll > MoonSharp.Interpreter.sha256)

# 5. Record the toolchain.
printf 'dotnet %s\ncommit %s\nbuilt %s\n' "$(dotnet --version)" "$commit" "$(date -u +%Y-%m-%d)" > lib/MoonSharp.Interpreter.build.txt
echo "lib/MoonSharp.Interpreter.dll: $(stat -c %s lib/MoonSharp.Interpreter.dll) bytes"
