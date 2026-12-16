#!/usr/bin/env bash
#
# Build the managed assemblies (Asher.SDK, Asher.Runtime) and all intended Linux patch
# modules into ./out and ./out/Mods. build.sh calls this automatically when artifacts
# are missing.
#
#   ./build-managed.sh
#
# Compiler:
#   By default this script uses the Roslyn compiler (csc.dll) from the .NET SDK selected
#   by the repository's global.json (run `dotnet --version` in the repo). It does not
#   rely on an unqualified `csc` from PATH. Reference assemblies come from Mono's
#   4.7.2-api profile (MONO_REFERENCE_DIR, default /usr/lib/mono/4.7.2-api); install
#   mono-devel on Debian/Ubuntu.
#   CSC may be set to explicitly override the compiler command; when set it must
#   provide its own standard-library reference flags (no implicit fallback).
#
# FNA compile reference:
#   ContentPatcher and GraphicsDeprofiler reference Microsoft.Xna.Framework types at
#   compile time. On Linux those types come from FNA, not Microsoft XNA. Set FNA_DLL
#   to an explicit compatible FNA.dll (for example from a Linux Dust installation),
#   or leave it unset to download the pinned official FNA 20.12 release source
#   (SHA-256 verified) and compile a compile-only FNA.dll reference with the same
#   Roslyn compiler. FNA.dll is never copied into the install payload or packages.
#
# Environment:
#   CSC                Optional explicit compiler command override
#   MONO_REFERENCE_DIR Mono 4.7.2-api reference directory (default /usr/lib/mono/4.7.2-api)
#   FNA_DLL            Optional explicit compatible FNA.dll compile reference
#   LANGVERSION        C# language version (default: 9.0)
#   ASHER_LINUX_OUT    Output directory override (default: Asher.Linux/out)
#
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$here/.." && pwd)"
out="${ASHER_LINUX_OUT:-$here/out}"
mods="$out/Mods"
expected_file="$here/expected-modules.txt"
LANGVERSION="${LANGVERSION:-9.0}"

FNA_VERSION="20.12"
FNA_ZIP_NAME="FNA-2012.zip"
FNA_ZIP_URL="https://github.com/FNA-XNA/FNA/releases/download/20.12/FNA-2012.zip"
FNA_ZIP_SHA256="8228d59e0998109d8a615fb12c0f184931b690cfcf4f8b332834199885ac1e3b"

fail() {
    echo "[build-managed] ERROR: $*" >&2
    exit 1
}

if [ ! -f "$expected_file" ]; then
    fail "expected modules list not found: $expected_file"
fi

mapfile -t expected_modules < <(
    sed -e 's/#.*//' -e 's/[[:space:]]//g' "$expected_file" | grep -v '^$'
)
if [ "${#expected_modules[@]}" -eq 0 ]; then
    fail "expected modules list is empty: $expected_file"
fi

compiler_cmd=()
reference_flags=()
if [ -n "${CSC:-}" ]; then
    # shellcheck disable=SC2206
    compiler_cmd=($CSC)
    if ! command -v "${compiler_cmd[0]}" >/dev/null 2>&1; then
        fail "CSC compiler command not found: ${compiler_cmd[0]}"
    fi
    echo "[build-managed] compiler override: $CSC"
else
    if ! command -v dotnet >/dev/null 2>&1; then
        fail "dotnet not found on PATH. Install the .NET SDK selected by global.json (10.0.100 latestFeature) or set CSC explicitly."
    fi
    sdk_version="$(dotnet --version 2>/dev/null)" ||
        fail "dotnet --version failed. Install the .NET SDK selected by global.json (10.0.100 latestFeature)."
    case "$sdk_version" in
        10.*) ;;
        *) fail "selected .NET SDK is '$sdk_version', but global.json requires the 10.0.100 feature band (latestFeature). Install .NET SDK 10." ;;
    esac
    sdk_line="$(dotnet --list-sdks | awk -v v="$sdk_version" '$1 == v { print; exit }')"
    if [ -z "$sdk_line" ]; then
        fail "could not locate selected SDK '$sdk_version' in 'dotnet --list-sdks'."
    fi
    sdk_base="${sdk_line#*[}"
    sdk_base="${sdk_base%]}"
    csc_dll="$sdk_base/$sdk_version/Roslyn/bincore/csc.dll"
    if [ ! -f "$csc_dll" ]; then
        fail "Roslyn compiler not found at '$csc_dll' for selected .NET SDK $sdk_version."
    fi
    ref_dir="${MONO_REFERENCE_DIR:-/usr/lib/mono/4.7.2-api}"
    for ref_assembly in mscorlib.dll System.dll System.Core.dll System.Web.Extensions.dll System.Xml.Linq.dll Microsoft.CSharp.dll; do
        if [ ! -f "$ref_dir/$ref_assembly" ]; then
            fail "missing .NET Framework 4.7.2 reference assembly '$ref_dir/$ref_assembly'. Install mono-devel or set MONO_REFERENCE_DIR."
        fi
    done
    compiler_cmd=(dotnet exec "$csc_dll")
    reference_flags=(-nostdlib "-lib:$ref_dir" -r:mscorlib.dll)
    echo "[build-managed] compiler: Roslyn from .NET SDK $sdk_version ($csc_dll)"
    echo "[build-managed] reference assemblies: $ref_dir"
fi

harmony="$repo_root/packages/Lib.Harmony.2.4.2/lib/net472/0Harmony.dll"
if [ ! -f "$harmony" ]; then
    fail "0Harmony.dll not found at $harmony"
fi

mkdir -p "$out" "$mods"
rm -f "$mods"/Asher.Patching.*.dll

common_flags=(
    -nologo
    -target:library
    -platform:anycpu
    "-langversion:$LANGVERSION"
    -codepage:65001
    -r:System.dll
    -r:System.Core.dll
    -r:System.Web.Extensions.dll
    -r:System.Xml.Linq.dll
    -r:Microsoft.CSharp.dll
)

resolve_fna_reference() {
    local explicit="${FNA_DLL:-}"
    if [ -n "$explicit" ]; then
        if [ ! -f "$explicit" ] || [ ! -r "$explicit" ]; then
            fail "FNA_DLL is set to '$explicit' but the file is missing or unreadable. Provide a compatible FNA.dll (for example from a Linux Dust installation) or unset FNA_DLL to build the pinned official FNA $FNA_VERSION compile reference."
        fi
        fna_reference="$(readlink -f "$explicit")"
        echo "[build-managed] FNA compile reference (explicit): $fna_reference"
        return
    fi

    local reference_root="$out/reference/fna-$FNA_VERSION"
    local zip="$out/reference/$FNA_ZIP_NAME"
    local dll="$reference_root/FNA.dll"
    if [ -f "$dll" ]; then
        fna_reference="$dll"
        echo "[build-managed] FNA compile reference (cached): $fna_reference"
        return
    fi

    if ! command -v curl >/dev/null 2>&1; then
        fail "curl is required to download the official FNA $FNA_VERSION source archive. Install curl or set FNA_DLL to a compatible FNA.dll."
    fi
    if ! command -v python3 >/dev/null 2>&1; then
        fail "python3 is required to extract the official FNA $FNA_VERSION source archive. Install python3 or set FNA_DLL to a compatible FNA.dll."
    fi

    mkdir -p "$out/reference"
    if [ ! -f "$zip" ]; then
        local partial="$zip.partial"
        rm -f "$partial"
        echo "[build-managed] downloading official FNA $FNA_VERSION source: $FNA_ZIP_URL"
        curl -fsSL --retry 3 -o "$partial" "$FNA_ZIP_URL" ||
            fail "failed to download official FNA $FNA_VERSION source from $FNA_ZIP_URL. Network access is required for the default FNA reference; alternatively set FNA_DLL to a compatible FNA.dll."
        mv "$partial" "$zip"
    fi

    local actual_hash
    actual_hash="$(sha256sum "$zip" | awk '{print $1}')" || fail "sha256sum failed for $zip"
    if [ "$actual_hash" != "$FNA_ZIP_SHA256" ]; then
        rm -f "$zip"
        fail "FNA source archive SHA-256 mismatch for $zip: got $actual_hash, expected $FNA_ZIP_SHA256. Refusing to build an unverified FNA reference."
    fi
    echo "[build-managed] verified FNA $FNA_VERSION source SHA-256: $actual_hash"

    rm -rf "$reference_root"
    mkdir -p "$reference_root"
    python3 -m zipfile -e "$zip" "$reference_root" ||
        fail "failed to extract $zip with python3 zipfile."
    local source_dir="$reference_root/FNA"
    if [ ! -f "$source_dir/FNA.csproj" ]; then
        fail "FNA.csproj not found after extracting $zip (expected $source_dir/FNA.csproj)."
    fi

    local response_file="$reference_root/fna-reference.rsp"
    python3 - "$source_dir" "$response_file" <<'PY'
import os
import sys
import xml.etree.ElementTree as ET

source_dir, response_file = sys.argv[1], sys.argv[2]
root = ET.parse(os.path.join(source_dir, "FNA.csproj")).getroot()
ns = {"m": "http://schemas.microsoft.com/developer/msbuild/2003"}
args = [
    "-nologo",
    "-target:library",
    "-platform:anycpu",
    "-langversion:4",
    "-codepage:65001",
    "-unsafe+",
    "-optimize+",
    "-deterministic",
    "-r:System.dll",
    "-r:System.Core.dll",
]

def quote(value):
    return '"' + value.replace('"', '\\"') + '"'

for node in root.findall(".//m:Compile", ns):
    path = node.attrib["Include"].replace("\\", "/")
    args.append(quote(os.path.join(source_dir, path)))
for node in root.findall(".//m:EmbeddedResource", ns):
    path = os.path.join(source_dir, node.attrib["Include"].replace("\\", "/"))
    logical = node.find("m:LogicalName", ns)
    if logical is not None and (logical.text or "").strip():
        args.append(quote(f"-resource:{path},{logical.text.strip()}"))
    else:
        args.append(quote(f"-resource:{path}"))
with open(response_file, "w", encoding="utf-8") as handle:
    handle.write("\n".join(args) + "\n")
PY

    echo "[build-managed] building compile-only FNA $FNA_VERSION reference -> $dll"
    "${compiler_cmd[@]}" "${reference_flags[@]}" -out:"$dll" @"$response_file" ||
        fail "failed to compile the official FNA $FNA_VERSION reference. Remove '$reference_root' and retry, or set FNA_DLL to a compatible FNA.dll."
    if [ ! -s "$dll" ]; then
        fail "FNA reference build did not produce $dll."
    fi
    fna_reference="$dll"
    echo "[build-managed] FNA compile reference (verified official source): $fna_reference ($(sha256sum "$fna_reference" | awk '{print $1}'))"
}

resolve_fna_reference

collect() {
    find "$1" -name '*.cs' -not -path '*/obj/*' -not -path '*/bin/*' -print
}

echo "[build-managed] Asher.SDK.dll"
"${compiler_cmd[@]}" "${reference_flags[@]}" "${common_flags[@]}" \
    -out:"$out/Asher.SDK.dll" \
    -r:"$harmony" \
    $(collect "$repo_root/Asher.SDK")

echo "[build-managed] Asher.Runtime.dll"
"${compiler_cmd[@]}" "${reference_flags[@]}" "${common_flags[@]}" \
    -out:"$out/Asher.Runtime.dll" \
    -r:"$harmony" \
    -r:"$out/Asher.SDK.dll" \
    $(collect "$repo_root/Asher.Runtime")

build_patch() {
    local name="$1"
    shift
    local project_dir="$repo_root/Patches/$name"
    if [ ! -d "$project_dir" ]; then
        fail "patch project directory not found for $name: $project_dir"
    fi
    echo "[build-managed] $name.dll"
    "${compiler_cmd[@]}" "${reference_flags[@]}" "${common_flags[@]}" \
        -out:"$mods/$name.dll" \
        -r:"$harmony" \
        -r:"$out/Asher.SDK.dll" \
        -r:"$fna_reference" \
        "$@" \
        $(collect "$project_dir")
}

for module in "${expected_modules[@]}"; do
    case "$module" in
        Asher.Patching.*) ;;
        *) fail "invalid entry in expected-modules.txt (must start with Asher.Patching.): $module" ;;
    esac
    build_patch "$module"
done

for module in "${expected_modules[@]}"; do
    if [ ! -s "$mods/$module.dll" ]; then
        fail "expected Linux module was not produced: $mods/$module.dll"
    fi
done

echo "[build-managed] Done. Assemblies in $out, ${#expected_modules[@]} patch modules in $mods"
