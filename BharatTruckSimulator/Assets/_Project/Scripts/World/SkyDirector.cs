using System.Collections.Generic;
using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;
using UnityEngine.Rendering;

namespace BharatTruck.World
{
    /// <summary>
    /// Shows the time of day and the weather: sun and moon, sky, haze, reflections, wet surfaces, lit windows, rain and the headlights.
    /// The figures come from Core (<see cref="Atmosphere"/>). Nothing here touches physics.
    /// </summary>
    public sealed class SkyDirector : MonoBehaviour
    {
        private const float HeadlightDay = 8f, HeadlightNight = 260f;

        /// <summary>A surface that gets darker and shinier in the rain.</summary>
        [System.Serializable]
        public struct WetSurface
        {
            public Material material;
            [Range(0f, 1f)] public float darker, shine;
        }

        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private CameraSwitcher cameras;
        [SerializeField] private WheelEffects effects;
        [SerializeField] private Light sun;
        [SerializeField] private Material sky, painted;
        [SerializeField] private ReflectionProbe probe;
        [SerializeField] private RainView rain;
        [SerializeField] private NightLamps lamps;
        [SerializeField] private WetSurface[] surfaces;
        [SerializeField] private TerrainLayer[] layers;

        private static readonly int BaseColour = Shader.PropertyToID("_BaseColor"), Smoothness = Shader.PropertyToID("_Smoothness"), Emission = Shader.PropertyToID("_EmissionColor"),
            Top = Shader.PropertyToID("_Top"), Edge = Shader.PropertyToID("_Edge"), Glow = Shader.PropertyToID("_Glow"), Ground = Shader.PropertyToID("_Ground"),
            Direction = Shader.PropertyToID("_Direction"), AirFigures = Shader.PropertyToID("_Air"), Drift = Shader.PropertyToID("_Drift");

        private readonly List<System.Action> undo = new List<System.Action>();
        private Color[] dryColours;
        private float[] dryShine;
        private float shownWet = -1f, shownNight = -1f, probeAge = float.MaxValue, drift;
        private Vector4 probeSky;
        private TruckVisuals lit;
        private bool dark, switchedOn;

        public Atmosphere Air { get; private set; }
        public AirLook Look { get; private set; }
        /// <summary>Seconds between new reflections of the sky, by graphics tier.</summary>
        public float ReflectionPause { get; set; } = 14f;
        public RainView Rain => rain;
        public int ReflectionsMade { get; private set; }

        public void Configure(PlayerSpawner player, CameraSwitcher switcher, WheelEffects wheels, Light sunLight, Material skyLook, Material paintedWorld, ReflectionProbe reflections, RainView drops,
            NightLamps nightLamps, WetSurface[] wetSurfaces, TerrainLayer[] terrain)
        {
            spawner = player;
            cameras = switcher;
            effects = wheels;
            sun = sunLight;
            sky = skyLook;
            painted = paintedWorld;
            probe = reflections;
            rain = drops;
            lamps = nightLamps;
            surfaces = wetSurfaces;
            layers = terrain;
        }

        private void Awake()
        {
            Air = new Atmosphere { Hour = LookSettings.Hour };
            Air.Snap(LookSettings.Time, LookSettings.Weather);
            dryColours = System.Array.ConvertAll(surfaces, s => s.material.GetColor(BaseColour));
            dryShine = System.Array.ConvertAll(surfaces, s => s.material.GetFloat(Smoothness));
            // Materials are shared files: in the editor they must be as before when play ends.
            for (int i = 0; i < surfaces.Length; i++)
            {
                int n = i;
                undo.Add(() => { surfaces[n].material.SetColor(BaseColour, dryColours[n]); surfaces[n].material.SetFloat(Smoothness, dryShine[n]); });
            }
            foreach (TerrainLayer layer in layers)
            {
                float shine = layer.smoothness;
                Vector4 colour = layer.diffuseRemapMax;
                undo.Add(() => { layer.smoothness = shine; layer.diffuseRemapMax = colour; });
            }
            Color glow = painted.GetColor(Emission);
            undo.Add(() => painted.SetColor(Emission, glow));
        }

        private void OnDestroy()
        {
            foreach (System.Action step in undo) step();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && Air != null) LookSettings.Hour = Air.Hour;
        }

        private void OnDisable() => LookSettings.Hour = Air.Hour;

        /// <summary>Shows a choice from the settings at once.</summary>
        public void Snap() => Air.Snap(LookSettings.Time, LookSettings.Weather);

        // After the camera has moved.
        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!spawner.ControlsLocked) Air.Step(dt, LookSettings.Time, LookSettings.Weather);
            AirLook look = Look = AirLook.Of(Air);
            drift = Mathf.Repeat(drift + dt * 0.006f, 1000f);
            // Darkness is lifted a little, because there is no tone mapping on the slower tiers.
            float lift = Mathf.Lerp(1.6f, 1f, look.Light) / Mathf.PI;

            sun.transform.rotation = Quaternion.LookRotation(-ToUnity(look.Direction));
            sun.color = Colour(look.SunColour);
            sun.intensity = look.SunPower * lift;
            Color above = Colour(look.SkyLight * (look.Ambient * lift)), below = Colour(look.GroundLight * (look.Ambient * lift));
            RenderSettings.ambientSkyColor = above;
            RenderSettings.ambientGroundColor = below;
            RenderSettings.ambientEquatorColor = Color.Lerp(above, below, 0.5f);
            RenderSettings.fogColor = Colour(look.Edge);
            RenderSettings.fogStartDistance = look.FogStart;
            RenderSettings.fogEndDistance = look.FogEnd;

            sky.SetVector(Top, ToUnity(look.Top));
            sky.SetVector(Edge, ToUnity(look.Edge));
            sky.SetVector(Glow, ToUnity(look.SunColour * (look.Day ? look.Light : 0.12f)));
            sky.SetVector(Ground, ToUnity(look.GroundLight * ((look.Light * 0.9f + 0.02f) * (1f - 0.4f * look.Wet))));
            sky.SetVector(Direction, ToUnity(look.Direction));
            sky.SetVector(AirFigures, new Vector4(look.Clouds, look.Light, look.Stars, look.Day ? 0f : 1f));
            sky.SetFloat(Drift, drift);

            Reflect(look, dt);
            Wet(look.Wet);
            if (Mathf.Abs(look.Night - shownNight) > 0.01f)
            {
                shownNight = look.Night;
                painted.SetColor(Emission, new Color(1f, 0.77f, 0.48f) * Mathf.Max(0.02f, shownNight * 0.9f));
            }
            effects.Light = Mathf.Lerp(0.1f, 1f, look.Light) * (1f - 0.25f * look.Clouds);
            effects.Wet = look.Wet;

            TruckController truck = spawner.Truck;
            Vector3 speed = truck != null ? truck.transform.forward * truck.ForwardSpeed : Vector3.zero;
            rain.Show(look, speed, cameras.Mode == CameraMode.Cabin && !cameras.IsOrbiting);
            lamps.Show(look);
            Headlights(look.Lamps);
        }

        /// <summary>Takes a new picture of the sky for shiny surfaces when it has changed.</summary>
        private void Reflect(in AirLook look, float dt)
        {
            probeAge += dt;
            var now = new Vector4(look.Top.Z, look.Edge.X, look.Clouds, look.Direction.X * 0.5f);
            if (spawner.Truck != null) probe.transform.position = spawner.Truck.transform.position + Vector3.up * 2f;
            if (ReflectionsMade > 0 && (probeAge < ReflectionPause || (now - probeSky).sqrMagnitude < 0.0016f)) return;
            probeAge = 0f;
            probeSky = now;
            ReflectionsMade++;
            probe.RenderProbe();
        }

        private void Wet(float wet)
        {
            if (Mathf.Abs(wet - shownWet) < 0.01f) return;
            shownWet = wet;
            for (int i = 0; i < surfaces.Length; i++)
            {
                Color colour = dryColours[i] * (1f - surfaces[i].darker * wet);
                colour.a = dryColours[i].a;
                surfaces[i].material.SetColor(BaseColour, colour);
                surfaces[i].material.SetFloat(Smoothness, Mathf.Lerp(dryShine[i], surfaces[i].shine, wet));
            }
            float tone = 1f - 0.3f * wet;
            foreach (TerrainLayer layer in layers)
            {
                layer.smoothness = 0.55f * wet;
                layer.diffuseRemapMax = new Vector4(tone, tone, tone, 1f);
            }
        }

        /// <summary>On by themselves when it gets dark, off again by day unless the driver switched them on.</summary>
        private void Headlights(float darkness)
        {
            TruckVisuals visuals = spawner.Visuals;
            if (visuals == null) return;
            if (visuals != lit)
            {
                lit = visuals;
                dark = switchedOn = false;
            }
            if (darkness > 0.55f && !dark)
            {
                dark = true;
                switchedOn = !visuals.LightsOn;
                visuals.SetLights(true);
            }
            else if (darkness < 0.3f && dark)
            {
                dark = false;
                if (switchedOn) visuals.SetLights(false);
            }
            visuals.HeadlightPower = Mathf.Lerp(HeadlightDay, HeadlightNight, darkness);
        }

        /// <summary>Lights and materials take gamma colours; the figures are linear.</summary>
        private static Color Colour(Vec3 linear) => new Color(linear.X, linear.Y, linear.Z).gamma;
        private static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
