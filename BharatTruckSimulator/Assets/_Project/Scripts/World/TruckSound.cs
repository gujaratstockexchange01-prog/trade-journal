using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>
    /// Plays the truck, the road and the weather. The sound is worked out in Core (<see cref="TruckSynth"/>) and filled into the audio source here;
    /// there are no sound files.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class TruckSound : MonoBehaviour
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private CameraSwitcher cameras;
        [SerializeField] private SkyDirector sky;
        [SerializeField] private HaulDirector haul;
        [SerializeField] private OffroadArea offroad;

        private readonly SoundWatcher watcher = new SoundWatcher();
        private System.Action<Shot, float> play;
        private volatile TruckSynth synth;
        private TruckController truck;
        private float[] springs = new float[0];
        private bool honking;

        /// <summary>What sounds now, for the tests.</summary>
        public SoundMix Mix { get; private set; }
        /// <summary>Loudest sample since it was last asked for.</summary>
        public float Peak
        {
            get
            {
                float value = peak;
                peak = 0f;
                return value;
            }
        }

        private volatile float peak;

        public void Configure(PlayerSpawner player, CameraSwitcher switcher, SkyDirector director, HaulDirector jobs, OffroadArea area)
        {
            spawner = player;
            cameras = switcher;
            sky = director;
            haul = jobs;
            offroad = area;
        }

        private void Awake()
        {
            play = (shot, strength) => synth.Play(shot, strength);
            Restart(false);
        }

        private void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += Restart;
            spawner.GearRefused += OnGearRefused;
            haul.CargoLanded += OnCargoLanded;
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= Restart;
            spawner.GearRefused -= OnGearRefused;
            haul.CargoLanded -= OnCargoLanded;
            Follow(null);
        }

        /// <summary>Also when headphones are plugged in: the sample rate can change and the source stops.</summary>
        private void Restart(bool deviceChanged)
        {
            synth = new TruckSynth(AudioSettings.outputSampleRate);
            watcher.Forget();
            GetComponent<AudioSource>().Play();
        }

        private void Follow(TruckController next)
        {
            if (truck != null) truck.Knocked -= OnKnocked;
            truck = next;
            if (truck != null) truck.Knocked += OnKnocked;
            watcher.Forget();
        }

        private void OnKnocked(float change, Collider other) => synth.Play(Shot.Crash, 0.3f + change * 0.12f);
        private void OnGearRefused() => synth.Play(Shot.Grind, 0.8f);
        private void OnCargoLanded() => synth.Play(Shot.Dump, 0.8f);

        public void Honk(bool on)
        {
            if (on == honking) return;
            honking = on;
            synth.Honk(on, LookSettings.Horn);
        }

        private void Update()
        {
            if (spawner.Truck != truck) Follow(spawner.Truck);
            bool awake = truck != null && truck.Wheels != null && !spawner.ControlsLocked;
            float volume = LookSettings.Volumes[LookSettings.Volume];
            if (awake)
            {
                SoundInput input = Listen();
                watcher.Step(input, Time.deltaTime, play);
                input.Boost = watcher.Boost;
                Mix = SoundMix.Of(input);
            }
            else watcher.Forget();
            synth.Set(Mix, volume, awake);
        }

        private SoundInput Listen()
        {
            WheelState[] wheels = truck.Wheels;
            HeavyTruckSpec spec = truck.Spec;
            if (springs.Length != wheels.Length) springs = new float[wheels.Length];
            int heard = -1;
            float slip = 0f, speed = truck.ForwardSpeed;
            bool puddle = false;
            for (int i = 0; i < wheels.Length; i++)
            {
                WheelState w = wheels[i];
                springs[i] = w.Compression;
                if (!w.Grounded) continue;
                if (heard < 0 || w.Drives && !wheels[heard].Drives) heard = i;
                slip = Mathf.Max(slip, Mathf.Abs(w.SlipRatio), Mathf.Abs(speed) > 3f ? Mathf.Abs(Mathf.Sin(w.SlipAngle)) : 0f);
                puddle |= offroad.WaterDepth(new Vector3(w.ContactPoint.X, w.ContactPoint.Y, w.ContactPoint.Z)) > 0.02f;
            }
            int gear = truck.Gear;
            AirLook air = sky.Look;
            return new SoundInput
            {
                Rpm = truck.EngineRpm, Idle = spec.idleRpm, Max = spec.maxRpm, Torque = spec.peakTorqueNm, Running = truck.EngineRunning,
                Load = truck.IsShifting ? 0.05f : spawner.Throttle * Mathf.Clamp01((spec.maxRpm - truck.EngineRpm) / 120f),
                Gear = gear, Ratio = gear > 0 ? spec.forwardRatios[gear - 1] : 3f, Reverse = gear < 0, Speed = speed, Slip = slip, Brake = truck.Brake,
                Ground = heard < 0 ? (SurfaceType?)null : truck.SurfaceUnder(heard), Puddle = puddle, Wet = air.Wet, Rain = air.Rain, Night = air.Night,
                Cab = cameras.Mode == CameraMode.Cabin && !cameras.IsOrbiting, Tipping = spawner.Visuals.TipMoving, Springs = springs, Full = truck.Cargo.Kg / truck.Cargo.RatedKg, Boost = watcher.Boost
            };
        }

        // Runs on the audio thread.
        private void OnAudioFilterRead(float[] data, int channels)
        {
            TruckSynth source = synth;
            if (source == null) return;
            source.Render(data, channels);
            float most = peak;
            for (int i = 0; i < data.Length; i += channels) most = Mathf.Max(most, Mathf.Abs(data[i]));
            peak = most;
        }
    }
}
