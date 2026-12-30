using System.IO;
using UnityEditor;
using UnityEngine;

namespace BharatTruck.Editor
{
    internal static class ProjectPaths
    {
        public const string Root = "Assets/_Project";
        public const string Scene = Root + "/Scenes/TestGround.unity";
        public const string TruckModels = Root + "/Models/Trucks";
        public const string TruckPrefabs = Root + "/Prefabs/Trucks";
        public const string TruckConfigs = Root + "/Config/Trucks";
        public const string TruckAssets = Root + "/Generated/Trucks";
        public const string TruckCatalogue = Root + "/Config/TruckCatalogue.asset";
        public const string OffroadMap = Root + "/Models/Terrain/offroad.bytes";
        public const string WorldMap = Root + "/Models/World/world.bytes";
        public const string WorldArt = Root + "/Models/World/art.bytes";
        public const string WorldSigns = Root + "/Models/World/signs.png";
        public const string WorldGround = Root + "/Models/World/ground.png";
        public const string WorldPicture = Root + "/Models/World/map.png";
        public const string OffroadAssets = Root + "/Generated/Offroad";
        public const string Interface = Root + "/Generated/Interface";
        public const string Materials = Root + "/Materials";
        public const string Terrain = Root + "/Terrain";

        public static void EnsureFolderFor(string assetPath)
        {
            string folder = Path.GetDirectoryName(assetPath);
            if (Directory.Exists(folder)) return;
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
        }

        /// <summary>Returns a URP Lit material asset, creating it on first use.</summary>
        public static Material LitMaterial(string name, Color colour, float smoothness = 0.2f)
        {
            string path = $"{Materials}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new FileNotFoundException("URP Lit shader not found. Is the URP package installed?");
                EnsureFolderFor(path);
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
