using System.IO;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;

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
            streamer.Configure(world, spawner, GroundMaterial(), Textured("World_Roads", RoadTexture(), 0.1f), Textured("World_Painted", PaletteTexture(world.Art), 0.15f),
                Textured("World_Signs", Load<Texture2D>(ProjectPaths.WorldSigns), 0.1f), plants);
            return streamer;
        }

        public static WorldTraffic AddTraffic(OpenWorld world, PlayerSpawner spawner)
        {
            var traffic = new GameObject("Traffic").AddComponent<WorldTraffic>();
            traffic.Configure(world, spawner, Textured("World_Painted", PaletteTexture(world.Art), 0.15f));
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
            var random = new System.Random(5);
            Texture2D grain = Picture("World_Grain", 128, 128, FilterMode.Bilinear, TextureWrapMode.Repeat, true, (x, y) =>
            {
                float shade = 0.735f + ((float)random.NextDouble() - 0.5f) * 0.3f; // 0.735 is half in linear light: neither lighter nor darker
                return new Color(shade, shade, shade);
            });
            material.SetTexture("_DetailAlbedoMap", grain);
            material.SetTextureScale("_DetailAlbedoMap", Vector2.one * 800f); // 6 m per repeat
            material.EnableKeyword("_DETAIL_MULX2");
            return material;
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

        private static Texture2D Picture(string name, int width, int height, FilterMode filter, TextureWrapMode wrap, bool mips, System.Func<int, int, Color> colour)
        {
            string path = $"{ProjectPaths.Materials}/{name}.png";
            ProjectPaths.EnsureFolderFor(path);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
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
