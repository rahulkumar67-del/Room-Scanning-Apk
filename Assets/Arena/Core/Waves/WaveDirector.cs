using System;
using System.Collections.Generic;
using Arena.Core.Room;
using UnityEngine;

namespace Arena.Core.Waves
{
    public enum WavePhase
    {
        /// <summary>Nothing running yet.</summary>
        Idle,
        /// <summary>Breaches open, enemies drip in until the budget is spent.</summary>
        Active,
        /// <summary>Budget spent, stragglers still alive.</summary>
        Clearing,
        /// <summary>Breaches shut, supplies restocked, score tallied.</summary>
        Breathing,
    }

    /// <summary>One enemy the director wants spawned.</summary>
    public readonly struct SpawnRequest
    {
        public readonly EnemyArchetype Archetype;
        public readonly Vector3 Position;
        public readonly Vector3 Facing;
        public readonly int BreachIndex;

        public SpawnRequest(EnemyArchetype archetype, Vector3 position, Vector3 facing, int breachIndex)
        {
            Archetype = archetype;
            Position = position;
            Facing = facing;
            BreachIndex = breachIndex;
        }
    }

    /// <summary>
    /// Decides what arrives, when, and through which wall.
    ///
    /// Pure logic with an injected clock and RNG, so an entire twenty-minute run can be
    /// simulated in a millisecond inside a unit test. Nothing here touches the scene -
    /// it emits <see cref="SpawnRequest"/> values and the presentation layer obeys them.
    /// </summary>
    public sealed class WaveDirector
    {
        // ---- Tuning ----
        public const int BaseBudget = 40;
        public const int BudgetPerWave = 28;
        /// <summary>Seconds of calm between waves: tally the score, restock, breathe.</summary>
        public const float BreatheDuration = 15f;
        public const float SpawnInterval = 1.1f;
        /// <summary>Waves 1-3 introduce one archetype each rather than dumping all three.</summary>
        public const int TutorialWaves = 3;

        readonly RoomAnalysis _analysis;
        readonly System.Random _rng;
        readonly int _playerCount;
        readonly AI.DifficultyProfile _profile;

        int _budgetRemaining;
        float _spawnCooldown;
        float _breatheRemaining;
        readonly List<BreachSite> _openBreaches = new List<BreachSite>();

        public int Wave { get; private set; }
        public WavePhase Phase { get; private set; } = WavePhase.Idle;
        /// <summary>Enemies the presentation layer has spawned and not yet reported dead.</summary>
        public int AliveCount { get; private set; }
        public IReadOnlyList<BreachSite> OpenBreaches => _openBreaches;

        public WaveDirector(
            RoomAnalysis analysis,
            int playerCount = 1,
            int seed = 0,
            AI.DifficultyProfile profile = null)
        {
            _analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
            _playerCount = Mathf.Max(1, playerCount);
            _rng = new System.Random(seed);
            _profile = profile ?? AI.DifficultyProfile.Medium();
        }

        /// <summary>Base spawn points for a wave, before difficulty is applied.</summary>
        public static int BudgetForWave(int wave) => BaseBudget + BudgetPerWave * Mathf.Max(0, wave - 1);

        /// <summary>
        /// Spawn points actually available. Hard sends more rather than tougher, which
        /// reads as pressure instead of as spongy enemies.
        /// </summary>
        public int ScaledBudgetForWave(int wave) =>
            Mathf.RoundToInt(BudgetForWave(wave) * _profile.BudgetMultiplier);

        /// <summary>
        /// How many enemies may be alive at once. Rises with the wave, but is hard-capped
        /// by how much floor the room actually has - a cupboard never sees eight invaders.
        /// </summary>
        public int ConcurrencyCap(int wave)
        {
            int byWave = 2 + wave / 2;
            int byRoom = _analysis.MaxConcurrentEnemies;
            int cap = Mathf.Min(byWave, byRoom);
            if (_playerCount > 1) cap = Mathf.RoundToInt(cap * 1.6f);

            // Difficulty raises the ceiling, but the room still has the final say - a
            // cupboard must never see eight invaders however hard the setting.
            cap = Mathf.RoundToInt(cap * _profile.ConcurrencyMultiplier);
            cap = Mathf.Min(cap, Mathf.RoundToInt(byRoom * _profile.ConcurrencyMultiplier));
            return Mathf.Max(2, cap);
        }

        /// <summary>
        /// Which archetypes may appear. The first three waves teach one lesson each:
        /// wave 1 move, wave 2 take cover, wave 3 cover is not enough.
        /// </summary>
        public static IReadOnlyList<EnemyArchetype> UnlockedFor(int wave)
        {
            if (wave <= 1) return new[] { EnemyArchetype.Crawler };
            if (wave == 2) return new[] { EnemyArchetype.Crawler, EnemyArchetype.Striker };
            return new[] { EnemyArchetype.Crawler, EnemyArchetype.Striker, EnemyArchetype.Wisp };
        }

        public void StartWave(int wave, Vector3 playerPos)
        {
            Wave = Mathf.Max(1, wave);
            Phase = WavePhase.Active;
            _budgetRemaining = ScaledBudgetForWave(Wave);
            _spawnCooldown = 0f;

            _openBreaches.Clear();
            _openBreaches.AddRange(
                _analysis.SelectBreaches(_analysis.MaxOpenBreaches, playerPos));
        }

        public void BeginNextWave(Vector3 playerPos) => StartWave(Wave + 1, playerPos);

        /// <summary>Presentation layer reports a kill or a despawn.</summary>
        public void NotifyEnemyRemoved()
        {
            AliveCount = Mathf.Max(0, AliveCount - 1);
        }

        /// <summary>
        /// Advances the director. Returns a spawn request when one is due, otherwise null.
        /// Call once per frame; it is cheap and allocation-free on the common path.
        /// </summary>
        public SpawnRequest? Tick(float deltaTime, Vector3 playerPos)
        {
            switch (Phase)
            {
                case WavePhase.Idle:
                    return null;

                case WavePhase.Breathing:
                    _breatheRemaining -= deltaTime;
                    if (_breatheRemaining <= 0f) BeginNextWave(playerPos);
                    return null;

                case WavePhase.Clearing:
                    if (AliveCount <= 0) EnterBreathe();
                    return null;

                case WavePhase.Active:
                    if (_budgetRemaining <= 0)
                    {
                        Phase = WavePhase.Clearing;
                        if (AliveCount <= 0) EnterBreathe();
                        return null;
                    }

                    _spawnCooldown -= deltaTime;
                    if (_spawnCooldown > 0f) return null;
                    if (AliveCount >= ConcurrencyCap(Wave)) return null;

                    return Spawn(playerPos);
            }
            return null;
        }

        void EnterBreathe()
        {
            Phase = WavePhase.Breathing;
            _breatheRemaining = BreatheDuration;
            _openBreaches.Clear();
        }

        SpawnRequest? Spawn(Vector3 playerPos)
        {
            if (_openBreaches.Count == 0) return null;

            var archetype = PickArchetype();
            var stats = EnemyStats.For(archetype);
            if (stats.Cost > _budgetRemaining)
            {
                // Cannot afford the roll; spend the remainder on the cheapest unit.
                archetype = EnemyArchetype.Crawler;
                stats = EnemyStats.For(archetype);
                if (stats.Cost > _budgetRemaining)
                {
                    _budgetRemaining = 0;
                    return null;
                }
            }

            var breachIndex = PickBreach(playerPos);
            var breach = _openBreaches[breachIndex];

            // Step in from the wall so nothing is born inside the plaster.
            var pos = breach.Position + breach.Normal * 0.35f;
            pos.y = stats.ResolveHeight(_analysis.Room.FloorY, _analysis.Room.CeilingY);

            // Ground units must arrive somewhere they can actually stand.
            if (stats.IsGroundBound && _analysis.Grid.NearestWalkable(pos, out int gx, out int gy))
                pos = _analysis.Grid.CellToWorld(gx, gy);

            var facing = new Vector3(playerPos.x - pos.x, 0f, playerPos.z - pos.z);
            if (facing.sqrMagnitude < 1e-4f) facing = breach.Normal;

            _budgetRemaining -= stats.Cost;
            _spawnCooldown = SpawnInterval;
            AliveCount++;

            return new SpawnRequest(archetype, pos, facing.normalized, breachIndex);
        }

        EnemyArchetype PickArchetype()
        {
            var unlocked = UnlockedFor(Wave);

            // Weight toward pressure units early and mix in ranged threats later.
            Span<int> weights = stackalloc int[unlocked.Count];
            for (int i = 0; i < unlocked.Count; i++)
            {
                weights[i] = unlocked[i] switch
                {
                    EnemyArchetype.Crawler => Mathf.Max(2, 8 - Wave),
                    EnemyArchetype.Striker => 4 + Wave / 2,
                    EnemyArchetype.Wisp => 2 + Wave / 3,
                    _ => 1,
                };
            }

            int total = 0;
            foreach (var w in weights) total += w;

            int roll = _rng.Next(total);
            for (int i = 0; i < unlocked.Count; i++)
            {
                roll -= weights[i];
                if (roll < 0) return unlocked[i];
            }
            return unlocked[0];
        }

        /// <summary>Prefers the breach furthest from the player, so waves come from behind sometimes.</summary>
        int PickBreach(Vector3 playerPos)
        {
            if (_openBreaches.Count == 1) return 0;

            // Two-candidate tournament: some pressure from far away, but not predictable.
            int a = _rng.Next(_openBreaches.Count);
            int b = _rng.Next(_openBreaches.Count);
            float da = FlatDistance(_openBreaches[a].Position, playerPos);
            float db = FlatDistance(_openBreaches[b].Position, playerPos);
            return da >= db ? a : b;
        }

        static float FlatDistance(Vector3 x, Vector3 y) =>
            new Vector2(x.x - y.x, x.z - y.z).magnitude;
    }
}
