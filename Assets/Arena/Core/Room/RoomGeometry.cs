using System.Collections.Generic;
using UnityEngine;

namespace Arena.Core.Room
{
    /// <summary>
    /// Pure geometry helpers for room analysis. No scene dependencies, no side effects,
    /// deterministic - so all of this is covered by headless EditMode tests.
    /// Polygons are XZ (Vector2.x = world x, Vector2.y = world z) and assumed simple.
    /// </summary>
    public static class RoomGeometry
    {
        /// <summary>Signed area; positive when the winding is counter-clockwise.</summary>
        public static float SignedArea(IReadOnlyList<Vector2> poly)
        {
            if (poly == null || poly.Count < 3) return 0f;
            float a = 0f;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                a += (poly[j].x * poly[i].y) - (poly[i].x * poly[j].y);
            return a * 0.5f;
        }

        public static float Area(IReadOnlyList<Vector2> poly) => Mathf.Abs(SignedArea(poly));

        /// <summary>Crossing-number test. Points exactly on an edge may fall either way.</summary>
        public static bool PointInPolygon(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y))
                {
                    float t = (p.y - a.y) / (b.y - a.y);
                    if (p.x < a.x + t * (b.x - a.x)) inside = !inside;
                }
            }
            return inside;
        }

        public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-9f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Shortest distance from a point to the polygon boundary, always non-negative.</summary>
        public static float DistanceToBoundary(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            if (poly == null || poly.Count < 2) return 0f;
            float best = float.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                best = Mathf.Min(best, DistanceToSegment(p, poly[j], poly[i]));
            return best;
        }

        /// <summary>
        /// Signed clearance: positive inside the polygon (distance to the nearest wall),
        /// negative outside. This is the field the inscribed-circle search maximises.
        /// </summary>
        public static float SignedClearance(Vector2 p, IReadOnlyList<Vector2> poly)
        {
            float d = DistanceToBoundary(p, poly);
            return PointInPolygon(p, poly) ? d : -d;
        }

        public static void Bounds(IReadOnlyList<Vector2> poly, out Vector2 min, out Vector2 max)
        {
            if (poly == null || poly.Count == 0) { min = max = Vector2.zero; return; }
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in poly) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        }

        /// <summary>
        /// Clearance to the nearest wall or furniture footprint. Negative when the point is
        /// outside the room or inside a piece of furniture.
        /// </summary>
        public static float ObstacleAwareClearance(
            Vector2 p, IReadOnlyList<Vector2> poly, IReadOnlyList<RoomVolume> obstacles)
        {
            float c = SignedClearance(p, poly);
            if (c <= 0f) return c;
            if (obstacles == null) return c;

            for (int i = 0; i < obstacles.Count; i++)
            {
                var v = obstacles[i];
                if (!v.Kind.OccupiesFloor()) continue;
                float d = v.HorizontalDistance(new Vector3(p.x, v.Center.y, p.y));
                if (d <= 0f) return -1f;
                if (d < c) c = d;
            }
            return c;
        }

        /// <summary>
        /// Largest circle that fits inside the polygon while avoiding every furniture
        /// footprint. Coarse grid sample, then iterative refinement around the best cell.
        /// This drives the melee-safety gate, so it is built to under-report rather than over.
        /// </summary>
        public static float LargestInscribedCircle(
            IReadOnlyList<Vector2> poly,
            IReadOnlyList<RoomVolume> obstacles,
            out Vector2 center,
            float initialCell = 0.25f)
        {
            center = Vector2.zero;
            if (poly == null || poly.Count < 3) return 0f;

            Bounds(poly, out var min, out var max);
            float bestR = -1f;
            var bestP = (min + max) * 0.5f;

            for (float x = min.x; x <= max.x; x += initialCell)
            {
                for (float y = min.y; y <= max.y; y += initialCell)
                {
                    var p = new Vector2(x, y);
                    float c = ObstacleAwareClearance(p, poly, obstacles);
                    if (c > bestR) { bestR = c; bestP = p; }
                }
            }

            float step = initialCell;
            for (int iter = 0; iter < 6; iter++)
            {
                step *= 0.5f;
                for (int dx = -2; dx <= 2; dx++)
                {
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var p = bestP + new Vector2(dx * step, dy * step);
                        float c = ObstacleAwareClearance(p, poly, obstacles);
                        if (c > bestR) { bestR = c; bestP = p; }
                    }
                }
            }

            center = bestP;
            return Mathf.Max(bestR, 0f);
        }

        /// <summary>
        /// Floor area with furniture footprints removed, by grid sampling. Feeds the
        /// validation gate, so it samples fine enough that a cluttered room is not
        /// reported as more playable than it really is.
        /// </summary>
        public static float ClearFloorArea(
            IReadOnlyList<Vector2> poly,
            IReadOnlyList<RoomVolume> obstacles,
            float cell = 0.05f)
        {
            if (poly == null || poly.Count < 3) return 0f;
            Bounds(poly, out var min, out var max);
            float cellArea = cell * cell;
            float total = 0f;

            for (float x = min.x + cell * 0.5f; x <= max.x; x += cell)
            {
                for (float y = min.y + cell * 0.5f; y <= max.y; y += cell)
                {
                    var p = new Vector2(x, y);
                    if (!PointInPolygon(p, poly)) continue;

                    bool blocked = false;
                    if (obstacles != null)
                    {
                        for (int i = 0; i < obstacles.Count; i++)
                        {
                            var v = obstacles[i];
                            if (!v.Kind.OccupiesFloor()) continue;
                            if (v.ContainsHorizontal(new Vector3(p.x, v.Center.y, p.y)))
                            {
                                blocked = true;
                                break;
                            }
                        }
                    }
                    if (!blocked) total += cellArea;
                }
            }
            return total;
        }

        /// <summary>Rectangular floor polygon, counter-clockwise.</summary>
        public static Vector2[] Rectangle(float width, float depth, Vector2 center = default)
        {
            float hw = width * 0.5f, hd = depth * 0.5f;
            return new[]
            {
                center + new Vector2(-hw, -hd),
                center + new Vector2(hw, -hd),
                center + new Vector2(hw, hd),
                center + new Vector2(-hw, hd),
            };
        }
    }
}
