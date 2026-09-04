using UnityEngine;

namespace Arena.Core.AI
{
    public enum Difficulty
    {
        /// <summary>The one to hand a client. Readable, forgiving, still a fight.</summary>
        Medium = 0,
        /// <summary>Coordinated, predictive, unforgiving. For someone who has played it.</summary>
        Hard = 1,
    }

    /// <summary>
    /// Every number that separates Medium from Hard, in one place.
    ///
    /// Difficulty here is mostly *behavioural*, not statistical. Inflating enemy health
    /// makes a fight longer, not harder, and it reads as spongy. What actually raises the
    /// pressure is the AI reacting sooner, remembering longer, spreading out around you,
    /// flanking rather than queueing, and pinning you in cover while someone else moves.
    /// So the health and damage multipliers stay modest and the perception, coordination
    /// and tactics numbers do the work.
    /// </summary>
    public sealed class DifficultyProfile
    {
        public Difficulty Level { get; private set; }
        public string Name { get; private set; }
        public string Blurb { get; private set; }

        // ---- Perception ----

        /// <summary>Seconds between seeing the player and acting on it.</summary>
        public float ReactionTime;
        /// <summary>How long a lost target is still hunted at its last known position.</summary>
        public float MemoryDuration;
        /// <summary>Cone half-angle, degrees. Wider means harder to approach unseen.</summary>
        public float FieldOfView;
        /// <summary>Metres a gunshot carries as an audible cue.</summary>
        public float HearingRadius;

        // ---- Marksmanship ----

        /// <summary>0..1. Fraction of shots that are aimed rather than scattered.</summary>
        public float Accuracy;
        /// <summary>Maximum aim error in degrees when a shot is not accurate.</summary>
        public float MaxAimError;
        /// <summary>Leads a moving target instead of firing where it already was.</summary>
        public bool PredictsMovement;
        /// <summary>Seconds of telegraph before a ranged attack lands.</summary>
        public float AttackWindup;
        public float AttackInterval;

        // ---- Tactics ----

        /// <summary>0..1 chance of taking a flanking route instead of a direct one.</summary>
        public float FlankChance;
        /// <summary>Fires at the edge of the player's cover to keep them pinned.</summary>
        public bool Suppresses;
        /// <summary>Breaks off to find fresh cover after taking this fraction of its health.</summary>
        public float RetreatHealthFraction;
        /// <summary>
        /// 0..1. How strongly the squad spreads around the player instead of queueing up
        /// from one direction. The single biggest contributor to feeling outplayed.
        /// </summary>
        public float Coordination;
        /// <summary>Minimum angular separation between attackers, degrees, at full coordination.</summary>
        public float DesiredSeparationAngle;

        // ---- Statistics (kept deliberately mild) ----

        public float HealthMultiplier;
        public float DamageMultiplier;
        public float SpeedMultiplier;
        /// <summary>Scales the wave spend, so Hard sends more rather than tougher.</summary>
        public float BudgetMultiplier;
        public float ConcurrencyMultiplier;

        public static DifficultyProfile For(Difficulty level) =>
            level == Difficulty.Hard ? Hard() : Medium();

        /// <summary>
        /// Medium. Enemies see you, take cover and occasionally flank, but they give you
        /// time to react and they do not gang up. This is the setting to demo on.
        /// </summary>
        public static DifficultyProfile Medium() => new DifficultyProfile
        {
            Level = Difficulty.Medium,
            Name = "MEDIUM",
            Blurb = "They use your room. You get time to think.",

            ReactionTime = 0.75f,
            MemoryDuration = 3.0f,
            FieldOfView = 100f,
            HearingRadius = 6f,

            Accuracy = 0.55f,
            MaxAimError = 9f,
            PredictsMovement = false,
            AttackWindup = 0.70f,
            AttackInterval = 2.4f,

            FlankChance = 0.25f,
            Suppresses = false,
            RetreatHealthFraction = 0.5f,
            Coordination = 0.35f,
            DesiredSeparationAngle = 50f,

            HealthMultiplier = 1.0f,
            DamageMultiplier = 1.0f,
            SpeedMultiplier = 1.0f,
            BudgetMultiplier = 1.0f,
            ConcurrencyMultiplier = 1.0f,
        };

        /// <summary>
        /// Hard. They react fast, hunt you after you break line of sight, surround you
        /// rather than queue, lead your movement, and pin you in cover while another one
        /// moves on your flank.
        /// </summary>
        public static DifficultyProfile Hard() => new DifficultyProfile
        {
            Level = Difficulty.Hard,
            Name = "HARD",
            Blurb = "They surround you, pin you, and hunt you when you hide.",

            ReactionTime = 0.28f,
            MemoryDuration = 8.0f,
            FieldOfView = 140f,
            HearingRadius = 12f,

            Accuracy = 0.88f,
            MaxAimError = 3.5f,
            PredictsMovement = true,
            AttackWindup = 0.45f,
            AttackInterval = 1.5f,

            FlankChance = 0.7f,
            Suppresses = true,
            RetreatHealthFraction = 0.35f,
            Coordination = 1.0f,
            DesiredSeparationAngle = 85f,

            HealthMultiplier = 1.25f,
            DamageMultiplier = 1.35f,
            SpeedMultiplier = 1.15f,
            BudgetMultiplier = 1.4f,
            ConcurrencyMultiplier = 1.35f,
        };

        /// <summary>Aim direction after applying this profile's marksmanship.</summary>
        public Vector3 ApplyAimError(Vector3 idealDirection, System.Random rng)
        {
            if (rng.NextDouble() < Accuracy) return idealDirection.normalized;

            float yaw = (float)(rng.NextDouble() * 2.0 - 1.0) * MaxAimError;
            float pitch = (float)(rng.NextDouble() * 2.0 - 1.0) * MaxAimError;
            return (Quaternion.Euler(pitch, yaw, 0f) * idealDirection).normalized;
        }

        /// <summary>
        /// Where to shoot at a moving target. On Medium this is just the target; on Hard
        /// it is where the target will be, which is what makes strafing stop working.
        /// </summary>
        public Vector3 PredictAimPoint(Vector3 targetPos, Vector3 targetVelocity, float projectileTravelTime)
        {
            if (!PredictsMovement) return targetPos;
            return targetPos + targetVelocity * projectileTravelTime;
        }
    }
}
