using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>
    /// Dust, mud, stones and water thrown up by the player's tyres, and the tracks they leave.
    /// Three draw calls in total; <see cref="Budget"/> lowers the amount on slower phones.
    /// </summary>
    public sealed class WheelEffects : MonoBehaviour
    {
        private const int Lanes = 4, Pieces = 200, FadePieces = 30;
        private const float PieceLength = 0.45f, Lift = 0.04f;

        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private OffroadArea offroad;
        [SerializeField] private Material dustMaterial, bitMaterial, trackMaterial;

        private struct Look { public float Dust, Bits; public Color DustColour, BitColour, Track; }

        private struct Lane { public bool Started, HasEdge; public Vector3 Last, Left, Right; public int Next; public float Travelled; }

        private readonly Lane[] lanes = new Lane[Lanes];
        private readonly Vector3[] vertices = new Vector3[Lanes * Pieces * 4];
        private readonly Vector2[] uvs = new Vector2[Lanes * Pieces * 4];
        private readonly Color32[] colours = new Color32[Lanes * Pieces * 4];
        private readonly byte[] strength = new byte[Lanes * Pieces];
        private float[] owed = new float[0];
        private ParticleSystem dust, bits;
        private Mesh tracks;
        private Transform trackObject;
        private TruckController owner;
        private bool tracksChanged;

        /// <summary>Share of the full particle count, 0 to 1. Set by the HUD from the graphics tier.</summary>
        public float Budget { get; set; } = 1f;
        /// <summary>Brightness of the day, 0 to 1: dust does not glow at night.</summary>
        public float Light { get; set; } = 1f;
        /// <summary>How wet the ground is, 0 to 1. Wet ground gives no dust, a wet road gives spray.</summary>
        public float Wet { get; set; }
        public int DustCount => dust.particleCount;
        public int BitCount => bits.particleCount;
        /// <summary>Track pieces laid since the scene started.</summary>
        public int TrackPieces { get; private set; }

        public void Configure(PlayerSpawner playerSpawner, OffroadArea area, Material dustLook, Material bitLook, Material trackLook)
        {
            spawner = playerSpawner;
            offroad = area;
            dustMaterial = dustLook;
            bitMaterial = bitLook;
            trackMaterial = trackLook;
        }

        private static Look LookOf(SurfaceType surface) => surface switch
        {
            SurfaceType.Sand => Make(1f, 0.5f, new Color(0.9f, 0.76f, 0.52f), new Color(0.86f, 0.69f, 0.42f), new Color(0.4f, 0.26f, 0.11f, 0.72f)),
            SurfaceType.Dirt => Make(0.75f, 0.25f, new Color(0.74f, 0.58f, 0.4f), new Color(0.52f, 0.36f, 0.22f), new Color(0.24f, 0.15f, 0.08f, 0.62f)),
            SurfaceType.Grass => Make(0.3f, 0.25f, new Color(0.7f, 0.6f, 0.42f), new Color(0.35f, 0.33f, 0.16f), new Color(0.2f, 0.17f, 0.08f, 0.45f)),
            SurfaceType.Gravel => Make(0.55f, 0.6f, new Color(0.74f, 0.71f, 0.66f), new Color(0.45f, 0.43f, 0.41f), new Color(0.3f, 0.28f, 0.25f, 0.4f)),
            SurfaceType.Rock => Make(0.25f, 0.3f, new Color(0.68f, 0.64f, 0.58f), new Color(0.4f, 0.37f, 0.34f), new Color(0.2f, 0.18f, 0.16f, 0.22f)),
            SurfaceType.Mud => Make(0f, 4.6f, Color.clear, new Color(0.2f, 0.125f, 0.07f), new Color(0.05f, 0.03f, 0.015f, 0.95f)),
            SurfaceType.Broken => Make(0.22f, 0.1f, new Color(0.7f, 0.62f, 0.52f), new Color(0.3f, 0.28f, 0.26f), new Color(0.04f, 0.04f, 0.04f, 0f)),
            _ => Make(0f, 0f, Color.clear, Color.clear, new Color(0.03f, 0.03f, 0.03f, 0f))
        };

        private static Look Make(float dust, float bits, Color dustColour, Color bitColour, Color track) =>
            new Look { Dust = dust, Bits = bits, DustColour = dustColour, BitColour = bitColour, Track = track };

        private void Awake()
        {
            dust = CreateParticles("Dust", dustMaterial, 200, 0f, 3.5f, 0.6f);
            bits = CreateParticles("Bits", bitMaterial, 160, 1f, 1f, 0.95f);

            trackObject = new GameObject("TyreTracks", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            trackObject.SetParent(transform, false);
            tracks = new Mesh { name = "TyreTracks" };
            tracks.MarkDynamic();
            var triangles = new int[Lanes * Pieces * 6];
            for (int i = 0, t = 0; i < Lanes * Pieces; i++)
            {
                int v = i * 4;
                triangles[t++] = v; triangles[t++] = v + 2; triangles[t++] = v + 1;
                triangles[t++] = v + 1; triangles[t++] = v + 2; triangles[t++] = v + 3;
            }
            tracks.vertices = vertices;
            tracks.triangles = triangles;
            trackObject.GetComponent<MeshFilter>().sharedMesh = tracks;
            var view = trackObject.GetComponent<MeshRenderer>();
            view.sharedMaterial = trackMaterial;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private ParticleSystem CreateParticles(string label, Material material, int most, float gravity, float growth, float alpha)
        {
            var child = new GameObject(label);
            child.SetActive(false); // the system must not start before it is set up
            child.transform.SetParent(transform, false);
            var system = child.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true;
            main.maxParticles = most;
            main.startSpeed = 0f;
            main.gravityModifier = gravity;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false; // particles come from Emit only
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, growth > 1f
                ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.12f), new GradientAlphaKey(0f, 1f) }
                : new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(alpha, 1f) });
            fade.color = gradient;
            if (growth > 1f)
            {
                ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(growth, AnimationCurve.Linear(0f, 1f / growth, 1f, 1f));
                ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.limit = 0.6f;
                drag.dampen = 0.08f;
            }
            var view = child.GetComponent<ParticleSystemRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
            child.SetActive(true);
            return system;
        }

        /// <summary>Throws bits of cargo; they share the tyres' particle system and draw call.</summary>
        public void Spill(Vector3 position, Vector3 velocity, Color colour, float size, float seconds)
        {
            if (Random.value > Budget + 0.3f) return;
            bits.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startColor = Lit(colour * (0.8f + Random.value * 0.35f) + Color.black),
                startSize = size, startLifetime = seconds
            }, 1);
        }

        /// <summary>Particles are drawn without lighting, so the time of day is put into their colour.</summary>
        private Color Lit(Color colour) => new Color(colour.r * Light, colour.g * Light, colour.b * Light, colour.a);

        private void OnDestroy() => Destroy(tracks);

        private void LateUpdate()
        {
            TruckController truck = spawner.Truck;
            if (truck == null || truck.Wheels == null) return;
            WheelState[] wheels = truck.Wheels;
            if (truck != owner)
            {
                owner = truck;
                owed = new float[wheels.Length];
                for (int i = 0; i < Lanes; i++) lanes[i].Started = false;
            }

            float speed = Mathf.Abs(truck.ForwardSpeed);
            for (int i = 0; i < wheels.Length; i++)
            {
                // Tracks come from the front axle and the last axle.
                int lane = i < 2 ? i : i >= wheels.Length - 2 ? i - wheels.Length + Lanes : -1;
                WheelState wheel = wheels[i];
                if (!wheel.Grounded)
                {
                    if (lane >= 0) lanes[lane].Started = false;
                    continue;
                }
                Look look = LookOf(truck.SurfaceUnder(i));
                Vector3 top = ToUnity(wheel.ContactPoint) + truck.transform.up * wheel.Sinkage;
                float water = offroad.WaterDepth(top);
                Throw(truck, wheel, i, look, top, water > 0.02f, speed);
                if (lane < 0) continue;
                float slide = Mathf.Max(Mathf.Abs(wheel.SlipRatio), Mathf.Abs(Mathf.Sin(wheel.SlipAngle))) * speed;
                Color track = look.Track;
                if (track.a <= 0f) track.a = Mathf.Clamp((slide - 1.2f) * 0.3f, 0f, 0.6f); // rubber on hard road, only when sliding
                if (water > 0.06f) track.a = 0f;
                Lay(ref lanes[lane], lane, top, ToUnity(wheel.Normal), wheel.Drives ? 0.32f : 0.16f, track);
            }

            if (!tracksChanged) return;
            tracksChanged = false;
            tracks.vertices = vertices;
            tracks.uv = uvs;
            tracks.colors32 = colours;
            tracks.bounds = new Bounds(truck.transform.position, new Vector3(800f, 200f, 800f));
        }

        private void Throw(TruckController truck, WheelState wheel, int index, in Look look, Vector3 ground, bool wet, float speed)
        {
            float rim = Mathf.Abs(wheel.Spin) * truck.WheelRadius, skid = Mathf.Max(0f, Mathf.Abs(rim - speed) - 0.5f);
            float activity = Mathf.Min(1.6f, (speed > 0.6f ? speed / 11f : 0f) + skid * 0.3f);
            float bitRate = look.Bits * 9f, dustRate = look.Dust * 11f * (1f - Wet);
            SurfaceType surface = truck.SurfaceUnder(index);
            float sprayRate = surface == SurfaceType.Asphalt || surface == SurfaceType.Broken ? 26f * Wet : 0f;
            owed[index] += Time.deltaTime * activity * Budget * (wet ? 62f : bitRate + dustRate + sprayRate) * (wheel.Drives ? 1f : 0.55f);
            Vector3 back = truck.transform.forward * -Mathf.Sign(wheel.Spin), side = truck.transform.right * Mathf.Sign(wheel.X);
            for (int n = 0; owed[index] >= 1f && n < 4; n++)
            {
                owed[index] -= 1f;
                float away = Mathf.Min(5f, 0.6f + rim * 0.33f) * Random.value, out01 = Random.value - 0.3f, up = 0.5f + Random.value;
                var emit = new ParticleSystem.EmitParams
                {
                    position = ground + back * 0.3f + side * ((Random.value - 0.5f) * (wheel.Drives ? 0.6f : 0.3f)) + Vector3.up * 0.1f
                };
                if (wet || Random.value * (bitRate + dustRate + sprayRate) < sprayRate)
                {
                    emit.velocity = back * (away * 0.7f) + side * (out01 * (1.5f + speed * 0.3f)) + Vector3.up * (up * (1.2f + speed * 0.28f));
                    emit.startColor = Lit(!wet ? new Color(0.62f, 0.67f, 0.7f, 0.6f) : Random.value < 0.5f ? new Color(0.42f, 0.33f, 0.24f) : new Color(0.3f, 0.21f, 0.13f));
                    emit.startSize = 0.12f + Random.value * 0.24f;
                    emit.startLifetime = 0.9f;
                    bits.Emit(emit, 1);
                }
                else if (Random.value * (bitRate + dustRate) < bitRate)
                {
                    bool mud = look.Bits > 2f;
                    emit.velocity = back * away + side * (out01 * (0.8f + speed * 0.06f)) + Vector3.up * (up * (1f + rim * 0.2f));
                    emit.startColor = Lit(look.BitColour * (0.8f + Random.value * 0.4f) + Color.black); // keeps alpha at 1
                    emit.startSize = (mud ? 0.07f : 0.035f) + Random.value * (mud ? 0.17f : 0.05f);
                    emit.startLifetime = 1.1f;
                    bits.Emit(emit, 1);
                }
                else
                {
                    emit.velocity = back * (away * 0.35f) + side * (out01 * 0.7f) + Vector3.up * (up * 0.5f);
                    emit.startColor = Lit(look.DustColour);
                    emit.startSize = 0.6f + activity * 0.6f;
                    emit.startLifetime = 1.3f + Random.value;
                    dust.Emit(emit, 1);
                }
            }
        }

        /// <summary>Adds a piece to one wheel's track once it has rolled far enough.</summary>
        private void Lay(ref Lane lane, int index, Vector3 ground, Vector3 normal, float halfWidth, Color colour)
        {
            Vector3 step = ground - lane.Last;
            step.y = 0f;
            float length = step.magnitude;
            if (colour.a <= 0.01f || lane.Started && length > 3f)
            {
                lane.Started = false;
                return;
            }
            if (!lane.Started)
            {
                lane.Started = true;
                lane.HasEdge = false;
                lane.Last = ground;
                return;
            }
            if (length < PieceLength) return;

            Vector3 across = Vector3.Cross(normal, step / length).normalized * halfWidth, lifted = ground + normal * Lift;
            Vector3 left = lifted - across, right = lifted + across;
            float before = lane.Travelled;
            lane.Travelled += length;
            if (lane.HasEdge)
            {
                int piece = index * Pieces + lane.Next, v = piece * 4;
                vertices[v] = lane.Left; vertices[v + 1] = lane.Right; vertices[v + 2] = left; vertices[v + 3] = right;
                uvs[v] = new Vector2(0f, before); uvs[v + 1] = new Vector2(1f, before);
                uvs[v + 2] = new Vector2(0f, lane.Travelled); uvs[v + 3] = new Vector2(1f, lane.Travelled);
                Color32 tint = colour;
                strength[piece] = tint.a;
                for (int k = 0; k < 4; k++) colours[v + k] = tint;
                // The oldest pieces, just ahead in the ring, fade out before they are reused.
                for (int k = 1; k <= FadePieces; k++)
                {
                    int old = index * Pieces + (lane.Next + k) % Pieces;
                    var alpha = (byte)(strength[old] * (k - 1) / FadePieces);
                    for (int c = 0; c < 4; c++) colours[old * 4 + c].a = alpha;
                }
                lane.Next = (lane.Next + 1) % Pieces;
                TrackPieces++;
                tracksChanged = true;
            }
            lane.Left = left;
            lane.Right = right;
            lane.HasEdge = true;
            lane.Last = ground;
        }

        private static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
