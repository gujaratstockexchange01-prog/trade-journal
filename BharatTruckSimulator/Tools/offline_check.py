#!/usr/bin/env python3
"""Licence-free check: compile every asmdef with Unity's own Roslyn compiler and run the
engine-independent tests. It does NOT import assets, enter play mode or build an APK;
use Tools/verify.sh on a machine with a licensed Unity editor for that.

Needs Docker. Usage: python3 Tools/offline_check.py [image]"""
import json, os, pathlib, subprocess, sys

IMAGE = sys.argv[1] if len(sys.argv) > 1 else "unityci/editor:ubuntu-6000.3.28f1-android-3.2.2"
ROOT = pathlib.Path(__file__).resolve().parent.parent
D = "/opt/unity/Editor/Data"
PKG = f"{D}/Resources/PackageManager"
# Packages precompiled by Unity, shipped for the URP project template.
LIB = f"{PKG}/ProjectTemplates/libcache/com.unity.template.3d-cross-platform-17.0.14/ScriptAssemblies"
NUNIT = f"{PKG}/BuiltInPackages/com.unity.ext.nunit/net40/unity-custom/nunit.framework.dll"
SHARDS = max(1, min(4, os.cpu_count() or 1))  # test processes run side by side
TEST_FILES = ["TruckRig.cs", "HeavyTruckTests.cs", "TruckCollectionTests.cs", "TerrainAndQualityTests.cs", "OffroadTests.cs", "HaulPilot.cs", "CargoTests.cs", "WorldPilot.cs", "WorldTests.cs", "CareerTests.cs", "LookAndSoundTests.cs", "UiTests.cs"]


def load_asmdefs():
    found = {}
    for path in (ROOT / "Assets").rglob("*.asmdef"):
        data = json.loads(path.read_text())
        data["sources"] = sorted(str(p.relative_to(ROOT)) for p in path.parent.rglob("*.cs"))
        found[data["name"]] = data
    return found


def ordered(asmdefs):
    done = []
    def visit(name):
        if name in done or name not in asmdefs: return
        for ref in asmdefs[name].get("references", []): visit(ref)
        done.append(name)
    for name in sorted(asmdefs): visit(name)
    return done


def compile_line(name, data, asmdefs, android):
    out = "/tmp/out/" + ("android" if android else "editor")
    engine = f"{D}/PlaybackEngines/AndroidPlayer/Variations/il2cpp/Managed" if android else f"{D}/Managed/UnityEngine"
    args = ["-nologo", "-noconfig", "-nostdlib+", "-target:library", "-langversion:9.0", "-warnaserror+",
            f"-out:{out}/{name}.dll"]
    defines = ["UNITY_6000", "UNITY_6000_0_OR_NEWER", "UNITY_6000_3_OR_NEWER", "ENABLE_INPUT_SYSTEM", "UNITY_ANDROID"]
    if not android: defines += ["UNITY_EDITOR", "UNITY_INCLUDE_TESTS"]
    args.append("'-define:" + ";".join(defines) + "'")
    args += [f"-r:{D}/NetStandard/ref/2.1.0/netstandard.dll", f"$(ls {D}/NetStandard/compat/2.1.0/shims/netfx/*.dll | sed 's/^/-r:/')"]
    if not data.get("noEngineReferences"):
        args.append(f"$(ls {engine}/UnityEngine*.dll | sed 's/^/-r:/')")
        if not android: args.append(f"$(ls {engine}/UnityEditor*.dll | sed 's/^/-r:/')")
    for ref in data.get("references", []):
        args.append(f"-r:{out}/{ref}.dll" if ref in asmdefs else f"-r:{LIB}/{ref}.dll")
    if "nunit.framework.dll" in data.get("precompiledReferences", []): args.append(f"-r:{NUNIT}")
    args += [f"'/project/{s}'" for s in data["sources"]]
    label = "Android IL2CPP profile" if android else "Editor"
    return (f"if {D}/NetCoreRuntime/dotnet {D}/DotNetSdkRoslyn/csc.dll {' '.join(args)}; "
            f"then echo 'PASS compile [{label}] {name}'; else echo 'FAIL compile [{label}] {name}'; status=1; fi")


def main():
    asmdefs = load_asmdefs()
    # The two profiles do not depend on each other, so they compile side by side.
    editor = [compile_line(n, asmdefs[n], asmdefs, False) for n in ordered(asmdefs)]
    android = [compile_line(n, asmdefs[n], asmdefs, True) for n in ordered(asmdefs)
               if not asmdefs[n].get("includePlatforms") and not asmdefs[n].get("defineConstraints")]
    script = ["mkdir -p /tmp/out/editor /tmp/out/android /tmp/run",
              "( status=0", *editor, "exit $status ) & first=$!", "( status=0", *android, "exit $status ) & second=$!",
              "status=0; wait $first || status=1; wait $second || status=1"]
    mono = f"{D}/MonoBleedingEdge/bin"
    tests = " ".join(f"/project/Assets/_Project/Tests/EditMode/{f}" for f in TEST_FILES)
    script += [
        f"cp /tmp/out/editor/BharatTruck.Core.dll /tmp/out/editor/BharatTruck.Settings.dll {NUNIT} "
        f"{D}/Managed/UnityEngine/UnityEngine.CoreModule.dll /tmp/run/",
        f"cd /tmp/run && {D}/NetCoreRuntime/dotnet {D}/DotNetSdkRoslyn/csc.dll -nologo -noconfig -nostdlib+ -out:run.exe "
        f"-r:{D}/NetStandard/ref/2.1.0/netstandard.dll $(ls {D}/NetStandard/compat/2.1.0/shims/netfx/*.dll | sed 's/^/-r:/') "
        f"-r:nunit.framework.dll -r:BharatTruck.Core.dll -r:BharatTruck.Settings.dll -r:UnityEngine.CoreModule.dll "
        f"{tests} /project/Tools/OfflineTestRunner.cs || exit 1",
        "cd /project",  # tests read the truck files by project-relative path, as in the editor
        f"for i in $(seq 0 {SHARDS - 1}); do {mono}/mono /tmp/run/run.exe $i {SHARDS} > /tmp/run/$i.log 2>&1 & pids[$i]=$!; done",
        "for p in ${pids[@]}; do wait $p || status=1; done; cat /tmp/run/*.log",
        "exit $status"]
    result = subprocess.run(["docker", "run", "--rm", "-i", "-v", f"{ROOT}:/project:ro", IMAGE, "bash", "-s"],
                            input="\n".join(script), text=True)
    sys.exit(result.returncode)


main()
