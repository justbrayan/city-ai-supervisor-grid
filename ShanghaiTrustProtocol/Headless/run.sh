#!/bin/sh
# Headless build + checks for the Unity core. Needs the .NET SDK (brew install dotnet).
# MSBuild and the .NET runtime break on paths containing ':' (this repo's folder name), so we work through a symlink in /tmp.
set -e
HERE="$(cd "$(dirname "$0")/.." && pwd)"; L=/tmp/stp-unity-headless; R=/tmp/stp-unity-headless-run
ln -sfn "$HERE" "$L"
export DOTNET_ROOT="${DOTNET_ROOT:-/opt/homebrew/opt/dotnet/libexec}" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet build "$L/Headless/Runner" -v q -nologo
dotnet build "$L/Headless/Tests" -v q -nologo
rm -rf "$R" && mkdir -p "$R/runner" "$R/tests"
cp -R "$L/Headless/Runner/bin/Debug/net11.0/." "$R/runner/"; cp -R "$L/Headless/Tests/bin/Debug/net11.0/." "$R/tests/"
dotnet "$R/runner/STP.Headless.Runner.dll" "$L/Assets/StreamingAssets/Map"
(cd "$R/tests" && STP_STREAMING_ASSETS="$L/Assets/StreamingAssets" dotnet test STP.Headless.Tests.dll)
