# Bharat Truck Simulator

Standalone Unity 6 (6000.3 LTS) URP project for Android. **Stage 1: drivable prototype. Stage 2: heavy-truck physics. Stage 3: six Indian heavy trucks and a garage. Stage 4: off-road valley. Stage 5: material haulage. Stage 6: open world. Stage 7: career. Stage 8: light, weather and sound. Stage 9: main menu, pause and new driving controls.**
It shares a repository with Trade Journal but nothing else.

## Status

| Check | Result |
|---|---|
| All scripts compile with Unity 6000.3.28f1's compiler (editor and Android IL2CPP profiles) | Passed |
| 227 engine-independent tests: the real `HeavyTruck` physics on flat road, slopes and uneven ground; seven kinds of ground compared; all six trucks driven over the whole 1.1 km off-road trail, empty and full; the cargo rules, and one whole job per truck from the first bucket to the payment; every road of the open world driven with real trucks, its route finding, traffic and services; the career rules, saved games damaged in every line, whole careers from the first job to level 10, and contracts driven on the real roads; the model and map files; terrain and quality tier; clock, weather and light at every minute of the day; the sound itself, measured for pitch, loudness and clipping; every screen laid out for 27 screen shapes (4:3 to 22:9, with and without a notch) and checked for overlaps, lost buttons, small letters and texts that do not fit | Passed |
| Sky shader compiles with glslang against Unity's own `UnityCG.cginc` (Vulkan) | Passed; its look in Unity is **not checked** |
| Project import and scene generation | **Not run**: needs a Unity licence |
| 17 play-mode tests (from the main menu to an order, the pause, steering arrows, time, weather and sound settings, a job that survives a restart, buying in the garage, driving, the open world and its streaming, a fuel station, every truck in the garage, every off-road section with its wheel effects, a tipper job from loading to payment), 3 project configuration tests | Written and compiling, **not run** |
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
| Steer | Drag the wheel, or hold an arrow | A / D |
| Accelerate | GAS | W |
| Brake | BRAKE | S or Space |
| Drive / reverse (nearly stopped) | DRIVE button | R |
| Camera: chase, cabin, top, far, bumper | CAM | C |
| Return to spawn, or to the nearest road in the open world | PAUSE > BACK TO THE ROAD | Backspace |
| Graphics: low, medium, high | PAUSE > SETTINGS | - |
| Horn (hold) | HORN | - |
| Pause, or close a screen | II, or the phone's Back key | Escape |
| Look around | Drag a finger over the road | - |
| Time of day, weather, sound, horn, steering, button size, camera | PAUSE > SETTINGS | - |
| Automatic / manual gearbox (manual starts in neutral) | AUTO | M |
| Manual: clutch, gear up, gear down | CLUTCH, GEAR +, GEAR - | Shift, E, Q |
| Differential: open, limited slip, locked | DIFF | F |
| Load for free driving: empty, half, full, 35% over (stopped) | PAUSE > TEST LOAD | L |
| Travel to the next off-road section, then back to the test ground (not during a job) | PAUSE > OFF-ROAD VALLEY | - |
| Job board: missions, contracts, the running job, give up | PAUSE > ORDERS | - |
| Load, unload, fill diesel, repair, open the garage: whatever is possible here | Orange button | G |
| Map: choose a place, then SHOW WAY or GO THERE | Tap the mini-map | - |
| Garage: buy, upgrade, refuel, repair, sell and repaint trucks, drag to look around | PAUSE > GARAGE | - |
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

## Open world

A connected 5 km square of land around the valley, with 22 km of road: a divided highway (NH-48, with a toll plaza), a mountain road that climbs
to 156 m, state and village roads, gravel and trail. On it lie one town, seven villages, four fuel stations, three workshops, two garages, and quarries and
building sites. The test ground is apart from it: use MAP or OFF-ROAD to go there.

- **Streaming**: the land is cut into 1600 squares of 124 m. Squares within 640 m of the truck are built from one 1.3 MB map file while driving, one step per frame, and
  dropped beyond 800 m. A square is at most four meshes: ground, road, buildings, signs. All painted things share one material; plants are drawn instanced.
  Fog ends the view at 540 m. The fullest square has 10,600 triangles of buildings.
- **Navigation**: the quickest way over the road network, shown as one line ("LEFT IN 300 m: DEVGARH ROAD") and drawn on the small and the big map.
- **Traffic**: 18 vehicles (11 on the low tier) that keep left, follow each other, slow for bends, turn at junctions and wait behind the truck.
- **Services**: diesel lasts 26 minutes at full throttle; crashes wear the truck. Pumps and workshops take money for both. A dry tank or a battered truck keeps going with less power, and a driver without money gets a little of both for free.

`Tools/world` holds the source: `world.js` describes the land and roads, `export.js` bakes them, and `art.js` takes shapes, signs and pictures from the phone version
of the game (which is not in this repository). All names, signs and shapes are original.

## Haulage

Ten missions, and contracts, between eight work yards, three on the trail and five in the open world: sand, soil, gravel, rocks, bricks and cement.
Accepting an order puts the truck on the road before the loading yard. Park beside the excavator, press the orange button,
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

## Career

The rules are in `Core/Career.cs` and `Core/HaulJob.cs`; `CareerStore` keeps the save.

- **Orders**: the ten fixed orders are missions that open with the driver's level. The contract board adds four offers that change after every contract: normal, fragile
  (cargo trucks only, at most 8% loss), fast (on time or nothing), two trips, and big truck (15 t and more). A mission done before pays 70%.
- **Success**: 85% of the order as good cargo inside the zone. One star for that, one for being on time, one for losing at most 3% without an overload fine.
- **Failure**: too much cargo lost, broken or tipped outside the zone; out of time; or a wrecked truck, which is towed to a workshop. It costs 10% of the pay, giving up 5%,
  never more than the driver has.
- **Experience**: ten levels, each with a prize, and ten goals that pay once.
- **Garage**: the Deccan Hauler is there from the start. Five upgrades in three steps change the real physics figures: engine torque, tyre grip, brakes, cargo shaken off, tank size.
  Anything but the first truck can be sold, at a loss.
- **Running costs**: a full load burns a third more diesel. Driving wears the truck, more off the road and when overloaded; big trucks cost more to repair.
- **Saved game**: money, experience, trucks, upgrades, stars, goals and the job under way with its cargo, clock and place. Written after everything that matters, every ten seconds
  during play and when the app is left. There are two copies; a damaged line loses only itself. Saves of earlier stages keep their money and chosen truck and get experience for their deliveries.

| Truck | Price | Level |
|---|---|---|
| Vindhya Titan 2520 | Rs 145,000 | 2 |
| Surya Quarry 2825 | Rs 215,000 | 3 |
| Kaveri Samrat 3528 | Rs 285,000 | 4 |
| Sahyadri Ghat 3723 | Rs 360,000 | 5 |
| Indus Colossal 4230 | Rs 450,000 | 6 |

## Light, weather and sound

Nothing here changes physics: rain makes the road look and sound wet, the grip stays the same.

- **Clock**: one hour passes in a minute of play. Sun by day, moon and stars by night. The time can also be fixed: morning, noon, evening, night.
- **Weather**: clear, cloudy, rain, fog. It changes by itself every few minutes, or stays as chosen. Fog comes by itself only at night and in the early morning.
- **Rules** are in `Core/Atmosphere.cs`; `World/SkyDirector` applies them: sun, haze, `Shaders/Sky.shader`, a reflection probe that sees only the sky, darker and shinier ground when wet,
  lit windows and stronger headlights at night. Headlights come on by themselves in the dark.
- **Surfaces**: URP Lit with small bumps and grain on land and roads, shining window panes. Wet ground gives no dust, a wet road gives spray. Standing puddles are only in the off-road valley.
- **Sound** is worked out sample by sample in `Core/TruckSynth.cs`; there are no recordings. Pitch follows the rpm, loudness and tone follow the load. Turbo, gear whine, tyres on eight kinds of ground,
  spray, skidding, brakes, air hiss, springs, creaks, reverse beeper, rain, wind, thunder, three horns.

| Tier | Rain drops | New reflection | Shadows | Headlight |
|---|---|---|---|---|
| Low | 350 | every 30 s | 35 m | one light per object |
| Medium | 800 | 14 s | 70 m | yes |
| High | 1500 | 5 s | 130 m, soft | yes |

A new reflection is made only when the sky has changed. Rain is one draw call, all lamps of streets and traffic are two.

## Screens and controls

The game starts at the main menu: drive on, orders, garage, settings, how to play. An order is shown in full, with its route on the map, before it is taken;
a slip with stars follows the delivery. The pause screen leads to all of them, puts a stuck truck back on the road and changes the test load.

- `ScreenDirector` shows one screen at a time and stops the game behind the menus. The Back key closes a screen, pauses the drive, and leaves the game from the main menu. A phone call pauses the drive
- Dashboard: speed, gear and a rev counter with its red part; diesel, condition and cargo weight with warning colours
- Steering with a wheel or two arrow buttons, three button sizes, five views (chase, cabin, top, far, bumper), and one finger to look around
- `UiPlan` in `Core` places everything. The canvas is never smaller than 1920 x 1080 units and grows with the screen; the controls follow the safe area, and menus shrink where a notch leaves less room. No letters are below 30 units, about 10 dp on a 360 dp high phone
- `Editor/UiBuilder` builds the canvas from that plan

The layout is checked by tests; how it looks in Unity is **not checked**.

## Trucks

| Truck | Type | Wheels | Empty | Payload | Torque | Top speed |
|---|---|---|---|---|---|---|
| Deccan Hauler 1615 | Cargo | 6 | 6.8 t | 9.4 t | 850 Nm | 80 km/h |
| Vindhya Titan 2520 | Tipper | 10 | 10.4 t | 15.6 t | 1180 Nm | 68 km/h |
| Surya Quarry 2825 | Dumper | 10 | 11.8 t | 18.2 t | 1320 Nm | 62 km/h |
| Kaveri Samrat 3528 | Cargo | 12 | 12.6 t | 22.4 t | 1420 Nm | 82 km/h |
| Sahyadri Ghat 3723 | Tipper | 12 | 13.4 t | 24.6 t | 1540 Nm | 65 km/h |
| Indus Colossal 4230 | Dumper | 12 | 15.2 t | 26.8 t | 1720 Nm | 58 km/h |

All but the first are bought in the garage; the choice and paint are remembered.

The trucks are original models written in code for this project (`Tools/truck-models/trucks.js`). They are not copies of any
manufacturer's vehicle and carry invented names. No third-party art is used. `export.js` in the same folder writes them to
`Models/Trucks`, and the editor turns each file into a prefab. three.js (MIT) is needed only to run the export.

## Verify

```
UNITY=/path/to/Unity Tools/verify.sh   # everything, needs a licensed editor
python3 Tools/offline_check.py         # compile + logic tests only, needs Docker
```

## Layout (`Assets/_Project`)

- `Scripts/Core`: `HeavyTruck` (engine, clutch, gearbox, differential, springs, tyres, brakes), `Surface` (ground kinds), `OffroadMap` and terrain maths, `WorldMap`, `RoutePlan`, `TrafficFlow` and `TruckCare` (open world), `CargoLoad`, `HaulJob` and `DiggerArm` (haulage rules), `UiPlan`, `ScreenFlow`, `DashRules` and `UiText` (screens), with no engine dependency
- `Scripts/Vehicle`: `TruckController` runs that model on a Rigidbody with ray-cast wheels; `TruckConfig` holds all truck tuning data; `TruckVisuals` moves the steering wheel, dials, lamps, mirrors and tipping body; `CargoPile` shows the load; `TruckCatalogue` lists the trucks
- `Scripts/World/OpenWorld`, `WorldStreamer`, `WorldTraffic`, `WorldServices`, `Navigator`: the open world in the scene
- `Scripts/World/HaulDirector` runs the jobs and `Excavator` poses the diggers
- `Scripts/World/SkyDirector`, `RainView`, `NightLamps`, `TruckSound`: time of day, weather, lamps and sound in the scene
- `Scripts/UI`: `ScreenDirector`, one `ScreenPanel` per menu, `DrivingHud`, `HudLayout`
- `Scripts/Input`, `Cameras`, `World`, `UI`, `Settings`: one assembly each
- `Models/Trucks`: the six trucks (geometry and specification); `Models/Terrain`: the baked off-road map; `Models/World`: the baked open world
- `Editor`: generates the prefabs, terrain and scene; Android builds
- `Settings/Rendering`: URP assets for the three quality tiers
- `Tests/EditMode`, `Tests/PlayMode`

Android: IL2CPP, ARM64, landscape, Vulkan with OpenGL ES 3 fallback, min API 26, target API 36,
package `com.bharattruck.simulator` (choose the final name before publishing; it cannot change later).
