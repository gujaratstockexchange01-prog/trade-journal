using System;
using System.Collections.Generic;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Does one job with one truck on the real map: into the yard, under the digger, along the trail, into the zone, body up.</summary>
    internal sealed class HaulPilot
    {
        private readonly OffroadMap map;
        private readonly WorldMap world; // null: the job stays on the trail
        private readonly HeavyTruckSpec spec;
        private readonly bool tips;
        private readonly float pace;
        private readonly TruckRig rig;

        public readonly HaulJob Job;
        public readonly CargoLoad Cargo;

        public HaulPilot(OffroadMap map, TruckModelFile model, HaulOrder order, float pace = 1f, WorldMap world = null)
        {
            this.world = world;
            this.map = map;
            this.pace = pace;
            spec = model.Spec;
            tips = model.Type != "Cargo";
            if (world != null)
            {
                WorldMap.Spot first = SpotOf(order.From);
                Job = new HaulJob(order, spec.ratedCargoKg, world.Route(first, SpotOf(order.To)).Length);
                Cargo = new CargoLoad(order.Kind, spec.ratedCargoKg, spec.bay, spec.cargoShake);
                first.Distance -= 45f;
                Vec3 lane = world.LanePose(first, true, out Vec3 ahead);
                rig = new TruckRig(0f, world.Height, (x, z) => Surface.Of(world.SurfaceAt(x, z)), spec, lane.X, lane.Z, (float)Math.Atan2(ahead.X, ahead.Z)).Carry(Cargo).Settle();
                return;
            }
            float from = TrailAt(order.From), to = TrailAt(order.To);
            Job = new HaulJob(order, spec.ratedCargoKg, Math.Abs(to - from));
            Cargo = new CargoLoad(order.Kind, spec.ratedCargoKg, spec.bay, spec.cargoShake);

            // Start on the trail, before the first yard, facing the way of the whole trip.
            float direction = Math.Sign(to - from), start = MathUtil.Clamp(from - direction * 45f, 14f, map.TrailLength - 14f);
            direction = Math.Sign(from - start) == 0 ? direction : Math.Sign(from - start);
            Vec3 pose = map.ParkingPose(start, out Vec3 f);
            float heading = (float)Math.Atan2(f.X * direction, f.Z * direction);
            rig = new TruckRig(0f, map.Height, (x, z) => Surface.Of(map.SurfaceAt(x, z)), spec, pose.X, pose.Z, heading, pose.Y - map.Height(pose.X, pose.Z)).Carry(Cargo).Settle();
        }

        private WorldMap.Spot SpotOf(string yard)
        {
            Vec3 c = map.YardOf(yard).Centre;
            return world.Locate(c.X, c.Z);
        }

        /// <summary>The first condition of the order that was broken on the way.</summary>
        public JobFailure Failure { get; private set; }
        public float Seconds => rig.Time;
        public float LowestUp => rig.LowestUp;

        private float TrailAt(string yard)
        {
            Vec3 c = map.YardOf(yard).Centre;
            return map.NearestTrail(c.X, c.Z, out _);
        }

        public HaulReceipt Run()
        {
            HaulReceipt receipt = default;
            for (int trip = 0; trip < Job.Order.Terms.Trips && !receipt.Accepted; trip++)
            {
                Drive(Job.Goal);
                LoadUp();
                Drive(Job.Goal);
                Unload();
                receipt = Job.Check();
            }
            return receipt;
        }

        private void Step()
        {
            rig.Run(TruckRig.Dt);
            Job.Tick(TruckRig.Dt, Cargo.Kg);
            if (Failure == JobFailure.None) Failure = Job.Failure(Cargo, 100f, false);
            Assert.That(rig.Up.Y, Is.GreaterThan(0.8f), "upright");
        }

        private void LoadUp()
        {
            OffroadMap.Yard yard = map.YardOf(Job.Goal);
            Vec3 digger = yard.Centre + yard.Out * HaulYard.DiggerOut + yard.Forward * HaulYard.DiggerForward;
            Vec3 heap = yard.Centre + yard.Out * HaulYard.HeapOut + yard.Forward * HaulYard.HeapForward - digger;
            var arm = new DiggerArm(heap.X, heap.Z) { Pallet = HaulYard.OnPallets(Cargo.Kind) };
            List<Vec3> points = arm.DropPoints(spec.bay, p => rig.PointAt(p) - digger);
            Assert.That(points.Count, Is.GreaterThan(1), "the digger reaches the body");
            Assert.That(HaulYard.Contains(yard, rig.PointAt(HaulYard.Tail)), "stands in the zone");
            var work = new LoadingWork(Cargo, Job, points, false);
            for (float time = 0f; !work.Finished; time += TruckRig.Dt)
            {
                Vec3 at = rig.PointAt(new Vec3(work.Point.X, spec.bay.floorY + spec.bay.wallHeight, spec.bay.centreZ + work.Point.Z)) - digger;
                Assert.That(arm.TryWork(work.Progress, at.X, at.Z, at.Y, out _), "arm in reach");
                if (work.Step(TruckRig.Dt) > 0f) rig.UpdateCargo();
                Step();
                Assert.That(time, Is.LessThan(120f), "loading ends");
            }
        }

        private void Unload()
        {
            OffroadMap.Yard yard = map.YardOf(Job.Goal);
            var body = new TipBody();
            if (tips) body.Toggle();
            for (float time = 0f; Cargo.Kg > 0f || body.Share > 0f; time += TruckRig.Dt)
            {
                float pitch = (float)Math.Asin(rig.Forward.Y);
                CargoAmount left = tips ? body.Step(TruckRig.Dt, Cargo, pitch) : Cargo.Take(spec.ratedCargoKg / HaulYard.HandSeconds * TruckRig.Dt);
                Job.Unload(left, HaulYard.Contains(yard, rig.PointAt(HaulYard.Tail)));
                rig.UpdateCargo();
                Step();
                Assert.That(time, Is.LessThan(60f), "unloading ends");
            }
        }

        /// <summary>Along the trail to a yard and to a stop in the middle of its zone.</summary>
        private void Drive(string id)
        {
            OffroadMap.Yard yard = map.YardOf(id);
            var path = new List<Vec3>(); // x, z and the speed in y
            const float approach = 26f;
            Vec3 ahead;
            if (world != null)
            {
                RoutePlan plan = world.Route(world.Locate(rig.Position.X, rig.Position.Z), SpotOf(id));
                RoutePlan.Leg final = plan.Legs[plan.Legs.Count - 1];
                final.Edge.Road.At(final.To, 0f, out Vec3 arriving);
                ahead = yard.Forward * (Vec3.Dot(arriving * final.Direction, yard.Forward) < 0f ? -1f : 1f);
                WorldPilot.Path(world, plan, path, pace, plan.Length - approach);
            }
            else ahead = AlongTrail(id, path, approach);

            Finish();

            Vec3 AlongTrail(string goal, List<Vec3> points, float early)
            {
            float at = map.NearestTrail(rig.Position.X, rig.Position.Z, out _), end = TrailAt(goal), direction = Math.Sign(end - at);
            for (float s = at + direction * 6f; direction * (end - direction * early - s) > 0f; s += direction * 2f)
            {
                Vec3 p = map.TrailPoint(s, out _);
                string section = map.SectionAt(s).Id;
                points.Add(new Vec3(p.X, (section == "rock" ? 2.4f : section == "mud" ? 6f : 7f) * pace, p.Z));
            }
            return yard.Forward * direction;
            }

            void Finish()
            {
            Vec3 last = path.Count > 0 ? new Vec3(path[path.Count - 1].X, 0f, path[path.Count - 1].Z) : new Vec3(rig.Position.X, 0f, rig.Position.Z);
            Vec3 centre = new Vec3(yard.Centre.X, 0f, yard.Centre.Z);
            float side = Vec3.Dot(last - centre, yard.Out);
            for (float left = approach; left > -8f; left -= 1f)
            {
                Vec3 p = centre - ahead * left + yard.Out * (side * (1f - MathUtil.SmoothStep(0f, 21f, approach - left)));
                path.Add(new Vec3(p.X, 2.8f, p.Z));
            }

            int next = 0;
            float still = 0f;
            for (float time = 0f; ; time += TruckRig.Dt)
            {
                Vec3 position = new Vec3(rig.Position.X, 0f, rig.Position.Z);
                while (next < path.Count - 1 && Flat(path[next] - position).Length < 4.5f + Math.Abs(rig.Truck.Speed) * 0.4f) next++;
                Vec3 aim = Flat(path[next] - position);
                float error = (float)Math.Atan2(aim.X * rig.Forward.Z - aim.Z * rig.Forward.X, aim.X * rig.Forward.X + aim.Z * rig.Forward.Z);
                float toGo = -Vec3.Dot(position - centre, ahead), speed = path[next].Y;
                for (int i = next; i < Math.Min(path.Count, next + 16); i++) speed = Math.Min(speed, path[i].Y + (i - next) * 0.3f);
                if (Math.Abs(error) > 0.4f) speed = Math.Min(speed, 3f);
                bool there = Math.Abs(toGo) < 3f && Flat(position - centre).Length < 6f && toGo < 0.3f;
                if (there) speed = 0f;
                rig.Controls.Steer = MathUtil.Clamp(error * 2.2f, -1f, 1f);
                rig.Controls.Throttle = rig.Truck.Speed < speed ? 1f : 0f;
                rig.Controls.Brake = there ? 1f : rig.Truck.Speed > speed + 0.8f ? 0.5f : 0f;
                Step();
                still = Math.Abs(rig.Truck.Speed) < 0.1f ? still + TruckRig.Dt : 0f;
                if (there && still > 1f) return;
                Assert.That(still, Is.LessThan(8f), $"stuck on the way to {id} at {position.X:0}, {position.Z:0}");
                Assert.That(time, Is.LessThan(1500f), "arrives");
            }
            }
        }

        private static Vec3 Flat(Vec3 v) => new Vec3(v.X, 0f, v.Z);
    }
}
