#!/usr/bin/env bash
#
# Build the Asher Linux bootstrap.
#
#   ./build.sh
#
# Output (in ./out):
#   out/libasher_bootstrap.so                  native LD_PRELOAD bootstrap
#   out/Asher.Runtime.dll                      real Asher runtime (built by build-managed.sh)
#   out/Asher.SDK.dll                          runtime dependency
#   out/0Harmony.dll                           Harmony 2.4.2 (vendored package)
#   out/THIRD-PARTY-NOTICES.md                 runtime third-party notice
#   out/Mods/Asher.Patching.*.dll              expected patch modules from expected-modules.txt
#
# The managed assemblies and patch modules are built locally by build-managed.sh
# (Roslyn from the .NET SDK selected by global.json; FNA compile reference from
# FNA_DLL or the pinned official FNA 20.12 source). Nothing is committed prebuilt.
#
# Environment:
#   CC              C compiler (default: gcc)
#   EXTRA_CFLAGS    extra compiler flags, e.g. "-m32" if DustAET is 32-bit
#   CSC             Explicit compiler command override passed to build-managed.sh
#   FNA_DLL         Explicit compatible FNA.dll compile reference
#   MONO_REFERENCE_DIR Mono 4.7.2-api reference directory for build-managed.sh
#   ASHER_LINUX_OUT Output directory override (default: Asher.Linux/out)
#
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$here/.." && pwd)"
out="${ASHER_LINUX_OUT:-$here/out}"
mods_out="$out/Mods"
native_src="$here/Native/bootstrap.c"
expected_file="$here/expected-modules.txt"

CC="${CC:-gcc}"
EXTRA_CFLAGS="${EXTRA_CFLAGS:-}"

mkdir -p "$out" "$mods_out"

echo "[build] Native bootstrap -> $out/libasher_bootstrap.so"
# shellcheck disable=SC2086
"$CC" -shared -fPIC -O2 -Wall -Wextra $EXTRA_CFLAGS \
    -o "$out/libasher_bootstrap.so" \
    "$native_src" \
    -ldl -lpthread

mapfile -t expected_modules < <(
    sed -e 's/#.*//' -e 's/[[:space:]]//g' "$expected_file" | grep -v '^$'
)

needs_managed_build=0
if [ ! -f "$out/Asher.Runtime.dll" ] || [ ! -f "$out/Asher.SDK.dll" ]; then
    needs_managed_build=1
fi
for module in "${expected_modules[@]}"; do
    if [ ! -s "$mods_out/$module.dll" ]; then
        needs_managed_build=1
    fi
done

if [ "$needs_managed_build" -ne 0 ]; then
    echo "[build] Managed assemblies/modules missing -> running build-managed.sh"
    export ASHER_LINUX_OUT="$out"
    bash "$here/build-managed.sh"
fi

for module in "${expected_modules[@]}"; do
    if [ ! -s "$mods_out/$module.dll" ]; then
        echo "[build] ERROR: expected Linux module missing after build: $mods_out/$module.dll" >&2
        exit 1
    fi
done

echo "[build] Staging 0Harmony.dll"
cp "$repo_root/packages/Lib.Harmony.2.4.2/lib/net472/0Harmony.dll" "$out/0Harmony.dll"

echo "[build] Staging THIRD-PARTY-NOTICES.md"
cp "$repo_root/Asher.Host/THIRD-PARTY-NOTICES.md" "$out/THIRD-PARTY-NOTICES.md"

echo "[build] Patch modules (${#expected_modules[@]} expected):"
ls -1 "$mods_out" 2>/dev/null | sed 's/^/  /'
echo "[build] Done. Artifacts in $out"
