using Arena.Core.Room;
using UnityEngine;

namespace Arena.Core.AI
{
    public enum Awareness
    {
        /// <summary>Has never seen the player. Moves toward the room's likely centre.</summary>
        Unaware,
        /// <summary>Heard something, or lost sight. Hunts the last known position.</summary>
        Searching,
        /// <summary>Sees the player right now.</summary>
        Engaged,
    }

    /// <summary>
    /// What one enemy knows about the player, and how stale that knowledge is.
    ///
    /// Memory is the thing that makes hiding interesting. Without it, breaking line of
    /// sight teleports you to safety and cover becomes an on/off switch; with it, ducking
    /// behind the sofa buys you seconds while something walks around to look, which is a
    /// far better reason to keep moving.
    ///
    /// Pure logic with an injected clock, so an engagement can be simulated in a test.
    /// </summary>
    public sealed class EnemyPerception
    {
        readonly DifficultyProfile _profile;

        public Awareness State { get; private set; } = Awareness.Unaware;
        /// <summary>Where the player was last seen or heard. Only meaningful when not Unaware.</summary>
        public Vector3 LastKnownPosition { get; private set; }
        /// <summary>Player velocity at the moment of last sighting, for lead prediction.</summary>
        public Vector3 LastKnownVelocity { get; private set; }
        /// <summary>Seconds since the player was last actually seen.</summary>
        public float TimeSinceSeen { get; private set; } = float.MaxValue;
        /// <summary>True once the reaction delay has elapsed and the enemy may act.</summary>
        public bool CanAct { get; private set; }

        float _sightedFor;

        public EnemyPerception(DifficultyProfile profile)
        {
            _profile = profile;
        }

        /// <summary>
        /// Advances perception one frame.
        /// <paramref name="hasLineOfSight"/> comes from the caller because only it can
        /// test against the room's real geometry.
        /// </summary>
        public void Tick(
            float deltaTime,
            Vector3 selfPosition,
            Vector3 selfForward,
            Vector3 playerPosition,
            Vector3 playerVelocity,
            bool hasLineOfSight)
        {
            bool sees = hasLineOfSight && WithinViewCone(selfPosition, selfForward, playerPosition);

            if (sees)
            {
                TimeSinceSeen = 0f;
                LastKnownPosition = playerPosition;
                LastKnownVelocity = playerVelocity;

                _sightedFor += deltaTime;
                State = Awareness.Engaged;
                // The reaction delay is what makes Medium survivable and Hard alarming.
                CanAct = _sightedFor >= _profile.ReactionTime;
                return;
            }

            _sightedFor = 0f;
            CanAct = false;

            if (State == Awareness.Unaware) return;

            TimeSinceSeen += deltaTime;
            State = TimeSinceSeen <= _profile.MemoryDuration
                ? Awareness.Searching
                : Awareness.Unaware;
        }

        /// <summary>
        /// A gunshot. Loud enough and close enough, and the enemy knows roughly where you
        /// are even with no line of sight - so shooting from behind cover has a cost.
        /// </summary>
        public void HearNoise(Vector3 origin, Vector3 selfPosition, float loudness = 1f)
        {
            float radius = _profile.HearingRadius * Mathf.Clamp01(loudness);
            if (Vector3.Distance(origin, selfPosition) > radius) return;

            if (State == Awareness.Engaged) return; // already has better information

            LastKnownPosition = origin;
            LastKnownVelocity = Vector3.zero;
            TimeSinceSeen = 0f;
            State = Awareness.Searching;
        }

        /// <summary>Being shot always reveals the shooter's rough direction.</summary>
        public void TakeHitFrom(Vector3 origin)
        {
            LastKnownPosition = origin;
            TimeSinceSeen = 0f;
            if (State != Awareness.Engaged) State = Awareness.Searching;
        }

        bool WithinViewCone(Vector3 selfPosition, Vector3 selfForward, Vector3 target)
        {
            var to = target - selfPosition;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return true;

            var fwd = new Vector3(selfForward.x, 0f, selfForward.z);
            if (fwd.sqrMagnitude < 1e-4f) return true;

            float angle = Vector3.Angle(fwd, to);
            return angle <= _profile.FieldOfView * 0.5f;
        }

        /// <summary>
        /// Where to aim now: the live position when engaged, otherwise the stale one.
        /// Shooting at a remembered position is how a miss reads as the enemy being
        /// wrong rather than the game being unfair.
        /// </summary>
        public Vector3 AimTarget(Vector3 livePlayerPosition) =>
            State == Awareness.Engaged ? livePlayerPosition : LastKnownPosition;

        /// <summary>Test seam: force a known state without simulating an engagement.</summary>
        public void ForceState(Awareness state, Vector3 lastKnown, bool canAct)
        {
            State = state;
            LastKnownPosition = lastKnown;
            CanAct = canAct;
            TimeSinceSeen = state == Awareness.Engaged ? 0f : 0.1f;
        }
    }
}
