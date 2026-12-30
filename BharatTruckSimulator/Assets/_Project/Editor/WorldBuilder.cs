using System.IO;
using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BharatTruck.Editor
{
    /// <summary>
    /// Puts the open world into the scene. Only the materials and the reader are saved: land, roads, buildings, plants and
    /// traffic are built from the baked files while playing, around the player.
    /// </summary>
    internal static class WorldBuilder
    {
        private const float EdgeMargin = 90f;

        public static OpenWorld Build(OffroadArea valley)
        {
            var item = new GameObject("OpenWorld");
            item.transform.position = valley.transform.position; // one coordinate system for both
            var world = item.AddComponent<OpenWorld>();
            world.Configure(Load<TextAsset>(ProjectPaths.WorldMap), Load<TextAsset>(ProjectPaths.WorldArt), valley);

            // Invisible walls a little before the end of the land.
            WorldMap map = world.Map;
            float half = map.Size * 0.5f - EdgeMargin;
            var middle = new Vector3(map.MinX + map.Size * 0.5f, 150f, map.MinZ + map.Size * 0.5f);
            foreach (Vector3 side in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                var wall = item.AddComponent<BoxCollider>();
                wall.center = middle + side * half;
                wall.size = new Vector3(side.x != 0f ? 2f : map.Size, 400f, side.z != 0f ? 2f : map.Size);
            }

            // Hides where the loaded squares end.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.78f, 0.82f, 0.85f);
            RenderSettings.fogStartDistance = 220f;
            RenderSettings.fogEndDistance = 540f;
            return world;
        }

        public static WorldStreamer AddStreamer(OpenWorld world, PlayerSpawner spawner)
        {
            var streamer = world.gameObject.AddComponent<WorldStreamer>();
            Material plants = Textured("World_Plants", PaletteTexture(world.Art), 0.05f);
            plants.enableInstancing = true;
            streamer.Configure(world, spawner, GroundMaterial(), RoadMaterial(), PaintedMaterial(world.Art),
                Textured("World_Signs", Load<Texture2D>(ProjectPaths.WorldSigns), 0.1f), plants);
            return streamer;
        }

        public static WorldTraffic AddTraffic(OpenWorld world, PlayerSpawner spawner)
        {
            var traffic = new GameObject("Traffic").AddComponent<WorldTraffic>();
            traffic.Configure(world, spawner, PaintedMaterial(world.Art));
            return traffic;
        }

        public static WorldServices AddServices(OpenWorld world, PlayerSpawner spawner, VehicleInputHub input, HaulDirector haul, WorldTraffic traffic)
        {
            var services = world.gameObject.AddComponent<WorldServices>();
            services.Configure(world, spawner, input, haul, traffic);
            return services;
        }

        public static Navigator AddNavigator(OpenWorld world, PlayerSpawner spawner, HaulDirector haul)
        {
            var navigator = world.gameObject.AddComponent<Navigator>();
            navigator.Configure(world, spawner, haul);
            return navigator;
        }

        public static Texture2D MapPicture() => Load<Texture2D>(ProjectPaths.WorldPicture);

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new FileNotFoundException("Open world file not found. Run Tools/world/export.js and Tools/world/art.js", path);
            return asset;
        }

        private static Material Textured(string name, Texture2D texture, float smoothness)
        {
            Material material = ProjectPaths.LitMaterial(name, Color.white, smoothness);
            material.SetTexture("_BaseMap", texture);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>One colour picture for the whole land, with fine grain on top so it is not blurred close by.</summary>
        private static Material GroundMaterial()
        {
            Material material = Textured("World_Ground", Load<Texture2D>(ProjectPaths.WorldGround), 0.03f);
            AddGrain(material, Vector2.one * 800f); // 6 m per repeat
            return material;
        }

        /// <summary>Fine grain and small bumps over a coarse picture.</summary>
        private static void AddGrain(Material material, Vector2 repeats)
        {
            var random = new System.Random(5);
            Texture2D grain = Picture("World_Grain", 128, 128, FilterMode.Bilinear, TextureWrapMode.Repeat, true, (x, y) =>
            {
                float shade = 0.735f + ((float)random.NextDouble() - 0.5f) * 0.3f; // 0.735 is half in linear light: neither lighter nor darker
                return new Color(shade, shade, shade);
            });
            material.SetTexture("_DetailAlbedoMap", grain);
            material.SetTexture("_DetailNormalMap", BumpPicture());
            material.SetFloat("_DetailNormalMapScale", 0.8f);
            material.SetTextureScale("_DetailAlbedoMap", repeats);
            material.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(material);
        }

        /// <summary>Small stones and dents, as a normal map that repeats without seams.</summary>
        public static Texture2D BumpPicture()
        {
            var made = AssetDatabase.LoadAssetAtPath<Texture2D>(ProjectPaths.Materials + "/World_Bumps.png");
            if (made != null) return made;
            const int size = 256;
            var random = new System.Random(23);
            var height = new float[size, size];
            for (int i = 0; i < 1400; i++)
            {
                int cx = random.Next(size), cy = random.Next(size);
                float radius = 2f + (float)random.NextDouble() * (float)random.NextDouble() * 9f, up = ((float)random.NextDouble() - 0.35f) * radius * 0.35f;
                int reach = Mathf.CeilToInt(radius);
                for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / radius;
                    if (d < 1f) height[(cx + dx + size) % size, (cy + dy + size) % size] += up * (1f - d * d) * (1f - d * d);
                }
            }
            Picture("World_Bumps", size, size, FilterMode.Trilinear, TextureWrapMode.Repeat, true, (x, y) =>
            {
                float sx = height[(x + size - 1) % size, y] - height[(x + 1) % size, y], sy = height[x, (y + size - 1) % size] - height[x, (y + 1) % size];
                Vector3 n = new Vector3(sx, sy, 2f).normalized;
                return new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f);
            });
            var importer = (TextureImporter)AssetImporter.GetAtPath(ProjectPaths.Materials + "/World_Bumps.png");
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(ProjectPaths.Materials + "/World_Bumps.png");
        }

        private static Material RoadMaterial()
        {
            Material material = Textured("World_Roads", RoadTexture(), 0.18f);
            AddGrain(material, new Vector2(WorldStreamer.RoadColumns * 3f, 5f)); // about 2.4 m per repeat
            return material;
        }

        /// <summary>Painted things. Window panes shine, and SkyDirector lights them at night.</summary>
        private static Material PaintedMaterial(WorldArt art)
        {
            const int size = OpenWorld.PaletteSize;
            Material material = Textured("World_Painted", PaletteTexture(art), 0.9f);
            // Alpha is the shine; RGB24 has no alpha, so this picture is written by hand.
            Texture2D shine = Picture("World_Shine", size, size, FilterMode.Point, TextureWrapMode.Clamp, false, (x, y) => new Color(0f, 0f, 0f, IsPane(art, y * size + x) ? 1f : 0.17f), TextureFormat.RGBA32);
            Texture2D panes = Picture("World_Panes", size, size, FilterMode.Point, TextureWrapMode.Clamp, false, (x, y) => IsPane(art, y * size + x) ? Color.white : Color.black);
            material.SetTexture("_MetallicGlossMap", shine);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.SetTexture("_EmissionMap", panes);
            material.SetColor("_EmissionColor", Color.white * 0.02f); // not quite black, so the shader variant is kept in the build
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>The blue-grey that the models use for glass in buildings.</summary>
        private static bool IsPane(WorldArt art, int colour) => colour < art.Colours
            && Mathf.Abs(art.Palette[colour * 3] - 0x2c) < 5 && Mathf.Abs(art.Palette[colour * 3 + 1] - 0x5d) < 5 && Mathf.Abs(art.Palette[colour * 3 + 2] - 0x73) < 5;

        /// <summary>Sky, sun, haze, rain, lamps and sound.</summary>
        public static SkyDirector AddSky(OpenWorld world, PlayerSpawner spawner, CameraSwitcher cameras, WheelEffects effects, Light sun, WorldTraffic traffic, OffroadArea offroad, HaulDirector haul,
            out TruckSound sound)
        {
            Shader shader = Shader.Find("BharatTruck/Sky");
            if (shader == null) throw new FileNotFoundException("The sky shader is missing.", ProjectPaths.Root + "/Shaders/Sky.shader");
            string path = ProjectPaths.Materials + "/Sky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (sky == null)
            {
                ProjectPaths.EnsureFolderFor(path);
                sky = new Material(shader);
                AssetDatabase.CreateAsset(sky, path);
            }
            RenderSettings.skybox = sky;

            var root = new GameObject("Sky");
            // The reflections show the sky only, so a new picture costs very little.
            var probe = new GameObject("SkyReflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(root.transform, false);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.cullingMask = 0;
            probe.resolution = 64;
            probe.hdr = false;
            probe.size = Vector3.one * 2000f;

            var rain = new GameObject("Rain").AddComponent<RainView>();
            rain.transform.SetParent(root.transform, false);
            rain.Configure(cameras.transform, OffroadBuilder.RainMaterial());
            var lamps = new GameObject("NightLamps").AddComponent<NightLamps>();
            lamps.transform.SetParent(root.transform, false);
            lamps.Configure(world, traffic, cameras.transform, OffroadBuilder.LampMaterial());

            var layers = new System.Collections.Generic.HashSet<TerrainLayer>();
            foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None)) layers.UnionWith(terrain.terrainData.terrainLayers);
            var director = root.AddComponent<SkyDirector>();
            director.Configure(spawner, cameras, effects, sun, sky, Existing("World_Painted"), probe, rain, lamps, new[]
            {
                Wet("World_Ground", 0.34f, 0.5f), Wet("World_Roads", 0.4f, 0.82f), Wet("World_Plants", 0.2f, 0.35f), Wet("Offroad_Rock", 0.3f, 0.6f), Wet("Prop_Concrete", 0.3f, 0.7f)
            }, new System.Collections.Generic.List<TerrainLayer>(layers).ToArray());

            sound = new GameObject("Sound", typeof(AudioSource)).AddComponent<TruckSound>();
            var source = sound.GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.priority = 0;
            sound.Configure(spawner, cameras, director, haul, offroad);
            return director;

            Material Existing(string name) => Load<Material>($"{ProjectPaths.Materials}/{name}.mat");
            SkyDirector.WetSurface Wet(string name, float darker, float shine) => new SkyDirector.WetSurface { material = Existing(name), darker = darker, shine = shine };
        }

        private static Texture2D PaletteTexture(WorldArt art)
        {
            const int size = OpenWorld.PaletteSize;
            if (art.Colours > size * size) throw new InvalidDataException("Too many colours for the palette texture.");
            return Picture("World_Palette", size, size, FilterMode.Point, TextureWrapMode.Clamp, false, (x, y) =>
            {
                int at = Mathf.Min(y * size + x, art.Colours - 1) * 3;
                return new Color32(art.Palette[at], art.Palette[at + 1], art.Palette[at + 2], 255);
            });
        }

        /// <summary>Road surfaces side by side: highway with median, highway, state road, village road, gravel, soil. 12 m from bottom to top.</summary>
        private static Texture2D RoadTexture()
        {
            const int column = 64, height = 512;
            var random = new System.Random(11);
            return Picture("World_Roads", column * WorldStreamer.RoadColumns, height, FilterMode.Trilinear, TextureWrapMode.Repeat, true, (x, y) =>
            {
                int kind = x / column;
                float across = Mathf.Abs((x % column + 0.5f) / column * 2f - 1f), along = (y + 0.5f) / height, grain = (float)random.NextDouble() * 0.05f;
                Color colour = kind switch
                {
                    0 or 1 or 2 => new Color(0.24f, 0.24f, 0.25f),
                    3 => new Color(0.33f, 0.32f, 0.31f),
                    4 => new Color(0.6f, 0.53f, 0.42f),
                    _ => new Color(0.6f, 0.45f, 0.29f)
                };
                bool dash = along < 0.5f;
                Color white = new Color(0.86f, 0.86f, 0.82f), yellow = new Color(0.9f, 0.72f, 0.2f);
                if (kind == 0 && across < 0.1f) colour = across > 0.07f ? (dash ? new Color(0.12f, 0.12f, 0.12f) : yellow) : new Color(0.36f, 0.46f, 0.2f); // planted median with a painted kerb
                else if (kind == 0 && Mathf.Abs(across - 0.52f) < 0.016f && dash) colour = white;
                else if (kind <= 1 && across > 0.9f && across < 0.94f) colour = yellow;
                else if (kind == 2 && across > 0.9f && across < 0.95f) colour = white;
                else if ((kind == 1 || kind == 2) && across < 0.03f && dash) colour = white;
                else if (kind == 4 && Mathf.Abs(across - 0.45f) < 0.16f) colour *= 0.88f; // wheel tracks
                return new Color(colour.r + grain, colour.g + grain, colour.b + grain);
            });
        }

        private static Texture2D Picture(string name, int width, int height, FilterMode filter, TextureWrapMode wrap, bool mips, System.Func<int, int, Color> colour, TextureFormat format = TextureFormat.RGB24)
        {
            string path = $"{ProjectPaths.Materials}/{name}.png";
            ProjectPaths.EnsureFolderFor(path);
            var texture = new Texture2D(width, height, format, false);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                texture.SetPixel(x, y, colour(x, y));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = filter;
            importer.wrapMode = wrap;
            importer.mipmapEnabled = mips;
            importer.anisoLevel = mips ? 4 : 0;
            if (filter == FilterMode.Point) importer.textureCompression = TextureImporterCompression.Uncompressed; // exact colours
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
