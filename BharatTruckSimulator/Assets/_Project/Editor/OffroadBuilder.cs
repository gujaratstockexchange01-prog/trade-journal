using System.Collections.Generic;
using System.IO;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BharatTruck.Editor
{
    /// <summary>Builds the off-road valley from the baked map: terrain tiles, stones, boulders, puddles and houses. The open world surrounds it.</summary>
    internal static class OffroadBuilder
    {
        private const int Tiles = 4;
        private static readonly Vector3 Centre = new Vector3(0f, 0f, 4200f); // the open world around it ends well before the test ground

        public static OffroadArea Build()
        {
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>(ProjectPaths.OffroadMap);
            if (file == null) throw new FileNotFoundException("Off-road map not found. Run node Tools/terrain/export.js", ProjectPaths.OffroadMap);

            AssetDatabase.DeleteAsset(ProjectPaths.OffroadAssets);
            ProjectPaths.EnsureFolderFor(ProjectPaths.OffroadAssets + "/x");
            var root = new GameObject("OffroadValley");
            root.transform.position = Centre;
            var area = root.AddComponent<OffroadArea>();
            area.Configure(file);
            OffroadMap map = area.Map;

            Material rock = ProjectPaths.LitMaterial("Offroad_Rock", new Color(0.52f, 0.48f, 0.42f), 0.05f);
            for (int row = 0; row < Tiles; row++)
            for (int column = 0; column < Tiles; column++)
            {
                BuildTile(area, map, column, row);
                BuildStones(area, map, column, row, rock);
            }
            BuildPuddles(area, map);
            BuildHouses(area, map);
            return area;
        }

        private static void BuildTile(OffroadArea area, OffroadMap map, int column, int row)
        {
            int cells = map.Cells / Tiles;
            float size = map.Size / Tiles;
            string name = $"Offroad_{column}_{row}";
            var data = new TerrainData { heightmapResolution = cells + 1, alphamapResolution = cells };
            data.size = new Vector3(size, map.MaxHeight, size); // after the resolution, which rescales it
            AssetDatabase.CreateAsset(data, $"{ProjectPaths.OffroadAssets}/{name}.asset"); // the splat map is a sub-asset

            var heights = new float[cells + 1, cells + 1];
            for (int z = 0; z <= cells; z++)
            for (int x = 0; x <= cells; x++)
                heights[z, x] = map.CornerHeight(column * cells + x, row * cells + z) / map.MaxHeight;
            data.SetHeights(0, 0, heights);

            // Only the ground kinds this tile needs: never more than four, so it draws in one pass.
            var kinds = new List<SurfaceType>();
            for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                SurfaceType kind = map.CellSurface(column * cells + x, row * cells + z);
                if (!kinds.Contains(kind)) kinds.Add(kind);
            }
            data.terrainLayers = kinds.ConvertAll(LayerFor).ToArray();
            var alphas = new float[cells, cells, kinds.Count];
            for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                // Average with the neighbours, so edges between grounds are soft.
                float total = 0f;
                for (int b = -1; b <= 1; b++)
                for (int a = -1; a <= 1; a++)
                {
                    int cx = Mathf.Clamp(column * cells + x + a, 0, map.Cells - 1), cz = Mathf.Clamp(row * cells + z + b, 0, map.Cells - 1);
                    int layer = kinds.IndexOf(map.CellSurface(cx, cz));
                    if (layer < 0) continue;
                    alphas[z, x, layer] += 1f;
                    total += 1f;
                }
                for (int layer = 0; layer < kinds.Count; layer++) alphas[z, x, layer] /= total;
            }
            data.SetAlphamaps(0, 0, alphas);
            EditorUtility.SetDirty(data);

            GameObject tile = Terrain.CreateTerrainGameObject(data);
            tile.name = name;
            tile.transform.SetParent(area.transform, false);
            tile.transform.localPosition = new Vector3(-map.Size * 0.5f + column * size, 0f, -map.Size * 0.5f + row * size);
            tile.AddComponent<OffroadSurface>().Configure(area);
            var terrain = tile.GetComponent<Terrain>();
            terrain.materialTemplate = TerrainBuilder.TerrainMaterial();
            terrain.heightmapPixelError = 6f;
            terrain.basemapDistance = 160f;
            terrain.shadowCastingMode = ShadowCastingMode.Off;
            terrain.allowAutoConnect = true;
        }

        private static TerrainLayer LayerFor(SurfaceType kind) => kind switch
        {
            SurfaceType.Dirt => TerrainBuilder.Layer("RedDirt", new Color(0.55f, 0.33f, 0.17f), new Color(0.65f, 0.42f, 0.23f), 6f),
            SurfaceType.Sand => TerrainBuilder.Layer("Sand", new Color(0.78f, 0.64f, 0.4f), new Color(0.86f, 0.73f, 0.49f), 6f),
            SurfaceType.Gravel => TerrainBuilder.Layer("Gravel", new Color(0.42f, 0.4f, 0.37f), new Color(0.62f, 0.59f, 0.54f), 4f),
            SurfaceType.Rock => TerrainBuilder.Layer("Stony", new Color(0.4f, 0.36f, 0.31f), new Color(0.55f, 0.5f, 0.43f), 7f),
            SurfaceType.Mud => TerrainBuilder.Layer("Mud", new Color(0.17f, 0.1f, 0.06f), new Color(0.26f, 0.16f, 0.09f), 5f),
            SurfaceType.Broken => TerrainBuilder.Layer("OldTarmac", new Color(0.31f, 0.3f, 0.29f), new Color(0.44f, 0.42f, 0.39f), 5f),
            _ => TerrainBuilder.Layer("DryGrass", new Color(0.46f, 0.43f, 0.2f), new Color(0.58f, 0.52f, 0.27f), 8f)
        };

        private sealed class Shape
        {
            public readonly List<Vector3> Points = new List<Vector3>();
            public readonly List<int> Triangles = new List<int>();

            /// <summary>Adds a triangle that faces up whichever way round its corners are given.</summary>
            public void Triangle(int a, int b, int c)
            {
                bool up = Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]).y >= 0f;
                Triangles.Add(a);
                Triangles.Add(up ? b : c);
                Triangles.Add(up ? c : b);
            }

            public Mesh Save(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = Points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(Points);
                mesh.SetTriangles(Triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, $"{ProjectPaths.OffroadAssets}/{name}.asset");
                return mesh;
            }
        }

        /// <summary>All stones and boulders of one tile in one mesh: one draw call, one collider.</summary>
        private static void BuildStones(OffroadArea area, OffroadMap map, int column, int row, Material material)
        {
            var shape = new Shape();
            foreach (OffroadMap.Stone s in map.Stones)
                if (InTile(s.X, s.Z)) Mound(s.X, s.Z, s.HalfWidth, s.HalfLength, s.Cos, s.Sin, q => s.Height * OffroadMap.Dome(q));
            foreach (OffroadMap.Boulder b in map.Boulders)
                if (InTile(b.X, b.Z)) Mound(b.X, b.Z, b.Radius, b.Radius * 1.15f, 1f, 0f, q => b.Radius * 1.1f * Mathf.Sqrt(Mathf.Max(0f, 1f - q)));
            if (shape.Points.Count == 0) return;

            string name = $"OffroadStones_{column}_{row}";
            GameObject item = AddMesh(area, name, shape.Save(name), material);
            item.AddComponent<MeshCollider>().sharedMesh = item.GetComponent<MeshFilter>().sharedMesh;
            item.AddComponent<GroundSurface>().Configure(SurfaceType.Rock);

            bool InTile(float x, float z) => TileOf(x) == column && TileOf(z) == row;
            int TileOf(float metres) => Mathf.Clamp((int)((metres / map.Size + 0.5f) * Tiles), 0, Tiles - 1);

            void Mound(float x, float z, float width, float length, float cos, float sin, System.Func<float, float> height)
            {
                float[] rings = { 0.4f, 0.75f, 1f };
                const int around = 8;
                int first = shape.Points.Count;
                shape.Points.Add(new Vector3(x, map.LandHeight(x, z) + height(0f), z));
                foreach (float ring in rings)
                    for (int i = 0; i < around; i++)
                    {
                        float angle = (i + ring) * Mathf.PI * 2f / around, a = Mathf.Cos(angle) * ring * width, b = Mathf.Sin(angle) * ring * length;
                        float px = x + a * cos - b * sin, pz = z + a * sin + b * cos;
                        shape.Points.Add(new Vector3(px, map.LandHeight(px, pz) + (ring < 1f ? height(ring * ring) : -0.05f), pz));
                    }
                for (int i = 0; i < around; i++)
                {
                    int next = (i + 1) % around;
                    shape.Triangle(first, first + 1 + i, first + 1 + next);
                    for (int ring = 0; ring < rings.Length - 1; ring++)
                    {
                        int inner = first + 1 + ring * around, outer = inner + around;
                        shape.Triangle(inner + i, outer + i, outer + next);
                        shape.Triangle(inner + i, outer + next, inner + next);
                    }
                }
            }
        }

        private static void BuildPuddles(OffroadArea area, OffroadMap map)
        {
            var shape = new Shape();
            foreach (OffroadMap.Puddle p in map.Puddles)
            {
                int first = shape.Points.Count;
                const int around = 16;
                shape.Points.Add(new Vector3(p.X, p.Y, p.Z));
                for (int i = 0; i < around; i++)
                {
                    float angle = i * Mathf.PI * 2f / around, reach = p.Radius * 1.3f; // the ground rises through the rim
                    shape.Points.Add(new Vector3(p.X + Mathf.Cos(angle) * reach, p.Y, p.Z + Mathf.Sin(angle) * reach));
                }
                for (int i = 0; i < around; i++) shape.Triangle(first, first + 1 + i, first + 1 + (i + 1) % around);
            }
            Material water = ProjectPaths.LitMaterial("Offroad_Puddle", new Color(0.2f, 0.16f, 0.12f), 0.96f);
            AddMesh(area, "OffroadPuddles", shape.Save("OffroadPuddles"), water).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void BuildHouses(OffroadArea area, OffroadMap map)
        {
            Material wall = ProjectPaths.LitMaterial("Offroad_House", new Color(0.72f, 0.42f, 0.3f), 0.05f);
            Material roof = ProjectPaths.LitMaterial("Offroad_Roof", new Color(0.82f, 0.77f, 0.68f), 0.05f);
            for (int i = 0; i < 5; i++)
            {
                Vec3 p = map.TrailPoint(20f + i * 20f, out Vec3 f);
                float side = i % 2 == 0 ? 17f : -17f, x = p.X + f.Z * side, z = p.Z - f.X * side, ground = map.LandHeight(x, z);
                Quaternion turn = Quaternion.LookRotation(new Vector3(f.X, 0f, f.Z));
                Block("House", new Vector3(x, ground + 1.2f, z), new Vector3(6f, 4.4f, 8f), wall);
                Block("Roof", new Vector3(x, ground + 3.5f, z), new Vector3(6.6f, 0.25f, 8.6f), roof);

                void Block(string name, Vector3 at, Vector3 size, Material material)
                {
                    GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    block.name = name;
                    block.isStatic = true;
                    block.transform.SetParent(area.transform, false);
                    block.transform.localPosition = at;
                    block.transform.localRotation = turn;
                    block.transform.localScale = size;
                    block.GetComponent<MeshRenderer>().sharedMaterial = material;
                }
            }
        }

        private static GameObject AddMesh(OffroadArea area, string name, Mesh mesh, Material material)
        {
            var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { isStatic = true };
            item.transform.SetParent(area.transform, false);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            item.GetComponent<MeshRenderer>().sharedMaterial = material;
            return item;
        }

        // ----- wheel effects -----

        public static Material DustMaterial() => EffectMaterial("Effect_Dust", 64, (u, v) => Mathf.SmoothStep(1f, 0f, Distance(u, v)));
        public static Material BitMaterial() => EffectMaterial("Effect_Bits", 32, (u, v) => Mathf.SmoothStep(1f, 0f, (Distance(u, v) - 0.7f) / 0.3f));

        /// <summary>One rain drop; every line shows the middle of the picture.</summary>
        public static Material RainMaterial() => EffectMaterial("Effect_Rain", 4, (u, v) => 1f);

        /// <summary>Glow of a lamp: a bright core in a soft halo, added to what is behind it.</summary>
        public static Material LampMaterial()
        {
            Material material = EffectMaterial("Effect_Lamp", 64, (u, v) =>
            {
                float d = Distance(u, v);
                return Mathf.Clamp01(Mathf.Pow(Mathf.Max(0f, 1f - d), 3f) + Mathf.SmoothStep(1f, 0f, (d - 0.1f) / 0.12f));
            });
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Plain see-through paint for the zone lines and the light column.</summary>
        public static Material ZoneMaterial()
        {
            Material material = EffectMaterial("Effect_Zone", 4, (u, v) => 1f);
            material.SetFloat("_Cull", (float)CullMode.Off); // seen from both sides
            return material;
        }

        /// <summary>Tread pattern: one metre of track per repeat, slanted lugs, soft edges.</summary>
        public static Material TrackMaterial() => EffectMaterial("Effect_Track", 64, (u, v) =>
        {
            float across = Mathf.Abs(u * 2f - 1f), lug = Mathf.Abs(Mathf.Repeat(v * 4f + across * 0.9f, 1f) - 0.5f) * 2f;
            return (0.55f + 0.45f * Mathf.SmoothStep(0f, 1f, (lug - 0.25f) / 0.2f)) * Mathf.SmoothStep(1f, 0f, (across - 0.86f) / 0.14f);
        });

        private static float Distance(float u, float v) => Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;

        private static Material EffectMaterial(string name, int size, System.Func<float, float, float> alpha)
        {
            string path = $"{ProjectPaths.Materials}/{name}.mat", picture = $"{ProjectPaths.Materials}/{name}.png";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) throw new FileNotFoundException("URP particle shader not found. Is the URP package installed?");
            ProjectPaths.EnsureFolderFor(path);

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / size, (y + 0.5f) / size))));
            File.WriteAllBytes(picture, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(picture);

            // Alpha-blended, tinted by vertex colour, no depth write.
            material = new Material(shader) { renderQueue = (int)RenderQueue.Transparent };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(picture));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("ShadowCaster", false);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
