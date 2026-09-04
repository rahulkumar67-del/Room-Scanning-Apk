using System.Collections.Generic;
using UnityEngine;

namespace Arena.Core.AI
{
    /// <summary>What one member has been told to do this engagement.</summary>
    public enum SquadRole
    {
        /// <summary>Close directly. The pressure that stops the player standing still.</summary>
        Assault,
        /// <summary>Take a wide route to a different bearing and attack from there.</summary>
        Flanker,
        /// <summary>Hold at range and keep the player pinned so a flanker can move.</summary>
        Suppressor,
    }

    /// <summary>
    /// Shared tactical state for everything currently alive.
    ///
    /// This is the component that makes a fight feel authored rather than incidental. On
    /// its own, every enemy running the same "walk at the player" logic produces a queue -
    /// they arrive one at a time along the same line and get shot one at a time. The squad
    /// brain assigns each member a bearing to attack from and a role to play, so the same
    /// three enemies arrive from three sides with one of them holding you down.
    ///
    /// Pure logic: it holds bearings and roles, not GameObjects, so a whole engagement can
    /// be asserted in a unit test.
    /// </summary>
    public sealed class SquadBrain
    {
        readonly DifficultyProfile _profile;
        readonly System.Random _rng;

        /// <summary>Bearing in degrees around the player that each member is claiming.</summary>
        readonly Dictionary<int, float> _claimedBearings = new Dictionary<int, float>();
        readonly Dictionary<int, SquadRole> _roles = new Dictionary<int, SquadRole>();

        /// <summary>Members currently suppressing. At most one, so the player is never fully pinned.</summary>
        int _suppressorId = -1;
        int _flankerCount;

        public SquadBrain(DifficultyProfile profile, int seed = 0)
        {
            _profile = profile;
            _rng = new System.Random(seed);
        }

        public int MemberCount => _roles.Count;
        public IReadOnlyDictionary<int, SquadRole> Roles => _roles;

        /// <summary>
        /// Registers a new arrival and gives it a job.
        ///
        /// Roles are rationed rather than rolled independently: at most one suppressor,
        /// and flankers capped at roughly half the squad, so the group always contains
        /// someone actually coming at the player. Independent rolls produce three
        /// flankers circling an empty room.
        /// </summary>
        public SquadRole Join(int id, Vector3 selfPosition, Vector3 playerPosition, bool canSuppress)
        {
            if (_roles.TryGetValue(id, out var existing)) return existing;

            var role = ChooseRole(id, canSuppress);
            _roles[id] = role;
            if (role == SquadRole.Suppressor) _suppressorId = id;
            if (role == SquadRole.Flanker) _flankerCount++;

            _claimedBearings[id] = ChooseBearing(id, selfPosition, playerPosition, role);
            return role;
        }

        SquadRole ChooseRole(int id, bool canSuppress)
        {
            // Someone must always be applying direct pressure.
            if (_roles.Count == 0) return SquadRole.Assault;

            if (canSuppress && _profile.Suppresses && _suppressorId < 0 && _roles.Count >= 2)
                return SquadRole.Suppressor;

            bool flankRoomLeft = _flankerCount < Mathf.Max(1, _roles.Count / 2 + 1);
            if (flankRoomLeft && _rng.NextDouble() < _profile.FlankChance)
                return SquadRole.Flanker;

            return SquadRole.Assault;
        }

        /// <summary>
        /// Picks a bearing around the player that is as far as possible from the ones
        /// already claimed, subject to how coordinated this difficulty is.
        ///
        /// On Medium the spread is loose, so enemies still bunch up somewhat and the
        /// player can back into a corner. On Hard they genuinely surround.
        /// </summary>
        float ChooseBearing(int id, Vector3 selfPosition, Vector3 playerPosition, SquadRole role)
        {
            float natural = BearingOf(selfPosition, playerPosition);

            // Uncoordinated enemies simply attack from wherever they happen to be.
            if (_profile.Coordination <= 0.01f || _claimedBearings.Count == 0) return natural;

            float desired = _profile.DesiredSeparationAngle * _profile.Coordination;

            // Sample candidate bearings and keep the one furthest from every claim.
            float bestBearing = natural;
            float bestClearance = -1f;

            for (int i = 0; i < 24; i++)
            {
                float candidate = i * 15f;

                // A flanker is meant to go the long way round; an assault should not be
                // dragged far from the direct line or it stops applying pressure.
                float pull = role == SquadRole.Flanker ? 0.15f : 0.6f;
                float deviation = Mathf.Abs(Mathf.DeltaAngle(candidate, natural));
                if (deviation > 180f * (1f - pull) + 30f) continue;

                float clearance = MinAngularDistanceToClaims(candidate, id);
                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    bestBearing = candidate;
                }
            }

            // Already well separated: no need to march anywhere.
            if (MinAngularDistanceToClaims(natural, id) >= desired) return natural;

            // Blend toward the free bearing by how coordinated we are.
            return Mathf.LerpAngle(natural, bestBearing, _profile.Coordination);
        }

        float MinAngularDistanceToClaims(float bearing, int excludingId)
        {
            float best = 360f;
            foreach (var kv in _claimedBearings)
            {
                if (kv.Key == excludingId) continue;
                best = Mathf.Min(best, Mathf.Abs(Mathf.DeltaAngle(bearing, kv.Value)));
            }
            return best;
        }

        /// <summary>The world position this member should attack from, at its assigned bearing.</summary>
        public Vector3 DesiredAttackPosition(int id, Vector3 playerPosition, float range)
        {
            float bearing = _claimedBearings.TryGetValue(id, out var b)
                ? b
                : BearingOf(Vector3.zero, playerPosition);

            float rad = bearing * Mathf.Deg2Rad;
            return playerPosition + new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * range;
        }

        public SquadRole RoleOf(int id) => _roles.TryGetValue(id, out var r) ? r : SquadRole.Assault;

        public float BearingFor(int id) => _claimedBearings.TryGetValue(id, out var b) ? b : 0f;

        /// <summary>Frees the dead member's bearing and role for whoever arrives next.</summary>
        public void Leave(int id)
        {
            if (_roles.TryGetValue(id, out var role))
            {
                if (role == SquadRole.Flanker) _flankerCount = Mathf.Max(0, _flankerCount - 1);
                if (id == _suppressorId) _suppressorId = -1;
            }
            _roles.Remove(id);
            _claimedBearings.Remove(id);
        }

        public void Clear()
        {
            _roles.Clear();
            _claimedBearings.Clear();
            _suppressorId = -1;
            _flankerCount = 0;
        }

        /// <summary>Compass bearing from the player to a point, degrees, 0 = +Z.</summary>
        public static float BearingOf(Vector3 from, Vector3 player)
        {
            var d = from - player;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) return 0f;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Widest angular gap between claimed bearings. A low value means the squad has
        /// surrounded the player; a high one means they are all on one side. Used by the
        /// tests to assert that coordination actually spreads them out.
        /// </summary>
        public float LargestUncoveredArc()
        {
            if (_claimedBearings.Count < 2) return 360f;

            var bearings = new List<float>(_claimedBearings.Values);
            bearings.Sort();

            float widest = 0f;
            for (int i = 0; i < bearings.Count; i++)
            {
                float next = i == bearings.Count - 1 ? bearings[0] + 360f : bearings[i + 1];
                widest = Mathf.Max(widest, next - bearings[i]);
            }
            return widest;
        }
    }
}
