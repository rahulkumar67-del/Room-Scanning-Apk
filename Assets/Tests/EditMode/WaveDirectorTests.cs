using System.Collections.Generic;
using Arena.Core.Room;
using Arena.Core.Waves;
using Arena.Sim;
using NUnit.Framework;
using UnityEngine;

namespace Arena.Tests
{
    public class WaveDirectorTests
    {
        const float Dt = 1f / 72f;

        static RoomAnalysis Living() =>
            RoomAnalysis.Build(SyntheticRoomSource.LivingRoom(), Vector3.zero);

        /// <summary>
        /// Runs a wave to completion, killing each enemy after a fixed delay, and reports
        /// what was spawned. This is the harness that lets a whole run be balanced without
        /// ever launching the game.
        /// </summary>
        static List<SpawnRequest> RunWave(WaveDirector d, Vector3 player, int maxTicks = 20000)
        {
            var spawned = new List<SpawnRequest>();
            var pending = new List<int>();
            int tick = 0;

            while (d.Phase != WavePhase.Breathing && tick++ < maxTicks)
            {
                var req = d.Tick(Dt, player);
                if (req.HasValue)
                {
                    spawned.Add(req.Value);
                    pending.Add(tick + 60); // dies about a second later
                }

                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    if (pending[i] > tick) continue;
                    pending.RemoveAt(i);
                    d.NotifyEnemyRemoved();
                }
            }
            return spawned;
        }

        // ---- Budget ---------------------------------------------------------------

        [Test]
        public void BudgetGrowsLinearlyWithWaveNumber()
        {
            Assert.AreEqual(40, WaveDirector.BudgetForWave(1));
            Assert.AreEqual(68, WaveDirector.BudgetForWave(2));
            Assert.AreEqual(96, WaveDirector.BudgetForWave(3));
            Assert.Greater(WaveDirector.BudgetForWave(10), WaveDirector.BudgetForWave(9));
        }

        [Test]
        public void SpawnedCostNeverExceedsTheWaveBudget()
        {
            for (int wave = 1; wave <= 8; wave++)
            {
                var d = new WaveDirector(Living(), seed: wave);
                d.StartWave(wave, Vector3.zero);
                var spawned = RunWave(d, Vector3.zero);

                int spent = 0;
                foreach (var s in spawned) spent += EnemyStats.For(s.Archetype).Cost;

                Assert.LessOrEqual(spent, WaveDirector.BudgetForWave(wave),
                    $"Wave {wave} overspent its budget.");
            }
        }

        [Test]
        public void EveryWaveActuallySpawnsSomething()
        {
            for (int wave = 1; wave <= 8; wave++)
            {
                var d = new WaveDirector(Living(), seed: wave * 7);
                d.StartWave(wave, Vector3.zero);
                Assert.IsNotEmpty(RunWave(d, Vector3.zero), $"Wave {wave} spawned nothing.");
            }
        }

        [Test]
        public void LaterWavesSendMoreEnemies()
        {
            var early = new WaveDirector(Living(), seed: 3);
            early.StartWave(1, Vector3.zero);
            int earlyCount = RunWave(early, Vector3.zero).Count;

            var late = new WaveDirector(Living(), seed: 3);
            late.StartWave(7, Vector3.zero);
            int lateCount = RunWave(late, Vector3.zero).Count;

            Assert.Greater(lateCount, earlyCount, "Wave 7 must be busier than wave 1.");
        }

        // ---- Concurrency ----------------------------------------------------------

        [Test]
        public void AliveCountNeverExceedsTheConcurrencyCap()
        {
            var analysis = Living();
            var d = new WaveDirector(analysis, seed: 11);
            d.StartWave(6, Vector3.zero);

            int cap = d.ConcurrencyCap(6);
            int peak = 0;

            // Deliberately never kill anything: the cap must hold on its own.
            for (int i = 0; i < 4000; i++)
            {
                d.Tick(Dt, Vector3.zero);
                peak = Mathf.Max(peak, d.AliveCount);
                Assert.LessOrEqual(d.AliveCount, cap, "Concurrency cap breached.");
            }
            Assert.AreEqual(cap, peak, "The director should actually reach its cap, not sit under it.");
        }

        [Test]
        public void SmallRoomsGetFewerSimultaneousEnemiesThanLargeOnes()
        {
            var small = new WaveDirector(
                RoomAnalysis.Build(SyntheticRoomSource.SmallRoom(), Vector3.zero));
            var large = new WaveDirector(Living());

            Assert.Less(small.ConcurrencyCap(10), large.ConcurrencyCap(10),
                "A cramped room must not be swarmed like a large one.");
        }

        [Test]
        public void CoopRaisesTheConcurrencyCap()
        {
            var solo = new WaveDirector(Living(), playerCount: 1);
            var duo = new WaveDirector(Living(), playerCount: 2);
            Assert.Greater(duo.ConcurrencyCap(5), solo.ConcurrencyCap(5));
        }

        [Test]
        public void ConcurrencyCapIsAtLeastTwoEvenInTheWorstRoom()
        {
            var d = new WaveDirector(RoomAnalysis.Build(SyntheticRoomSource.Corridor(), Vector3.zero));
            Assert.GreaterOrEqual(d.ConcurrencyCap(1), 2);
        }

        // ---- Teaching waves -------------------------------------------------------

        [Test]
        public void WaveOneIsCrawlersOnly()
        {
            var d = new WaveDirector(Living(), seed: 5);
            d.StartWave(1, Vector3.zero);
            foreach (var s in RunWave(d, Vector3.zero))
                Assert.AreEqual(EnemyArchetype.Crawler, s.Archetype,
                    "Wave 1 teaches movement and nothing else.");
        }

        [Test]
        public void WaveTwoIntroducesTheStrikerButNotTheWisp()
        {
            var unlocked = WaveDirector.UnlockedFor(2);
            CollectionAssert.Contains(unlocked, EnemyArchetype.Striker);
            CollectionAssert.DoesNotContain(unlocked, EnemyArchetype.Wisp);
        }

        [Test]
        public void WaveThreeUnlocksEverything()
        {
            var unlocked = WaveDirector.UnlockedFor(3);
            Assert.AreEqual(3, unlocked.Count);
            CollectionAssert.Contains(unlocked, EnemyArchetype.Wisp);
        }

        [Test]
        public void LaterWavesActuallyUseAllThreeArchetypes()
        {
            var seen = new HashSet<EnemyArchetype>();
            for (int seed = 0; seed < 12; seed++)
            {
                var d = new WaveDirector(Living(), seed: seed);
                d.StartWave(6, Vector3.zero);
                foreach (var s in RunWave(d, Vector3.zero)) seen.Add(s.Archetype);
            }
            Assert.AreEqual(3, seen.Count, "By wave 6 all three archetypes should appear.");
        }

        // ---- Spawn placement ------------------------------------------------------

        [Test]
        public void NothingSpawnsInsideTheWallItCameThrough()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var analysis = RoomAnalysis.Build(room, Vector3.zero);
            var d = new WaveDirector(analysis, seed: 21);
            d.StartWave(5, Vector3.zero);

            foreach (var s in RunWave(d, Vector3.zero))
                Assert.IsTrue(room.IsInsideFloor(s.Position),
                    $"{s.Archetype} spawned outside the room at {s.Position}.");
        }

        [Test]
        public void NothingSpawnsOnTopOfThePlayer()
        {
            var analysis = Living();
            var player = new Vector3(1.0f, 0f, 0.5f);
            var d = new WaveDirector(analysis, seed: 33);
            d.StartWave(5, player);

            foreach (var s in RunWave(d, player))
            {
                float dist = new Vector2(s.Position.x - player.x, s.Position.z - player.z).magnitude;
                Assert.GreaterOrEqual(dist, 1.0f,
                    $"{s.Archetype} spawned {dist:0.00} m from the player - close enough to feel cheap.");
            }
        }

        [Test]
        public void GroundEnemiesSpawnOnWalkableFloor()
        {
            var analysis = Living();
            var d = new WaveDirector(analysis, seed: 44);
            d.StartWave(6, Vector3.zero);

            foreach (var s in RunWave(d, Vector3.zero))
            {
                if (!EnemyStats.For(s.Archetype).IsGroundBound) continue;
                Assert.IsTrue(analysis.Grid.IsWalkable(s.Position),
                    $"{s.Archetype} spawned on unwalkable ground at {s.Position}.");
            }
        }

        [Test]
        public void WispsSpawnAboveHeadHeightButBelowTheCeiling()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var analysis = RoomAnalysis.Build(room, Vector3.zero);
            var d = new WaveDirector(analysis, seed: 55);
            d.StartWave(8, Vector3.zero);

            bool sawWisp = false;
            foreach (var s in RunWave(d, Vector3.zero))
            {
                if (s.Archetype != EnemyArchetype.Wisp) continue;
                sawWisp = true;
                Assert.Greater(s.Position.y, room.FloorY + 1.0f, "A Wisp that low is not flying.");
                Assert.Less(s.Position.y, room.CeilingY, "A Wisp must not spawn through the ceiling.");
            }
            Assert.IsTrue(sawWisp, "Expected at least one Wisp by wave 8.");
        }

        [Test]
        public void WispHeightIsClampedInALowRoom()
        {
            // A 1.85 m ceiling would otherwise put a 1.9 m hover height in the plaster.
            var room = SyntheticRoomSource.LowCeiling();
            float h = EnemyStats.For(EnemyArchetype.Wisp).ResolveHeight(room.FloorY, room.CeilingY);
            Assert.Less(h, room.CeilingY, "Hover height must be clamped under the ceiling.");
            Assert.Greater(h, room.FloorY, "...but still off the floor.");
        }

        // ---- Phase machine --------------------------------------------------------

        [Test]
        public void DirectorIsIdleUntilStarted()
        {
            var d = new WaveDirector(Living());
            Assert.AreEqual(WavePhase.Idle, d.Phase);
            Assert.IsNull(d.Tick(Dt, Vector3.zero));
        }

        [Test]
        public void WaveEndsOnlyAfterTheLastEnemyIsGone()
        {
            var d = new WaveDirector(Living(), seed: 2);
            d.StartWave(1, Vector3.zero);

            // Drain kills but always leave exactly one alive, so the budget can run out
            // while the wave still legitimately has an enemy standing.
            int guard = 0;
            while (d.Phase == WavePhase.Active && guard++ < 20000)
            {
                d.Tick(Dt, Vector3.zero);
                while (d.AliveCount > 1) d.NotifyEnemyRemoved();
            }

            Assert.AreEqual(WavePhase.Clearing, d.Phase, "Budget spent, so the wave should be clearing.");
            Assert.AreEqual(1, d.AliveCount);

            d.Tick(Dt, Vector3.zero);
            Assert.AreEqual(WavePhase.Clearing, d.Phase,
                "The wave must not end while an enemy is still standing.");

            d.NotifyEnemyRemoved();
            d.Tick(Dt, Vector3.zero);
            Assert.AreEqual(WavePhase.Breathing, d.Phase,
                "With the room clear the breather should begin.");
        }

        [Test]
        public void WaveDoesNotEndWhileBudgetRemains()
        {
            // Wave 1 caps at two concurrent enemies but has budget for four, so clearing
            // the field mid-wave must resume spawning rather than finish the wave.
            var d = new WaveDirector(Living(), seed: 2);
            d.StartWave(1, Vector3.zero);

            for (int i = 0; i < 600; i++) d.Tick(Dt, Vector3.zero);
            while (d.AliveCount > 0) d.NotifyEnemyRemoved();

            d.Tick(Dt, Vector3.zero);
            Assert.AreEqual(WavePhase.Active, d.Phase,
                "Killing the current pair must not end a wave that still has budget left.");
        }

        [Test]
        public void BreathePeriodEndsAndAdvancesToTheNextWave()
        {
            var d = new WaveDirector(Living(), seed: 4);
            d.StartWave(1, Vector3.zero);
            RunWave(d, Vector3.zero);
            Assert.AreEqual(WavePhase.Breathing, d.Phase);
            Assert.AreEqual(1, d.Wave);

            for (float t = 0; t < WaveDirector.BreatheDuration + 1f; t += Dt)
                d.Tick(Dt, Vector3.zero);

            Assert.AreEqual(2, d.Wave, "The next wave should start on its own after the breather.");
            Assert.AreEqual(WavePhase.Active, d.Phase);
        }

        [Test]
        public void BreachesCloseBetweenWaves()
        {
            var d = new WaveDirector(Living(), seed: 6);
            d.StartWave(1, Vector3.zero);
            Assert.IsNotEmpty(d.OpenBreaches);

            RunWave(d, Vector3.zero);
            Assert.IsEmpty(d.OpenBreaches, "Breaches must snap shut during the breather.");
        }

        [Test]
        public void OpenBreachesNeverExceedTheRoomLimit()
        {
            var analysis = Living();
            var d = new WaveDirector(analysis, seed: 8);
            d.StartWave(4, Vector3.zero);
            Assert.LessOrEqual(d.OpenBreaches.Count, analysis.MaxOpenBreaches);
        }

        // ---- Determinism ----------------------------------------------------------

        [Test]
        public void SameSeedProducesTheSameWave()
        {
            var a = new WaveDirector(Living(), seed: 99);
            a.StartWave(5, Vector3.zero);
            var first = RunWave(a, Vector3.zero);

            var b = new WaveDirector(Living(), seed: 99);
            b.StartWave(5, Vector3.zero);
            var second = RunWave(b, Vector3.zero);

            Assert.AreEqual(first.Count, second.Count);
            for (int i = 0; i < first.Count; i++)
            {
                Assert.AreEqual(first[i].Archetype, second[i].Archetype);
                Assert.Less(Vector3.Distance(first[i].Position, second[i].Position), 1e-4f);
            }
        }

        [Test]
        public void DirectorSurvivesEveryPlayableRoom()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                var analysis = RoomAnalysis.Build(room, Vector3.zero);
                if (ValidationGate.Evaluate(analysis).HasBlocker) continue;

                var d = new WaveDirector(analysis, seed: 1);
                d.StartWave(3, Vector3.zero);
                Assert.IsNotEmpty(RunWave(d, Vector3.zero), $"[{name}] wave 3 spawned nothing.");
            }
        }
    }
}
