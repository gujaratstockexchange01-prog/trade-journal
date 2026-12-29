namespace BharatTruck.Core
{
    /// <summary>Where things stand in a work yard, in metres from its middle, and the marked zone a truck must stand in.</summary>
    public static class HaulYard
    {
        public const float ZoneHalfWidth = 5.5f, ZoneHalfLength = 9f;
        public const float DiggerOut = 7f, DiggerForward = 3f, HeapOut = 12.6f, HeapForward = 8.6f;
        /// <summary>Seconds for workers to unload a full truck that cannot tip.</summary>
        public const float HandSeconds = 9f;
        /// <summary>The tail of a truck in truck space: this point decides whether it unloads in the zone.</summary>
        public static readonly Vec3 Tail = new Vec3(0f, 0.9f, -4.6f);

        /// <summary>Bricks and bags are lifted on pallets, everything else is dug.</summary>
        public static bool OnPallets(CargoKind kind) => kind == CargoKind.Bricks || kind == CargoKind.Cement;

        public static bool Contains(in OffroadMap.Yard yard, Vec3 point)
        {
            Vec3 d = point - yard.Centre;
            float across = Vec3.Dot(d, yard.Out), along = Vec3.Dot(d, yard.Forward);
            return across > -ZoneHalfWidth && across < ZoneHalfWidth && along > -ZoneHalfLength && along < ZoneHalfLength;
        }
    }
}
