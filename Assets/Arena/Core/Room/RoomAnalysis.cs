using System;
using System.Collections.Generic;
using UnityEngine;

namespace Arena.Core.Room
{
    /// <summary>How much of a body a piece of furniture will hide.</summary>
    public enum CoverClass
    {
        None = 0,
        /// <summary>Under 0.5 m - a coffee table. Only helps if you go right down.</summary>
        Low,
        /// <summary>0.5 to 1.1 m - a sofa or sideboard. Crouch behind it.</summary>
        Mid,
        /// <summary>Over 1.1 m - a shelf or wardrobe. Full standing cover.</summary>
        High,
    }

    /// <summary>Rough size band, used to scale enemy counts to the space available.</summary>
    public enum RoomSizeClass { Tight, Small, Medium, Large }

    /// <summary>A piece of real furniture the player can hide behind, with its wear state.</summary>
    public sealed class CoverSpot
    {
        public RoomVolume Volume;
        public CoverClass Class;
        /// <summary>Height of the top face above the floor.</summary>
        public float TopHeight;
        /// <summary>Rounds absorbed. Past <see cref="BurnThreshold"/> the cover is spent.</summary>
        public int HitsTaken;
        public const int BurnThreshold = 18;

        public bool IsBurned => HitsTaken >= BurnThreshold;
        public float BurnFraction => Mathf.Clamp01(HitsTaken / (float)BurnThreshold);

        /// <summary>Standing position a defender would take to use this as cover from a threat.</summary>
        public Vector3 ShelterPoint(Vector3 threat, float standoff = 0.45f)
        {
            var c = Volume.Center;
            var away = new Vector3(c.x - threat.x, 0f, c.z - threat.z);
            if (away.sqrMagnitude < 1e-4f) away = Vector3.forward;
            away.Normalize();
            return new Vector3(c.x, 0f, c.z) + away * (ExtentAlong(away) + standoff);
        }

        /// <summary>
        /// How far the box actually reaches in a given horizontal direction.
        ///
        /// Using the largest dimension instead would push the shelter point behind a
        /// 2 m sofa by a full metre regardless of which way you approach it, which sends
        /// it through the wall the sofa is pushed against. This projects the box's real
        /// half-extents onto the direction, so a sofa approached from the front is
        /// 0.45 m deep and approached from the end is 1.05 m deep.
        /// </summary>
        public float ExtentAlong(Vector3 direction)
        {
            var rot = Volume.Rotation;
            var localX = rot * Vector3.right;
            var localZ = rot * Vector3.forward;

            return Mathf.Abs(Vector3.Dot(direction, localX)) * Volume.Size.x * 0.5f
                 + Mathf.Abs(Vector3.Dot(direction, localZ)) * Volume.Size.z * 0.5f;
        }
    }

    /// <summary>A wall position an invader can breach through.</summary>
    public sealed class BreachSite
    {
        public Vector3 Position;
        /// <summary>Points into the room.</summary>
        public Vector3 Normal;
        public int PlaneIndex;
        public float Score;
        /// <summary>Clear floor depth in front of the wall, metres.</summary>
        public float Clearance;
    }

    /// <summary>A real horizontal surface an ammo cache can sit on.</summary>
    public sealed class SupplySite
    {
        public Vector3 Position;
        public SurfaceKind Kind;
        public float Score;
        public int VolumeIndex;
    }

    /// <summary>
    /// Everything gameplay needs to know about a room, derived once after the scan.
    /// Built from an <see cref="ArenaRoom"/> and nothing else, so the identical analysis
    /// runs on a real scanned room, a procedural test room, and a replayed JSON capture.
    /// </summary>
    public sealed class RoomAnalysis
    {
        public ArenaRoom Room { get; private set; }
        public FloorGrid Grid { get; private set; }

        public float FloorArea { get; private set; }
        public float ClearFloorArea { get; private set; }
        public float CeilingHeight { get; private set; }
        public float InscribedRadius { get; private set; }
        public Vector3 InscribedCenter { get; private set; }

        public List<CoverSpot> Cover { get; } = new List<CoverSpot>();
        public List<BreachSite> Breaches { get; } = new List<BreachSite>();
        public List<SupplySite> Supplies { get; } = new List<SupplySite>();

        public RoomSizeClass SizeClass { get; private set; }

        /// <summary>Concurrent-enemy ceiling for this room. Scaled again by wave and player count.</summary>
        public int MaxConcurrentEnemies => SizeClass switch
        {
            RoomSizeClass.Tight => 3,
            RoomSizeClass.Small => 4,
            RoomSizeClass.Medium => 6,
            _ => 8,
        };

        /// <summary>Breaches allowed open at once.</summary>
        public int MaxOpenBreaches => FloorArea >= 14f ? 3 : 2;

        public static RoomAnalysis Build(ArenaRoom room, Vector3 playerStart)
        {
            var a = new RoomAnalysis { Room = room };
            a.CeilingHeight = room.CeilingHeight;
            a.FloorArea = RoomGeometry.Area(room.FloorPolygon);
            a.ClearFloorArea = RoomGeometry.ClearFloorArea(room.FloorPolygon, room.FloorObstacles);

            a.InscribedRadius = RoomGeometry.LargestInscribedCircle(
                room.FloorPolygon, room.FloorObstacles, out var ic);
            a.InscribedCenter = new Vector3(ic.x, room.FloorY, ic.y);

            a.SizeClass =
                a.ClearFloorArea < 6f ? RoomSizeClass.Tight :
                a.ClearFloorArea < 8f ? RoomSizeClass.Small :
                a.ClearFloorArea < 14f ? RoomSizeClass.Medium : RoomSizeClass.Large;

            a.Grid = FloorGrid.Build(room);
            a.BuildCover();
            a.BuildBreaches(playerStart);
            a.BuildSupplies(playerStart);
            return a;
        }

        public static CoverClass Classify(float topHeightAboveFloor)
        {
            if (topHeightAboveFloor < 0.2f) return CoverClass.None;
            if (topHeightAboveFloor < 0.5f) return CoverClass.Low;
            if (topHeightAboveFloor <= 1.1f) return CoverClass.Mid;
            return CoverClass.High;
        }

        void BuildCover()
        {
            Cover.Clear();
            foreach (var v in Room.Volumes)
            {
                if (!v.Kind.IsCoverCandidate()) continue;
                // You cannot hide behind something bolted to the wall with open air
                // beneath it - a mounted television is scenery, not cover.
                if (!v.IsFloorStanding(Room.FloorY)) continue;

                float top = v.TopY - Room.FloorY;
                var cls = Classify(top);
                if (cls == CoverClass.None) continue;
                // Something too narrow to hide behind is not cover, whatever its height.
                if (Mathf.Max(v.Size.x, v.Size.z) < 0.4f) continue;
                Cover.Add(new CoverSpot { Volume = v, Class = cls, TopHeight = top });
            }
        }

        /// <summary>
        /// Scores every wall for its suitability as a breach point. A breach needs floor
        /// in front of it or invaders walk straight into furniture, and breaches must be
        /// spread out or every wave arrives from the same corner.
        /// </summary>
        void BuildBreaches(Vector3 playerStart)
        {
            Breaches.Clear();
            const float minClearance = 0.8f;

            for (int i = 0; i < Room.Planes.Length; i++)
            {
                var p = Room.Planes[i];
                if (p.Kind != SurfaceKind.WallFace) continue;
                if (p.Width < 0.9f || p.Height < 1.6f) continue;

                // Sample across the wall; a wide wall can host more than one breach.
                int samples = Mathf.Clamp(Mathf.FloorToInt(p.Width / 0.9f), 1, 5);
                for (int s = 0; s < samples; s++)
                {
                    float u = samples == 1 ? 0f : (s / (float)(samples - 1)) - 0.5f;
                    // Breaches sit at chest height so invaders step out, not fall out.
                    var pos = p.PointAt(u * 0.8f, 0f);
                    pos.y = Room.FloorY + 1.0f;

                    float clear = FloorClearanceInFront(pos, p.Normal);
                    if (clear < minClearance) continue;

                    float distToPlayer = Vector3.Distance(
                        new Vector3(pos.x, 0f, pos.z), new Vector3(playerStart.x, 0f, playerStart.z));

                    // Reward space in front and a bit of distance; punish spawning on top of the player.
                    float score = clear * 1.4f + Mathf.Clamp(distToPlayer, 0f, 5f) * 0.6f + p.Area * 0.05f;
                    if (distToPlayer < 1.2f) score -= 100f;

                    Breaches.Add(new BreachSite
                    {
                        Position = pos,
                        Normal = p.Normal,
                        PlaneIndex = i,
                        Clearance = clear,
                        Score = score,
                    });
                }
            }

            Breaches.RemoveAll(b => b.Score < 0f);
            Breaches.Sort((x, y) => y.Score.CompareTo(x.Score));
        }

        /// <summary>Walks outward from a wall until the floor stops being walkable.</summary>
        float FloorClearanceInFront(Vector3 wallPoint, Vector3 inward, float max = 2.5f)
        {
            var origin = new Vector3(wallPoint.x, Room.FloorY, wallPoint.z);
            var dir = new Vector3(inward.x, 0f, inward.z).normalized;
            float step = 0.1f;
            float d = 0f;
            while (d < max)
            {
                d += step;
                var p = origin + dir * d;
                if (!Room.IsInsideFloor(p)) return d - step;
                foreach (var v in Room.FloorObstacles)
                {
                    if (v.ContainsHorizontal(new Vector3(p.x, v.Center.y, p.z))) return d - step;
                }
            }
            return max;
        }

        /// <summary>
        /// Ammo caches go on real horizontal surfaces. Scoring favours surfaces that are
        /// reachable, big enough to read as a shelf, and spread around the room so the
        /// player keeps walking to different furniture between waves.
        /// </summary>
        void BuildSupplies(Vector3 playerStart)
        {
            Supplies.Clear();
            for (int i = 0; i < Room.Volumes.Length; i++)
            {
                var v = Room.Volumes[i];
                if (!v.Kind.IsSupplySurface()) continue;
                if (v.FootprintArea < 0.25f) continue;

                float top = v.TopY - Room.FloorY;
                // Above shoulder height or below shin height is awkward to reach.
                if (top < 0.25f || top > 1.4f) continue;

                var pos = v.TopCenter + Vector3.up * 0.04f;
                float dist = Vector3.Distance(
                    new Vector3(pos.x, 0f, pos.z), new Vector3(playerStart.x, 0f, playerStart.z));

                float score = v.FootprintArea * 2f + Mathf.Clamp(dist, 0f, 4f) * 0.5f;
                if (v.Kind == SurfaceKind.Table) score += 1.0f; // reads best on camera

                Supplies.Add(new SupplySite
                {
                    Position = pos,
                    Kind = v.Kind,
                    Score = score,
                    VolumeIndex = i,
                });
            }
            Supplies.Sort((x, y) => y.Score.CompareTo(x.Score));
        }

        /// <summary>
        /// Picks breaches for a wave: highest scoring first, but never two within
        /// <paramref name="minSpread"/> of each other, and never within 1.2 m of the player.
        /// </summary>
        public List<BreachSite> SelectBreaches(int count, Vector3 playerPos, float minSpread = 1.5f)
        {
            var chosen = new List<BreachSite>(count);
            foreach (var b in Breaches)
            {
                if (chosen.Count >= count) break;
                if (Vector3.Distance(Flat(b.Position), Flat(playerPos)) < 1.2f) continue;

                bool tooClose = false;
                foreach (var c in chosen)
                {
                    if (Vector3.Distance(Flat(b.Position), Flat(c.Position)) < minSpread)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (!tooClose) chosen.Add(b);
            }

            // A cramped room may not offer enough spread; relax rather than spawn nothing.
            if (chosen.Count == 0 && Breaches.Count > 0) chosen.Add(Breaches[0]);
            return chosen;
        }

        /// <summary>Cover that currently shields <paramref name="head"/> from <paramref name="threat"/>.</summary>
        public CoverSpot CoverProtecting(Vector3 head, Vector3 threat)
        {
            foreach (var c in Cover)
            {
                if (c.IsBurned) continue;
                // Head must be below the top of the cover to actually be hidden.
                if (head.y > Room.FloorY + c.TopHeight + 0.05f) continue;
                if (SegmentIntersectsVolume(head, threat, c.Volume)) return c;
            }
            return null;
        }

        /// <summary>Slab test against a yaw-rotated box.</summary>
        public static bool SegmentIntersectsVolume(Vector3 a, Vector3 b, RoomVolume v)
        {
            var la = v.ToLocal(a);
            var lb = v.ToLocal(b);
            var dir = lb - la;
            var h = v.Size * 0.5f;

            float tMin = 0f, tMax = 1f;
            for (int axis = 0; axis < 3; axis++)
            {
                float o = la[axis], d = dir[axis], lo = -h[axis], hi = h[axis];
                if (Mathf.Abs(d) < 1e-6f)
                {
                    if (o < lo || o > hi) return false;
                    continue;
                }
                float t1 = (lo - o) / d, t2 = (hi - o) / d;
                if (t1 > t2) (t1, t2) = (t2, t1);
                tMin = Mathf.Max(tMin, t1);
                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
            return true;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
