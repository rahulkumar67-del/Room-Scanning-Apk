using System;
using Arena.Core.AI;
using Arena.Core.Room;
using Arena.Core.Waves;
using UnityEngine;

namespace Arena.Game
{
    /// <summary>Everything an agent needs from the world, so the agent never reaches for it.</summary>
    public sealed class EnemyContext
    {
        public RoomAnalysis Analysis;
        public DifficultyProfile Profile;
        public SquadBrain Squad;

        public Func<Vector3> PlayerPosition;
        public Func<Vector3> PlayerVelocity;
        /// <summary>Is the player currently shielded from this point by real furniture?</summary>
        public Func<Vector3, CoverSpot> PlayerCoverFrom;

        /// <summary>Called when an attack lands: (agent, damage, origin).</summary>
        public Action<EnemyAgent, float, Vector3> DealDamage;
        /// <summary>Called when an enemy fires at cover instead of the player.</summary>
        public Action<CoverSpot, Vector3> SuppressCover;
    }

    /// <summary>
    /// One invader, running a perception-driven tactical brain.
    ///
    /// The behaviour that matters is not in the state machine but in what feeds it: an
    /// <see cref="EnemyPerception"/> that remembers where you were, a
    /// <see cref="SquadBrain"/> that hands out a bearing so the group surrounds instead of
    /// queues, and <see cref="TacticalPositions"/> which answers every "where should I
    /// stand" question from the player's real furniture.
    ///
    /// All three archetypes share this component. The differences between them are
    /// parameters and a couple of branches, not separate systems.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class EnemyAgent : MonoBehaviour
    {
        enum State
        {
            /// <summary>Stepping out of the wall it breached, before it can be shot at.</summary>
            Emerging,
            /// <summary>Moving to the bearing the squad assigned.</summary>
            Manoeuvring,
            /// <summary>Winding up a shot. Telegraphed on purpose.</summary>
            Attacking,
            /// <summary>Firing at the edge of the player's cover to pin them.</summary>
            Suppressing,
            /// <summary>Hurt; breaking off to find something to hide behind.</summary>
            Retreating,
            /// <summary>Lost the player; walking to where they were last seen.</summary>
            Searching,
        }

        public EnemyArchetype Archetype { get; private set; }
        public bool IsAlive => _health > 0f;
        public SquadRole Role { get; private set; }
        public int AgentId { get; private set; }

        /// <summary>Raised with (agent, killedByMelee, wasHeadshot).</summary>
        public event Action<EnemyAgent, bool, bool> OnKilled;

        EnemyContext _ctx;
        EnemyStats _stats;
        EnemyPerception _perception;
        System.Random _rng;

        float _health;
        float _maxHealth;
        State _state = State.Emerging;
        float _stateTimer;
        float _attackCooldown;
        float _repathTimer;

        Vector3 _moveGoal;
        bool _hasGoal;
        int[] _flowField;
        float _flowRefreshTimer;
        Vector3 _flowGoal;
        CoverSpot _usingCover;
        Transform _head;

        const float EmergeDuration = 0.9f;
        const float FlowRefreshInterval = 0.5f;
        const float RepathInterval = 1.2f;
        const float MeleeReach = 0.95f;
        const float HeadOffset = 0.32f;
        const float ArriveTolerance = 0.35f;
        /// <summary>How far ahead a lead shot assumes the round takes to arrive.</summary>
        const float ProjectileTravelTime = 0.25f;

        public void Initialize(EnemyContext context, EnemyArchetype archetype, int agentId, int seed)
        {
            _ctx = context ?? throw new ArgumentNullException(nameof(context));
            Archetype = archetype;
            AgentId = agentId;
            _stats = EnemyStats.For(archetype);
            _rng = new System.Random(seed);

            var profile = _ctx.Profile;
            _maxHealth = _stats.MaxHealth * profile.HealthMultiplier;
            _health = _maxHealth;

            _perception = new EnemyPerception(profile);

            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            _head = transform.Find("Head");

            // Ranged units can be told to hold the player down; a Crawler cannot.
            Role = _ctx.Squad.Join(agentId, transform.position, _ctx.PlayerPosition(),
                canSuppress: _stats.IsRanged);

            _state = State.Emerging;
            _stateTimer = EmergeDuration;
        }

        void Update()
        {
            if (!IsAlive || _ctx == null) return;

            float dt = Time.deltaTime;
            var player = _ctx.PlayerPosition();

            _attackCooldown = Mathf.Max(0f, _attackCooldown - dt);
            _stateTimer -= dt;
            _repathTimer -= dt;

            _perception.Tick(dt, EyePosition, transform.forward, player,
                _ctx.PlayerVelocity(), HasLineOfSightTo(player));

            switch (_state)
            {
                case State.Emerging: TickEmerging(dt); break;
                case State.Manoeuvring: TickManoeuvring(dt, player); break;
                case State.Attacking: TickAttacking(dt, player); break;
                case State.Suppressing: TickSuppressing(dt, player); break;
                case State.Retreating: TickRetreating(dt, player); break;
                case State.Searching: TickSearching(dt, player); break;
            }
        }

        // ---- States --------------------------------------------------------------

        void TickEmerging(float dt)
        {
            // Walk out of the wall so the player sees it arrive rather than appear.
            transform.position += transform.forward * (Speed * 0.4f * dt);
            if (_stateTimer <= 0f) Enter(State.Manoeuvring);
        }

        void TickManoeuvring(float dt, Vector3 player)
        {
            if (ShouldRetreat()) { Enter(State.Retreating); return; }

            if (_perception.State == Awareness.Unaware || _perception.State == Awareness.Searching)
            {
                Enter(State.Searching);
                return;
            }

            // Melee simply closes and swings.
            if (!_stats.IsRanged)
            {
                float gap = FlatDistance(transform.position, player);
                if (gap <= MeleeReach)
                {
                    FaceToward(player, dt);
                    if (_attackCooldown <= 0f && _perception.CanAct)
                    {
                        Strike(player);
                        _attackCooldown = _ctx.Profile.AttackInterval * 0.55f;
                    }
                    return;
                }
                MoveToward(player, dt);
                FaceToward(player, dt);
                return;
            }

            RefreshTacticalGoal(player);

            bool inPosition = !_hasGoal || FlatDistance(transform.position, _moveGoal) <= ArriveTolerance;
            if (!inPosition) MoveToward(_moveGoal, dt);
            FaceToward(player, dt);

            if (!_perception.CanAct || _attackCooldown > 0f) return;

            // Pinned behind furniture: shoot the cover instead, if this difficulty does that.
            var playerCover = _ctx.PlayerCoverFrom?.Invoke(EyePosition);
            if (playerCover != null)
            {
                if (Role == SquadRole.Suppressor && _ctx.Profile.Suppresses)
                {
                    Enter(State.Suppressing);
                    _stateTimer = 1.6f;
                }
                else if (_repathTimer <= 0f)
                {
                    // Cannot hit them from here, so move rather than stand and waste rounds.
                    _hasGoal = false;
                    _repathTimer = RepathInterval;
                }
                return;
            }

            if (!HasLineOfSightTo(player)) return;

            Enter(State.Attacking);
            _stateTimer = _ctx.Profile.AttackWindup;
        }

        void TickAttacking(float dt, Vector3 player)
        {
            FaceToward(player, dt);
            if (_stateTimer > 0f) return;

            Shoot(player);
            _attackCooldown = _ctx.Profile.AttackInterval;
            Enter(State.Manoeuvring);
        }

        void TickSuppressing(float dt, Vector3 player)
        {
            FaceToward(player, dt);

            var cover = _ctx.PlayerCoverFrom?.Invoke(EyePosition);
            if (cover == null || _stateTimer <= 0f)
            {
                Enter(State.Manoeuvring);
                return;
            }

            if (_attackCooldown > 0f) return;
            _attackCooldown = _ctx.Profile.AttackInterval * 0.5f;

            // Deliberately does no damage: it wears the cover down and tells the player
            // they are pinned. Being killed through your own sofa would read as a bug.
            var point = TacticalPositions.SuppressionPoint(cover, player, _ctx.Analysis.Room.FloorY);
            _ctx.SuppressCover?.Invoke(cover, point);
        }

        void TickRetreating(float dt, Vector3 player)
        {
            if (!_hasGoal || _repathTimer <= 0f)
            {
                _repathTimer = RepathInterval;
                if (TacticalPositions.TryFindConcealment(_ctx.Analysis, transform.position, player, out var spot))
                {
                    _moveGoal = spot.Position;
                    _usingCover = spot.Cover;
                    _hasGoal = true;
                }
                else
                {
                    // Nowhere to hide: better to keep fighting than to stand still.
                    Enter(State.Manoeuvring);
                    return;
                }
            }

            MoveToward(_moveGoal, dt);
            FaceToward(player, dt);

            bool arrived = FlatDistance(transform.position, _moveGoal) <= ArriveTolerance;
            bool recovered = _health > _maxHealth * _ctx.Profile.RetreatHealthFraction;
            if (arrived || recovered || _usingCover == null || _usingCover.IsBurned)
            {
                _hasGoal = false;
                Enter(State.Manoeuvring);
            }
        }

        void TickSearching(float dt, Vector3 player)
        {
            if (_perception.State == Awareness.Engaged)
            {
                _hasGoal = false;
                Enter(State.Manoeuvring);
                return;
            }

            // Hunt the last known position. This is what makes breaking line of sight a
            // delay rather than an escape.
            var goal = _perception.State == Awareness.Searching
                ? _perception.LastKnownPosition
                : _ctx.Analysis.InscribedCenter;

            MoveToward(goal, dt);

            var look = Flat(goal - transform.position);
            if (look.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.Slerp(
                    transform.rotation, Quaternion.LookRotation(look, Vector3.up), dt * 4f);

            if (FlatDistance(transform.position, goal) < 0.5f && _perception.State != Awareness.Engaged)
            {
                // Arrived and found nothing. Sweep, then resume hunting.
                transform.Rotate(0f, 90f * dt, 0f);
            }
        }

        void Enter(State state)
        {
            _state = state;
            _stateTimer = 0f;
        }

        bool ShouldRetreat() =>
            _stats.IsRanged &&
            _health < _maxHealth * _ctx.Profile.RetreatHealthFraction &&
            _state != State.Retreating;

        // ---- Goal selection ------------------------------------------------------

        /// <summary>
        /// Picks where this enemy wants to stand, honouring its squad role. The squad
        /// supplies a bearing so the group surrounds; the room supplies the cover.
        /// </summary>
        void RefreshTacticalGoal(Vector3 player)
        {
            if (_hasGoal && _repathTimer > 0f) return;
            _repathTimer = RepathInterval;

            float range = _stats.PreferredRange;

            // A flanker owes the squad a specific bearing; anyone else takes the best
            // firing position they can find and only falls back to a bearing.
            if (Role != SquadRole.Flanker &&
                TacticalPositions.TryFindFiringPosition(
                    _ctx.Analysis, transform.position, player, range, out var firing))
            {
                _moveGoal = firing.Position;
                _usingCover = firing.Cover;
                _hasGoal = true;
                return;
            }

            float bearing = _ctx.Squad.BearingFor(AgentId);
            if (TacticalPositions.TryFindPositionOnBearing(
                    _ctx.Analysis, player, bearing, range, out var onBearing))
            {
                _moveGoal = onBearing;
                _hasGoal = true;
                return;
            }

            _moveGoal = player;
            _hasGoal = true;
        }

        // ---- Movement ------------------------------------------------------------

        float Speed => _stats.MoveSpeed * _ctx.Profile.SpeedMultiplier;

        void MoveToward(Vector3 goal, float dt)
        {
            Vector3 step;

            if (_stats.IsGroundBound)
            {
                RefreshFlowField(goal, dt);
                if (_flowField != null &&
                    _ctx.Analysis.Grid.StepDownhill(_flowField, transform.position, out var next))
                    step = Flat(next - transform.position).normalized;
                else
                    step = Flat(goal - transform.position).normalized;
            }
            else
            {
                // Wisps ignore the floor plan entirely. That is the point of them.
                step = Flat(goal - transform.position).normalized;
            }

            var pos = transform.position + step * (Speed * dt);
            pos.y = _stats.ResolveHeight(_ctx.Analysis.Room.FloorY, _ctx.Analysis.Room.CeilingY)
                    + (_stats.IsGroundBound ? HeadOffset : 0f);

            if (_ctx.Analysis.Room.IsInsideFloor(pos)) transform.position = pos;
        }

        void RefreshFlowField(Vector3 goal, float dt)
        {
            _flowRefreshTimer -= dt;
            bool goalMoved = FlatDistance(goal, _flowGoal) > 0.4f;
            if (_flowField != null && _flowRefreshTimer > 0f && !goalMoved) return;

            _flowRefreshTimer = FlowRefreshInterval;
            _flowGoal = goal;
            _flowField = _ctx.Analysis.Grid.BuildFlowField(goal);
        }

        void FaceToward(Vector3 target, float dt)
        {
            var look = Flat(target - transform.position);
            if (look.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.Slerp(
                transform.rotation, Quaternion.LookRotation(look, Vector3.up), dt * 7f);
        }

        // ---- Attacks -------------------------------------------------------------

        Vector3 EyePosition => _head != null ? _head.position : transform.position;

        void Shoot(Vector3 player)
        {
            // Lead the target on Hard, fire at where they are on Medium.
            var aimPoint = _ctx.Profile.PredictAimPoint(
                _perception.AimTarget(player), _ctx.PlayerVelocity(), ProjectileTravelTime);

            var ideal = (aimPoint - EyePosition).normalized;
            var actual = _ctx.Profile.ApplyAimError(ideal, _rng);

            // A scattered shot should miss, so the damage only lands if the error is
            // small enough that the round would still have found the player.
            float cone = Vector3.Angle(actual, (player - EyePosition).normalized);
            if (cone > 6f) return;

            _ctx.DealDamage?.Invoke(this, _stats.DamagePerHit * _ctx.Profile.DamageMultiplier, EyePosition);
        }

        void Strike(Vector3 player)
        {
            _ctx.DealDamage?.Invoke(this, _stats.DamagePerHit * _ctx.Profile.DamageMultiplier, EyePosition);
        }

        bool HasLineOfSightTo(Vector3 target)
        {
            foreach (var c in _ctx.Analysis.Cover)
            {
                if (c.IsBurned) continue;
                if (RoomAnalysis.SegmentIntersectsVolume(EyePosition, target, c.Volume)) return false;
            }
            return true;
        }

        // ---- Damage --------------------------------------------------------------

        /// <summary>Returns true if this hit killed it.</summary>
        public bool ApplyDamage(float amount, bool melee, bool headshot, Vector3 from)
        {
            if (!IsAlive) return false;

            // Being shot reveals the shooter even through a wall.
            _perception.TakeHitFrom(from);

            _health -= amount;
            if (_health > 0f)
            {
                if (ShouldRetreat()) Enter(State.Retreating);
                return false;
            }

            _health = 0f;
            OnKilled?.Invoke(this, melee, headshot);
            return true;
        }

        /// <summary>A gunshot the enemy may hear even with no line of sight.</summary>
        public void HearNoise(Vector3 origin, float loudness = 1f) =>
            _perception?.HearNoise(origin, transform.position, loudness);

        public bool IsHeadshot(Vector3 worldPoint)
        {
            float headY = _head != null ? _head.position.y : transform.position.y + HeadOffset;
            return worldPoint.y >= headY - 0.12f;
        }

        /// <summary>For the debug overlay: what this enemy is thinking.</summary>
        public string DebugState => $"{Archetype} {Role} {_state} {_perception?.State}";

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        static float FlatDistance(Vector3 a, Vector3 b) => Flat(a - b).magnitude;
    }
}
