using BharatTruck.Core;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;

namespace BharatTruck.Editor
{
    /// <summary>Builds the drivable prototype truck from primitives.</summary>
    internal static class TruckPrefabBuilder
    {
        public static TruckController Build()
        {
            TruckConfig config = LoadOrCreateConfig();
            var root = new GameObject("PrototypeTruck");
            try
            {
                root.AddComponent<Rigidbody>().mass = config.physics.tareKg;
                var controller = root.AddComponent<TruckController>();
                Transform cargo = BuildBody(root.transform);
                controller.Configure(config, BuildWheels(root.transform, config.physics), cargo);

                // India drives on the left, so the driver sits on the right.
                var mount = new GameObject(PlayerSpawner.CabinMountName).transform;
                mount.SetParent(root.transform, false);
                mount.localPosition = new Vector3(0.5f, 2.45f, 2.75f);
                mount.localRotation = Quaternion.Euler(6f, 0f, 0f);

                ProjectPaths.EnsureFolderFor(ProjectPaths.TruckPrefab);
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ProjectPaths.TruckPrefab);
                return prefab.GetComponent<TruckController>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static TruckConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<TruckConfig>(ProjectPaths.TruckConfig);
            if (config != null) return config;
            ProjectPaths.EnsureFolderFor(ProjectPaths.TruckConfig);
            config = ScriptableObject.CreateInstance<TruckConfig>();
            AssetDatabase.CreateAsset(config, ProjectPaths.TruckConfig);
            return config;
        }

        /// <returns>The cargo heap, scaled by the load.</returns>
        private static Transform BuildBody(Transform root)
        {
            Material orange = ProjectPaths.LitMaterial("Truck_Cabin", new Color(0.93f, 0.42f, 0.06f), 0.5f);
            Material cargo = ProjectPaths.LitMaterial("Truck_Cargo", new Color(0.12f, 0.33f, 0.62f), 0.3f);
            Material dark = ProjectPaths.LitMaterial("Truck_Dark", new Color(0.07f, 0.07f, 0.08f), 0.3f);
            Material glass = ProjectPaths.LitMaterial("Truck_Glass", new Color(0.1f, 0.16f, 0.2f), 0.9f);
            Material yellow = ProjectPaths.LitMaterial("Truck_Trim", new Color(0.98f, 0.8f, 0.1f), 0.4f);
            Material lamp = ProjectPaths.LitMaterial("Truck_Headlamp", Color.white, 0.8f);
            Material tail = ProjectPaths.LitMaterial("Truck_Taillamp", new Color(0.75f, 0.03f, 0.03f), 0.6f);

            Box(root, "Chassis", new Vector3(0f, 0.85f, -0.1f), new Vector3(1f, 0.3f, 7f), dark, true);
            Box(root, "Cabin", new Vector3(0f, 2f, 2.75f), new Vector3(2.3f, 2f, 1.7f), orange, true);
            // Open tipper body, so the load inside is visible.
            Box(root, "CargoFloor", new Vector3(0f, 1.2f, -0.95f), new Vector3(2.4f, 0.1f, 5.2f), cargo, true);
            Box(root, "CargoFrontWall", new Vector3(0f, 2.05f, 1.6f), new Vector3(2.4f, 1.7f, 0.1f), cargo, true);
            Box(root, "CargoTailgate", new Vector3(0f, 1.85f, -3.5f), new Vector3(2.4f, 1.3f, 0.1f), cargo, true);
            foreach (float side in new[] { -1f, 1f })
            {
                Box(root, "CargoSide", new Vector3(side * 1.15f, 1.85f, -0.95f), new Vector3(0.1f, 1.3f, 5.2f), cargo, true);
                Box(root, "CargoTrim", new Vector3(side * 1.15f, 2.54f, -0.95f), new Vector3(0.16f, 0.08f, 5.24f), yellow, false);
            }
            var heap = new GameObject("CargoHeap").transform;
            heap.SetParent(root, false);
            heap.localPosition = new Vector3(0f, 1.25f, -0.95f);
            Box(heap, "Load", new Vector3(0f, 0.45f, 0f), new Vector3(2.18f, 0.9f, 4.98f),
                ProjectPaths.LitMaterial("Truck_Load", new Color(0.76f, 0.6f, 0.34f), 0.05f), false);
            Box(root, "Windscreen", new Vector3(0f, 2.4f, 3.61f), new Vector3(2f, 0.8f, 0.04f), glass, false);
            Box(root, "Grille", new Vector3(0f, 1.5f, 3.61f), new Vector3(1.3f, 0.45f, 0.05f), dark, false);
            Box(root, "FrontBumper", new Vector3(0f, 0.95f, 3.65f), new Vector3(2.3f, 0.3f, 0.2f), yellow, true);
            Box(root, "Dashboard", new Vector3(0f, 1.8f, 3.3f), new Vector3(2.1f, 0.25f, 0.4f), dark, false);
            foreach (float side in new[] { -1f, 1f })
            {
                Box(root, "Headlamp", new Vector3(side * 0.9f, 1.45f, 3.62f), new Vector3(0.3f, 0.25f, 0.06f), lamp, false);
                Box(root, "Taillamp", new Vector3(side * 0.95f, 1.35f, -3.57f), new Vector3(0.3f, 0.15f, 0.05f), tail, false);
                Box(root, "SideWindow", new Vector3(side * 1.16f, 2.4f, 2.9f), new Vector3(0.03f, 0.7f, 0.9f), glass, false);
            }
            return heap;
        }

        private static Transform[] BuildWheels(Transform root, HeavyTruckSpec spec)
        {
            Material rubber = ProjectPaths.LitMaterial("Truck_Tyre", new Color(0.04f, 0.04f, 0.04f), 0.1f);
            Material rim = ProjectPaths.LitMaterial("Truck_Rim", new Color(0.7f, 0.7f, 0.72f), 0.6f);
            float radius = spec.wheelRadius;
            var wheels = new Transform[spec.axles.Length * 2];
            for (int i = 0; i < wheels.Length; i++)
            {
                AxleSpec axle = spec.axles[i / 2];
                bool left = i % 2 == 0;
                Transform visual = wheels[i] = new GameObject($"Wheel_Axle{i / 2 + 1}{(left ? "Left" : "Right")}").transform;
                visual.SetParent(root, false);
                visual.localPosition = new Vector3(left ? -spec.halfTrack : spec.halfTrack, radius, axle.z);
                float width = axle.drives ? 0.55f : 0.3f; // Twin rear tyres read as one wide wheel.
                Cylinder(visual, "Tyre", radius * 2f, width, rubber);
                Cylinder(visual, "Rim", radius * 1.1f, width + 0.04f, rim);
                // An off-round hub bar makes wheel rotation visible.
                Box(visual, "HubBar", Vector3.zero, new Vector3(width + 0.08f, radius * 1.2f, 0.12f), rubber, false);
            }
            return wheels;
        }

        private static void Box(Transform parent, string name, Vector3 position, Vector3 size, Material material, bool solid)
        {
            GameObject box = Primitive(PrimitiveType.Cube, parent, name, material, solid);
            box.transform.localPosition = position;
            box.transform.localScale = size;
        }

        private static void Cylinder(Transform parent, string name, float diameter, float width, Material material)
        {
            GameObject cylinder = Primitive(PrimitiveType.Cylinder, parent, name, material, false);
            cylinder.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cylinder.transform.localScale = new Vector3(diameter, width * 0.5f, diameter);
        }

        private static GameObject Primitive(PrimitiveType type, Transform parent, string name, Material material, bool solid)
        {
            GameObject item = GameObject.CreatePrimitive(type);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(item.GetComponent<Collider>());
            return item;
        }
    }
}
