using System.Collections.Generic;
using BharatTruck.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace BharatTruck.Vehicle
{
    /// <summary>
    /// The cargo seen in the body: a heap for sand, soil and gravel, stacked pieces for bricks, bags and rocks.
    /// One draw call either way. Its origin is the middle of the cargo floor.
    /// </summary>
    public sealed class CargoPile : MonoBehaviour
    {
        /// <summary>The heap's mean height is 1 / 1.37 of its highest point.</summary>
        private const float HeapPeak = 1.37f;
        private static readonly int BaseColour = Shader.PropertyToID("_BaseColor");

        [SerializeField] private CargoBay bay;
        [SerializeField] private Mesh heapMesh;
        [SerializeField] private Material material;

        private readonly Dictionary<CargoKind, Mesh> stacks = new Dictionary<CargoKind, Mesh>();
        private Transform view;
        private MeshFilter filter;
        private MeshRenderer viewRenderer;
        private Material own;
        private CargoKind? shownKind;

        public void Configure(CargoBay cargoBay, Mesh heap, Material look)
        {
            bay = cargoBay;
            heapMesh = heap;
            material = look;
        }

        private static bool Piece(CargoKind kind, out Vector3 size, out float untidy)
        {
            untidy = kind == CargoKind.Rocks ? 1f : 0.06f;
            size = kind switch
            {
                CargoKind.Bricks => new Vector3(0.53f, 0.29f, 0.65f),
                CargoKind.Cement => new Vector3(0.92f, 0.28f, 0.64f),
                CargoKind.Rocks => new Vector3(0.58f, 0.46f, 0.6f),
                _ => Vector3.zero
            };
            return size.x > 0f;
        }

        public void Show(CargoLoad load)
        {
            if (view == null) Begin();
            bool any = load.Kg > 20f;
            viewRenderer.enabled = any;
            if (!any) return;

            bool stacked = Piece(load.Kind, out Vector3 size, out float untidy);
            if (shownKind != load.Kind)
            {
                shownKind = load.Kind;
                own.SetColor(BaseColour, ColourOf(load.Material));
                if (!stacked) filter.sharedMesh = heapMesh;
                else
                {
                    if (!stacks.TryGetValue(load.Kind, out Mesh mesh)) stacks[load.Kind] = mesh = Stack(size, untidy);
                    filter.sharedMesh = mesh;
                }
            }
            float forward = Mathf.Clamp(load.OffsetZ, -bay.halfLength * 0.45f, bay.halfLength * 0.45f);
            if (stacked)
            {
                int pieces = Mathf.Min(filter.sharedMesh.vertexCount / 24, Mathf.CeilToInt(load.Volume / (size.x * size.y * size.z)));
                filter.sharedMesh.SetSubMesh(0, new SubMeshDescriptor(0, pieces * 36), MeshUpdateFlags.DontRecalculateBounds);
                // Stacks fill from the front; when the load sits at the back, from the rear.
                view.localRotation = Quaternion.Euler(0f, forward < 0f ? 180f : 0f, 0f);
                view.localScale = Vector3.one;
                view.localPosition = Vector3.zero;
                return;
            }
            view.localScale = new Vector3(bay.halfWidth, Mathf.Max(0.08f, load.Height * HeapPeak), bay.halfLength - Mathf.Abs(forward) * 0.8f);
            view.localPosition = new Vector3(0f, 0f, forward * 0.4f);
            view.localRotation = Quaternion.Euler(0f, 0f, -load.OffsetX * 20f); // higher on the heavy side
        }

        public static Color ColourOf(CargoMaterial cargo) =>
            new Color32((byte)(cargo.Colour >> 16), (byte)(cargo.Colour >> 8), (byte)cargo.Colour, 255);

        private void Begin()
        {
            var item = new GameObject("CargoView", typeof(MeshFilter), typeof(MeshRenderer));
            view = item.transform;
            view.SetParent(transform, false);
            item.layer = gameObject.layer;
            filter = item.GetComponent<MeshFilter>();
            viewRenderer = item.GetComponent<MeshRenderer>();
            own = new Material(material);
            viewRenderer.sharedMaterial = own;
        }

        private void OnDestroy()
        {
            foreach (Mesh mesh in stacks.Values) Destroy(mesh);
            if (own != null) Destroy(own);
        }

        /// <summary>Every piece the body can hold, layer on layer; Show draws only the first ones.</summary>
        private Mesh Stack(Vector3 size, float untidy)
        {
            int columns = Mathf.Max(1, (int)(2f * bay.halfWidth / size.x)), rows = Mathf.Max(1, (int)(2f * bay.halfLength / size.z));
            int layers = Mathf.CeilToInt(bay.wallHeight * 1.3f / size.y);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            var random = new System.Random(7);
            float Any() => (float)random.NextDouble() - 0.5f;
            Vector3[] faces = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            for (int layer = 0; layer < layers; layer++)
            for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                var at = new Vector3((column - (columns - 1) * 0.5f) * size.x, (layer + 0.5f) * size.y, ((rows - 1) * 0.5f - row) * size.z);
                Quaternion turn = Quaternion.Euler(Any() * 50f * untidy, Any() * 90f * untidy, Any() * 50f * untidy);
                Vector3 half = size * (0.47f * (1f + Any() * 0.4f * untidy));
                foreach (Vector3 face in faces)
                {
                    Vector3 across = face.y != 0f ? Vector3.right : Vector3.up, along = Vector3.Cross(face, across);
                    int first = vertices.Count;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        Vector3 p = face + across * (corner % 2 * 2 - 1) + along * (corner / 2 * 2 - 1);
                        vertices.Add(at + turn * Vector3.Scale(p, half));
                        normals.Add(turn * face);
                    }
                    triangles.AddRange(new[] { first, first + 1, first + 2, first + 2, first + 1, first + 3 });
                }
            }
            var mesh = new Mesh { name = "CargoStack", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.MarkDynamic();
            return mesh;
        }
    }
}
