using UnityEngine;

namespace Arena.Core.Combat
{
    /// <summary>
    /// Sidearm ammunition and fire timing.
    ///
    /// There is no automatic reload on purpose. Ammunition comes from caches sitting on
    /// real furniture, or from melee kills - so running dry is what walks the player to
    /// their own coffee table, and what makes punching something a real decision rather
    /// than a flourish.
    /// </summary>
    public sealed class Sidearm
    {
        public const int MagazineSize = 12;
        public const float RefireDelay = 0.12f;
        public const float BaseDamage = 15f;
        public const float HeadshotMultiplier = 2.5f;
        /// <summary>Hard cap so a player cannot hoard their way past the supply loop.</summary>
        public const int MaxCarried = 36;

        float _cooldown;

        public int Ammo { get; private set; } = MagazineSize;
        public bool IsEmpty => Ammo <= 0;
        public bool IsReady => _cooldown <= 0f && Ammo > 0;

        public void Tick(float deltaTime)
        {
            if (_cooldown > 0f) _cooldown = Mathf.Max(0f, _cooldown - deltaTime);
        }

        /// <summary>Consumes a round if one is available and the refire delay has elapsed.</summary>
        public bool TryFire()
        {
            if (!IsReady) return false;
            Ammo--;
            _cooldown = RefireDelay;
            return true;
        }

        /// <summary>Returns how many rounds were actually taken, so caches can report it.</summary>
        public int AddAmmo(int rounds)
        {
            if (rounds <= 0) return 0;
            int before = Ammo;
            Ammo = Mathf.Min(MaxCarried, Ammo + rounds);
            return Ammo - before;
        }

        public void Refill() => Ammo = MagazineSize;

        public static float DamageFor(bool headshot) =>
            headshot ? BaseDamage * HeadshotMultiplier : BaseDamage;
    }

    /// <summary>
    /// Velocity-driven melee.
    ///
    /// Controllers rather than hand tracking, because hand tracking loses fast motion to
    /// blur and occlusion at exactly the moment a punch happens. A velocity threshold arms
    /// the strike so resting a hand on a table is never a hit, and the cooldown is per-hand
    /// so players cannot simply windmill.
    /// </summary>
    public sealed class Gauntlet
    {
        /// <summary>Below this the controller is being carried, not swung.</summary>
        public const float ArmingSpeed = 1.8f;
        /// <summary>Speed at which damage saturates. Beyond this is just enthusiasm.</summary>
        public const float MaxSpeed = 6.0f;
        public const float MinDamage = 20f;
        public const float MaxDamage = 60f;
        public const float CooldownPerHand = 0.45f;
        /// <summary>A melee kill pays for one round. Risk exchanged for resource.</summary>
        public const int AmmoRewardPerKill = 1;

        float _leftCooldown;
        float _rightCooldown;

        public void Tick(float deltaTime)
        {
            _leftCooldown = Mathf.Max(0f, _leftCooldown - deltaTime);
            _rightCooldown = Mathf.Max(0f, _rightCooldown - deltaTime);
        }

        public bool IsArmed(float controllerSpeed) => controllerSpeed >= ArmingSpeed;

        public bool CanStrike(bool leftHand, float controllerSpeed) =>
            IsArmed(controllerSpeed) && (leftHand ? _leftCooldown : _rightCooldown) <= 0f;

        /// <summary>Registers a strike and returns the damage it deals. Zero if not allowed.</summary>
        public float Strike(bool leftHand, float controllerSpeed)
        {
            if (!CanStrike(leftHand, controllerSpeed)) return 0f;

            if (leftHand) _leftCooldown = CooldownPerHand;
            else _rightCooldown = CooldownPerHand;

            return DamageFor(controllerSpeed);
        }

        /// <summary>Maps swing speed onto the damage band. Clamped at both ends.</summary>
        public static float DamageFor(float controllerSpeed)
        {
            if (controllerSpeed < ArmingSpeed) return 0f;
            float t = Mathf.InverseLerp(ArmingSpeed, MaxSpeed, controllerSpeed);
            return Mathf.Lerp(MinDamage, MaxDamage, t);
        }
    }
}
