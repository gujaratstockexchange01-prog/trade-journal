using System;
using System.Collections.Generic;
using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>
    /// Everything on the truck that moves or changes colour apart from the wheels: axles, steering wheel, dials,
    /// lamps, mirrors, tipping body and paint. It only reads the <see cref="TruckController"/>.
    /// </summary>
    [RequireComponent(typeof(TruckController))]
    public sealed class TruckVisuals : MonoBehaviour
    {
        [Serializable]
        public sealed class Rig
        {
            public Transform steeringWheel, speedNeedle, rpmNeedle, bed, gate, ram;
            [Tooltip("Left wheel, right wheel and axle beam, repeated for each axle.")]
            public Transform[] axles;
            public Renderer[] painted, mirrorGlass;
            public Camera[] mirrorCameras;
            public Light headlight;
            public Material head, tail, signal, reverse;
            public Color[] palette;
            public int mainColour, trimColour;
            [Tooltip("Ram ends as (height, forward): on the frame, and under the floor of the lowered bed.")]
            public Vector2 ramBottom, ramTop;
        }

        private const float DialSweep = 270f;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapScale = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Rig rig;

        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private TruckController truck;
        private Texture2D palette;
        private Material head, tail, signal, reverse;
        private RenderTexture[] mirrorImages = Array.Empty<RenderTexture>();
        private bool mirrorsOn;
        private readonly TipBody tipBody = new TipBody();
        private float posedTip = -1f;

        public bool LightsOn { get; private set; }
        public bool CanTip => rig.bed != null;
        /// <summary>0 = body down, 1 = fully raised.</summary>
        public float Tip => tipBody.Share;
        public bool TipRaising => tipBody.Raising;
        public bool TipMoving => tipBody.Raising ? Tip < 1f : Tip > 0f;
        /// <summary>Cargo ran out over the tail.</summary>
        public event Action<CargoAmount> Poured;
        /// <summary>The body has come down again.</summary>
        public event Action TipFinished;

        /// <summary>Used by the prefab builder.</summary>
        public void Configure(Rig parts) => rig = parts;

        private void Awake()
        {
            truck = GetComponent<TruckController>();
            // Own copies of the materials and palette, so paint and lamps never change the shared assets.
            palette = Own(new Texture2D(rig.palette.Length, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp });
            var copies = new Dictionary<Material, Material>();
            foreach (Renderer part in rig.painted)
            {
                Material[] materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (!copies.TryGetValue(materials[i], out Material copy))
                    {
                        copies[materials[i]] = copy = Own(new Material(materials[i]));
                        copy.SetTexture(BaseMap, palette);
                    }
                    materials[i] = copy;
                }
                part.sharedMaterials = materials;
            }
            head = copies[rig.head];
            tail = copies[rig.tail];
            signal = copies[rig.signal];
            reverse = copies[rig.reverse];
            Paint(null);
            SetLights(false);
            SetMirrors(false);
            PoseTip();
        }

        private void OnDestroy()
        {
            foreach (UnityEngine.Object item in owned)
            {
                if (item is RenderTexture image) image.Release();
                Destroy(item);
            }
        }

        /// <summary>Repaints the truck; null restores its original colour.</summary>
        public void Paint(Color? colour)
        {
            var colours = (Color[])rig.palette.Clone();
            if (colour.HasValue)
            {
                // Keep the trim visible when the new paint matches it.
                if (Similar(colour.Value, colours[rig.trimColour])) colours[rig.trimColour] = colours[rig.mainColour];
                colours[rig.mainColour] = colour.Value;
            }
            palette.SetPixels(colours);
            palette.Apply(false);
        }

        public void SetLights(bool on)
        {
            LightsOn = on;
            rig.headlight.enabled = on;
        }

        /// <summary>Strength of the beam. It is raised in the dark.</summary>
        public float HeadlightPower { set => rig.headlight.intensity = value; }

        /// <summary>Live door mirrors cost two small extra camera passes, so they run only in the cabin view.</summary>
        public void SetMirrors(bool on)
        {
            mirrorsOn = on;
            foreach (Camera view in rig.mirrorCameras) view.enabled = false;
            if (!on || mirrorImages.Length > 0) return;
            mirrorImages = new RenderTexture[rig.mirrorCameras.Length];
            for (int i = 0; i < mirrorImages.Length; i++)
            {
                mirrorImages[i] = Own(new RenderTexture(128, 256, 16));
                rig.mirrorCameras[i].targetTexture = mirrorImages[i];
                Material glass = Own(new Material(rig.mirrorGlass[i].sharedMaterial));
                glass.SetTexture(BaseMap, mirrorImages[i]);
                glass.SetColor("_BaseColor", Color.white);
                glass.SetVector(BaseMapScale, new Vector4(-1f, 1f, 1f, 0f)); // a mirror swaps left and right
                rig.mirrorGlass[i].sharedMaterial = glass;
            }
        }

        /// <summary>Raises or lowers the tipping body. Refused while moving or without a tipping body.</summary>
        public bool TryToggleTip()
        {
            if (!CanTip || (!tipBody.Raising && truck.SpeedKmh > 2f)) return false;
            tipBody.Toggle();
            return true;
        }

        private void LateUpdate()
        {
            for (int i = 0; i < rig.axles.Length; i += 3)
            {
                Vector3 left = rig.axles[i].localPosition, right = rig.axles[i + 1].localPosition;
                rig.axles[i + 2].localPosition = (left + right) * 0.5f;
                rig.axles[i + 2].localRotation = Quaternion.FromToRotation(Vector3.right, right - left);
            }
            rig.steeringWheel.localRotation = Quaternion.Euler(0f, 0f, -truck.SteerAngle * 7f);
            rig.speedNeedle.localRotation = Needle(truck.SpeedKmh / 100f);
            rig.rpmNeedle.localRotation = Needle(truck.EngineRpm / 3000f);

            bool backing = truck.Direction == DriveDirection.Reverse;
            head.SetColor(Emission, LightsOn ? new Color(2f, 1.8f, 1.3f) : Color.black);
            tail.SetColor(Emission, truck.IsBraking ? new Color(2f, 0.1f, 0.05f) : LightsOn ? new Color(0.4f, 0.02f, 0.02f) : Color.black);
            signal.SetColor(Emission, (backing || Tip > 0f) && Time.time % 0.8f < 0.4f ? new Color(2f, 0.9f, 0.05f) : Color.black);
            reverse.SetColor(Emission, backing ? Color.white : Color.black);

            if (mirrorsOn)
                for (int i = 0; i < rig.mirrorCameras.Length; i++) // one mirror per frame, in turn
                    rig.mirrorCameras[i].enabled = Time.frameCount % rig.mirrorCameras.Length == i;

            if (posedTip != Tip) PoseTip();
        }

        /// <summary>The cargo runs out in physics time, so the truck feels it leave.</summary>
        private void FixedUpdate()
        {
            if (Tip <= 0f && !tipBody.Raising) return;
            float kg = truck.Cargo.Kg;
            CargoAmount left = tipBody.Step(Time.fixedDeltaTime, truck.Cargo, Mathf.Asin(Mathf.Clamp(transform.forward.y, -1f, 1f)));
            truck.BodyRaised = Tip > 0f;
            if (kg > 0f) truck.CargoChanged();
            if (left.Kg > 0f) Poured?.Invoke(left);
            if (Tip <= 0f) TipFinished?.Invoke();
        }

        private void PoseTip()
        {
            if (!CanTip) return;
            posedTip = Tip;
            float angle = tipBody.Angle * Mathf.Rad2Deg;
            rig.bed.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            if (rig.gate != null) rig.gate.localRotation = Quaternion.Euler(angle + Mathf.Min(angle, 20f), 0f, 0f);
            var bottom = new Vector3(0f, rig.ramBottom.x, rig.ramBottom.y);
            Vector3 hinge = rig.bed.localPosition;
            Vector3 top = hinge + rig.bed.localRotation * (new Vector3(0f, rig.ramTop.x, rig.ramTop.y) - hinge);
            rig.ram.gameObject.SetActive(Tip > 0f);
            rig.ram.localPosition = (bottom + top) * 0.5f;
            rig.ram.localRotation = Quaternion.FromToRotation(Vector3.up, top - bottom);
            Vector3 size = rig.ram.localScale;
            rig.ram.localScale = new Vector3(size.x, Vector3.Distance(bottom, top) * 0.5f, size.z);
        }

        private static Quaternion Needle(float value) => Quaternion.Euler(0f, 0f, DialSweep * (0.5f - Mathf.Clamp01(value)));

        private static bool Similar(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.03f;

        private T Own<T>(T item) where T : UnityEngine.Object
        {
            owned.Add(item);
            return item;
        }
    }
}
