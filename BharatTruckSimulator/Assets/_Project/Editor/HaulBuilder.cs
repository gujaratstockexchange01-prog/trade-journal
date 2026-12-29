using System.Collections.Generic;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BharatTruck.Editor
{
    /// <summary>Builds the work yards of the valley and the open world: a digger with its heap in each, the zone marking and the job director.</summary>
    internal static class HaulBuilder
    {
        private static Material yellow, dark, loose;
        private static Mesh cone;

        public static HaulDirector Build(PlayerSpawner spawner, VehicleInputHub input, OffroadArea area, WheelEffects effects, OpenWorld world)
        {
            yellow = ProjectPaths.LitMaterial("Digger_Yellow", new Color(0.94f, 0.69f, 0.12f), 0.35f);
            dark = ProjectPaths.LitMaterial("Digger_Dark", new Color(0.18f, 0.17f, 0.15f), 0.3f);
            loose = ProjectPaths.LitMaterial("Cargo_Loose", new Color(0.86f, 0.71f, 0.4f), 0.05f);
            cone = Save("CargoCone", ConeMesh());

            Mesh tracks = Save("DiggerTracks", Tracks()), house = Save("DiggerHouse", House()), boom = Save("DiggerBoom", BoomParts());
            Mesh stick = Save("DiggerStick", StickParts()), scoop = Save("DiggerScoop", Scoop()), hook = Save("DiggerHook", Hook());
            var root = new GameObject("Haulage").transform;
            var director = root.gameObject.AddComponent<HaulDirector>();
            OffroadMap.Yard[] yards = area.Map.Yards;
            var diggers = new Excavator[yards.Length];
            for (int i = 0; i < yards.Length; i++) diggers[i] = Digger(yards[i]);
            Material paint = OffroadBuilder.ZoneMaterial();
            director.Configure(spawner, input, area, world, effects, diggers, Line("Zone", 0.4f, new Color(1f, 0.82f, 0.05f, 0.95f), true),
                Line("Beacon", 1.6f, new Color(1f, 0.82f, 0.1f, 0.3f), false), cone, loose);
            return director;

            LineRenderer Line(string name, float width, Color colour, bool onGround)
            {
                var item = new GameObject(name);
                item.transform.SetParent(root, false);
                var line = item.AddComponent<LineRenderer>();
                line.sharedMaterial = paint;
                line.widthMultiplier = width;
                line.startColor = line.endColor = colour;
                line.useWorldSpace = true;
                line.loop = onGround;
                line.positionCount = 0;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                if (!onGround) return line;
                line.alignment = LineAlignment.TransformZ; // flat on the ground instead of facing the camera
                item.transform.rotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
                return line;
            }

            Excavator Digger(OffroadMap.Yard yard)
            {
                Vec3 at = OnGround(yard.Centre + yard.Out * HaulYard.DiggerOut + yard.Forward * HaulYard.DiggerForward);
                Vec3 heapAt = OnGround(yard.Centre + yard.Out * HaulYard.HeapOut + yard.Forward * HaulYard.HeapForward);
                Transform digger = new GameObject("Digger_" + yard.Id).transform;
                digger.SetParent(root, false);
                digger.position = area.ToWorld(at); // world axes: the arm works out its own bearing
                Part("Tracks", digger, Vector3.zero, tracks).transform.localRotation = Quaternion.LookRotation(new Vector3(yard.Forward.X, 0f, yard.Forward.Z));
                var rig = new Excavator.Rig { top = Empty("Top", digger, Vector3.zero) };
                Part("House", rig.top, Vector3.zero, house);
                rig.boom = Empty("Boom", rig.top, new Vector3(0f, DiggerArm.ShoulderY, DiggerArm.ShoulderZ));
                Part("BoomShape", rig.boom, Vector3.zero, boom);
                rig.stick = Empty("Stick", rig.boom, new Vector3(0f, 0f, DiggerArm.Boom));
                Part("StickShape", rig.stick, Vector3.zero, stick);
                rig.bucket = Empty("Bucket", rig.stick, new Vector3(0f, 0f, DiggerArm.Stick));
                rig.scoop = Part("Scoop", rig.bucket, Vector3.zero, scoop);
                rig.hook = Part("Hook", rig.bucket, Vector3.zero, hook);
                rig.scoopFill = Loose("Fill", rig.bucket, new Vector3(0f, -0.95f, 0.08f), new Vector3(0.6f, 0.6f, 0.5f));
                rig.pallet = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(rig.pallet.GetComponent<Collider>());
                rig.pallet.name = "Pallet";
                rig.pallet.transform.SetParent(rig.bucket, false);
                rig.pallet.transform.localPosition = new Vector3(0f, -1.18f, 0f);
                rig.pallet.transform.localScale = new Vector3(1.25f, 0.78f, 1f);
                rig.pallet.GetComponent<MeshRenderer>().sharedMaterial = loose;
                GameObject heap = Loose("Heap", digger, area.ToWorld(heapAt) - digger.position - Vector3.up * 0.12f, new Vector3(3f, 2.1f, 3f));
                rig.heap = heap.transform;
                rig.coloured = new Renderer[] { rig.scoopFill.GetComponent<MeshRenderer>(), rig.pallet.GetComponent<MeshRenderer>(), heap.GetComponent<MeshRenderer>() };

                Block(digger, new Vector3(0f, 1.6f, 0f), 2.1f, 3.4f);
                Block(digger, heap.transform.localPosition + Vector3.up, 2.4f, 2.4f);
                var excavator = digger.gameObject.AddComponent<Excavator>();
                excavator.Configure(rig);
                return excavator;
            }

            Vec3 OnGround(Vec3 map)
            {
                map.Y = world.Map.Height(map.X, map.Z);
                return map;
            }
        }

        private static void Block(Transform parent, Vector3 centre, float radius, float height)
        {
            var solid = Empty("Solid", parent, centre).gameObject.AddComponent<BoxCollider>();
            solid.size = new Vector3(radius * 1.8f, height, radius * 1.8f);
        }

        private static Transform Empty(string name, Transform parent, Vector3 position)
        {
            Transform item = new GameObject(name).transform;
            item.SetParent(parent, false);
            item.localPosition = position;
            return item;
        }

        private static GameObject Part(string name, Transform parent, Vector3 position, Mesh mesh)
        {
            GameObject item = Empty(name, parent, position).gameObject;
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            item.AddComponent<MeshRenderer>().sharedMaterials = new[] { yellow, dark };
            return item;
        }

        private static GameObject Loose(string name, Transform parent, Vector3 position, Vector3 scale)
        {
            GameObject item = Empty(name, parent, position).gameObject;
            item.transform.localScale = scale;
            item.AddComponent<MeshFilter>().sharedMesh = cone;
            item.AddComponent<MeshRenderer>().sharedMaterial = loose;
            return item;
        }

        private static Mesh Save(string name, Mesh mesh)
        {
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, $"{ProjectPaths.OffroadAssets}/{name}.asset");
            return mesh;
        }

        // ----- shapes -----

        /// <summary>Boxes and drums in two materials: 0 yellow, 1 dark.</summary>
        private sealed class Kit
        {
            private readonly List<Vector3> points = new List<Vector3>();
            private readonly List<int>[] triangles = { new List<int>(), new List<int>() };

            public Kit Box(int material, Vector3 size, Vector3 centre, float pitch = 0f, float roll = 0f)
            {
                Quaternion turn = Quaternion.Euler(pitch * Mathf.Rad2Deg, 0f, roll * Mathf.Rad2Deg);
                foreach (Vector3 face in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                {
                    Vector3 across = face.y != 0f ? Vector3.right : Vector3.up, along = Vector3.Cross(face, across);
                    int first = points.Count;
                    for (int i = 0; i < 4; i++)
                        points.Add(centre + turn * Vector3.Scale(face + across * (i % 2 * 2 - 1) + along * (i / 2 * 2 - 1), size * 0.5f));
                    triangles[material].AddRange(new[] { first, first + 1, first + 2, first + 2, first + 1, first + 3 });
                }
                return this;
            }

            /// <summary>A cylinder lying across the machine.</summary>
            public Kit Drum(int material, float radius, float length, Vector3 centre)
            {
                const int sides = 12;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                    Vector3 p = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a)) * radius, q = new Vector3(0f, Mathf.Cos(b), Mathf.Sin(b)) * radius;
                    Vector3 end = Vector3.right * (length * 0.5f);
                    Facing(material, (p + q) * 0.5f, centre + p - end, centre + p + end, centre + q - end);
                    Facing(material, (p + q) * 0.5f, centre + q - end, centre + p + end, centre + q + end);
                    Facing(material, end, centre + end, centre + p + end, centre + q + end);
                    Facing(material, -end, centre - end, centre + p - end, centre + q - end);
                }
                return this;
            }

            private void Facing(int material, Vector3 outward, Vector3 a, Vector3 b, Vector3 c)
            {
                bool right = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) > 0f;
                int first = points.Count;
                points.Add(a);
                points.Add(right ? b : c);
                points.Add(right ? c : b);
                triangles[material].AddRange(new[] { first, first + 1, first + 2 });
            }

            public Mesh Mesh()
            {
                var mesh = new Mesh { subMeshCount = 2 };
                mesh.SetVertices(points);
                mesh.SetTriangles(triangles[0], 0);
                mesh.SetTriangles(triangles[1], 1);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static Mesh Tracks()
        {
            var kit = new Kit().Box(1, new Vector3(1.7f, 0.4f, 1.8f), new Vector3(0f, 0.75f, 0f));
            foreach (float side in new[] { -1.12f, 1.12f })
            {
                kit.Box(1, new Vector3(0.62f, 0.8f, 3.9f), new Vector3(side, 0.42f, 0f));
                kit.Drum(1, 0.4f, 0.63f, new Vector3(side, 0.42f, 1.95f)).Drum(1, 0.4f, 0.63f, new Vector3(side, 0.42f, -1.95f));
            }
            return kit.Mesh();
        }

        private static Mesh House() => new Kit()
            .Box(1, new Vector3(1.6f, 0.22f, 1.6f), new Vector3(0f, 1.02f, 0f))
            .Box(0, new Vector3(2.5f, 0.95f, 3.3f), new Vector3(0f, 1.58f, -0.55f))
            .Box(1, new Vector3(2.4f, 0.5f, 1f), new Vector3(0f, 1.55f, -2.05f))
            .Box(0, new Vector3(1.05f, 1.5f, 1.5f), new Vector3(-0.72f, 2.4f, 0.35f))
            .Box(1, new Vector3(1.07f, 0.85f, 1.2f), new Vector3(-0.72f, 2.62f, 0.38f))
            .Box(1, new Vector3(0.8f, 0.85f, 1.52f), new Vector3(-0.72f, 2.62f, 0.36f))
            .Box(1, new Vector3(0.14f, 0.8f, 0.14f), new Vector3(0.8f, 2.4f, -1.3f))
            .Box(1, new Vector3(0.5f, 0.7f, 0.6f), new Vector3(0f, 1.9f, 0.95f)).Mesh();

        private static Mesh BoomParts() => new Kit()
            .Box(0, new Vector3(0.42f, 0.62f, 2.6f), new Vector3(0f, 0.22f, 1.2f), -0.18f)
            .Box(0, new Vector3(0.38f, 0.5f, 2.6f), new Vector3(0f, 0.22f, 3.5f), 0.18f)
            .Box(1, new Vector3(0.12f, 0.12f, 2.2f), new Vector3(0f, 0.68f, 2.6f), -0.05f)
            .Drum(1, 0.2f, 0.56f, new Vector3(0f, 0f, DiggerArm.Boom)).Mesh();

        private static Mesh StickParts() => new Kit()
            .Box(0, new Vector3(0.32f, 0.42f, DiggerArm.Stick + 0.5f), new Vector3(0f, 0.04f, DiggerArm.Stick * 0.5f - 0.2f))
            .Box(1, new Vector3(0.1f, 0.1f, 1.9f), new Vector3(0f, 0.32f, 1.5f))
            .Drum(1, 0.13f, 0.5f, new Vector3(0f, 0f, DiggerArm.Stick)).Mesh();

        private static Mesh Scoop()
        {
            var kit = new Kit()
                .Box(1, new Vector3(1.35f, 0.09f, 1.1f), new Vector3(0f, -1f, 0.1f))
                .Box(1, new Vector3(1.35f, 0.95f, 0.09f), new Vector3(0f, -0.55f, -0.45f), 0.2f)
                .Box(1, new Vector3(0.25f, 0.5f, 0.3f), new Vector3(0f, -0.2f, -0.3f));
            foreach (float side in new[] { -0.64f, 0.64f }) kit.Box(1, new Vector3(0.09f, 0.85f, 1.05f), new Vector3(side, -0.62f, 0.08f));
            foreach (float tooth in new[] { -0.45f, 0f, 0.45f }) kit.Box(1, new Vector3(0.12f, 0.07f, 0.3f), new Vector3(tooth, -1f, 0.75f));
            return kit.Mesh();
        }

        private static Mesh Hook() => new Kit()
            .Box(1, new Vector3(0.06f, 0.8f, 0.06f), new Vector3(-0.3f, -0.4f, 0f), 0f, -0.35f)
            .Box(1, new Vector3(0.06f, 0.8f, 0.06f), new Vector3(0.3f, -0.4f, 0f), 0f, 0.35f)
            .Box(0, new Vector3(1.4f, 0.1f, 1.1f), new Vector3(0f, -1.62f, 0f)).Mesh();

        /// <summary>A lumpy heap with a radius and height of one metre, open underneath.</summary>
        private static Mesh ConeMesh()
        {
            const int around = 18, rings = 4;
            var points = new List<Vector3> { new Vector3(0f, 0.92f, 0f) };
            var triangles = new List<int>();
            for (int ring = 1; ring <= rings; ring++)
            for (int i = 0; i < around; i++)
            {
                float angle = i * Mathf.PI * 2f / around, share = ring / (float)rings, y = 1f - share;
                float radius = share * (1f + 0.1f * Mathf.Sin(angle * 3f) + 0.06f * Mathf.Sin(angle * 7f + y * 9f));
                points.Add(new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius));
                int next = (i + 1) % around, at = 1 + (ring - 1) * around, inner = at - around;
                if (ring == 1) triangles.AddRange(new[] { 0, at + next, at + i });
                else triangles.AddRange(new[] { inner + i, at + next, at + i, inner + i, inner + next, at + next });
            }
            var mesh = new Mesh();
            mesh.SetVertices(points);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
