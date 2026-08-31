using System;
using UnityEngine;

namespace Arena.Core.Combat
{
    public enum LifeState { Alive, Downed, Dead }

    /// <summary>
    /// Player health in three segments, with a deliberate anti-turtling rule.
    ///
    /// Health regenerates after a lull, but only up to the ceiling of the segment you are
    /// currently in, and you permanently lose one segment per wave. So hiding behind the
    /// sofa buys you the current wave and never the whole run - which is the pressure that
    /// makes the player leave cover and use the room.
    ///
    /// Pure logic with an explicit clock, so a full match can be simulated under test.
    /// </summary>
    public sealed class Health
    {
        public const int SegmentCount = 3;
        public const float SegmentSize = 100f / SegmentCount;
        public const float RegenDelay = 6f;
        public const float RegenPerSecond = 12f;
        /// <summary>Seconds to bleed out once downed, before a teammate must reach you.</summary>
        public const float BleedOutDuration = 20f;
        public const float ReviveHoldTime = 3f;

        float _current = 100f;
        float _sinceDamage;
        float _bleedRemaining;

        /// <summary>Segments burned by wave progression. Caps how far health can recover.</summary>
        public int SegmentsLost { get; private set; }

        public float Current => _current;
        public LifeState State { get; private set; } = LifeState.Alive;
        public float BleedRemaining => _bleedRemaining;
        /// <summary>0..1 across the bleed-out timer, for the downed UI.</summary>
        public float BleedFraction => Mathf.Clamp01(_bleedRemaining / BleedOutDuration);

        /// <summary>Highest health currently reachable, given segments already burned.</summary>
        public float RegenCeiling => Mathf.Max(SegmentSize, (SegmentCount - SegmentsLost) * SegmentSize);

        /// <summary>Fires when the player drops. True argument means downed, false means dead.</summary>
        public event Action<bool> OnDown;
        public event Action OnRevived;
        public event Action<float, Vector3> OnDamaged;

        /// <summary>Whether a downed player can be picked up. Solo runs end instead.</summary>
        public bool AllowDownedState { get; set; } = true;

        public void Reset()
        {
            _current = 100f;
            _sinceDamage = 0f;
            _bleedRemaining = 0f;
            SegmentsLost = 0;
            State = LifeState.Alive;
        }

        /// <summary>Burns a segment at the start of a wave. The ratchet that stops turtling.</summary>
        public void BurnSegment()
        {
            if (SegmentsLost >= SegmentCount - 1) return; // always leave one to fight with
            SegmentsLost++;
            _current = Mathf.Min(_current, RegenCeiling);
        }

        public void ApplyDamage(float amount, Vector3 from)
        {
            if (amount <= 0f || State == LifeState.Dead) return;

            if (State == LifeState.Downed)
            {
                // Being shot while down accelerates the bleed rather than double-killing.
                _bleedRemaining = Mathf.Max(0f, _bleedRemaining - amount * 0.2f);
                return;
            }

            _current = Mathf.Max(0f, _current - amount);
            _sinceDamage = 0f;
            OnDamaged?.Invoke(amount, from);

            if (_current > 0f) return;

            if (AllowDownedState)
            {
                State = LifeState.Downed;
                _bleedRemaining = BleedOutDuration;
                OnDown?.Invoke(true);
            }
            else
            {
                State = LifeState.Dead;
                OnDown?.Invoke(false);
            }
        }

        public void Tick(float deltaTime)
        {
            switch (State)
            {
                case LifeState.Dead:
                    return;

                case LifeState.Downed:
                    _bleedRemaining -= deltaTime;
                    if (_bleedRemaining <= 0f)
                    {
                        _bleedRemaining = 0f;
                        State = LifeState.Dead;
                        OnDown?.Invoke(false);
                    }
                    return;

                case LifeState.Alive:
                    _sinceDamage += deltaTime;
                    if (_sinceDamage < RegenDelay) return;
                    if (_current >= RegenCeiling) return;
                    _current = Mathf.Min(RegenCeiling, _current + RegenPerSecond * deltaTime);
                    return;
            }
        }

        /// <summary>Brings a downed player back with one segment of health.</summary>
        public void Revive()
        {
            if (State != LifeState.Downed) return;
            State = LifeState.Alive;
            _bleedRemaining = 0f;
            _sinceDamage = 0f;
            _current = Mathf.Min(SegmentSize, RegenCeiling);
            OnRevived?.Invoke();
        }
    }
}
