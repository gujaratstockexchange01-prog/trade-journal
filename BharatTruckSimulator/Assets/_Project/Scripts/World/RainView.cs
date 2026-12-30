using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Rain around the camera: one mesh of short lines, one draw call.</summary>
    public sealed class RainView : MonoBehaviour
    {
        public const int Most = 1500;

        [SerializeField] private Transform eye;
        [SerializeField] private Material material;

        private readonly Vector3[] ends = new Vector3[Most * 2];
        private readonly Color32[] colours = new Color32[Most * 2];
        private Vec3[] seeds;
        private Mesh mesh;
        private MeshRenderer view;
        private float clock;
        private int shownEnds;

        /// <summary>Drops in heavy rain, by graphics tier.</summary>
        public int Limit { get; set; } = 800;
        public int Drops { get; private set; }

        public void Configure(Transform cameraEye, Material look)
        {
            eye = cameraEye;
            material = look;
        }

        private void Awake()
        {
            seeds = new Vec3[Most];
            var lines = new int[Most * 2];
            for (int i = 0; i < Most; i++) seeds[i] = new Vec3(Random.value, Random.value, Random.value);
            for (int i = 0; i < lines.Length; i++) lines[i] = i;
            mesh = new Mesh { name = "Rain" };
            mesh.MarkDynamic();
            mesh.vertices = ends;
            mesh.uv = System.Array.ConvertAll(lines, _ => new Vector2(0.5f, 0.5f)); // the opaque middle of the round spot
            mesh.SetIndices(lines, MeshTopology.Lines, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 60f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = gameObject.AddComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
            view.enabled = false;
        }

        private void OnDestroy() => Destroy(mesh);

        /// <summary>velocity: of the truck, so the drops slant towards it. inCab: no drops inside.</summary>
        public void Show(in AirLook look, Vector3 velocity, bool inCab)
        {
            Drops = look.Rain > 0.02f ? Mathf.Min(Most, Mathf.RoundToInt(Limit * look.Rain)) : 0;
            view.enabled = Drops > 0;
            if (Drops == 0) return;
            clock = Mathf.Repeat(clock + Time.deltaTime, 600f);
            transform.SetPositionAndRotation(eye.position, Quaternion.identity);
            Vector3 p = eye.position;
            var at = new Vec3(p.x, p.y, p.z);
            Vec3 streak = RainField.Streak(new Vec3(velocity.x, 0f, velocity.z));
            float open = inCab ? 2.6f : 0.4f, light = 0.25f + 0.75f * look.Light;
            Color32 tint = new Color(0.62f * light, 0.68f * light, 0.75f * light).gamma;
            for (int i = 0; i < Drops; i++)
            {
                Vec3 a = RainField.Drop(seeds[i], clock, at), b = a + streak;
                ends[i * 2] = new Vector3(a.X, a.Y, a.Z);
                ends[i * 2 + 1] = new Vector3(b.X, b.Y, b.Z);
                float strength = RainField.Strength(a, open) * 127f;
                tint.a = (byte)strength;
                colours[i * 2] = tint;
                tint.a = (byte)(strength * 0.2f);
                colours[i * 2 + 1] = tint;
            }
            // Lines beyond the wanted number shrink to nothing and are fully see-through.
            for (int i = Drops * 2; i < shownEnds; i++) { ends[i] = Vector3.zero; colours[i] = default; }
            shownEnds = Drops * 2;
            mesh.SetVertices(ends);
            mesh.SetColors(colours);
        }
    }
}
