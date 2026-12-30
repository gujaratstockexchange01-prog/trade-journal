using System.Collections.Generic;
using BharatTruck.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace BharatTruck.World
{
    /// <summary>
    /// Keeps the land around the player loaded, in squares of 124 m. A square is one mesh of ground, one of road, one of
    /// buildings and one of signs, built from the map while driving: at most one mesh group per frame. Fog hides the edge.
    /// Plants are drawn instanced, without objects of their own.
    /// </summary>
    public sealed class WorldStreamer : MonoBehaviour
    {
        public const float LoadRange = 640f, DropRange = 800f;
        private const float SignRange = 320f, NearPlants = 110f, SolidRange = 50f, RoadRepeat = 12f;
        /// <summary>Columns of the road texture, see WorldBuilder.</summary>
        public const int RoadColumns = 8, MedianColumn = 0, SoilColumn = 5;
        private const int Batch = 400;

        [SerializeField] private OpenWorld world;
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private Material ground, roads, painted, signs, plants;

        private sealed class Square
        {
            public GameObject Root, Signs;
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public Vector3 Centre;
            public bool Built;
        }

        /// <summary>A shape with its normals worked out once.</summary>
        private sealed class Cut { public Vector3[] Points, Normals; public Vector2[] Colours; public WorldArt.Sign[] Signs; }

        private readonly Dictionary<int, Square> loaded = new Dictionary<int, Square>();
        private readonly Dictionary<int, Cut> cuts = new Dictionary<int, Cut>();
        private readonly List<int> dropped = new List<int>();
        private readonly List<(WorldMap.Road road, int point)> pieces = new List<(WorldMap.Road, int)>();
        private readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        private readonly List<CapsuleCollider> solids = new List<CapsuleCollider>();
        private Mesh[] plantMeshes;
        private Matrix4x4[][] plantPlaces;
        private int[] plantCounts;
        private float nextLook;

        public int LoadedSquares => loaded.Count;
        /// <summary>Metres to which plants are drawn; less on weak phones.</summary>
        public float PlantRange { get; set; } = 380f;

        public void Configure(OpenWorld openWorld, PlayerSpawner player, Material land, Material road, Material palette, Material signboards, Material greenery)
        {
            world = openWorld;
            spawner = player;
            ground = land;
            roads = road;
            painted = palette;
            signs = signboards;
            plants = greenery;
        }

        private void Awake()
        {
            int kinds = WorldArt.PlantKinds * 2;
            plantMeshes = new Mesh[kinds];
            plantPlaces = new Matrix4x4[kinds][];
            plantCounts = new int[kinds];
            for (int i = 0; i < kinds; i++)
            {
                plantMeshes[i] = world.ShapeMesh(WorldArt.PlantName(i / 2, i % 2 == 1));
                plantPlaces[i] = new Matrix4x4[Batch];
            }
        }

        private void OnDestroy()
        {
            foreach (Square square in loaded.Values)
                foreach (Mesh mesh in square.Meshes) Destroy(mesh);
            if (plantMeshes == null) return;
            foreach (Mesh mesh in plantMeshes) Destroy(mesh);
        }

        private void Update()
        {
            if (spawner.Truck == null) return;
            Vector3 focus = spawner.Truck.transform.position;
            Drop(focus);
            if (!LoadNext(focus, LoadRange)) BuildNext(focus);
            if (Time.time >= nextLook)
            {
                nextLook = Time.time + 0.25f;
                Look(focus);
            }
            DrawPlants();
        }

        /// <summary>Loads everything around a place at once, for a jump to it.</summary>
        public void LoadAround(Vector3 focus)
        {
            Drop(focus);
            while (LoadNext(focus, LoadRange)) { }
            while (BuildNext(focus)) { }
            Look(focus);
            Physics.SyncTransforms(); // the wheels look for the ground before the next physics step
        }

        private static float Gap(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private Vector3 CentreOf(int column, int row)
        {
            WorldMap map = world.Map;
            return world.ToWorld(new Vec3(map.MinX + (column + 0.5f) * map.SquareSize, 0f, map.MinZ + (row + 0.5f) * map.SquareSize));
        }

        private void Drop(Vector3 focus)
        {
            dropped.Clear();
            foreach (KeyValuePair<int, Square> pair in loaded) if (Gap(pair.Value.Centre, focus) > DropRange) dropped.Add(pair.Key);
            foreach (int index in dropped)
            {
                Square square = loaded[index];
                loaded.Remove(index);
                Destroy(square.Root);
                foreach (Mesh mesh in square.Meshes) Destroy(mesh);
            }
        }

        /// <summary>Lays the ground and roads of the closest missing square.</summary>
        private bool LoadNext(Vector3 focus, float range)
        {
            WorldMap map = world.Map;
            Vec3 p = world.ToMap(focus);
            int column = Mathf.FloorToInt((p.X - map.MinX) / map.SquareSize), row = Mathf.FloorToInt((p.Z - map.MinZ) / map.SquareSize);
            int reach = Mathf.CeilToInt(range / map.SquareSize), bestColumn = -1, bestRow = -1;
            float best = range;
            for (int z = Mathf.Max(0, row - reach); z <= Mathf.Min(map.Squares - 1, row + reach); z++)
            for (int x = Mathf.Max(0, column - reach); x <= Mathf.Min(map.Squares - 1, column + reach); x++)
            {
                float gap = Gap(CentreOf(x, z), focus);
                if (gap >= best || loaded.ContainsKey(z * map.Squares + x)) continue;
                best = gap;
                bestColumn = x;
                bestRow = z;
            }
            if (bestColumn < 0) return false;

            int index = bestRow * map.Squares + bestColumn;
            var square = new Square { Root = new GameObject("Square_" + bestColumn + "_" + bestRow), Centre = CentreOf(bestColumn, bestRow) };
            square.Root.transform.SetParent(transform, false);
            loaded.Add(index, square);
            LayGround(square, bestColumn, bestRow);
            LayRoads(square, index);
            return true;
        }

        private bool BuildNext(Vector3 focus)
        {
            int best = -1;
            float least = float.MaxValue;
            foreach (KeyValuePair<int, Square> pair in loaded)
            {
                float gap = Gap(pair.Value.Centre, focus);
                if (pair.Value.Built || gap >= least) continue;
                least = gap;
                best = pair.Key;
            }
            if (best < 0) return false;
            Square square = loaded[best];
            square.Built = true;
            PutUp(square, world.Map.Things[best]);
            return true;
        }

        // ----- meshes -----

        private void Clear()
        {
            points.Clear();
            normals.Clear();
            uvs.Clear();
            triangles.Clear();
        }

        private readonly List<Vector4> tangents = new List<Vector4>();

        private GameObject Finish(Square square, string name, Material material, bool solid)
        {
            var mesh = new Mesh { name = name, indexFormat = points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.SetNormals(normals);
            if (solid)
            {
                // The fine bumps of land and roads need a direction to lie in.
                while (tangents.Count < points.Count) tangents.Add(new Vector4(1f, 0f, 0f, -1f));
                mesh.SetTangents(tangents, 0, points.Count);
            }
            mesh.RecalculateBounds();
            square.Meshes.Add(mesh);
            var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(square.Root.transform, false);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            var view = item.GetComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = solid ? ShadowCastingMode.Off : ShadowCastingMode.On;
            if (!solid) return item;
            item.AddComponent<MeshCollider>().sharedMesh = mesh;
            item.AddComponent<WorldSurface>().Configure(world);
            return item;
        }

        private void LayGround(Square square, int squareColumn, int squareRow)
        {
            Clear();
            WorldMap map = world.Map;
            int n = map.SquareCells, firstColumn = squareColumn * n, firstRow = squareRow * n;
            for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                int column = firstColumn + x, row = firstRow + z;
                points.Add(new Vector3(map.MinX + column * map.CellSize, map.CornerHeight(column, row), map.MinZ + row * map.CellSize));
                uvs.Add(new Vector2(column / (float)map.Cells, row / (float)map.Cells));
                // From the heights around, so squares meet without a seam in the light.
                float slopeX = Height(column + 1, row) - Height(column - 1, row), slopeZ = Height(column, row + 1) - Height(column, row - 1);
                normals.Add(new Vector3(-slopeX, 2f * map.CellSize, -slopeZ).normalized);
            }
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                if (map.CellInValley(firstColumn + x, firstRow + z)) continue;
                int a = z * (n + 1) + x, b = a + 1, c = a + n + 1, d = c + 1;
                triangles.Add(a); triangles.Add(d); triangles.Add(b); // same diagonal as WorldMap.LandHeight
                triangles.Add(a); triangles.Add(c); triangles.Add(d);
            }
            if (triangles.Count > 0) Finish(square, "Ground", ground, true);

            float Height(int column, int row) => map.CornerHeight(Mathf.Clamp(column, 0, map.Cells), Mathf.Clamp(row, 0, map.Cells));
        }

        private void LayRoads(Square square, int index)
        {
            Clear();
            world.Map.PiecesIn(index, pieces);
            foreach ((WorldMap.Road road, int i) in pieces)
            {
                Vec3 f = road.Forward(i), g = road.Forward(i + 1);
                float v0 = i * road.Spacing % RoadRepeat / RoadRepeat, v1 = v0 + road.Spacing / RoadRepeat;
                // Where roads overlap the bigger one lies on top, by a hair.
                float drop = (int)road.Class * 0.02f + (road.Id.Length == 0 ? 0.01f : 0f);
                bool median = (road.Flags[i] & 16) != 0;
                for (int strip = 0; strip < WorldMap.Strips; strip++)
                {
                    if ((road.Flags[i] >> strip & 1) != 0) continue;
                    bool soil = strip == 0 || strip == 3;
                    int column = soil ? SoilColumn : median ? MedianColumn : 1 + Mathf.Min((int)road.Class, 3);
                    // Across the paving the texture runs once, from the right edge to the left.
                    float u0 = soil || strip == 1 ? 0.02f : 0.5f, u1 = soil || strip == 2 ? 0.98f : 0.5f;
                    int first = points.Count;
                    Corner(i, strip, f, u0, v0);
                    Corner(i, strip + 1, f, u1, v0);
                    Corner(i + 1, strip, g, u0, v1);
                    Corner(i + 1, strip + 1, g, u1, v1);
                    Vector3 up = Vector3.Cross(points[first + 1] - points[first + 2], points[first + 3] - points[first]).normalized;
                    if (up.y < 0f) up = -up;
                    for (int k = 0; k < 4; k++) normals.Add(up);
                    // Strips run from right to left, so this order faces up.
                    triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 3);
                    triangles.Add(first); triangles.Add(first + 3); triangles.Add(first + 2);

                    void Corner(int point, int across, Vec3 along, float u, float v)
                    {
                        float side = road.Offset(point, across);
                        points.Add(new Vector3(road.X[point] - along.Z * side, road.Y[point * 5 + across] - drop, road.Z[point] + along.X * side));
                        uvs.Add(new Vector2((column + u) / RoadColumns, v));
                    }
                }
            }
            if (points.Count > 0) Finish(square, "Road", roads, true);
        }

        private void PutUp(Square square, WorldMap.Thing[] things)
        {
            WorldMap map = world.Map;
            Clear();
            foreach (WorldMap.Thing thing in things)
            {
                Cut cut = CutOf(thing.Shape);
                float height = map.Height(thing.X, thing.Z), sin = Mathf.Sin(thing.Heading), cos = Mathf.Cos(thing.Heading);
                for (int i = 0; i < cut.Points.Length; i++)
                {
                    Vector3 p = cut.Points[i], n = cut.Normals[i];
                    triangles.Add(points.Count);
                    points.Add(new Vector3(thing.X + p.x * cos + p.z * sin, height + p.y, thing.Z - p.x * sin + p.z * cos));
                    normals.Add(new Vector3(n.x * cos + n.z * sin, n.y, -n.x * sin + n.z * cos));
                    uvs.Add(cut.Colours[i]);
                }
            }
            if (points.Count > 0) Finish(square, "Buildings", painted, false);

            Clear();
            foreach (WorldMap.Thing thing in things)
            {
                Cut cut = CutOf(thing.Shape);
                if (cut.Signs.Length == 0) continue;
                Quaternion turn = Quaternion.Euler(0f, thing.Heading * Mathf.Rad2Deg, 0f);
                var at = new Vector3(thing.X, map.Height(thing.X, thing.Z), thing.Z);
                foreach (WorldArt.Sign s in cut.Signs)
                {
                    Quaternion facing = turn * Quaternion.Euler(0f, s.Turn * Mathf.Rad2Deg, 0f);
                    Vector3 middle = at + turn * new Vector3(s.X, s.Y, s.Z);
                    int first = points.Count;
                    // Seen from the front, +x of the board is on the reader's left.
                    Add(0.5f, -0.5f, s.U0, s.V0);
                    Add(-0.5f, -0.5f, s.U1, s.V0);
                    Add(0.5f, 0.5f, s.U0, s.V1);
                    Add(-0.5f, 0.5f, s.U1, s.V1);
                    triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
                    triangles.Add(first); triangles.Add(first + 3); triangles.Add(first + 1);

                    void Add(float x, float y, float u, float v)
                    {
                        points.Add(middle + facing * new Vector3(x * s.Width, y * s.Height, 0f));
                        normals.Add(facing * Vector3.forward);
                        uvs.Add(new Vector2(u, v));
                    }
                }
            }
            if (points.Count == 0) return;
            square.Signs = Finish(square, "Signs", signs, false);
            square.Signs.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private Cut CutOf(int index)
        {
            if (cuts.TryGetValue(index, out Cut cut)) return cut;
            WorldArt.Shape shape = world.Art.Find(world.Map.ShapeNames[index]);
            int n = shape.Points.Length;
            cut = new Cut { Points = new Vector3[n], Normals = new Vector3[n], Colours = new Vector2[n], Signs = shape.Signs };
            for (int i = 0; i < n; i++) cut.Points[i] = new Vector3(shape.Points[i].X, shape.Points[i].Y, shape.Points[i].Z);
            for (int i = 0; i < n; i += 3)
            {
                Vector3 normal = Vector3.Cross(cut.Points[i + 1] - cut.Points[i], cut.Points[i + 2] - cut.Points[i]).normalized;
                for (int k = i; k < i + 3; k++)
                {
                    cut.Normals[k] = normal;
                    cut.Colours[k] = OpenWorld.PaletteUv(shape.Colours[i / 3]);
                }
            }
            cuts.Add(index, cut);
            return cut;
        }

        // ----- a few times a second -----

        private void Look(Vector3 focus)
        {
            WorldMap map = world.Map;
            Vec3 me = world.ToMap(focus);
            int solid = 0;
            System.Array.Clear(plantCounts, 0, plantCounts.Length);
            foreach (KeyValuePair<int, Square> pair in loaded)
            {
                float gap = Gap(pair.Value.Centre, focus);
                if (pair.Value.Signs != null) pair.Value.Signs.SetActive(gap < SignRange + map.SquareSize);
                if (gap > PlantRange + map.SquareSize) continue;
                foreach (WorldMap.Plant plant in map.Plants[pair.Key]) Stand(plant);
                if (gap > SolidRange + map.SquareSize) continue;
                foreach (WorldMap.Thing thing in map.Things[pair.Key])
                    if (thing.Radius > 0f && Away(thing.X, thing.Z) < SolidRange + thing.Radius) Block(thing.X, thing.Z, thing.Radius);
            }
            for (int i = solid; i < solids.Count; i++) solids[i].enabled = false;

            float Away(float x, float z) => Mathf.Sqrt((x - me.X) * (x - me.X) + (z - me.Z) * (z - me.Z));

            void Stand(WorldMap.Plant plant)
            {
                float away = Away(plant.X, plant.Z);
                if (away > PlantRange) return;
                int kind = plant.Kind * 2 + (away > NearPlants ? 1 : 0), count = plantCounts[kind];
                if (count == Batch) return;
                float turn = (plant.X * 12.9898f + plant.Z * 78.233f) % 360f;
                plantPlaces[kind][count] = Matrix4x4.TRS(world.ToWorld(new Vec3(plant.X, map.Height(plant.X, plant.Z), plant.Z)), Quaternion.Euler(0f, turn, 0f), Vector3.one * plant.Size);
                plantCounts[kind] = count + 1;
                if (plant.Kind is 0 or 1 or 3 or 4 && away < SolidRange) Block(plant.X, plant.Z, 0.35f * plant.Size);
            }

            // Only what is close enough to be hit has a collider. The layer hides them from the wheels, like the truck itself.
            void Block(float x, float z, float radius)
            {
                if (solid == solids.Count)
                {
                    var item = new GameObject("Solid", typeof(CapsuleCollider)) { layer = Vehicle.TruckController.TruckLayer };
                    item.transform.SetParent(transform, false);
                    solids.Add(item.GetComponent<CapsuleCollider>());
                }
                CapsuleCollider capsule = solids[solid++];
                capsule.enabled = true;
                capsule.radius = radius;
                capsule.height = 8f + radius * 2f;
                capsule.transform.position = world.ToWorld(new Vec3(x, map.Height(x, z) + 3f, z));
            }
        }

        private void DrawPlants()
        {
            for (int i = 0; i < plantCounts.Length; i++)
            {
                if (plantCounts[i] == 0) continue;
                var how = new RenderParams(plants)
                {
                    worldBounds = new Bounds(spawner.Truck.transform.position, Vector3.one * (PlantRange * 2f + 40f)),
                    shadowCastingMode = i % 2 == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = i % 2 == 0
                };
                Graphics.RenderMeshInstanced(how, plantMeshes[i], 0, plantPlaces[i], plantCounts[i]);
            }
        }
    }
}
