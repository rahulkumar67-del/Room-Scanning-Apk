using System;
using System.Collections.Generic;
using Arena.Core.Room;
using UnityEngine;

namespace Arena.Sim
{
    /// <summary>
    /// Builds plausible rooms procedurally, with no headset and no Meta SDK involved.
    ///
    /// This is what makes the whole game testable. <see cref="LivingRoom"/> is the default
    /// play space for the desktop simulator; the awkward presets exist so the validation
    /// gate and room analysis are exercised against the shapes that break MR demos in
    /// public - corridors, cupboards, low ceilings and rooms with nothing to stand behind.
    /// </summary>
    public sealed class SyntheticRoomSource : IRoomSource
    {
        readonly Func<ArenaRoom> _factory;
        public string SourceName { get; }

        public SyntheticRoomSource(string name, Func<ArenaRoom> factory)
        {
            SourceName = "Synthetic (" + name + ")";
            _factory = factory;
        }

        public void BeginLoad(Action<ArenaRoom> onLoaded, Action<string> onFailed)
        {
            ArenaRoom room;
            try
            {
                room = _factory();
            }
            catch (Exception e)
            {
                onFailed(e.Message);
                return;
            }

            // Deliberately outside the try: an exception raised by the consumer is its own
            // bug and must surface as itself, not be relabelled as a room-loading failure.
            onLoaded(room);
        }

        public static SyntheticRoomSource Default() => new SyntheticRoomSource("living room", LivingRoom);

        // ---- Presets -------------------------------------------------------------

        /// <summary>
        /// A 5.0 x 4.0 m living room with a sofa, a coffee table and a shelf unit.
        /// Deliberately ordinary: this is the room the concept is pitched against.
        /// </summary>
        public static ArenaRoom LivingRoom()
        {
            var room = Box("living-room", 5.0f, 4.0f, 2.6f);
            var vols = new List<RoomVolume>
            {
                // Sofa against the -Z wall: mid cover, the primary hiding place.
                Volume(SurfaceKind.Couch, new Vector3(-0.6f, 0.42f, -1.55f), new Vector3(2.1f, 0.84f, 0.9f)),
                // Coffee table in the middle: low cover and a supply surface.
                Volume(SurfaceKind.Table, new Vector3(-0.5f, 0.21f, -0.35f), new Vector3(1.1f, 0.42f, 0.6f)),
                // Shelf unit against the +X wall: high cover and a supply surface.
                Volume(SurfaceKind.Storage, new Vector3(2.05f, 0.6f, 0.9f), new Vector3(0.4f, 1.2f, 1.6f)),
                // A screen on the wall - reads as furniture, not usable cover.
                Volume(SurfaceKind.Screen, new Vector3(0.2f, 1.25f, 1.85f), new Vector3(1.2f, 0.7f, 0.08f)),
            };
            room.Volumes = vols.ToArray();
            return room;
        }

        /// <summary>Just over the 6 m2 floor for a match. Exercises tight-space mode.</summary>
        public static ArenaRoom SmallRoom()
        {
            var room = Box("small-room", 2.8f, 2.6f, 2.4f);
            room.Volumes = new[]
            {
                Volume(SurfaceKind.Table, new Vector3(0.9f, 0.22f, -0.7f), new Vector3(0.7f, 0.44f, 0.5f)),
            };
            return room;
        }

        /// <summary>Long and thin. Legal on area, awful on shape - breaches must not bunch up.</summary>
        public static ArenaRoom Corridor()
        {
            var room = Box("corridor", 6.5f, 1.5f, 2.5f);
            room.Volumes = new[]
            {
                Volume(SurfaceKind.Storage, new Vector3(-2.4f, 0.5f, 0f), new Vector3(0.5f, 1.0f, 0.9f)),
            };
            return room;
        }

        /// <summary>Under the ceiling minimum. Must be blocked.</summary>
        public static ArenaRoom LowCeiling()
        {
            var room = Box("low-ceiling", 4.5f, 4.0f, 1.85f);
            room.Volumes = new[]
            {
                Volume(SurfaceKind.Couch, new Vector3(0f, 0.4f, -1.5f), new Vector3(2.0f, 0.8f, 0.85f)),
                Volume(SurfaceKind.Table, new Vector3(0f, 0.22f, 0f), new Vector3(1.0f, 0.44f, 0.6f)),
            };
            return room;
        }

        /// <summary>Below the floor-area minimum. Must be blocked.</summary>
        public static ArenaRoom Cupboard() => Box("cupboard", 1.8f, 1.4f, 2.3f);

        /// <summary>Plenty of space, but nothing to restock from. Must be blocked.</summary>
        public static ArenaRoom EmptyBox() => Box("empty-box", 4.5f, 4.0f, 2.6f);

        /// <summary>Big room, exactly one surface. Supply logic must fall back to a timer.</summary>
        public static ArenaRoom OneSurface()
        {
            var room = Box("one-surface", 4.6f, 4.2f, 2.7f);
            room.Volumes = new[]
            {
                Volume(SurfaceKind.Table, new Vector3(0.8f, 0.23f, 0.4f), new Vector3(1.0f, 0.46f, 0.7f)),
            };
            return room;
        }

        /// <summary>
        /// A larger room whose furniture is NOT all shoved against the walls.
        ///
        /// This distinction matters more than it sounds. In a room where everything lines
        /// the walls there is nowhere to stand *behind* anything, so enemies can never
        /// break line of sight and flanking degenerates into walking around the outside.
        /// A free-standing island and shelf give the AI real geometry to work with, and
        /// it is the room to test tactical behaviour against.
        /// </summary>
        public static ArenaRoom OpenPlan()
        {
            var room = Box("open-plan", 6.0f, 5.0f, 2.7f);
            room.Volumes = new[]
            {
                // Kitchen island, free-standing in the middle of the floor.
                Volume(SurfaceKind.Storage, new Vector3(0.4f, 0.55f, 0.3f), new Vector3(1.6f, 1.1f, 0.8f)),
                // Bookcase standing proud of the wall, with room to walk behind it.
                Volume(SurfaceKind.Storage, new Vector3(-1.6f, 0.85f, 1.2f), new Vector3(0.45f, 1.7f, 1.4f)),
                // Sofa floating in the room rather than against the wall.
                Volume(SurfaceKind.Couch, new Vector3(1.4f, 0.42f, -1.4f), new Vector3(2.0f, 0.84f, 0.85f), yaw: 15f),
                Volume(SurfaceKind.Table, new Vector3(-1.5f, 0.23f, -1.3f), new Vector3(1.0f, 0.46f, 0.65f)),
            };
            return room;
        }

        /// <summary>Non-convex floor. Catches analysis that assumes a rectangle.</summary>
        public static ArenaRoom LShaped()
        {
            const float h = 0f;
            var poly = new[]
            {
                new Vector2(-2.5f, -2.0f),
                new Vector2(2.5f, -2.0f),
                new Vector2(2.5f, 0.2f),
                new Vector2(0.3f, 0.2f),
                new Vector2(0.3f, 2.4f),
                new Vector2(-2.5f, 2.4f),
            };

            var room = new ArenaRoom
            {
                Id = "l-shaped",
                FloorY = h,
                CeilingY = h + 2.6f,
                FloorPolygon = poly,
                Volumes = new[]
                {
                    Volume(SurfaceKind.Couch, new Vector3(-1.2f, 0.42f, -1.55f), new Vector3(1.8f, 0.84f, 0.85f)),
                    Volume(SurfaceKind.Table, new Vector3(-1.4f, 0.22f, 1.6f), new Vector3(0.9f, 0.44f, 0.6f)),
                },
            };
            room.Planes = WallsFromPolygon(poly, h, h + 2.6f);
            return room;
        }

        /// <summary>Every preset, for the robustness sweep.</summary>
        public static IEnumerable<(string name, ArenaRoom room)> AllPresets()
        {
            yield return ("living-room", LivingRoom());
            yield return ("small-room", SmallRoom());
            yield return ("corridor", Corridor());
            yield return ("low-ceiling", LowCeiling());
            yield return ("cupboard", Cupboard());
            yield return ("empty-box", EmptyBox());
            yield return ("one-surface", OneSurface());
            yield return ("l-shaped", LShaped());
            yield return ("open-plan", OpenPlan());
        }

        // ---- Builders ------------------------------------------------------------

        public static RoomVolume Volume(SurfaceKind kind, Vector3 center, Vector3 size, float yaw = 0f) =>
            new RoomVolume { Kind = kind, Center = center, Size = size, YawDegrees = yaw };

        /// <summary>Rectangular room centred on the origin, floor at y = 0.</summary>
        public static ArenaRoom Box(string id, float width, float depth, float height)
        {
            var poly = RoomGeometry.Rectangle(width, depth);
            var room = new ArenaRoom
            {
                Id = id,
                FloorY = 0f,
                CeilingY = height,
                FloorPolygon = poly,
                Volumes = Array.Empty<RoomVolume>(),
            };
            room.Planes = WallsFromPolygon(poly, 0f, height);
            return room;
        }

        /// <summary>
        /// One wall plane per polygon edge, plus floor and ceiling. Wall normals point
        /// into the room, which the breach logic relies on.
        /// </summary>
        static RoomPlane[] WallsFromPolygon(Vector2[] poly, float floorY, float ceilingY)
        {
            float h = ceilingY - floorY;
            var planes = new List<RoomPlane>(poly.Length + 2);
            bool ccw = RoomGeometry.SignedArea(poly) > 0f;

            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                Vector2 edge = b - a;
                float len = edge.magnitude;
                if (len < 0.05f) continue;

                Vector2 dir = edge / len;
                // Inward normal depends on winding direction.
                Vector2 n2 = ccw ? new Vector2(-dir.y, dir.x) : new Vector2(dir.y, -dir.x);
                Vector2 mid = (a + b) * 0.5f;

                planes.Add(new RoomPlane
                {
                    Kind = SurfaceKind.WallFace,
                    Center = new Vector3(mid.x, floorY + h * 0.5f, mid.y),
                    Normal = new Vector3(n2.x, 0f, n2.y).normalized,
                    Width = len,
                    Height = h,
                });
            }

            RoomGeometry.Bounds(poly, out var min, out var max);
            var center2 = (min + max) * 0.5f;
            var span = max - min;

            planes.Add(new RoomPlane
            {
                Kind = SurfaceKind.Floor,
                Center = new Vector3(center2.x, floorY, center2.y),
                Normal = Vector3.up,
                Width = span.x,
                Height = span.y,
            });
            planes.Add(new RoomPlane
            {
                Kind = SurfaceKind.Ceiling,
                Center = new Vector3(center2.x, ceilingY, center2.y),
                Normal = Vector3.down,
                Width = span.x,
                Height = span.y,
            });

            return planes.ToArray();
        }
    }
}
