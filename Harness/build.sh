#!/usr/bin/env bash
set -euo pipefail

# Resolve paths from this script so it works regardless of the caller's cwd.
SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd -- "$SCRIPT_DIR/.." && pwd)"
cd "$SCRIPT_DIR"

SRC="${1:-$PROJECT_ROOT/Assets/Game/World/LowPolyLand/Runtime}"
TEST="${2:-Tests/Program.cs}"
OUT="${3:-/tmp/hout/h.dll}"

if [[ "$TEST" != /* ]]; then TEST="$SCRIPT_DIR/$TEST"; fi
if [[ ! -d "$SRC" ]]; then
    echo "Runtime source directory not found: $SRC" >&2
    exit 1
fi
if [[ ! -f "$TEST" ]]; then
    echo "Test source file not found: $TEST" >&2
    exit 1
fi
if [[ ! -d "$SCRIPT_DIR/UM" ]]; then
    echo "Unity.Mathematics source is missing. Clone it into Harness/UM." >&2
    exit 1
fi

DOTNET_BIN="$(command -v dotnet || true)"
if [[ -z "$DOTNET_BIN" ]]; then
    echo ".NET SDK 8 is required but 'dotnet' was not found." >&2
    exit 1
fi
DOTNET_REAL="$(readlink -f "$DOTNET_BIN")"
DOTNET_ROOT_DIR="${DOTNET_ROOT:-$(dirname "$DOTNET_REAL")}"
SDK_DIR="$(find "$DOTNET_ROOT_DIR/sdk" -mindepth 1 -maxdepth 1 -type d -name '8.*' | sort -V | tail -n 1)"
REF_PACK="$(find "$DOTNET_ROOT_DIR/packs/Microsoft.NETCore.App.Ref" -mindepth 1 -maxdepth 1 -type d -name '8.*' | sort -V | tail -n 1)"

if [[ -z "$SDK_DIR" || -z "$REF_PACK" ]]; then
    echo "Could not locate .NET 8 SDK and reference packs under $DOTNET_ROOT_DIR." >&2
    exit 1
fi

CSC="$SDK_DIR/Roslyn/bincore/csc.dll"
REF="$REF_PACK/ref/net8.0"
if [[ ! -f "$CSC" || ! -d "$REF" ]]; then
    echo "C# compiler or .NET 8 reference assemblies are missing." >&2
    exit 1
fi

mkdir -p "$(dirname "$OUT")"
mapfile -t SOURCES < <(find "$SCRIPT_DIR/UM" "$SCRIPT_DIR/Stubs" -type f -name '*.cs' | sort)

while IFS= read -r file; do
    case "$file" in
        *LowPolyRuntimePanel.cs|*PlayerDigger.cs|*FlyCamera.cs) continue ;;
    esac
    if [[ -n "${EXCL:-}" && "$file" =~ ${EXCL} ]]; then continue; fi
    SOURCES+=("$file")
done < <(find "$SRC" -maxdepth 1 -type f -name '*.cs' | sort)

SOURCES+=("$TEST")
mapfile -t REFERENCES < <(find "$REF" -maxdepth 1 -type f -name '*.dll' | sort)
ARGS=()
for reference in "${REFERENCES[@]}"; do ARGS+=("-r:$reference"); done

dotnet exec "$CSC" -nologo -langversion:9 -unsafe -optimize+ \
    -nowarn:CS0649,CS0169,CS0414,CS0108,CS0618,CS1591,CS0660,CS0661,CS0659,CS0809,CS0067 \
    -target:exe "-out:$OUT" "${ARGS[@]}" "${SOURCES[@]}"

cat > "${OUT%.dll}.runtimeconfig.json" <<'JSON'
{
  "runtimeOptions": {
    "tfm": "net8.0",
    "framework": {
      "name": "Microsoft.NETCore.App",
      "version": "8.0.0"
    }
  }
}
JSON

echo "Built: $OUT"
