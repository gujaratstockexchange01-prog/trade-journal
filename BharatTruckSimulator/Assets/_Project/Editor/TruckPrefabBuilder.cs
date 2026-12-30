using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;

namespace BharatTruck.Editor
{
    /// <summary>
    /// Turns every file in Models/Trucks into a drivable prefab, and lists them in the truck catalogue.
    /// The models are this project's own work: see Tools/truck-models.
    /// </summary>
    internal static class TruckPrefabBuilder
    {
        private static readonly int[] PaintColours = { 0xf07a1a, 0xc7332a, 0xe0a50c, 0x2a8650, 0x1f64b0, 0x6d2f86, 0xf2ede0, 0x23303a };

        public static TruckCatalogue BuildAll()
        {
            var entries = new List<TruckCatalogue.Entry>();
            foreach (TruckModelFile file in Directory.GetFiles(ProjectPaths.TruckModels, "*.bytes")
                         .Select(path => TruckModelFile.Read(File.ReadAllBytes(path))).OrderBy(f => f.Order))
                entries.Add(new Builder(file).Build());

            var catalogue = LoadOrCreate<TruckCatalogue>(ProjectPaths.TruckCatalogue, out _);
            catalogue.trucks = entries.ToArray();
            catalogue.paints = PaintColours.Select(Colour).ToArray();
            EditorUtility.SetDirty(catalogue);
            return catalogue;
        }

        private static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (!created) return asset;
            ProjectPaths.EnsureFolderFor(path);
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static Color Colour(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        /// <summary>Builds one truck. Its meshes, palette and materials share one asset file.</summary>
        private sealed class Builder
        {
            private readonly TruckModelFile file;
            private readonly HeavyTruckSpec spec;
            private readonly string assetPath;
            private readonly Texture2D palette;
            private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
            private readonly Dictionary<string, KeyValuePair<Mesh, Material[]>> parts = new Dictionary<string, KeyValuePair<Mesh, Material[]>>();
            private readonly List<Renderer> painted = new List<Renderer>();
            private Transform root;

            public Builder(TruckModelFile model)
            {
                file = model;
                spec = model.Spec;
                assetPath = $"{ProjectPaths.TruckAssets}/{model.Id}.asset";
                palette = new Texture2D(model.Colours.Length, 1, TextureFormat.RGBA32, false)
                {
                    name = "Palette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
                };
                palette.SetPixels(model.Colours.Select(Colour).ToArray());
                palette.Apply();
            }

            public TruckCatalogue.Entry Build()
            {
                AssetDatabase.DeleteAsset(assetPath); // Generated file: always rebuilt from the model.
                ProjectPaths.EnsureFolderFor(assetPath);
                AssetDatabase.CreateAsset(palette, assetPath);

                var config = LoadOrCreate<TruckConfig>($"{ProjectPaths.TruckConfigs}/{file.Id}.asset", out bool created);
                if (created)
                {
                    config.displayName = file.Name;
                    config.physics = spec;
                    EditorUtility.SetDirty(config);
                }

                var item = new GameObject(file.Name);
                try
                {
                    root = item.transform;
                    item.AddComponent<Rigidbody>().mass = spec.tareKg;
                    var controller = item.AddComponent<TruckController>();
                    var visuals = item.AddComponent<TruckVisuals>();
                    BuildTruck(controller, visuals, config);

                    string path = $"{ProjectPaths.TruckPrefabs}/{file.Id}.prefab";
                    ProjectPaths.EnsureFolderFor(path);
                    GameObject prefab = PrefabUtility.SaveAsPrefabAsset(item, path);
                    return new TruckCatalogue.Entry
                    {
                        id = file.Id, type = file.Type, note = file.Note, wheels = file.WheelCount, config = config,
                        prefab = prefab.GetComponent<TruckController>()
                    };
                }
                finally
                {
                    Object.DestroyImmediate(item);
                }
            }

            private void BuildTruck(TruckController controller, TruckVisuals visuals, TruckConfig config)
            {
                var rig = new TruckVisuals.Rig
                {
                    palette = file.Colours.Select(Colour).ToArray(),
                    mainColour = file.ColourIndex("main"), trimColour = file.ColourIndex("trim")
                };
                AddPart("body", Child("Body", root, Vector3.zero), Vector3.zero);
                Transform bed = BuildBed(rig, out CargoPile pile);
                Transform[] wheels = BuildWheels(rig);
                BuildCabin(rig);
                BuildColliders(bed);

                // India drives on the left, so the driver sits on the right.
                Transform eye = Child(PlayerSpawner.CabinMountName, root, Point("eye"));
                eye.localRotation = Quaternion.Euler(13f, -7f, 0f);

                rig.painted = painted.ToArray();
                rig.head = MaterialFor("head");
                rig.tail = MaterialFor("tail");
                rig.signal = MaterialFor("signal");
                rig.reverse = MaterialFor("reverse");
                visuals.Configure(rig);
                controller.Configure(config, wheels, pile);
            }

            /// <returns>The bed's own transform when it tips, otherwise the truck root.</returns>
            private Transform BuildBed(TruckVisuals.Rig rig, out CargoPile pile)
            {
                bool tips = file.Anchors.TryGetValue("hinge", out float[] hinge);
                Vector3 pivot = tips ? new Vector3(0f, hinge[0], hinge[1]) : Vector3.zero;
                Transform bed = Child("Bed", root, pivot);
                AddPart("bed", bed, pivot);
                if (tips)
                {
                    rig.bed = bed;
                    if (file.Anchors.TryGetValue("gate", out float[] g))
                    {
                        var top = new Vector3(0f, g[0], g[1]);
                        rig.gate = Child("Tailgate", bed, top - pivot);
                        AddPart("gate", rig.gate, top);
                    }
                    float[] ram = file.Anchors["ram"];
                    rig.ramBottom = new Vector2(ram[0], ram[1]);
                    rig.ramTop = new Vector2(ram[2], ram[3]);
                    rig.ram = Primitive(PrimitiveType.Cylinder, "Ram", root, ProjectPaths.LitMaterial("Truck_Ram", new Color(0.7f, 0.72f, 0.73f), 0.7f));
                    rig.ram.localScale = new Vector3(0.17f, 1f, 0.17f);
                }
                CargoBay bay = spec.bay;
                pile = Child("Cargo", bed, new Vector3(0f, bay.floorY, bay.centreZ) - pivot).gameObject.AddComponent<CargoPile>();
                pile.Configure(bay, HeapMesh(), ProjectPaths.LitMaterial("Truck_Load", Color.white, 0.05f));
                return bed;
            }

            private Transform[] BuildWheels(TruckVisuals.Rig rig)
            {
                var wheels = new Transform[spec.axles.Length * 2];
                rig.axles = new Transform[spec.axles.Length * 3];
                for (int axle = 0; axle < spec.axles.Length; axle++)
                {
                    bool front = spec.axles[axle].steers;
                    for (int side = 0; side < 2; side++)
                    {
                        bool left = side == 0;
                        Transform hub = Child($"Wheel_Axle{axle + 1}{(left ? "Left" : "Right")}", root,
                            new Vector3(left ? -spec.halfTrack : spec.halfTrack, spec.wheelRadius, spec.axles[axle].z));
                        // Modelled for the left side; turned around, the same wheel faces outwards on the right.
                        Transform mesh = Child("Mesh", hub, Vector3.zero);
                        mesh.localRotation = Quaternion.Euler(0f, left ? 0f : 180f, 0f);
                        AddPart(front ? "front" : "rear", mesh, Vector3.zero);
                        wheels[axle * 2 + side] = rig.axles[axle * 3 + side] = hub;
                    }
                    Transform beam = rig.axles[axle * 3 + 2] = Child($"Axle{axle + 1}", root, new Vector3(0f, spec.wheelRadius, spec.axles[axle].z));
                    AddPart(front ? "frontAxle" : "rearAxle", beam, Vector3.zero);
                }
                return wheels;
            }

            private void BuildCabin(TruckVisuals.Rig rig)
            {
                Transform column = Child("SteeringColumn", root, Point("steering"));
                column.localRotation = Tilt(file.Anchors["steering"][3]);
                rig.steeringWheel = Child("SteeringWheel", column, Vector3.zero);
                AddPart("steering", rig.steeringWheel, Vector3.zero);

                Material face = UnlitMaterial("Truck_Dial", Color.white, DialTexture());
                Material hand = UnlitMaterial("Truck_Needle", new Color(1f, 0.35f, 0.16f), null);
                rig.speedNeedle = Dial("dial0");
                rig.rpmNeedle = Dial("dial1");

                Material glass = UnlitMaterial("Truck_Mirror", new Color(0.62f, 0.72f, 0.77f), null);
                rig.mirrorGlass = new Renderer[2];
                rig.mirrorCameras = new Camera[2];
                for (int i = 0; i < 2; i++)
                {
                    float[] m = file.Anchors["mirror" + i];
                    Transform mirror = Primitive(PrimitiveType.Quad, "Mirror" + i, root, glass);
                    mirror.localPosition = Point("mirror" + i);
                    mirror.localScale = new Vector3(m[3], m[4], 1f);
                    rig.mirrorGlass[i] = mirror.GetComponent<Renderer>();
                    Transform view = Child("MirrorView" + i, root, Point("mirror" + i) + Vector3.back * 0.1f);
                    view.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Sign(m[0]) * 0.9f, -0.7f, -9.9f));
                    var camera = rig.mirrorCameras[i] = view.gameObject.AddComponent<Camera>();
                    camera.enabled = false;
                    camera.fieldOfView = 34f;
                    camera.farClipPlane = 250f;
                    camera.depth = -10f;
                }

                Transform lamp = Child("HeadlightBeam", root, new Vector3(0f, 1.35f, 4.15f));
                lamp.localRotation = Quaternion.Euler(5f, 0f, 0f);
                var light = rig.headlight = lamp.gameObject.AddComponent<Light>();
                light.type = LightType.Spot;
                light.range = 80f;
                light.spotAngle = 75f;
                light.innerSpotAngle = 30f;
                light.intensity = 60f; // SkyDirector raises it in the dark
                light.color = new Color(1f, 0.95f, 0.8f);
                light.shadows = LightShadows.None;
                light.enabled = false;

                Transform Dial(string anchor)
                {
                    float[] d = file.Anchors[anchor];
                    Transform dial = Child(anchor, root, Point(anchor));
                    dial.localRotation = Tilt(d[4]);
                    Primitive(PrimitiveType.Quad, "Face", dial, face).localScale = Vector3.one * d[3] * 2f;
                    Transform needle = Child("Needle", dial, new Vector3(0f, 0f, -0.004f));
                    Transform blade = Primitive(PrimitiveType.Quad, "Blade", needle, hand);
                    blade.localPosition = new Vector3(0f, d[3] * 0.3f, 0f);
                    blade.localScale = new Vector3(0.007f, d[3] * 0.8f, 1f);
                    return needle;
                }
            }

            private void BuildColliders(Transform bed)
            {
                float roof = Highest("body"), rim = Highest("bed");
                Solid(root, new Vector3(0f, 0.98f, -0.15f), new Vector3(1f, 0.35f, 8.2f));
                Solid(root, new Vector3(0f, (0.95f + roof) * 0.5f, 3f), new Vector3(2.4f, roof - 0.95f, 2f));
                foreach (float side in new[] { -1f, 1f })
                    Solid(bed, new Vector3(side * 1.22f, (1.2f + rim) * 0.5f, -1.2f) - bed.localPosition, new Vector3(0.1f, rim - 1.2f, 6.1f));
                Solid(bed, new Vector3(0f, 1.25f, -1.2f) - bed.localPosition, new Vector3(2.4f, 0.1f, 6.1f));

                static void Solid(Transform parent, Vector3 centre, Vector3 size)
                {
                    var box = parent.gameObject.AddComponent<BoxCollider>();
                    box.center = centre;
                    box.size = size;
                }
            }

            private float Highest(string part) =>
                file.Pieces.Where(p => p.Part == part).SelectMany(p => p.Positions.Where((_, i) => i % 3 == 1)).Max();

            private Vector3 Point(string anchor)
            {
                float[] a = file.Anchors[anchor];
                return new Vector3(a[0], a[1], a[2]);
            }

            private static Quaternion Tilt(float radians) => Quaternion.Euler(radians * Mathf.Rad2Deg, 0f, 0f);

            private void AddPart(string part, Transform target, Vector3 pivot)
            {
                if (!parts.TryGetValue(part, out KeyValuePair<Mesh, Material[]> made))
                {
                    TruckModelFile.Piece[] pieces = file.Pieces.Where(p => p.Part == part).ToArray();
                    var vertices = new List<Vector3>();
                    var normals = new List<Vector3>();
                    var uv = new List<Vector2>();
                    var mesh = new Mesh { name = part, subMeshCount = pieces.Length };
                    var starts = new int[pieces.Length];
                    for (int k = 0; k < pieces.Length; k++)
                    {
                        starts[k] = vertices.Count;
                        for (int i = 0; i < pieces[k].Colours.Length; i++)
                        {
                            vertices.Add(new Vector3(pieces[k].Positions[i * 3], pieces[k].Positions[i * 3 + 1], pieces[k].Positions[i * 3 + 2]) - pivot);
                            normals.Add(new Vector3(pieces[k].Normals[i * 3], pieces[k].Normals[i * 3 + 1], pieces[k].Normals[i * 3 + 2]).normalized);
                            uv.Add(new Vector2((pieces[k].Colours[i] + 0.5f) / file.Colours.Length, 0.5f));
                        }
                    }
                    mesh.SetVertices(vertices);
                    mesh.SetNormals(normals);
                    mesh.SetUVs(0, uv);
                    for (int k = 0; k < pieces.Length; k++) mesh.SetTriangles(pieces[k].Triangles, k, false, starts[k]);
                    mesh.RecalculateBounds();
                    AssetDatabase.AddObjectToAsset(mesh, assetPath);
                    parts[part] = made = new KeyValuePair<Mesh, Material[]>(mesh, pieces.Select(p => MaterialFor(p.Finish)).ToArray());
                }
                painted.Add(AddMesh(target.gameObject, made.Key, made.Value));
            }

            /// <summary>A heap one metre high that fills a floor from -1 to 1 in both directions.</summary>
            private Mesh HeapMesh()
            {
                const int across = 12, along = 22;
                var vertices = new List<Vector3>();
                var triangles = new List<int>();
                for (int j = 0; j <= along; j++)
                for (int i = 0; i <= across; i++)
                {
                    float x = i * 2f / across - 1f, z = j * 2f / along - 1f;
                    float lump = 0.94f + 0.12f * Mathf.PerlinNoise(i * 0.7f, j * 0.7f);
                    vertices.Add(new Vector3(x, (1f - Mathf.Pow(x, 6f)) * (1f - Mathf.Pow(z, 6f)) * (0.86f + 0.1f * Mathf.Cos(z * 5f + x)) * lump, z));
                    if (i == across || j == along) continue;
                    int a = j * (across + 1) + i, b = a + across + 1;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
                var mesh = new Mesh { name = "Heap" };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AssetDatabase.AddObjectToAsset(mesh, assetPath);
                return mesh;
            }

            private Material MaterialFor(string finish)
            {
                if (materials.TryGetValue(finish, out Material material)) return material;
                material = new Material(ProjectPaths.LitMaterial("Truck_Base", Color.white)) { name = finish };
                material.SetTexture("_BaseMap", palette);
                (float smooth, float metal) = finish switch
                {
                    "paint" => (0.62f, 0.08f),
                    "metal" => (0.72f, 0.85f),
                    "glass" => (0.92f, 0.2f),
                    "glassdark" => (0.8f, 0f),
                    "matte" => (0.12f, 0f),
                    _ => (0.7f, 0f)
                };
                material.SetFloat("_Smoothness", smooth);
                material.SetFloat("_Metallic", metal);
                if (finish.StartsWith("glass")) MakeTransparent(material, finish == "glass" ? 0.26f : 0.75f);
                if (finish == "head" || finish == "tail" || finish == "signal" || finish == "reverse")
                {
                    // Not quite black, so the editor keeps the emission shader variant in the build.
                    material.EnableKeyword("_EMISSION");
                    material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    material.SetColor("_EmissionColor", Color.white * 0.02f);
                }
                AssetDatabase.AddObjectToAsset(material, assetPath);
                return materials[finish] = material;
            }

            private static void MakeTransparent(Material material, float alpha)
            {
                material.SetColor("_BaseColor", new Color(1f, 1f, 1f, alpha));
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetShaderPassEnabled("ShadowCaster", false);
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            private static Material UnlitMaterial(string name, Color colour, Texture2D texture)
            {
                Material material = ProjectPaths.LitMaterial(name, colour);
                material.shader = Shader.Find("Universal Render Pipeline/Unlit");
                material.SetColor("_BaseColor", colour);
                material.SetTexture("_BaseMap", texture);
                return material;
            }

            /// <summary>A shared gauge face: 270 degree sweep, eleven ticks, red zone at the end.</summary>
            private static Texture2D DialTexture()
            {
                string path = ProjectPaths.TruckAssets + "/Dial.asset";
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture != null) return texture;
                const int size = 128;
                texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Dial" };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f, r = Mathf.Sqrt(u * u + v * v);
                    float value = 0.5f + Mathf.Atan2(u, v) * Mathf.Rad2Deg / 270f; // 0 at lower left, 1 at lower right
                    float tick = Mathf.Abs(value * 10f - Mathf.Round(value * 10f)) * 0.47f * r;
                    Color colour = new Color(0.04f, 0.07f, 0.08f);
                    if (value > -0.01f && value < 1.01f)
                    {
                        if (r > 0.8f && r < 0.9f && value > 0.8f) colour = new Color(0.85f, 0.16f, 0.11f);
                        if (r > 0.7f && r < 0.93f && tick < 0.02f) colour = new Color(1f, 0.96f, 0.86f);
                    }
                    if (r > 0.97f) colour = new Color(0.75f, 0.77f, 0.78f);
                    texture.SetPixel(x, y, colour);
                }
                texture.Apply();
                AssetDatabase.CreateAsset(texture, path);
                return texture;
            }

            private static Transform Child(string name, Transform parent, Vector3 position)
            {
                Transform child = new GameObject(name).transform;
                child.SetParent(parent, false);
                child.localPosition = position;
                return child;
            }

            private static MeshRenderer AddMesh(GameObject target, Mesh mesh, params Material[] shared)
            {
                target.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = target.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = shared;
                return renderer;
            }

            private static Transform Primitive(PrimitiveType type, string name, Transform parent, Material material)
            {
                GameObject item = GameObject.CreatePrimitive(type);
                item.name = name;
                item.transform.SetParent(parent, false);
                item.GetComponent<MeshRenderer>().sharedMaterial = material;
                Object.DestroyImmediate(item.GetComponent<Collider>());
                return item.transform;
            }
        }
    }
}
