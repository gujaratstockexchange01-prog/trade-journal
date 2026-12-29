# Bharat Truck Simulator

Standalone Unity 6 (6000.3 LTS) URP project for Android. **Stage 1: drivable prototype. Stage 2: heavy-truck physics. Stage 3: six Indian heavy trucks and a garage.**
It shares a repository with Trade Journal but nothing else.

## Status

| Check | Result |
|---|---|
| All scripts compile with Unity 6000.3.28f1's compiler (editor and Android IL2CPP profiles) | Passed |
| 84 engine-independent tests: the real `HeavyTruck` physics on flat road, 12% and 18% slopes, sand and uneven ground; all six trucks driven empty, full and overloaded; the six model files; terrain and quality tier | Passed |
| Project import and scene generation | **Not run**: needs a Unity licence |
| 8 play-mode tests (driving, and choosing, painting and driving every truck), 3 project configuration tests | Written and compiling, **not run** |
| Android APK build, run on a phone | **Not run** |

The engine-independent tests use a small rigid body that is integrated like PhysX, not PhysX itself.
The Unity build is not verified until `Tools/verify.sh` passes and the APK has been driven on a phone.

## Open and drive

1. In Unity Hub install **6000.3.28f1** (or a newer 6000.3) with **Android Build Support**, including SDK, NDK and OpenJDK.
2. Add this folder as a project and open it. The first import generates the trucks, terrain and scene
   (or use **Bharat Truck > Rebuild Scene and Trucks**).
3. Open `Assets/_Project/Scenes/TestGround` if it is not already open, then press Play.
4. For a phone build use **Bharat Truck > Build Android APK (development)**.

After the first import, commit the generated `Scenes`, `Prefabs`, `Config`, `Generated`, `Materials` and `Terrain` folders, `ProjectSettings`,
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
| Automatic / manual gearbox (manual starts in neutral) | AUTO | M |
| Manual: clutch, gear up, gear down | CLUTCH, GEAR +, GEAR - | Shift, E, Q |
| Differential: open, limited slip, locked | DIFF | F |
| Load: empty, half, full, 35% over (stopped) | LOAD | L |
| Garage: choose and repaint a truck, drag to look around | GARAGE | - |
| Headlights | LIGHTS | N |
| Raise / lower the body and drop the load (tipper or dumper, stopped) | TIP BODY | T |

## Trucks

| Truck | Type | Wheels | Empty | Payload | Torque | Top speed |
|---|---|---|---|---|---|---|
| Deccan Hauler 1615 | Cargo | 6 | 6.8 t | 9.4 t | 850 Nm | 80 km/h |
| Vindhya Titan 2520 | Tipper | 10 | 10.4 t | 15.6 t | 1180 Nm | 68 km/h |
| Surya Quarry 2825 | Dumper | 10 | 11.8 t | 18.2 t | 1320 Nm | 62 km/h |
| Kaveri Samrat 3528 | Cargo | 12 | 12.6 t | 22.4 t | 1420 Nm | 82 km/h |
| Sahyadri Ghat 3723 | Tipper | 12 | 13.4 t | 24.6 t | 1540 Nm | 65 km/h |
| Indus Colossal 4230 | Dumper | 12 | 15.2 t | 26.8 t | 1720 Nm | 58 km/h |

All six are available from the start; the choice and paint are remembered.

The trucks are original models written in code for this project (`Tools/truck-models/trucks.js`). They are not copies of any
manufacturer's vehicle and carry invented names. No third-party art is used. `export.js` in the same folder writes them to
`Models/Trucks`, and the editor turns each file into a prefab. three.js (MIT) is needed only to run the export.

## Verify

```
UNITY=/path/to/Unity Tools/verify.sh   # everything, needs a licensed editor
python3 Tools/offline_check.py         # compile + logic tests only, needs Docker
```

## Layout (`Assets/_Project`)

- `Scripts/Core`: `HeavyTruck` (engine, clutch, gearbox, differential, springs, tyres, brakes) and terrain maths, with no engine dependency
- `Scripts/Vehicle`: `TruckController` runs that model on a Rigidbody with ray-cast wheels; `TruckConfig` holds all truck tuning data; `TruckVisuals` moves the steering wheel, dials, lamps, mirrors and tipping body; `TruckCatalogue` lists the trucks
- `Scripts/Input`, `Cameras`, `World`, `UI`, `Settings`: one assembly each
- `Models/Trucks`: the six trucks (geometry and specification)
- `Editor`: generates the prefabs, terrain and scene; Android builds
- `Settings/Rendering`: URP assets for the three quality tiers
- `Tests/EditMode`, `Tests/PlayMode`

Android: IL2CPP, ARM64, landscape, Vulkan with OpenGL ES 3 fallback, min API 26, target API 36,
package `com.bharattruck.simulator` (choose the final name before publishing; it cannot change later).
