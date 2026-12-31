#!/usr/bin/env bash
set -euo pipefail

# Resolve script paths independently from the caller's working directory.
CALLER_DIR="$(pwd -P)"
SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd -- "$SCRIPT_DIR/.." && pwd)"
cd "$SCRIPT_DIR"

SRC="${1:-$PROJECT_ROOT/Assets/Game/World/Terrain/Runtime}"
TEST="${2:-$SCRIPT_DIR/Tests/CoreTest.cs}"
OUT="${3:-$SCRIPT_DIR/out/core.dll}"

# Relative arguments are interpreted from the directory where build.sh was called.
if [[ "$SRC" != /* ]]; then SRC="$CALLER_DIR/$SRC"; fi
if [[ "$TEST" != /* ]]; then TEST="$CALLER_DIR/$TEST"; fi
if [[ "$OUT" != /* ]]; then OUT="$CALLER_DIR/$OUT"; fi

if [[ ! -d "$SRC" ]]; then
    echo "Runtime source directory not found: $SRC" >&2
    exit 1
fi
if [[ ! -f "$TEST" ]]; then
    echo "Test source file not found: $TEST" >&2
    exit 1
fi
if [[ ! -d "$SCRIPT_DIR/Stubs" ]]; then
    echo "Harness stubs are missing: $SCRIPT_DIR/Stubs" >&2
    exit 1
fi

# Read the exact Unity.Mathematics version locked by this project.
EXPECTED_MATH_VERSION="$(sed -nE '/"com.unity.mathematics"[[:space:]]*:/,/^[[:space:]]*}/s/.*"version"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' "$PROJECT_ROOT/Packages/packages-lock.json" | head -n 1)"
if [[ -z "$EXPECTED_MATH_VERSION" ]]; then
    EXPECTED_MATH_VERSION="$(sed -nE 's/.*"com.unity.mathematics"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' "$PROJECT_ROOT/Packages/manifest.json" | head -n 1)"
fi
if [[ -z "$EXPECTED_MATH_VERSION" ]]; then
    echo "Could not read com.unity.mathematics version from the project package files." >&2
    exit 1
fi

MATH_DLL=""
MATH_SOURCE_DIR=""
if [[ -n "${UNITY_MATHEMATICS_DLL:-}" ]]; then
    # Unity 6 forwards Unity.Mathematics types to UnityEngine.MathematicsModule.
    # Reference that module from the exact Player build instead of the forwarding DLL.
    MATH_DLL="$UNITY_MATHEMATICS_DLL"
    if [[ "$MATH_DLL" != /* ]]; then MATH_DLL="$CALLER_DIR/$MATH_DLL"; fi
    if [[ ! -f "$MATH_DLL" ]]; then
        echo "Unity.Mathematics runtime module was not found: $MATH_DLL" >&2
        exit 1
    fi
    if [[ "$(basename "$MATH_DLL")" != "UnityEngine.MathematicsModule.dll" ]]; then
        echo "Expected UnityEngine.MathematicsModule.dll, received: $(basename "$MATH_DLL")" >&2
        exit 1
    fi
else
    # Local PackageCache folders use a hash suffix, not necessarily the package version.
    if [[ -n "${UNITY_MATHEMATICS_DIR:-}" ]]; then
        MATH_PACKAGE_DIR="$UNITY_MATHEMATICS_DIR"
        if [[ "$MATH_PACKAGE_DIR" != /* ]]; then MATH_PACKAGE_DIR="$CALLER_DIR/$MATH_PACKAGE_DIR"; fi
    else
        MATH_PACKAGE_DIR=""
        for candidate in "$PROJECT_ROOT"/Library/PackageCache/com.unity.mathematics@*; do
            [[ -d "$candidate" ]] || continue
            candidate_json="$candidate/package.json"
            [[ -f "$candidate_json" ]] || continue
            candidate_version="$(awk -F '"' '/"version"[[:space:]]*:/ { print $4; exit }' "$candidate_json")"
            if [[ "$candidate_version" == "$EXPECTED_MATH_VERSION" ]]; then
                MATH_PACKAGE_DIR="$candidate"
                break
            fi
        done
    fi
    if [[ -z "$MATH_PACKAGE_DIR" || ! -d "$MATH_PACKAGE_DIR" ]]; then
        echo "Unity.Mathematics $EXPECTED_MATH_VERSION was not found in Library/PackageCache." >&2
        echo "Open this KAVS project in Unity to resolve packages, or set UNITY_MATHEMATICS_DIR to the exact package folder." >&2
        exit 1
    fi

    PACKAGE_JSON="$MATH_PACKAGE_DIR/package.json"
    if [[ ! -f "$PACKAGE_JSON" && -f "$MATH_PACKAGE_DIR/../package.json" ]]; then
        PACKAGE_JSON="$MATH_PACKAGE_DIR/../package.json"
    fi
    if [[ ! -f "$PACKAGE_JSON" ]]; then
        echo "Unity.Mathematics package.json was not found near: $MATH_PACKAGE_DIR" >&2
        exit 1
    fi

    ACTUAL_MATH_VERSION="$(sed -nE 's/^[[:space:]]*"version"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' "$PACKAGE_JSON" | head -n 1)"
    if [[ "$ACTUAL_MATH_VERSION" != "$EXPECTED_MATH_VERSION" ]]; then
        echo "Unity.Mathematics version mismatch: project expects $EXPECTED_MATH_VERSION, source is ${ACTUAL_MATH_VERSION:-unknown}." >&2
        exit 1
    fi

    # Locate the generated vector implementation instead of assuming package layout.
    MATH_SOURCE_FILE="$(find "$MATH_PACKAGE_DIR" -type f \( -name 'float3.gen.cs' -o -name 'float3.cs' \) -print -quit)"
    if [[ -z "$MATH_SOURCE_FILE" ]]; then
        echo "Unity.Mathematics $EXPECTED_MATH_VERSION source files were not found under: $MATH_PACKAGE_DIR" >&2
        echo "For Unity 6 CI, pass the matching UnityEngine.MathematicsModule.dll through UNITY_MATHEMATICS_DLL." >&2
        exit 1
    fi
    MATH_SOURCE_DIR="$(dirname "$MATH_SOURCE_FILE")"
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
if [[ "$TEST" == *TreeShapeHierarchyTest.cs || "$TEST" == *TreeBarkMeshTest.cs ]]; then
    mapfile -t SOURCES < <(find "$SCRIPT_DIR/Stubs" -type f -name '*.cs' ! -name 'TreeRuntime.cs' | sort)
else
    mapfile -t SOURCES < <(find "$SCRIPT_DIR/Stubs" -type f -name '*.cs' | sort)
fi

if [[ -n "$MATH_DLL" ]]; then
    :
else
    mapfile -t MATH_SOURCES < <(find "$MATH_SOURCE_DIR" -type f -name '*.cs' ! -name 'Forwarders.cs' | sort)
    if [[ "${#MATH_SOURCES[@]}" -eq 0 ]]; then
        echo "No Unity.Mathematics source files were found in: $MATH_SOURCE_DIR" >&2
        exit 1
    fi
    SOURCES+=("${MATH_SOURCES[@]}")
fi

if [[ "$TEST" == *TreeShapeHierarchyTest.cs || "$TEST" == *TreeBarkMeshTest.cs ]]; then
    TREE_CORE="$PROJECT_ROOT/Assets/Game/World/Trees/Runtime/Core"
    TREE_GAME="$PROJECT_ROOT/Assets/Game/World/Trees/Runtime/Game"
    TREE_SOURCES=(ShapeBuilder.cs TreeShape.cs TreeMath.cs TreeSettings.cs TreeRandom.cs)
    if [[ "$TEST" == *TreeBarkMeshTest.cs ]]; then
        TREE_SOURCES+=(TreeMeshData.cs SpineRing.cs)
        TREE_SOURCES+=(BarkMesher.cs BarkSurfaces.cs)
    fi
    for file in "${TREE_SOURCES[@]}"; do
        source="$TREE_CORE/$file"
        if [[ ! -f "$source" ]]; then source="$TREE_GAME/$file"; fi
        if [[ ! -f "$source" ]]; then
            echo "Tree runtime source is missing: $file" >&2
            exit 1
        fi
        SOURCES+=("$source")
    done
else
    while IFS= read -r file; do
        case "$file" in
            *TerrainRuntimePanel.cs|*FlyCamera.cs) continue ;;
        esac
        if [[ -n "${EXCL:-}" && "$file" =~ ${EXCL} ]]; then continue; fi
        SOURCES+=("$file")
    done < <(find "$SRC" -maxdepth 1 -type f -name '*.cs' | sort)
fi

SOURCES+=("$TEST")
mapfile -t REFERENCES < <(find "$REF" -maxdepth 1 -type f -name '*.dll' | sort)
ARGS=()
for reference in "${REFERENCES[@]}"; do ARGS+=("-r:$reference"); done
if [[ -n "$MATH_DLL" ]]; then ARGS+=("-r:$MATH_DLL"); fi

dotnet exec "$CSC" -nologo -langversion:9 -unsafe -optimize+ \
    -nowarn:CS0649,CS0169,CS0414,CS0108,CS0618,CS1591,CS0660,CS0661,CS0659,CS0809,CS0067 \
    -target:exe "-out:$OUT" "${ARGS[@]}" "${SOURCES[@]}"

if [[ -n "$MATH_DLL" ]]; then
    RUNTIME_DIR="${UNITY_MATHEMATICS_RUNTIME_DIR:-$(dirname "$MATH_DLL")}"
    if [[ ! -d "$RUNTIME_DIR" ]]; then
        echo "Unity runtime assembly directory was not found: $RUNTIME_DIR" >&2
        exit 1
    fi

    # The Mathematics module may reference UnityEngine runtime modules at load time.
    # Copy the matching Player-managed assemblies beside the standalone Harness executable.
    find "$RUNTIME_DIR" -maxdepth 1 -type f \( -name 'UnityEngine*.dll' -o -name 'Unity.Scripting.dll' \) \
        -exec cp -f {} "$(dirname "$OUT")/" \;
fi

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
