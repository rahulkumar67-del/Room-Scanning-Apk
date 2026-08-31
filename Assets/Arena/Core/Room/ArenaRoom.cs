using System;
using System.Collections.Generic;
using UnityEngine;

namespace Arena.Core.Room
{
    /// <summary>
    /// A flat, quad-shaped surface: a wall face, the floor, the ceiling, a door or a window.
    /// Position/rotation are in room space (Y up, floor at <see cref="ArenaRoom.FloorY"/>).
    /// </summary>
    [Serializable]
    public struct RoomPlane
    {
        public SurfaceKind Kind;
        public Vector3 Center;
        /// <summary>Outward normal — for a wall face this points INTO the room.</summary>
        public Vector3 Normal;
        /// <summary>Horizontal extent along the plane, metres.</summary>
        public float Width;
        /// <summary>Vertical extent along the plane, metres.</summary>
        public float Height;

        public float Area => Width * Height;

        /// <summary>Unit vector along the plane's width axis.</summary>
        public Vector3 Right
        {
            get
            {
                var up = Mathf.Abs(Vector3.Dot(Normal, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
                return Vector3.Normalize(Vector3.Cross(up, Normal));
            }
        }

        /// <summary>Unit vector along the plane's height axis.</summary>
        public Vector3 Up => Vector3.Normalize(Vector3.Cross(Normal, Right));

        /// <summary>Maps normalised plane coordinates (-0.5..0.5 on each axis) to a world point.</summary>
        public Vector3 PointAt(float u, float v) => Center + Right * (u * Width) + Up * (v * Height);
    }

    /// <summary>
    /// An oriented bounding box around a piece of furniture. Yaw-only rotation, which is
    /// what scene understanding actually gives us and keeps the maths cheap and testable.
    /// </summary>
    [Serializable]
    public struct RoomVolume
    {
        public SurfaceKind Kind;
        /// <summary>Centre of the box, including its vertical mid-point.</summary>
        public Vector3 Center;
        /// <summary>Full extents (not half-extents), metres.</summary>
        public Vector3 Size;
        /// <summary>Rotation about Y only, degrees.</summary>
        public float YawDegrees;

        public float TopY => Center.y + Size.y * 0.5f;
        public float BottomY => Center.y - Size.y * 0.5f;
        /// <summary>Area of the box's top face, m².</summary>
        public float FootprintArea => Size.x * Size.z;

        /// <summary>
        /// Does this actually rest on the floor? A wall-mounted television has a volume
        /// and a generous footprint, but it neither blocks walking nor hides a crouching
        /// player, so it must not be treated as furniture underfoot.
        /// </summary>
        public bool IsFloorStanding(float floorY, float tolerance = 0.3f) =>
            BottomY <= floorY + tolerance;

        public Quaternion Rotation => Quaternion.Euler(0f, YawDegrees, 0f);

        /// <summary>Centre of the top face — where a supply cache would sit.</summary>
        public Vector3 TopCenter => new Vector3(Center.x, TopY, Center.z);

        /// <summary>Transforms a world point into the box's local, axis-aligned frame.</summary>
        public Vector3 ToLocal(Vector3 world) => Quaternion.Euler(0f, -YawDegrees, 0f) * (world - Center);

        public bool Contains(Vector3 world)
        {
            var l = ToLocal(world);
            var h = Size * 0.5f;
            return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z;
        }

        /// <summary>Ignores Y — used for carving furniture out of the walkable floor.</summary>
        public bool ContainsHorizontal(Vector3 world)
        {
            var l = ToLocal(new Vector3(world.x, Center.y, world.z));
            var h = Size * 0.5f;
            return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.z) <= h.z;
        }

        /// <summary>Horizontal distance from a point to the box's footprint; 0 when inside.</summary>
        public float HorizontalDistance(Vector3 world)
        {
            var l = ToLocal(new Vector3(world.x, Center.y, world.z));
            var h = Size * 0.5f;
            float dx = Mathf.Max(Mathf.Abs(l.x) - h.x, 0f);
            float dz = Mathf.Max(Mathf.Abs(l.z) - h.z, 0f);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The four footprint corners, world space, counter-clockwise.</summary>
        public void FootprintCorners(Vector3[] into)
        {
            var r = Rotation;
            float hx = Size.x * 0.5f, hz = Size.z * 0.5f;
            into[0] = Center + r * new Vector3(-hx, 0f, -hz);
            into[1] = Center + r * new Vector3(hx, 0f, -hz);
            into[2] = Center + r * new Vector3(hx, 0f, hz);
            into[3] = Center + r * new Vector3(-hx, 0f, hz);
        }
    }

    /// <summary>
    /// An engine-agnostic snapshot of one scanned room. Every gameplay system reads this
    /// and nothing else, so the same code runs against MRUK on device, against a procedural
    /// room in the Editor, and against a captured JSON room in tests.
    /// </summary>
    [Serializable]
    public class ArenaRoom
    {
        /// <summary>Stable id so a captured room can be recognised across sessions.</summary>
        public string Id = "room";
        /// <summary>Floor outline in room space, XZ plane, counter-clockwise, metres.</summary>
        public Vector2[] FloorPolygon = Array.Empty<Vector2>();
        public float FloorY;
        public float CeilingY = 2.5f;
        public RoomPlane[] Planes = Array.Empty<RoomPlane>();
        public RoomVolume[] Volumes = Array.Empty<RoomVolume>();

        public float CeilingHeight => CeilingY - FloorY;

        public IEnumerable<RoomPlane> Walls
        {
            get
            {
                foreach (var p in Planes)
                    if (p.Kind == SurfaceKind.WallFace) yield return p;
            }
        }

        /// <summary>Centre of the floor polygon's bounding box, at floor height. The colocation origin.</summary>
        public Vector3 FloorCenter
        {
            get
            {
                if (FloorPolygon.Length == 0) return new Vector3(0f, FloorY, 0f);
                Vector2 min = FloorPolygon[0], max = FloorPolygon[0];
                foreach (var p in FloorPolygon)
                {
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
                var c = (min + max) * 0.5f;
                return new Vector3(c.x, FloorY, c.y);
            }
        }

        public bool IsInsideFloor(Vector3 worldPoint) =>
            RoomGeometry.PointInPolygon(new Vector2(worldPoint.x, worldPoint.z), FloorPolygon);

        RoomVolume[] _floorObstacles;

        /// <summary>
        /// The volumes that genuinely stand in the way: furniture on the floor, with
        /// wall-mounted and flush items removed. Everything that reasons about walkable
        /// space - clear area, the inscribed circle, the nav grid - must use this rather
        /// than <see cref="Volumes"/>, or a television will eat the floor beneath it.
        /// </summary>
        public RoomVolume[] FloorObstacles
        {
            get
            {
                if (_floorObstacles != null) return _floorObstacles;

                var list = new List<RoomVolume>(Volumes.Length);
                foreach (var v in Volumes)
                    if (v.Kind.OccupiesFloor() && v.IsFloorStanding(FloorY))
                        list.Add(v);

                _floorObstacles = list.ToArray();
                return _floorObstacles;
            }
        }
    }
}
