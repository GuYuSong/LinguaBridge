#!/bin/sh
# Builds the program for macOS: bin/osx-arm64/LinguaBridge for Apple silicon, bin/osx-x64/LinguaBridge for Intel. It contains
# .NET, so only this script needs the .NET 10 SDK or newer. Temporary files stay outside of the project.
#
# Usage: sh build.sh [arm64] [x64]      Without an argument, it builds for this Mac.
set -eu
here=$(cd "$(dirname "$0")" && pwd)
# In Rosetta, uname would name the wrong processor.
if [ "$(sysctl -n hw.optional.arm64 2>/dev/null || :)" = 1 ]; then own=arm64; else own=x64; fi
[ $# -gt 0 ] || set -- "$own"
command -v dotnet >/dev/null || { echo 'The .NET 10 SDK or newer is required: https://dotnet.microsoft.com/download/dotnet/10.0' >&2; exit 1; }
for arch; do
    work="${TMPDIR:-/tmp}/LinguaBridge-build/$arch"
    dotnet publish "$here/src/LinguaBridge.csproj" --configuration Release --runtime "osx-$arch" --output "$here/bin/osx-$arch" --nologo \
        "-p:BaseIntermediateOutputPath=$work/obj/" "-p:BaseOutputPath=$work/bin/"
    [ "$arch" != "$own" ] || "$here/bin/osx-$arch/LinguaBridge" bridge status >/dev/null || { echo 'The new program does not start.' >&2; exit 1; }
done
