using Arena.Core.Combat;
using Arena.Core.Waves;
using NUnit.Framework;
using UnityEngine;

namespace Arena.Tests
{
    public class HealthTests
    {
        const float Dt = 1f / 72f;

        static void Advance(Health h, float seconds)
        {
            for (float t = 0; t < seconds; t += Dt) h.Tick(Dt);
        }

        [Test]
        public void StartsAtFullHealthAndAlive()
        {
            var h = new Health();
            Assert.AreEqual(100f, h.Current, 1e-3f);
            Assert.AreEqual(LifeState.Alive, h.State);
        }

        [Test]
        public void DamageReducesHealth()
        {
            var h = new Health();
            h.ApplyDamage(30f, Vector3.zero);
            Assert.AreEqual(70f, h.Current, 1e-3f);
        }

        [Test]
        public void NoRegenBeforeTheDelayElapses()
        {
            var h = new Health();
            h.ApplyDamage(40f, Vector3.zero);
            Advance(h, Health.RegenDelay - 1f);
            Assert.AreEqual(60f, h.Current, 0.5f, "Regen must not start while still under fire.");
        }

        [Test]
        public void RegenResumesAfterALull()
        {
            var h = new Health();
            h.ApplyDamage(40f, Vector3.zero);
            Advance(h, Health.RegenDelay + 2f);
            Assert.Greater(h.Current, 60f, "Health should recover once the player is left alone.");
        }

        [Test]
        public void RegenIsCappedByTheCurrentSegment()
        {
            var h = new Health();
            h.BurnSegment();               // ceiling drops to about 66
            h.ApplyDamage(60f, Vector3.zero);
            Advance(h, 30f);               // plenty of time to top up

            Assert.AreEqual(h.RegenCeiling, h.Current, 0.5f);
            Assert.Less(h.Current, 100f, "A burned segment must never come back.");
        }

        [Test]
        public void BurningSegmentsRatchetsTheCeilingDown()
        {
            var h = new Health();
            float start = h.RegenCeiling;
            h.BurnSegment();
            float afterOne = h.RegenCeiling;
            h.BurnSegment();
            float afterTwo = h.RegenCeiling;

            Assert.Less(afterOne, start);
            Assert.Less(afterTwo, afterOne);
        }

        [Test]
        public void OneSegmentIsAlwaysLeftToFightWith()
        {
            var h = new Health();
            for (int i = 0; i < 10; i++) h.BurnSegment();
            Assert.AreEqual(Health.SegmentSize, h.RegenCeiling, 0.5f,
                "The player must never be ratcheted down to zero maximum health.");
        }

        [Test]
        public void BurningASegmentClampsCurrentHealthToTheNewCeiling()
        {
            var h = new Health();
            h.BurnSegment();
            Assert.LessOrEqual(h.Current, h.RegenCeiling + 1e-3f);
        }

        [Test]
        public void ReachingZeroDownsThePlayerInCoop()
        {
            var h = new Health { AllowDownedState = true };
            h.ApplyDamage(200f, Vector3.zero);
            Assert.AreEqual(LifeState.Downed, h.State);
            Assert.Greater(h.BleedRemaining, 0f);
        }

        [Test]
        public void ReachingZeroKillsOutrightWhenSolo()
        {
            var h = new Health { AllowDownedState = false };
            h.ApplyDamage(200f, Vector3.zero);
            Assert.AreEqual(LifeState.Dead, h.State, "A solo run ends rather than waiting for a revive.");
        }

        [Test]
        public void BleedingOutKillsADownedPlayer()
        {
            var h = new Health { AllowDownedState = true };
            h.ApplyDamage(200f, Vector3.zero);
            Advance(h, Health.BleedOutDuration + 1f);
            Assert.AreEqual(LifeState.Dead, h.State);
        }

        [Test]
        public void ReviveRestoresOneSegment()
        {
            var h = new Health { AllowDownedState = true };
            h.ApplyDamage(200f, Vector3.zero);
            h.Revive();

            Assert.AreEqual(LifeState.Alive, h.State);
            Assert.Greater(h.Current, 0f);
            Assert.LessOrEqual(h.Current, Health.SegmentSize + 1e-3f);
        }

        [Test]
        public void ShootingADownedPlayerShortensTheBleedButDoesNotInstantlyKill()
        {
            var h = new Health { AllowDownedState = true };
            h.ApplyDamage(200f, Vector3.zero);
            float before = h.BleedRemaining;

            h.ApplyDamage(20f, Vector3.zero);
            Assert.Less(h.BleedRemaining, before);
            Assert.AreEqual(LifeState.Downed, h.State, "Damage while down must not skip the revive window.");
        }

        [Test]
        public void DeadPlayersIgnoreFurtherDamage()
        {
            var h = new Health { AllowDownedState = false };
            h.ApplyDamage(200f, Vector3.zero);
            h.ApplyDamage(50f, Vector3.zero);
            Assert.AreEqual(LifeState.Dead, h.State);
        }

        [Test]
        public void DamageEventReportsTheDirectionItCameFrom()
        {
            var h = new Health();
            Vector3 seen = Vector3.zero;
            h.OnDamaged += (_, from) => seen = from;

            var source = new Vector3(3f, 1f, -2f);
            h.ApplyDamage(10f, source);
            Assert.AreEqual(source, seen, "The HUD needs the source to point the damage arc.");
        }
    }

    public class SidearmTests
    {
        [Test]
        public void StartsLoaded()
        {
            Assert.AreEqual(Sidearm.MagazineSize, new Sidearm().Ammo);
        }

        [Test]
        public void FiringConsumesARound()
        {
            var s = new Sidearm();
            Assert.IsTrue(s.TryFire());
            Assert.AreEqual(Sidearm.MagazineSize - 1, s.Ammo);
        }

        [Test]
        public void CannotFireFasterThanTheRefireDelay()
        {
            var s = new Sidearm();
            Assert.IsTrue(s.TryFire());
            Assert.IsFalse(s.TryFire(), "Two shots in the same frame is a cheat.");

            s.Tick(Sidearm.RefireDelay + 0.01f);
            Assert.IsTrue(s.TryFire());
        }

        [Test]
        public void RunsDryAndStaysDry()
        {
            var s = new Sidearm();
            for (int i = 0; i < Sidearm.MagazineSize; i++)
            {
                Assert.IsTrue(s.TryFire(), $"Shot {i + 1} should have been available.");
                s.Tick(Sidearm.RefireDelay + 0.01f);
            }

            Assert.IsTrue(s.IsEmpty);
            Assert.IsFalse(s.TryFire(), "There is no automatic reload - that is the whole supply loop.");
        }

        [Test]
        public void AmmoIsCappedSoHoardingCannotBypassTheSupplyLoop()
        {
            var s = new Sidearm();
            s.AddAmmo(1000);
            Assert.AreEqual(Sidearm.MaxCarried, s.Ammo);
        }

        [Test]
        public void AddAmmoReportsWhatWasActuallyTaken()
        {
            var s = new Sidearm();
            s.AddAmmo(Sidearm.MaxCarried);
            Assert.AreEqual(0, s.AddAmmo(10), "A full player should take nothing from a cache.");
        }

        [Test]
        public void HeadshotsHurtMore()
        {
            Assert.Greater(Sidearm.DamageFor(headshot: true), Sidearm.DamageFor(headshot: false));
        }

        [Test]
        public void TwoHeadshotsKillACrawler()
        {
            float hp = EnemyStats.For(EnemyArchetype.Crawler).MaxHealth;
            Assert.GreaterOrEqual(Sidearm.DamageFor(true) * 2f, hp,
                "A Crawler should die to a quick pair of headshots.");
        }

        [Test]
        public void AStrikerTakesRealCommitmentToKill()
        {
            float hp = EnemyStats.For(EnemyArchetype.Striker).MaxHealth;
            Assert.Greater(hp / Sidearm.DamageFor(false), 3f,
                "The Striker should not fold to three body shots, or cover never matters.");
        }
    }

    public class GauntletTests
    {
        [Test]
        public void RestingAHandDoesNotCountAsAPunch()
        {
            var g = new Gauntlet();
            Assert.IsFalse(g.IsArmed(0.5f));
            Assert.AreEqual(0f, g.Strike(leftHand: true, controllerSpeed: 0.5f), 1e-3f);
        }

        [Test]
        public void DamageScalesWithSwingSpeed()
        {
            float slow = Gauntlet.DamageFor(Gauntlet.ArmingSpeed);
            float fast = Gauntlet.DamageFor(Gauntlet.MaxSpeed);
            Assert.Less(slow, fast);
            Assert.AreEqual(Gauntlet.MinDamage, slow, 1e-3f);
            Assert.AreEqual(Gauntlet.MaxDamage, fast, 1e-3f);
        }

        [Test]
        public void DamageSaturatesRatherThanRewardingFlailing()
        {
            Assert.AreEqual(Gauntlet.MaxDamage, Gauntlet.DamageFor(Gauntlet.MaxSpeed * 3f), 1e-3f);
        }

        [Test]
        public void CooldownIsPerHandSoPlayersCannotWindmill()
        {
            var g = new Gauntlet();
            Assert.Greater(g.Strike(leftHand: true, controllerSpeed: 4f), 0f);
            Assert.AreEqual(0f, g.Strike(leftHand: true, controllerSpeed: 4f), 1e-3f,
                "The same hand must not strike twice instantly.");

            Assert.Greater(g.Strike(leftHand: false, controllerSpeed: 4f), 0f,
                "The other hand is independent.");
        }

        [Test]
        public void CooldownExpires()
        {
            var g = new Gauntlet();
            g.Strike(leftHand: true, controllerSpeed: 4f);
            g.Tick(Gauntlet.CooldownPerHand + 0.01f);
            Assert.Greater(g.Strike(leftHand: true, controllerSpeed: 4f), 0f);
        }

        [Test]
        public void AFullSpeedPunchKillsACrawlerOutright()
        {
            Assert.GreaterOrEqual(Gauntlet.DamageFor(Gauntlet.MaxSpeed),
                EnemyStats.For(EnemyArchetype.Crawler).MaxHealth,
                "A committed punch should drop the weakest enemy, or melee is never worth the risk.");
        }
    }

    public class ScoreKeeperTests
    {
        [Test]
        public void KillsAwardArchetypePoints()
        {
            var s = new ScoreKeeper();
            int awarded = s.AwardKill(EnemyArchetype.Striker, headshot: false, melee: false);
            Assert.AreEqual(EnemyStats.For(EnemyArchetype.Striker).Score, awarded);
            Assert.AreEqual(1, s.Kills);
        }

        [Test]
        public void HeadshotsAndMeleeBothPayMore()
        {
            var plain = new ScoreKeeper().AwardKill(EnemyArchetype.Crawler, false, false);
            var head = new ScoreKeeper().AwardKill(EnemyArchetype.Crawler, true, false);
            var melee = new ScoreKeeper().AwardKill(EnemyArchetype.Crawler, false, true);

            Assert.Greater(head, plain);
            Assert.Greater(melee, plain);
            Assert.Greater(melee, head, "Melee is the riskier choice and should pay best.");
        }

        [Test]
        public void ChainedKillsBuildACombo()
        {
            var s = new ScoreKeeper();
            s.AwardKill(EnemyArchetype.Crawler, false, false);
            s.Tick(0.5f, 0f);
            int second = s.AwardKill(EnemyArchetype.Crawler, false, false);

            Assert.Greater(second, EnemyStats.For(EnemyArchetype.Crawler).Score,
                "A quick follow-up kill should be worth more than the first.");
            Assert.Greater(s.ComboMultiplier, 1f);
        }

        [Test]
        public void ComboLapsesAfterTheWindow()
        {
            var s = new ScoreKeeper();
            s.AwardKill(EnemyArchetype.Crawler, false, false);
            s.Tick(0.5f, 0f);
            s.AwardKill(EnemyArchetype.Crawler, false, false);
            Assert.Greater(s.ComboMultiplier, 1f);

            for (float t = 0; t < ScoreKeeper.ComboWindow + 1f; t += 0.1f) s.Tick(0.1f, 0f);
            Assert.AreEqual(1f, s.ComboMultiplier, 1e-3f, "The chain should lapse once kills stop.");
        }

        [Test]
        public void ComboIsCapped()
        {
            var s = new ScoreKeeper();
            for (int i = 0; i < 100; i++)
            {
                s.AwardKill(EnemyArchetype.Crawler, false, false);
                s.Tick(0.1f, 0f);
            }
            Assert.LessOrEqual(s.ComboMultiplier, ScoreKeeper.MaxCombo + 1e-3f);
        }

        [Test]
        public void FlawlessWavePaysABonus()
        {
            var clean = new ScoreKeeper();
            int cleanBonus = clean.CompleteWave(3);

            var hurt = new ScoreKeeper();
            hurt.NoteTookDamage();
            int hurtBonus = hurt.CompleteWave(3);

            Assert.AreEqual(ScoreKeeper.FlawlessWaveBonus, cleanBonus - hurtBonus);
        }

        [Test]
        public void DamageFlagResetsBetweenWaves()
        {
            var s = new ScoreKeeper();
            s.NoteTookDamage();
            s.CompleteWave(1);
            Assert.IsFalse(s.TookDamageThisWave, "Each wave gets a fresh chance at a flawless bonus.");
        }

        [Test]
        public void AccuracyIsReportedAndSafeWithNoShots()
        {
            var s = new ScoreKeeper();
            Assert.AreEqual(0f, s.Accuracy, 1e-3f, "No shots must not divide by zero.");

            s.NoteShotFired();
            s.NoteShotFired();
            s.NoteShotHit();
            Assert.AreEqual(0.5f, s.Accuracy, 1e-3f);
        }

        [Test]
        public void TracksTheTwoRoomSpecificBragStats()
        {
            var s = new ScoreKeeper();
            s.Tick(1f, 1.5f);
            s.Tick(1f, 0.5f);
            s.NoteTookCover();
            s.NoteTookCover();

            Assert.AreEqual(2f, s.DistanceWalked, 1e-3f);
            Assert.AreEqual(2, s.TimesTookCover);
            StringAssert.Contains("Distance walked", s.Summary());
            StringAssert.Contains("Times in cover", s.Summary());
        }
    }
}
