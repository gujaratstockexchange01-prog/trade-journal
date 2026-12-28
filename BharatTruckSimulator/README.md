# Bharat Truck Simulator

Standalone Unity 6 (6000.3 LTS) URP project for Android. **Stage 1: drivable prototype.**
It shares a repository with Trade Journal but nothing else.

## Status

| Check | Result |
|---|---|
| All scripts compile with Unity 6000.3.28f1's compiler (editor and Android IL2CPP profiles) | Passed |
| 19 engine-independent tests (gearbox, brakes, reverse, steering, terrain shape, quality tier) | Passed |
| Project import and scene generation | **Not run**: needs a Unity licence |
| 5 play-mode driving tests, 3 project configuration tests | Written and compiling, **not run** |
| Android APK build, run on a phone | **Not run** |

Stage 1 is not verified until `Tools/verify.sh` passes and the APK has been driven on a phone.

## Open and drive

1. In Unity Hub install **6000.3.28f1** (or a newer 6000.3) with **Android Build Support**, including SDK, NDK and OpenJDK.
2. Add this folder as a project and open it. The first import generates the truck, terrain and scene
   (or use **Bharat Truck > Rebuild Prototype Scene and Truck**).
3. Open `Assets/_Project/Scenes/TestGround` if it is not already open, then press Play.
4. For a phone build use **Bharat Truck > Build Android APK (development)**.

After the first import, commit the generated `Scenes`, `Prefabs`, `Config`, `Materials` and `Terrain` folders, `ProjectSettings`,
`Packages/packages-lock.json` and the global settings asset that URP creates in `Assets`.

| Action | Touch | Keyboard |
|---|---|---|
| Steer | Drag the wheel | A / D |
| Accelerate | GAS | W |
| Brake | BRAKE | S or Space |
| Drive / reverse (nearly stopped) | DRIVE button | R |
| Camera: chase, cabin, top | CAM | C |
| Return to spawn | RESET | Backspace |
| Graphics: low, medium, high | GFX | - |

## Verify

```
UNITY=/path/to/Unity Tools/verify.sh   # everything, needs a licensed editor
python3 Tools/offline_check.py         # compile + logic tests only, needs Docker
```

## Layout (`Assets/_Project`)

- `Scripts/Core`: drivetrain, steering and terrain maths with no engine dependency
- `Scripts/Vehicle`: `TruckController`, wheels, and `TruckConfig` (all truck tuning data)
- `Scripts/Input`, `Cameras`, `World`, `UI`, `Settings`: one assembly each
- `Editor`: generates the prefab, terrain and scene; Android builds
- `Settings/Rendering`: URP assets for the three quality tiers
- `Tests/EditMode`, `Tests/PlayMode`

Android: IL2CPP, ARM64, landscape, Vulkan with OpenGL ES 3 fallback, min API 26, target API 36,
package `com.bharattruck.simulator` (choose the final name before publishing; it cannot change later).
