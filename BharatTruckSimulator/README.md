# Bharat Truck Simulator

Standalone Unity 6 (6000.3 LTS) URP project for Android. **Stage 1: drivable prototype. Stage 2: heavy-truck physics. Stage 3: six Indian heavy trucks and a garage. Stage 4: off-road valley. Stage 5: material haulage.**
It shares a repository with Trade Journal but nothing else.

## Status

| Check | Result |
|---|---|
| All scripts compile with Unity 6000.3.28f1's compiler (editor and Android IL2CPP profiles) | Passed |
| 126 engine-independent tests: the real `HeavyTruck` physics on flat road, slopes and uneven ground; seven kinds of ground compared; all six trucks driven over the whole 1.1 km off-road trail, empty and full; the cargo rules, and one whole job per truck from the first bucket to the payment; the model and map files; terrain and quality tier | Passed |
| Project import and scene generation | **Not run**: needs a Unity licence |
| 10 play-mode tests (driving, every truck in the garage, every off-road section with its wheel effects, a tipper job from loading to payment), 3 project configuration tests | Written and compiling, **not run** |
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
| Return to spawn, or to the trail when off-road | RESET | Backspace |
| Graphics: low, medium, high | GFX | - |
| Automatic / manual gearbox (manual starts in neutral) | AUTO | M |
| Manual: clutch, gear up, gear down | CLUTCH, GEAR +, GEAR - | Shift, E, Q |
| Differential: open, limited slip, locked | DIFF | F |
| Load for free driving: empty, half, full, 35% over (stopped) | LOAD | L |
| Travel to the next off-road section, then back to the test ground | OFF-ROAD | - |
| Job board: choose an order, see the last delivery slip, cancel | JOBS | - |
| Load, one more bucket, unload: whatever is possible here | Orange button | G |
| Garage: choose and repaint a truck, drag to look around | GARAGE | - |
| Headlights | LIGHTS | N |
| Raise / lower the body and drop the load (tipper or dumper, stopped) | TIP BODY | T |

## Off-road valley

A 529 m square valley with a 1.1 km trail: broken village road, gravel, mud with puddles, rocks, a steep hill (up to 22%) and a sand quarry.

| Ground | Grip | Tyre sinks (full 16 t truck) | Top speed | 40-0 km/h |
|---|---|---|---|---|
| Tarmac | 0.85 | 0 | 78 km/h | 9.9 m |
| Broken road | 0.74 | 0 | 77 km/h | 9.8 m |
| Rock | 0.70 | 0 | 75 km/h | 9.7 m |
| Dirt | 0.62 | 0.8 cm | 70 km/h | 11.3 m |
| Gravel | 0.58 | 1.2 cm | 65 km/h | 12.3 m |
| Sand | 0.48 | 4.9 cm | 29 km/h | 13.0 m |
| Mud | 0.40 | 8.3 cm | 27 km/h | 15.4 m |

Figures are for the Deccan Hauler at its rated load, from `OffroadTests`. Spinning wheels dig deeper into sand and mud.
Close rear axles share a balance beam, so both keep their load over stones. A heavily overloaded truck can get stuck in sand.

The land is described once, in `Tools/terrain/terrain.js`; `export.js` there bakes it into `Models/Terrain/offroad.bytes`.
For phones it is built as 16 culled tiles with at most four ground textures each (one pass), stones are merged per tile,
and tyre dust, mud and tracks take three draw calls with fewer particles on lower graphics tiers.

## Haulage

Six orders between three work yards on the trail: sand, soil, gravel, rocks, bricks and cement.
Accepting an order puts the truck on the trail before the loading yard. Park beside the excavator, press the orange button,
drive to the other yard, bring the tail into the yellow zone and raise the body. Cargo trucks are unloaded by hand.

- **Weight**: a bucket adds real weight at the place it falls. Mass, centre of mass and inertia follow, so the truck accelerates, brakes, sits and leans differently.
- **Capacity**: at most 135% of the rated load, or less if the body is full. More than 10% over is fined.
- **Loss**: bumps, hard corners, speed (sand, soil), crashes and rolling over throw cargo off. Bricks and cement also break, and some break when tipped.
- **Tipping**: the body rises to 47 degrees; each material starts to run at its own angle, and its weight moves back and up while it does.
- **Payment**: only good cargo inside the zone counts. Under 85% of the order, another trip is needed.

| | Empty | Half | Full | 35% over |
|---|---|---|---|---|
| Deccan Hauler 0-30 km/h | 4.0 s | 5.5 s | 7.1 s | 8.3 s |
| Deccan Hauler 40-0 km/h | 10.2 m | 9.1 m | 11.0 m | 13.1 m |
| Deccan Hauler rear springs | 10.7 cm | 16.2 cm | 20.0 cm | 23.3 cm |

Figures are from `CargoTests`. Rocky ground shakes the light Deccan Hauler most: it lost 9% of a soil load at walking pace.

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

- `Scripts/Core`: `HeavyTruck` (engine, clutch, gearbox, differential, springs, tyres, brakes), `Surface` (ground kinds), `OffroadMap` and terrain maths, `CargoLoad`, `HaulJob` and `DiggerArm` (haulage rules), with no engine dependency
- `Scripts/Vehicle`: `TruckController` runs that model on a Rigidbody with ray-cast wheels; `TruckConfig` holds all truck tuning data; `TruckVisuals` moves the steering wheel, dials, lamps, mirrors and tipping body; `CargoPile` shows the load; `TruckCatalogue` lists the trucks
- `Scripts/World/HaulDirector` runs the jobs and `Excavator` poses the diggers
- `Scripts/Input`, `Cameras`, `World`, `UI`, `Settings`: one assembly each
- `Models/Trucks`: the six trucks (geometry and specification); `Models/Terrain`: the baked off-road map
- `Editor`: generates the prefabs, terrain and scene; Android builds
- `Settings/Rendering`: URP assets for the three quality tiers
- `Tests/EditMode`, `Tests/PlayMode`

Android: IL2CPP, ARM64, landscape, Vulkan with OpenGL ES 3 fallback, min API 26, target API 36,
package `com.bharattruck.simulator` (choose the final name before publishing; it cannot change later).
