using System.Collections.Generic;
using Arena.Core.Room;
using UnityEngine;

namespace Arena.Core.AI
{
    /// <summary>A candidate place to stand, and why.</summary>
    public readonly struct TacticalSpot
    {
        public readonly Vector3 Position;
        public readonly float Score;
        /// <summary>The furniture providing cover here, if any.</summary>
        public readonly CoverSpot Cover;

        public TacticalSpot(Vector3 position, float score, CoverSpot cover)
        {
            Position = position;
            Score = score;
            Cover = cover;
        }
    }

    /// <summary>
    /// Chooses where an enemy should stand, using the player's actual furniture.
    ///
    /// This is the half of the AI that would be impossible without the room scan. Every
    /// query here is answered from the cover map and the walkable grid, so the tactics an
    /// enemy displays are specific to the room it is fighting in - it flanks around the
    /// player's real sofa and shoots from behind their real shelf.
    ///
    /// All pure functions over <see cref="RoomAnalysis"/>, so they are unit tested against
    /// procedural rooms without a scene.
    /// </summary>
    public static class TacticalPositions
    {
        /// <summary>
        /// Best place to shoot the player from: has line of sight to them, and something
        /// solid covering the approach. Scored, not first-match, so the choice degrades
        /// gracefully in a room with poor cover instead of returning nothing.
        /// </summary>
        public static bool TryFindFiringPosition(
            RoomAnalysis analysis,
            Vector3 self,
            Vector3 player,
            float preferredRange,
            out TacticalSpot spot)
        {
            spot = default;
            var best = new TacticalSpot(Vector3.zero, float.MinValue, null);
            bool found = false;

            foreach (var cover in analysis.Cover)
            {
                if (cover.IsBurned) continue;

                // Stand at the edge of the furniture rather than behind its centre, so
                // there is a firing line past it instead of a wall of sofa.
                foreach (var candidate in EdgePositions(cover, player, analysis.Room.FloorY))
                {
                    if (!analysis.Grid.IsWalkable(candidate)) continue;

                    float range = Flat(candidate - player).magnitude;
                    if (range < 1.2f) continue;

                    float rangeScore = -Mathf.Abs(range - preferredRange);
                    float travelScore = -Flat(candidate - self).magnitude * 0.35f;
                    float coverScore = cover.Class == CoverClass.High ? 2.5f
                                     : cover.Class == CoverClass.Mid ? 1.5f : 0.5f;

                    float score = rangeScore + travelScore + coverScore;
                    if (score <= best.Score) continue;

                    best = new TacticalSpot(candidate, score, cover);
                    found = true;
                }
            }

            if (found) spot = best;
            return found;
        }

        /// <summary>
        /// A walkable point at the given bearing and range from the player, used to
        /// realise a squad assignment. Sweeps outward from the ideal bearing rather than
        /// failing, so a cramped room still yields something usable.
        /// </summary>
        public static bool TryFindPositionOnBearing(
            RoomAnalysis analysis,
            Vector3 player,
            float bearingDegrees,
            float range,
            out Vector3 position)
        {
            // Try the exact bearing first, then progressively wider offsets, then shorter
            // ranges. In a small room the ideal ring simply may not exist.
            for (float rangeScale = 1f; rangeScale >= 0.5f; rangeScale -= 0.25f)
            {
                for (float offset = 0f; offset <= 90f; offset += 15f)
                {
                    foreach (float sign in Signs(offset))
                    {
                        float bearing = bearingDegrees + offset * sign;
                        float rad = bearing * Mathf.Deg2Rad;
                        var candidate = player +
                            new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * (range * rangeScale);
                        candidate.y = analysis.Room.FloorY;

                        if (!analysis.Room.IsInsideFloor(candidate)) continue;
                        if (!analysis.Grid.IsWalkable(candidate)) continue;

                        position = candidate;
                        return true;
                    }
                }
            }

            position = player;
            return false;
        }

        static IEnumerable<float> Signs(float offset)
        {
            yield return 1f;
            if (offset > 0f) yield return -1f;
        }

        /// <summary>
        /// Where to stand to be hidden from the player. The mirror of the player's own
        /// cover logic, used when an enemy is hurt and breaks off.
        /// </summary>
        public static bool TryFindConcealment(
            RoomAnalysis analysis, Vector3 self, Vector3 player, out TacticalSpot spot)
        {
            spot = default;
            var best = new TacticalSpot(Vector3.zero, float.MinValue, null);
            bool found = false;

            // Sample an arc of positions behind each piece of furniture and keep the ones
            // that genuinely block the sightline, rather than trusting a single point
            // opposite the player. Real rooms push furniture against walls, so the one
            // ideal spot is usually outside the room while a usable one sits beside it.
            var eye = new Vector3(player.x, analysis.Room.FloorY + 1.6f, player.z);

            foreach (var cover in analysis.Cover)
            {
                if (cover.IsBurned) continue;
                if (cover.Class == CoverClass.Low) continue; // will not hide a standing body

                foreach (var candidate in ConcealmentCandidates(cover, player, analysis.Room.FloorY))
                {
                    if (!analysis.Room.IsInsideFloor(candidate)) continue;
                    if (!analysis.Grid.IsWalkable(candidate)) continue;
                    if (Flat(candidate - player).magnitude < 1.5f) continue;

                    // The test that matters: is the body actually hidden from the player?
                    var body = new Vector3(candidate.x, analysis.Room.FloorY + 0.5f, candidate.z);
                    if (!RoomAnalysis.SegmentIntersectsVolume(body, eye, cover.Volume)) continue;

                    float score = -Flat(candidate - self).magnitude
                                  + (cover.Class == CoverClass.High ? 2f : 1f);

                    if (score <= best.Score) continue;
                    best = new TacticalSpot(candidate, score, cover);
                    found = true;
                }
            }

            if (found) spot = best;
            return found;
        }

        /// <summary>
        /// Positions on the far side of a piece of furniture, fanned out so a sofa shoved
        /// against a wall still offers somewhere to tuck in beside it.
        /// </summary>
        static IEnumerable<Vector3> ConcealmentCandidates(CoverSpot cover, Vector3 player, float floorY)
        {
            var centre = new Vector3(cover.Volume.Center.x, floorY, cover.Volume.Center.z);
            var away = Flat(centre - player);
            if (away.sqrMagnitude < 1e-4f) away = Vector3.forward;
            away.Normalize();

            foreach (float angle in new[] { 0f, 25f, -25f, 50f, -50f, 75f, -75f })
            {
                var dir = Quaternion.Euler(0f, angle, 0f) * away;
                float depth = cover.ExtentAlong(dir);
                yield return centre + dir * (depth + 0.4f);
            }
        }

        /// <summary>
        /// Point on the edge of the player's cover to shoot at while suppressing.
        ///
        /// Firing at the silhouette rather than at the player is what makes the furniture
        /// visibly part of the fight: sparks walk along the top of the real sofa and the
        /// player understands they are pinned, without ever being hit through it.
        /// </summary>
        public static Vector3 SuppressionPoint(CoverSpot cover, Vector3 player, float floorY)
        {
            var top = new Vector3(
                cover.Volume.Center.x,
                floorY + cover.TopHeight,
                cover.Volume.Center.z);

            // Bias toward the side the player is on, so the fire looks aimed at them.
            var lateral = Flat(player - cover.Volume.Center);
            if (lateral.sqrMagnitude > 1e-4f)
            {
                float halfWidth = Mathf.Max(cover.Volume.Size.x, cover.Volume.Size.z) * 0.5f;
                top += lateral.normalized * Mathf.Min(halfWidth, 0.4f);
            }
            return top;
        }

        /// <summary>Positions just past each end of a piece of furniture, facing the player.</summary>
        static IEnumerable<Vector3> EdgePositions(CoverSpot cover, Vector3 player, float floorY)
        {
            var v = cover.Volume;
            var centre = new Vector3(v.Center.x, floorY, v.Center.z);

            var toPlayer = Flat(player - centre);
            if (toPlayer.sqrMagnitude < 1e-4f) toPlayer = Vector3.forward;
            toPlayer.Normalize();

            var side = Vector3.Cross(Vector3.up, toPlayer);
            float halfWidth = Mathf.Max(v.Size.x, v.Size.z) * 0.5f;
            float standoff = halfWidth + 0.35f;

            yield return centre + side * standoff;
            yield return centre - side * standoff;
            // And tucked directly behind, for a peek rather than a lean.
            yield return centre - toPlayer * (halfWidth + 0.4f);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
