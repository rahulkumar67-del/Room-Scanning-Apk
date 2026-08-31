namespace Arena.Core.Room
{
    /// <summary>
    /// Semantic label for a scanned surface. Mirrors the MRUK label set we care about,
    /// but is deliberately our own enum so gameplay never references a Meta type.
    /// <see cref="Arena.Room.Mruk.MrukRoomSource"/> is the only place these are mapped.
    /// </summary>
    public enum SurfaceKind
    {
        Unknown = 0,
        Floor,
        Ceiling,
        WallFace,
        Table,
        Couch,
        Storage,
        Bed,
        Screen,
        DoorFrame,
        WindowFrame,
        Plant,
        Other,
    }

    public static class SurfaceKindExtensions
    {
        /// <summary>Can ammo and health caches be placed on top of this?</summary>
        public static bool IsSupplySurface(this SurfaceKind k) =>
            k == SurfaceKind.Table || k == SurfaceKind.Storage || k == SurfaceKind.Couch;

        /// <summary>Is this a solid body a player can physically hide behind?</summary>
        public static bool IsCoverCandidate(this SurfaceKind k) =>
            k == SurfaceKind.Couch || k == SurfaceKind.Table || k == SurfaceKind.Storage ||
            k == SurfaceKind.Bed || k == SurfaceKind.Screen || k == SurfaceKind.Other;

        /// <summary>Furniture occupies floor; door and window frames are flush with walls and do not.</summary>
        public static bool OccupiesFloor(this SurfaceKind k) =>
            k != SurfaceKind.DoorFrame && k != SurfaceKind.WindowFrame &&
            k != SurfaceKind.Floor && k != SurfaceKind.Ceiling && k != SurfaceKind.WallFace;
    }
}
