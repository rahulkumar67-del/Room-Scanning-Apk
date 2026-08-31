using System;
using Arena.Core.Room;
using Arena.Core.Waves;
using UnityEngine;

namespace Arena.Game
{
    /// <summary>
    /// One invader. Behaviour differs by archetype, but all three share this component
    /// because the differences are parameters and a state machine, not separate systems.
    ///
    /// Movement uses the room's flow field rather than a NavMesh, so ground units walk
    /// around the player's actual sofa. The Striker additionally queries the cover map and
    /// deliberately puts real furniture between itself and the player - which is what
    /// makes the room feel like it is being fought over rather than stood in.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class EnemyAgent : MonoBehaviour
    {
        enum State { Emerging, Advancing, TakingCover, Attacking, Dying }

        public EnemyArchetype Archetype { get; private set; }
        public bool IsAlive => _health > 0f;
        /// <summary>Raised with (agent, killedByMelee, wasHeadshot).</summary>
        public event Action<EnemyAgent, bool, bool> OnKilled;

        EnemyStats _stats;
        RoomAnalysis _analysis;
        Func<Vector3> _targetProvider;
        Action<EnemyAgent, float, Vector3> _attack;

        float _health;
        State _state = State.Emerging;
        float _stateTimer;
        float _attackCooldown;
        int[] _flowField;
        float _flowRefreshTimer;
        Vector3 _coverGoal;
        CoverSpot _usingCover;
        Transform _head;

        const float EmergeDuration = 0.9f;
        const float FlowRefreshInterval = 0.6f;
        const float AttackWindup = 0.6f;
        const float AttackInterval = 2.2f;
        const float MeleeReach = 0.9f;
        /// <summary>Vertical offset treated as the head, for headshot detection.</summary>
        const float HeadOffset = 0.32f;

        public void Initialize(
            EnemyArchetype archetype,
            RoomAnalysis analysis,
            Func<Vector3> targetProvider,
            Action<EnemyAgent, float, Vector3> attack)
        {
            Archetype = archetype;
            _stats = EnemyStats.For(archetype);
            _analysis = analysis;
            _targetProvider = targetProvider;
            _attack = attack;
            _health = _stats.MaxHealth;
            _state = State.Emerging;
            _stateTimer = EmergeDuration;

            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            _head = transform.Find("Head");
        }

        void Update()
        {
            if (!IsAlive || _analysis == null || _targetProvider == null) return;

            float dt = Time.deltaTime;
            var target = _targetProvider();

            _attackCooldown = Mathf.Max(0f, _attackCooldown - dt);
            _stateTimer -= dt;

            switch (_state)
            {
                case State.Emerging:
                    // Step out of the wall before doing anything else, so the player sees
                    // it arrive rather than having it appear mid-room.
                    transform.position += transform.forward * (_stats.MoveSpeed * 0.4f * dt);
                    if (_stateTimer <= 0f) _state = State.Advancing;
                    break;

                case State.Advancing:
                    Advance(target, dt);
                    break;

                case State.TakingCover:
                    MoveToward(_coverGoal, dt);
                    FaceTarget(target, dt);
                    if (Vector3.Distance(Flat(transform.position), Flat(_coverGoal)) < 0.25f ||
                        _stateTimer <= 0f)
                        _state = State.Advancing;
                    break;

                case State.Attacking:
                    FaceTarget(target, dt);
                    if (_stateTimer <= 0f)
                    {
                        FireAtTarget(target);
                        _state = State.Advancing;
                    }
                    break;
            }
        }

        void Advance(Vector3 target, float dt)
        {
            float dist = Vector3.Distance(Flat(transform.position), Flat(target));

            if (_stats.IsRanged)
            {
                // A Striker that has lost its cover looks for a fresh piece of furniture
                // rather than standing in the open trading shots.
                if (_usingCover == null || _usingCover.IsBurned)
                {
                    if (TryPickCover(target))
                    {
                        _state = State.TakingCover;
                        _stateTimer = 4f;
                        return;
                    }
                }

                if (_attackCooldown <= 0f && HasLineOfSight(target))
                {
                    _state = State.Attacking;
                    _stateTimer = AttackWindup;
                    _attackCooldown = AttackInterval;
                    return;
                }

                // Hold the preferred range: close if far, back off if crowded.
                if (dist > _stats.PreferredRange + 0.5f) MoveToward(target, dt);
                else if (dist < _stats.PreferredRange - 0.8f) MoveToward(target, dt, reverse: true);

                FaceTarget(target, dt);
                return;
            }

            // Melee units simply close.
            if (dist <= MeleeReach)
            {
                if (_attackCooldown <= 0f)
                {
                    FireAtTarget(target);
                    _attackCooldown = AttackInterval * 0.6f;
                }
                FaceTarget(target, dt);
                return;
            }

            MoveToward(target, dt);
            FaceTarget(target, dt);
        }

        void MoveToward(Vector3 goal, float dt, bool reverse = false)
        {
            Vector3 step;

            if (_stats.IsGroundBound)
            {
                RefreshFlowField(goal, dt);
                if (_flowField != null &&
                    _analysis.Grid.StepDownhill(_flowField, transform.position, out var next))
                {
                    step = (Flat(next) - Flat(transform.position)).normalized;
                }
                else
                {
                    step = (Flat(goal) - Flat(transform.position)).normalized;
                }
            }
            else
            {
                // Wisps ignore the floor entirely - that is the point of them.
                step = (Flat(goal) - Flat(transform.position)).normalized;
            }

            if (reverse) step = -step;

            var pos = transform.position + step * (_stats.MoveSpeed * dt);
            pos.y = _stats.ResolveHeight(_analysis.Room.FloorY, _analysis.Room.CeilingY)
                    + (_stats.IsGroundBound ? HeadOffset : 0f);

            // Never walk out of the room, whatever the flow field says.
            if (_analysis.Room.IsInsideFloor(pos)) transform.position = pos;
        }

        void RefreshFlowField(Vector3 goal, float dt)
        {
            _flowRefreshTimer -= dt;
            if (_flowField != null && _flowRefreshTimer > 0f) return;
            _flowRefreshTimer = FlowRefreshInterval;
            _flowField = _analysis.Grid.BuildFlowField(goal);
        }

        /// <summary>Finds furniture that would put something solid between it and the player.</summary>
        bool TryPickCover(Vector3 target)
        {
            CoverSpot best = null;
            float bestScore = float.MaxValue;

            foreach (var c in _analysis.Cover)
            {
                if (c.IsBurned) continue;
                var spot = c.ShelterPoint(target);
                if (!_analysis.Room.IsInsideFloor(spot)) continue;

                // Prefer cover that is close to us and not on top of the player.
                float toUs = Vector3.Distance(Flat(spot), Flat(transform.position));
                float toTarget = Vector3.Distance(Flat(spot), Flat(target));
                if (toTarget < 1.5f) continue;

                if (toUs < bestScore) { bestScore = toUs; best = c; }
            }

            if (best == null) return false;
            _usingCover = best;
            _coverGoal = best.ShelterPoint(target);
            _coverGoal.y = _analysis.Room.FloorY + HeadOffset;
            return true;
        }

        bool HasLineOfSight(Vector3 target)
        {
            var from = _head != null ? _head.position : transform.position;
            foreach (var c in _analysis.Cover)
            {
                if (c.IsBurned) continue;
                if (RoomAnalysis.SegmentIntersectsVolume(from, target, c.Volume)) return false;
            }
            return true;
        }

        void FireAtTarget(Vector3 target)
        {
            var from = _head != null ? _head.position : transform.position;
            _attack?.Invoke(this, _stats.DamagePerHit, from);
        }

        void FaceTarget(Vector3 target, float dt)
        {
            var look = Flat(target) - Flat(transform.position);
            if (look.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.Slerp(
                transform.rotation, Quaternion.LookRotation(look, Vector3.up), dt * 6f);
        }

        /// <summary>Returns true if this shot killed it.</summary>
        public bool ApplyDamage(float amount, bool melee, bool headshot)
        {
            if (!IsAlive) return false;

            _health -= amount;
            if (_health > 0f) return false;

            _health = 0f;
            _state = State.Dying;
            OnKilled?.Invoke(this, melee, headshot);
            return true;
        }

        /// <summary>Was the hit point high enough on the body to count as a head shot?</summary>
        public bool IsHeadshot(Vector3 worldPoint)
        {
            float headY = (_head != null ? _head.position.y : transform.position.y + HeadOffset);
            return worldPoint.y >= headY - 0.12f;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
