using System;
using System.Collections.Generic;
using System.Globalization;

namespace BharatTruck.Core
{
    /// <summary>A way along the road network, and what to tell the driver about it.</summary>
    public sealed class RoutePlan
    {
        public enum Side { Ahead, Left, Right }

        public readonly struct Leg
        {
            public readonly WorldMap.Edge Edge;
            public readonly float From, To;
            public Leg(WorldMap.Edge edge, float from, float to) { Edge = edge; From = from; To = to; }
            public float Length => Math.Abs(To - From);
            public float Direction => To >= From ? 1f : -1f;
        }

        public readonly struct Turn
        {
            /// <summary>Metres from the start of the route.</summary>
            public readonly float At;
            public readonly Side Side;
            public readonly WorldMap.Road Onto;
            public Turn(float at, Side side, WorldMap.Road onto) { At = at; Side = side; Onto = onto; }
        }

        public readonly IReadOnlyList<Leg> Legs;
        public readonly float Length;

        public RoutePlan(IReadOnlyList<Leg> legs)
        {
            Legs = legs;
            foreach (Leg leg in legs) Length += leg.Length;
        }

        /// <summary>Points every `step` metres, `side` metres to the left of the direction of travel.</summary>
        public List<Vec3> Trace(float step, float side = 0f)
        {
            var points = new List<Vec3>();
            foreach (Leg leg in Legs)
                for (float d = 0f; d < leg.Length; d += step)
                    points.Add(leg.Edge.Road.At(leg.From + d * leg.Direction, side * leg.Direction, out _));
            return points;
        }

        public List<Turn> Turns()
        {
            var turns = new List<Turn>();
            float at = 0f;
            for (int i = 0; i < Legs.Count; i++)
            {
                Leg next = Legs[i];
                if (i > 0)
                {
                    Leg last = Legs[i - 1];
                    Vec3 a = Heading(last, last.To - last.Direction * Math.Min(18f, last.Length)), b = Heading(next, next.From + next.Direction * Math.Min(18f, next.Length));
                    float left = a.X * b.Z - a.Z * b.X, angle = (float)Math.Atan2(left, Vec3.Dot(a, b));
                    if (next.Edge.Road != last.Edge.Road || Math.Abs(angle) > 0.6f)
                        turns.Add(new Turn(at, angle > 0.5f ? Side.Left : angle < -0.5f ? Side.Right : Side.Ahead, next.Edge.Road));
                }
                at += next.Length;
            }
            return turns;
        }

        private static Vec3 Heading(Leg leg, float distance)
        {
            leg.Edge.Road.At(distance, 0f, out Vec3 forward);
            return forward * leg.Direction;
        }

        /// <summary>One line for the driver. Forward is the truck's own direction, away its distance from the road.</summary>
        public string Advice(Vec3 forward, float away)
        {
            Leg first = Legs[0];
            if (away < 14f && Length > 60f && first.Length > 25f && Vec3.Dot(forward, Heading(first, first.From)) < -0.4f) return "WRONG WAY: TURN AROUND";
            List<Turn> turns = Turns();
            if (turns.Count == 0) return "STRAIGHT ON  " + Metres(Length);
            Turn turn = turns[0];
            string way = turn.Side switch { Side.Left => "LEFT", Side.Right => "RIGHT", _ => "STRAIGHT ON" };
            return $"{way} {(turn.At < 25f ? "NOW" : "IN " + Metres(turn.At))}: {turn.Onto.Name.ToUpperInvariant()}";
        }

        public static string Metres(float m) =>
            m > 950f ? (m / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " km" : Math.Max(10, (int)Math.Round(m / 10f) * 10) + " m";
    }
}
