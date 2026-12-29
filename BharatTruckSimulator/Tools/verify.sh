#!/usr/bin/env bash
# Full verification. Needs a licensed Unity 6000.3 editor with Android Build Support.
# Usage: UNITY=/path/to/Unity Tools/verify.sh     (close the project in the editor first)
set -euo pipefail
: "${UNITY:?Set UNITY to the Unity editor executable}"
cd "$(dirname "$0")/.."
mkdir -p Logs TestResults
unity() { local log="Logs/$1.log"; shift
  "$UNITY" -batchmode -projectPath "$PWD" -buildTarget Android -logFile "$log" "$@" || { tail -60 "$log"; echo "FAILED, see $log"; exit 1; }; }

echo "1/4 Import project and generate scene"
unity setup -quit -executeMethod BharatTruck.Editor.ProjectSetup.Run
echo "2/4 Edit-mode tests"
unity editmode -runTests -testPlatform EditMode -testResults "$PWD/TestResults/editmode.xml"
echo "3/4 Play-mode driving tests"
unity playmode -runTests -testPlatform PlayMode -testResults "$PWD/TestResults/playmode.xml"
echo "4/4 Android APK"
unity android -quit -executeMethod BharatTruck.Editor.AndroidBuilder.BuildDevelopmentApk
ls -lh Builds/Android/*.apk
echo "All automated checks passed. Now install the APK on a phone and drive it."
