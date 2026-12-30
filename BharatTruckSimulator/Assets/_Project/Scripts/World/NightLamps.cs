using System.Collections.Generic;
using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Street lamps, the lamps of other vehicles and the light they throw on the road. Two draw calls, no real lights.</summary>
    public sealed class NightLamps : MonoBehaviour
    {
        private const int Most = 256;
        private const float Reach = 420f;

        [SerializeField] private OpenWorld world;
        [SerializeField] private WorldTraffic traffic;
        [SerializeField] private Transform eye;
        [SerializeField] private Material material;

        private static readonly Color Bulb = new Color(1f, 0.87f, 0.64f), Head = new Color(1f, 0.97f, 0.88f), Tail = new Color(0.74f, 0.19f, 0.15f), Brake = new Color(1f, 0.28f, 0.19f);
        private readonly ParticleSystem.Particle[] spots = new ParticleSystem.Particle[Most], pools = new ParticleSystem.Particle[Most];
        private ParticleSystem glow, ground;
        private List<StreetLamps.Lamp> street;
        private bool shown;

        /// <summary>Lamps drawn at the moment.</summary>
        public int Count { get; private set; }

        public void Configure(OpenWorld openWorld, WorldTraffic vehicles, Transform cameraEye, Material look)
        {
            world = openWorld;
            traffic = vehicles;
            eye = cameraEye;
            material = look;
        }

        private void Awake()
        {
            glow = Create("Bulbs", ParticleSystemRenderMode.Billboard);
            ground = Create("Pools", ParticleSystemRenderMode.HorizontalBillboard);
        }

        private void Start() => street = StreetLamps.Of(world.Map);

        private ParticleSystem Create(string label, ParticleSystemRenderMode mode)
        {
            var child = new GameObject(label);
            child.SetActive(false); // the system must not start before it is set up
            child.transform.SetParent(transform, false);
            var system = child.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Most;
            main.startSpeed = 0f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            var view = child.GetComponent<ParticleSystemRenderer>();
            view.sharedMaterial = material;
            view.renderMode = mode;
            view.maxParticleSize = 2f;
            view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.receiveShadows = false;
            child.SetActive(true);
            return system;
        }

        public void Show(in AirLook look)
        {
            Count = 0;
            int pooled = 0;
            if (street != null && look.Lamps > 0.01f && world.Contains(eye.position))
            {
                float haze = Mathf.Max(45f, look.FogEnd * 0.8f), power = look.Lamps;
                Vector3 at = eye.position;
                foreach (StreetLamps.Lamp lamp in street)
                {
                    Vector3 bulb = world.ToWorld(lamp.Bulb);
                    if ((bulb - at).sqrMagnitude > Reach * Reach) continue;
                    Spot(bulb, 2.6f, Bulb, 1f);
                    Pool(world.ToWorld(lamp.Ground), 18f, 0.42f);
                }
                foreach (TrafficFlow.Vehicle v in traffic.Vehicles)
                {
                    if (!v.OnRoad) continue;
                    Vector3 middle = world.ToWorld(v.Position) + Vector3.up * 0.85f, forward = new Vector3(v.Forward.X, v.Forward.Y, v.Forward.Z), side = Vector3.Cross(Vector3.up, forward).normalized;
                    float ahead = v.HalfLength * 0.98f, apart = v.Kind == VehicleKind.Bike ? 0f : v.Kind == VehicleKind.Auto ? 0.45f : v.HalfLength > 3f ? 0.9f : 0.62f;
                    for (int i = -1; i <= 1; i += 2)
                    {
                        Spot(middle + forward * ahead + side * (apart * i), 1.5f, Head, 1f);
                        Spot(middle - forward * ahead + side * (apart * i), 0.8f, v.Speed < 1f ? Brake : Tail, 1f);
                    }
                    Pool(world.ToWorld(v.Position) + forward * (ahead + 5f), 8f, 0.36f);
                }

                void Spot(Vector3 position, float size, Color colour, float strength)
                {
                    if (Count < Most) spots[Count++] = Lamp(position, size, colour, strength);
                }

                void Pool(Vector3 position, float size, float strength)
                {
                    if (pooled < Most) pools[pooled++] = Lamp(position + Vector3.up * 0.16f, size, Bulb, strength);
                }

                ParticleSystem.Particle Lamp(Vector3 position, float size, Color colour, float strength)
                {
                    colour.a = strength * power * Mathf.Exp(-Vector3.Distance(position, at) / haze);
                    return new ParticleSystem.Particle { position = position, startSize = size, startColor = colour, startLifetime = 1000f, remainingLifetime = 1000f };
                }
            }
            if (Count == 0 && !shown) return;
            shown = Count > 0;
            glow.SetParticles(spots, Count);
            ground.SetParticles(pools, pooled);
        }
    }
}
