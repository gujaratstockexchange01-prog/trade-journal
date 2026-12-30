using System;
using System.Collections.Generic;

namespace BharatTruck.Core
{
    /// <summary>Which roadside poles carry a street lamp: those near towns, villages, pumps, workshops and garages.</summary>
    public static class StreetLamps
    {
        public struct Lamp { public Vec3 Bulb, Ground; }

        private const float Reach = 190f, BulbHeight = 7.2f;

        public static List<Lamp> Of(WorldMap map)
        {
            var lamps = new List<Lamp>();
            foreach (WorldMap.Thing[] square in map.Things)
            foreach (WorldMap.Thing thing in square)
            {
                if (map.ShapeNames[thing.Shape] != "pole0" || !Lit(map, thing.X, thing.Z)) continue;
                float cos = (float)Math.Cos(thing.Heading), sin = (float)Math.Sin(thing.Heading); // the arm points to -x of the pole
                float x = thing.X - cos * 3f, z = thing.Z + sin * 3f;
                lamps.Add(new Lamp
                {
                    Bulb = new Vec3(thing.X - cos, map.LandHeight(thing.X, thing.Z) + BulbHeight, thing.Z + sin),
                    Ground = new Vec3(x, Math.Max(map.Height(x, z), map.LandHeight(x, z)), z)
                });
            }
            return lamps;
        }

        private static bool Lit(WorldMap map, float x, float z)
        {
            foreach (WorldMap.Place p in map.Places)
            {
                if (p.Kind == PlaceKind.View || p.Kind == PlaceKind.LoadingYard || p.Kind == PlaceKind.Site) continue;
                float dx = p.Position.X - x, dz = p.Position.Z - z;
                if (dx * dx + dz * dz < Reach * Reach) return true;
            }
            return false;
        }
    }
}
