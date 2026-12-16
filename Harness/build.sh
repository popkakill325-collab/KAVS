#!/bin/bash
# usage: build.sh <SrcRuntimeDir> <TestFile> <out.dll>
SRC=${1:-/home/claude/proj/Assets/LowPolyLand/Runtime}
TEST=${2:-Tests/Program.cs}
OUT=${3:-/tmp/hout/h.dll}
REF=$(ls -d /usr/lib/dotnet/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0)
CSC=/usr/lib/dotnet/sdk/8.0.134/Roslyn/bincore/csc.dll
mkdir -p $(dirname $OUT)
FILES=$(find UM Stubs -name '*.cs'; ls $SRC/*.cs | grep -v -E "LowPolyRuntimePanel|PlayerDigger|FlyCamera|${EXCL:-NOTHING_TO_EXCLUDE}"; echo $TEST)
REFS=$(for f in $REF/*.dll; do echo -n "-r:$f "; done)
dotnet exec $CSC -nologo -langversion:9 -unsafe -optimize+ -nowarn:CS0649,CS0169,CS0414,CS0108,CS0618,CS1591,CS0660,CS0661,CS0659,CS0809,CS0067 -target:exe -out:$OUT $REFS $FILES
