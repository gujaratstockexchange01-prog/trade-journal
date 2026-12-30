using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.Settings;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BharatTruck.Editor
{
    /// <summary>Assembles the TestGround scene: lighting, terrain, props, open world, spawn and camera. UiBuilder adds the screens.</summary>
    internal static class TestGroundSceneBuilder
    {
        public static void Build(TruckCatalogue trucks)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Light sun = BuildLighting();
            TerrainBuilder.Build();
            BuildProps();
            OffroadArea offroad = OffroadBuilder.Build();
            OpenWorld world = WorldBuilder.Build(offroad);

            var spawnPoint = new GameObject("PlayerSpawnPoint").transform;
            spawnPoint.position = new Vector3(TestGroundShape.TurnRadius, TestGroundShape.BaseHeight + 0.2f, -60f);

            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(CameraSwitcher));
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.GetComponent<Camera>();
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 700f;
            cameraObject.transform.position = spawnPoint.position + new Vector3(0f, 4.6f, -11.5f);
            var switcher = cameraObject.GetComponent<CameraSwitcher>();

            var systems = new GameObject("GameSystems");
            var graphics = systems.AddComponent<GraphicsQualityManager>();
            var keyboard = systems.AddComponent<KeyboardVehicleInput>();
            var input = systems.AddComponent<VehicleInputHub>();
            var spawner = systems.AddComponent<PlayerSpawner>();
            spawner.Configure(trucks, spawnPoint, input, switcher);
            spawner.ConfigureOffroad(offroad);
            WorldStreamer streamer = WorldBuilder.AddStreamer(world, spawner);
            WorldTraffic traffic = WorldBuilder.AddTraffic(world, spawner);
            spawner.ConfigureWorld(world, streamer, traffic);
            var effects = new GameObject("WheelEffects").AddComponent<WheelEffects>();
            effects.Configure(spawner, offroad, OffroadBuilder.DustMaterial(), OffroadBuilder.BitMaterial(), OffroadBuilder.TrackMaterial());

            HaulDirector haul = HaulBuilder.Build(spawner, input, offroad, effects, world);
            WorldServices services = WorldBuilder.AddServices(world, spawner, input, haul, traffic);
            Navigator navigator = WorldBuilder.AddNavigator(world, spawner, haul);

            SkyDirector sky = WorldBuilder.AddSky(world, spawner, switcher, effects, sun, traffic, offroad, haul, out TruckSound sound);

            UiBuilder.Build(new UiNeeds
            {
                input = input, keyboard = keyboard, spawner = spawner, cameras = switcher, graphics = graphics, trucks = trucks, effects = effects, haul = haul,
                world = world, streamer = streamer, traffic = traffic, services = services, navigator = navigator, sky = sky, sound = sound
            });

            ProjectPaths.EnsureFolderFor(ProjectPaths.Scene);
            EditorSceneManager.SaveScene(scene, ProjectPaths.Scene);
        }

        private static Light BuildLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            // Fixed gradient ambient: needs no light bake, so it looks the same on every device.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.17f);
            return sun; // SkyDirector moves it with the clock
        }

        private static void BuildProps()
        {
            Material concrete = ProjectPaths.LitMaterial("Prop_Concrete", new Color(0.62f, 0.6f, 0.56f));
            Material cone = ProjectPaths.LitMaterial("Prop_Cone", new Color(0.95f, 0.3f, 0.05f));
            var root = new GameObject("TestProps").transform;
            float ground = TestGroundShape.BaseHeight;

            // Slope tests inside the oval: 12% and 18%, each with a deck to stop on.
            Ramp("Ramp12", 0f, 7f);
            Ramp("Ramp18", -30f, 10.2f);

            // Low speed breaker across the straight ahead of the spawn point.
            GameObject breaker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(breaker, "SpeedBreaker", new Vector3(TestGroundShape.TurnRadius, ground - 0.9f, 60f),
                new Vector3(2f, TestGroundShape.RoadHalfWidth, 2f), Quaternion.Euler(0f, 0f, 90f), concrete);
            // The default capsule collider would be the wrong shape, so match the visible mesh.
            Object.DestroyImmediate(breaker.GetComponent<Collider>());
            breaker.AddComponent<MeshCollider>().convex = true;

            // Slalom on the far straight.
            for (int i = 0; i < 6; i++)
            {
                GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Place(item, "SlalomCone", new Vector3(-TestGroundShape.TurnRadius, ground + 0.5f, -60f + i * 24f),
                    new Vector3(0.4f, 0.5f, 0.4f), Quaternion.identity, cone);
                item.AddComponent<Rigidbody>().mass = 5f;
            }

            void Ramp(string name, float x, float angle)
            {
                const float run = 16f, width = 8f, thickness = 1f, deckLength = 14f;
                float sin = Mathf.Sin(angle * Mathf.Deg2Rad), cos = Mathf.Cos(angle * Mathf.Deg2Rad);
                float rise = run * sin, flat = run * cos;
                float y = ground + rise * 0.5f - thickness * 0.5f * cos, z = (deckLength + flat) * 0.5f - thickness * 0.5f * sin;
                var size = new Vector3(width, thickness, run);
                Slab(name + "Up", new Vector3(x, y, -z), size, -angle);
                Slab(name + "Deck", new Vector3(x, ground + rise - thickness * 0.5f, 0f), new Vector3(width, thickness, deckLength), 0f);
                Slab(name + "Down", new Vector3(x, y, z), size, angle);
            }

            void Slab(string name, Vector3 position, Vector3 size, float pitch) =>
                Place(GameObject.CreatePrimitive(PrimitiveType.Cube), name, position, size, Quaternion.Euler(pitch, 0f, 0f), concrete);

            void Place(GameObject item, string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
            {
                item.name = name;
                item.transform.SetParent(root, false);
                item.transform.SetPositionAndRotation(position, rotation);
                item.transform.localScale = scale;
                item.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
        }
    }
}
