using System.Collections.Generic;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>
    /// Runs haulage jobs between the yards of the valley and the open world: the digger fills the truck, the player drives, the cargo is unloaded in the
    /// marked zone and the site pays. The rules are in Core (<see cref="HaulJob"/>, <see cref="CargoLoad"/>).
    /// </summary>
    public sealed class HaulDirector : MonoBehaviour
    {
        private const int Heaps = 6;
        private const float LookInterval = 0.2f, HeapSlope = 0.62f;

        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private VehicleInputHub input;
        [SerializeField] private OffroadArea offroad;
        [SerializeField] private OpenWorld world;
        [SerializeField] private WheelEffects effects;
        [Tooltip("In the order of the yards in the map.")]
        [SerializeField] private Excavator[] excavators;
        [SerializeField] private LineRenderer zone, beacon;
        [SerializeField] private Mesh heapMesh;
        [SerializeField] private Material heapMaterial;

        private struct GroundHeap { public Transform Item; public MeshRenderer View; public CargoKind Kind; public float Volume; }

        private readonly GroundHeap[] heaps = new GroundHeap[Heaps];
        private TruckController truck;
        private TruckVisuals visuals;
        private LoadingWork loading;
        private List<Vec3> reachable = new List<Vec3>();
        private bool unloadingByHand;
        private int nextHeap;
        private float nextLook, messageUntil, confirmUntil, warnAgain, nextWay, way, hurtSinceWarning, spillOwed;
        private string shownGoal;

        public HaulJob Job { get; private set; }
        /// <summary>The last settled delivery.</summary>
        public HaulReceipt Receipt { get; private set; }
        public HaulJob LastJob { get; private set; }
        public string Message { get; private set; } = string.Empty;
        /// <summary>What to do next, or the distance to the goal.</summary>
        public string Hint { get; private set; } = string.Empty;
        /// <summary>What the action button does now; null hides it.</summary>
        public string ActionLabel { get; private set; }
        public bool Busy => loading != null || unloadingByHand;

        public void Configure(PlayerSpawner player, VehicleInputHub hub, OffroadArea area, OpenWorld openWorld, WheelEffects wheelEffects, Excavator[] diggers,
            LineRenderer zoneLine, LineRenderer beaconLine, Mesh heap, Material heapLook)
        {
            spawner = player;
            input = hub;
            offroad = area;
            world = openWorld;
            effects = wheelEffects;
            excavators = diggers;
            zone = zoneLine;
            beacon = beaconLine;
            heapMesh = heap;
            heapMaterial = heapLook;
        }

        private void Awake() => ShowGoal(null);
        private void OnEnable() => input.ActionPressed += Act;
        private void OnDisable() => input.ActionPressed -= Act;

        // ----- job -----

        /// <summary>Accepts an order, empties the truck and takes it to the loading yard.</summary>
        public void StartJob(int order)
        {
            if (truck == null) return;
            CancelJob();
            HaulOrder chosen = HaulOrder.All[order];
            float distance = world.RoadDistance(YardCentre(chosen.From), YardCentre(chosen.To));
            Job = new HaulJob(chosen, truck.Spec.ratedCargoKg, distance);
            truck.Carry(truck.EmptyLoad(chosen.Kind));
            spawner.CargoLocked = true;
            excavators[YardIndex(chosen.From)].SetMaterial(chosen.Kind);
            spawner.TravelToYard(chosen.From);
            hurtSinceWarning = nextWay = 0f;
            Say("GO TO THE DIGGER");
            nextLook = 0f;
        }

        public void CancelJob()
        {
            StopLoading();
            unloadingByHand = false;
            spawner.CargoLocked = false;
            if (Job != null && truck != null) truck.Carry(truck.EmptyLoad(CargoKind.Sand));
            Job = null;
            ShowGoal(null);
        }

        private void StopLoading()
        {
            if (loading == null) return;
            loading = null;
            excavators[YardIndex(Job.Order.From)].Rest();
        }

        /// <summary>The action button.</summary>
        public void Act()
        {
            if (truck == null || spawner.ControlsLocked) return;
            Look();
            if (ActionLabel == null) return;
            nextLook = 0f;
            if (loading != null) loading.Stop();
            else if (CanLoad)
            {
                loading = new LoadingWork(truck.Cargo, Job, new List<Vec3>(reachable), Job.Loaded);
                Say(HaulYard.OnPallets(truck.Cargo.Kind) ? "LOADING PALLETS" : "LOADING");
            }
            else if (visuals.CanTip)
            {
                if (!visuals.TipRaising && Job != null && !InGoalZone && Time.time > confirmUntil)
                {
                    confirmUntil = Time.time + 4f;
                    Say("OUTSIDE THE ZONE! PRESS AGAIN TO TIP HERE");
                    return;
                }
                visuals.TryToggleTip();
            }
            else unloadingByHand = true;
        }

        private bool Still => truck.SpeedKmh < 1.3f;
        private Vector3 Tail => truck.PointAt(HaulYard.Tail);
        private bool InGoalZone => Job != null && HaulYard.Contains(offroad.Map.YardOf(Job.Goal), offroad.ToMap(Tail));
        private bool CanLoad => Job != null && reachable.Count > 1 && !(visuals.Tip > 0f)
            && (!Job.Loaded || truck.Cargo.MaxKg - truck.Cargo.Kg > 300f);

        /// <summary>Works out what the player can do here, a few times a second.</summary>
        private void Look()
        {
            reachable.Clear();
            bool still = Still;
            if (Job != null && loading == null && still && Vector3.Distance(truck.transform.position, YardCentre(Job.Order.From)) < 15f)
                reachable = excavators[YardIndex(Job.Order.From)].DropPoints(truck);

            if (loading != null) ActionLabel = "STOP LOADING";
            else if (unloadingByHand) ActionLabel = null;
            else if (visuals.Tip > 0f || visuals.TipRaising) ActionLabel = visuals.TipRaising ? "LOWER BODY" : truck.Cargo.Kg > 1f ? "RAISE BODY" : null;
            else if (!still) ActionLabel = null;
            else if (CanLoad) ActionLabel = Job.Loaded ? "ONE MORE BUCKET" : "LOAD CARGO";
            else if (truck.Cargo.Kg < 1f || Job == null) ActionLabel = null;
            else if (visuals.CanTip) ActionLabel = "RAISE BODY";
            else ActionLabel = InGoalZone && Job.Loaded ? "UNLOAD" : null;

            Hint = HintText(still);
            ShowGoal(Job?.Goal);
        }

        private string HintText(bool still)
        {
            if (Job == null) return string.Empty;
            if (loading != null) return "LOADING " + Tonnes(truck.Cargo.Kg);
            if (unloadingByHand || visuals.Tip > 0f) return "UNLOADING";
            Vector3 centre = YardCentre(Job.Goal);
            float straight = Vector3.Distance(truck.transform.position, centre);
            if (straight < 26f)
            {
                if (!Job.Loaded) return reachable.Count > 1 ? "PRESS LOAD CARGO" : straight < 13f && !still ? "STOP HERE" : "PARK BESIDE THE DIGGER";
                return !InGoalZone ? "BRING THE TAIL INTO THE ZONE" : still ? "UNLOAD NOW" : "STOP HERE";
            }
            if (Time.time >= nextWay)
            {
                nextWay = Time.time + 1f;
                way = world.RoadDistance(truck.transform.position, centre);
            }
            int left = Mathf.FloorToInt(Job.BonusSeconds - Job.Time);
            string bonus = left > 0 ? $"   BONUS {left / 60}:{left % 60:00}" : string.Empty;
            return $"{Job.Goal.ToUpperInvariant()} YARD {RoutePlan.Metres(Mathf.Max(straight, way))}{bonus}";
        }

        private void FixedUpdate()
        {
            if (spawner.Truck != truck) TakeTruck(spawner.Truck);
            if (truck == null || truck.Cargo == null) return;
            if (Job != null) Job.Tick(Time.fixedDeltaTime, truck.Cargo.Kg);
            if (loading != null) LoadStep();
            if (unloadingByHand) HandStep();
            if (Job != null && Job.Loaded && truck.Cargo.Kg <= 0f && !Busy && visuals.Tip <= 0f) Settle();
            if (Time.time < nextLook) return;
            nextLook = Time.time + LookInterval;
            Look();
            if (Time.time > messageUntil) Message = string.Empty;
        }

        /// <summary>A new truck comes from the garage without the old one's cargo, so its job ends.</summary>
        private void TakeTruck(TruckController next)
        {
            if (truck != null)
            {
                truck.CargoDamaged -= OnCargoDamaged;
                visuals.Poured -= OnPoured;
            }
            truck = null;
            if (Job != null)
            {
                CancelJob();
                Say("JOB CANCELLED: NEW TRUCK");
            }
            truck = next;
            visuals = next != null ? next.GetComponent<TruckVisuals>() : null;
            if (next == null) return;
            truck.CargoDamaged += OnCargoDamaged;
            visuals.Poured += OnPoured;
        }

        private void LoadStep()
        {
            // The digger stops when the truck moves away.
            if (!Still)
            {
                bool any = truck.Cargo.Kg >= 1f;
                StopLoading();
                if (any) Job.FinishLoading();
                nextWay = 0f;
                Say("LOADING STOPPED");
                return;
            }
            CargoBay bay = truck.Spec.bay;
            Vector3 rim = truck.PointAt(new Vec3(loading.Point.X, bay.floorY + bay.wallHeight, bay.centreZ + loading.Point.Z));
            Excavator digger = excavators[YardIndex(Job.Order.From)];
            digger.Work(loading.Progress, rim);
            float added = loading.Step(Time.fixedDeltaTime);
            if (added > 0f)
            {
                truck.CargoChanged();
                if (!HaulYard.OnPallets(truck.Cargo.Kind))
                    for (int i = 0; i < 20; i++) Drop(rim + Vector3.up * 0.4f, Vector3.down, 1.1f);
            }
            if (!loading.Finished) return;
            bool full = loading.Brimming;
            StopLoading();
            nextWay = 0f;
            float share = truck.Cargo.Kg / truck.Cargo.RatedKg;
            Say(Tonnes(truck.Cargo.Kg) + " LOADED. " + (full ? "BODY IS FULL. " : string.Empty)
                + (share > HaulJob.FreeOverload ? "OVERLOADED: YOU WILL BE FINED" : share > 1.01f ? "OVERLOADED: DRIVE GENTLY"
                : Mathf.Abs(truck.Cargo.OffsetX) > 0.22f || Mathf.Abs(truck.Cargo.OffsetZ) > 1.1f ? "LOAD IS OFF CENTRE: TAKE CARE" : "DRIVE TO THE " + Job.Goal.ToUpperInvariant() + " YARD"));
        }

        private void HandStep()
        {
            if (!Still) { unloadingByHand = false; return; }
            CargoAmount left = truck.Cargo.Take(truck.Cargo.RatedKg / HaulYard.HandSeconds * Time.fixedDeltaTime);
            truck.CargoChanged();
            OnPoured(left);
            if (truck.Cargo.Kg <= 0f) unloadingByHand = false;
        }

        private void OnPoured(CargoAmount left)
        {
            Vector3 tail = Tail, back = -truck.transform.forward;
            float already = Job != null ? Job.Delivered + Job.Spoilt : 3000f;
            Dump(tail + back * (1f + Mathf.Min(1.4f, Mathf.Pow(already / 3000f, 1f / 3f))), left.Kg / truck.Cargo.Material.Density, truck.Cargo);
            if (visuals.CanTip) Drop(tail + Vector3.up * 0.3f, back * 1.4f, 0.9f);
            Job?.Unload(left, InGoalZone && Job.Loaded);
        }

        private void Settle()
        {
            HaulReceipt receipt = Job.Check();
            if (!receipt.Accepted)
            {
                Say($"ORDER IS SHORT: {Tonnes(receipt.MissingKg)} MORE FROM THE {Job.Goal.ToUpperInvariant()} YARD");
                return;
            }
            Receipt = receipt;
            LastJob = Job;
            HaulStore.Add(receipt.Total, Job.Delivered);
            Say("DELIVERED! Rs " + receipt.Total.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
            CancelJob();
        }

        // ----- cargo that leaves the truck -----

        private void OnCargoDamaged(CargoAmount hurt, float side)
        {
            CargoBay bay = truck.Spec.bay;
            Vector3 edge = truck.PointAt(new Vec3(side * 1.2f, bay.floorY + bay.wallHeight, bay.centreZ - 1f));
            Vector3 velocity = truck.GetComponent<Rigidbody>().linearVelocity + truck.transform.right * (side * 1.2f) + Vector3.up;
            spillOwed = Mathf.Min(8f, spillOwed + hurt.Kg / (truck.Cargo.Material.Lump > 0f ? truck.Cargo.Material.Lump : 3f));
            for (; spillOwed >= 1f; spillOwed -= 1f) Drop(edge, velocity, 0.7f);

            hurtSinceWarning += hurt.Kg + hurt.Broken;
            if (Job == null || Time.time < warnAgain || hurtSinceWarning < Job.Taken * 0.01f) return;
            hurtSinceWarning = 0f;
            warnAgain = Time.time + 6f;
            Say(hurt.Broken > hurt.Kg ? "CARGO IS BREAKING! SLOW DOWN" : "CARGO IS SPILLING! SLOW DOWN");
        }

        private void Drop(Vector3 at, Vector3 velocity, float spread)
        {
            bool lump = truck.Cargo.Material.Lump > 0f;
            effects.Spill(at + Random.insideUnitSphere * (spread * 0.5f), velocity + Random.insideUnitSphere * (spread * 0.5f),
                CargoPile.ColourOf(truck.Cargo.Material), lump ? 0.35f : 0.1f + Random.value * 0.16f, 1.1f);
        }

        /// <summary>Adds to the heap at this spot, or starts a new one. The oldest heap goes when there are too many.</summary>
        private void Dump(Vector3 at, float volume, CargoLoad cargo)
        {
            int index = -1;
            for (int i = 0; i < Heaps; i++)
            {
                if (heaps[i].Item == null || heaps[i].Kind != cargo.Kind || heaps[i].Volume <= 0f) continue;
                Vector3 apart = heaps[i].Item.position - at;
                if (apart.x * apart.x + apart.z * apart.z < 2.6f) index = i;
            }
            if (index < 0)
            {
                index = nextHeap;
                nextHeap = (nextHeap + 1) % Heaps;
                if (heaps[index].Item == null) heaps[index] = NewHeap();
                heaps[index].Kind = cargo.Kind;
                heaps[index].Volume = 0f;
                heaps[index].View.material.color = CargoPile.ColourOf(cargo.Material);
                Vector3 from = at + Vector3.up * 3f;
                heaps[index].Item.position = Physics.Raycast(from, Vector3.down, out RaycastHit hit, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    ? hit.point - Vector3.up * 0.08f : at;
            }
            heaps[index].Volume += volume;
            float radius = Mathf.Pow(3f * heaps[index].Volume / (HeapSlope * Mathf.PI), 1f / 3f);
            heaps[index].Item.localScale = new Vector3(radius, radius * HeapSlope, radius);
        }

        private GroundHeap NewHeap()
        {
            // No collider: a truck must be able to pull away from the heap it just made.
            var item = new GameObject("CargoHeap", typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(transform, false);
            item.GetComponent<MeshFilter>().sharedMesh = heapMesh;
            var view = item.GetComponent<MeshRenderer>();
            view.sharedMaterial = heapMaterial;
            return new GroundHeap { Item = item.transform, View = view };
        }

        private void OnDestroy()
        {
            foreach (GroundHeap heap in heaps) if (heap.View != null) Destroy(heap.View.material);
        }

        // ----- places -----

        private int YardIndex(string id) => System.Array.FindIndex(offroad.Map.Yards, y => y.Id == id);
        private Vector3 YardCentre(string id) => offroad.ToWorld(offroad.Map.YardOf(id).Centre);

        /// <summary>Paints the zone on the ground of the goal yard, with a light column above it.</summary>
        private void ShowGoal(string id)
        {
            if (id != null) beacon.enabled = Vector3.Distance(truck.transform.position, YardCentre(id)) > 24f;
            if (id == shownGoal && zone.enabled == (id != null)) return;
            shownGoal = id;
            zone.enabled = id != null;
            if (id == null) { beacon.enabled = false; return; }
            OffroadMap.Yard yard = offroad.Map.YardOf(id);
            var points = new List<Vector3>();
            Side(-1f, -1f, 1f, -1f, 11);
            Side(1f, -1f, 1f, 1f, 18);
            Side(1f, 1f, -1f, 1f, 11);
            Side(-1f, 1f, -1f, -1f, 18);
            zone.positionCount = points.Count;
            zone.SetPositions(points.ToArray());
            Vector3 centre = YardCentre(id);
            beacon.positionCount = 2;
            beacon.SetPosition(0, centre);
            beacon.SetPosition(1, centre + Vector3.up * 24f);

            void Side(float a0, float l0, float a1, float l1, int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    float t = i / (float)steps;
                    Vec3 p = yard.Centre + yard.Out * (Mathf.Lerp(a0, a1, t) * HaulYard.ZoneHalfWidth) + yard.Forward * (Mathf.Lerp(l0, l1, t) * HaulYard.ZoneHalfLength);
                    p.Y = world.Map.Height(p.X, p.Z) + 0.07f;
                    points.Add(offroad.ToWorld(p));
                }
            }
        }

        private void Say(string text)
        {
            Message = text;
            messageUntil = Time.time + 4f;
        }

        public static string Tonnes(float kg) => (kg / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " T";
    }
}
