using BharatTruck.Core;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;

namespace BharatTruck.Editor
{
    /// <summary>Turns <see cref="TestGroundShape"/> into terrain, texture and layer assets.</summary>
    internal static class TerrainBuilder
    {
        private const int HeightResolution = 513;
        private const int AlphaResolution = 512;

        public static Terrain Build()
        {
            string dataPath = ProjectPaths.Terrain + "/TestGroundTerrain.asset";
            ProjectPaths.EnsureFolderFor(dataPath);
            AssetDatabase.DeleteAsset(dataPath);

            var data = new TerrainData { heightmapResolution = HeightResolution, alphamapResolution = AlphaResolution };
            // Size must be set after the resolution, which rescales it.
            data.size = new Vector3(TestGroundShape.Size, TestGroundShape.MaxHeight, TestGroundShape.Size);
            // The splat map is stored as a sub-asset, so the terrain must be on disk first.
            AssetDatabase.CreateAsset(data, dataPath);

            data.terrainLayers = new[]
            {
                Layer("Grass", new Color(0.33f, 0.4f, 0.17f), new Color(0.45f, 0.42f, 0.24f), 8f),
                Layer("Asphalt", new Color(0.2f, 0.2f, 0.21f), new Color(0.27f, 0.27f, 0.27f), 5f),
                Layer("Sand", new Color(0.78f, 0.64f, 0.4f), new Color(0.86f, 0.73f, 0.49f), 6f),
                Layer("Dirt", new Color(0.42f, 0.28f, 0.17f), new Color(0.52f, 0.36f, 0.22f), 6f)
            };
            data.SetHeights(0, 0, Heights());
            data.SetAlphamaps(0, 0, Alphas());
            EditorUtility.SetDirty(data);

            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "TestGroundTerrain";
            terrainObject.transform.position = new Vector3(-TestGroundShape.Size * 0.5f, 0f, -TestGroundShape.Size * 0.5f);
            terrainObject.AddComponent<TestGroundSurface>();
            var terrain = terrainObject.GetComponent<Terrain>();
            terrain.materialTemplate = TerrainMaterial();
            terrain.heightmapPixelError = 8f;
            terrain.basemapDistance = 250f;
            return terrain;
        }

        private static float[,] Heights()
        {
            var heights = new float[HeightResolution, HeightResolution];
            for (int row = 0; row < HeightResolution; row++)
            for (int col = 0; col < HeightResolution; col++)
                heights[row, col] = TestGroundShape.Height(ToMetres(col, HeightResolution), ToMetres(row, HeightResolution))
                                    / TestGroundShape.MaxHeight;
            return heights;
        }

        private static float[,,] Alphas()
        {
            var alphas = new float[AlphaResolution, AlphaResolution, 4];
            for (int row = 0; row < AlphaResolution; row++)
            for (int col = 0; col < AlphaResolution; col++)
            {
                float x = ToMetres(col, AlphaResolution), z = ToMetres(row, AlphaResolution);
                float road = TestGroundShape.RoadWeight(x, z), sand = TestGroundShape.SandWeight(x, z), dirt = TestGroundShape.UnevenWeight(x, z);
                alphas[row, col, 0] = 1f - road - sand - dirt; // the zones never overlap
                alphas[row, col, 1] = road;
                alphas[row, col, 2] = sand;
                alphas[row, col, 3] = dirt;
            }
            return alphas;
        }

        private static float ToMetres(int index, int resolution) =>
            (index / (resolution - 1f) - 0.5f) * TestGroundShape.Size;

        internal static Material TerrainMaterial()
        {
            string path = ProjectPaths.Materials + "/TestGroundTerrain.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            ProjectPaths.EnsureFolderFor(path);
            material = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        internal static TerrainLayer Layer(string name, Color a, Color b, float tileSize)
        {
            string layerPath = $"{ProjectPaths.Terrain}/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer != null) return Bumpy(layer);

            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            var random = new System.Random(name.Length);
            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.Lerp(a, b, (float)random.NextDouble());
            texture.SetPixels(pixels);

            string texturePath = $"{ProjectPaths.Terrain}/{name}.png";
            System.IO.File.WriteAllBytes(texturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(texturePath);

            layer = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath),
                tileSize = new Vector2(tileSize, tileSize),
                smoothness = 0f
            };
            AssetDatabase.CreateAsset(layer, layerPath);
            return Bumpy(layer);
        }

        private static TerrainLayer Bumpy(TerrainLayer layer)
        {
            layer.normalMapTexture = WorldBuilder.BumpPicture();
            layer.normalScale = 0.7f;
            EditorUtility.SetDirty(layer);
            return layer;
        }
    }
}
