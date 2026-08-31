using UnityEngine;

namespace Arena.Core.Waves
{
    /// <summary>
    /// Three invader types, and only three.
    ///
    /// Each one exists to punish a different way of standing still, and together they
    /// form the pressure loop the room is built around:
    ///   Crawler punishes staying put,
    ///   Striker punishes standing in the open,
    ///   Wisp punishes hiding behind one piece of furniture forever.
    /// Adding a fourth would be content; these three are the mechanic.
    /// </summary>
    public enum EnemyArchetype
    {
        /// <summary>Fast, floor-bound melee. Numerous and cheap. Keeps the player moving.</summary>
        Crawler = 0,

        /// <summary>Ranged, takes cover behind real furniture. The reason you duck behind your sofa.</summary>
        Striker = 1,

        /// <summary>Hovers near the ceiling and ignores floor cover. Flushes campers out.</summary>
        Wisp = 2,
    }

    /// <summary>Tuning for one archetype. Values live in one place so balance is reviewable.</summary>
    public readonly struct EnemyStats
    {
        public readonly EnemyArchetype Archetype;
        /// <summary>Spawn cost against the wave budget.</summary>
        public readonly int Cost;
        public readonly float MaxHealth;
        public readonly float MoveSpeed;
        /// <summary>Points awarded for a kill, before multipliers.</summary>
        public readonly int Score;
        /// <summary>Height above the floor this enemy operates at.</summary>
        public readonly float HoverHeight;
        /// <summary>Distance it tries to hold from the player. Zero for melee.</summary>
        public readonly float PreferredRange;
        public readonly float DamagePerHit;

        public EnemyStats(EnemyArchetype archetype, int cost, float maxHealth, float moveSpeed,
            int score, float hoverHeight, float preferredRange, float damagePerHit)
        {
            Archetype = archetype;
            Cost = cost;
            MaxHealth = maxHealth;
            MoveSpeed = moveSpeed;
            Score = score;
            HoverHeight = hoverHeight;
            PreferredRange = preferredRange;
            DamagePerHit = damagePerHit;
        }

        public bool IsRanged => PreferredRange > 0.1f;
        /// <summary>Does floor furniture block this enemy, and can it be hidden from?</summary>
        public bool IsGroundBound => HoverHeight < 0.6f;

        public static EnemyStats For(EnemyArchetype a) => a switch
        {
            EnemyArchetype.Crawler => new EnemyStats(
                EnemyArchetype.Crawler, cost: 10, maxHealth: 30f, moveSpeed: 2.2f,
                score: 100, hoverHeight: 0f, preferredRange: 0f, damagePerHit: 8f),

            EnemyArchetype.Striker => new EnemyStats(
                EnemyArchetype.Striker, cost: 25, maxHealth: 60f, moveSpeed: 1.3f,
                score: 250, hoverHeight: 0f, preferredRange: 3.0f, damagePerHit: 12f),

            EnemyArchetype.Wisp => new EnemyStats(
                EnemyArchetype.Wisp, cost: 20, maxHealth: 40f, moveSpeed: 1.0f,
                score: 200, hoverHeight: 1.9f, preferredRange: 2.5f, damagePerHit: 10f),

            _ => For(EnemyArchetype.Crawler),
        };

        /// <summary>Hover height clamped so a Wisp never spawns inside a low ceiling.</summary>
        public float ResolveHeight(float floorY, float ceilingY)
        {
            if (HoverHeight <= 0f) return floorY;
            float headroom = Mathf.Max(ceilingY - 0.35f, floorY + 0.5f);
            return Mathf.Min(floorY + HoverHeight, headroom);
        }
    }
}
