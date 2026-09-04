using System.Collections.Generic;
using Arena.Core.AI;
using Arena.Core.Room;
using Arena.Core.Waves;
using Arena.Sim;
using NUnit.Framework;
using UnityEngine;

namespace Arena.Tests
{
    public class DifficultyProfileTests
    {
        [Test]
        public void HardReactsFasterAndRemembersLongerThanMedium()
        {
            var m = DifficultyProfile.Medium();
            var h = DifficultyProfile.Hard();

            Assert.Less(h.ReactionTime, m.ReactionTime, "Hard must act on a sighting sooner.");
            Assert.Greater(h.MemoryDuration, m.MemoryDuration, "Hard must hunt you for longer.");
            Assert.Greater(h.FieldOfView, m.FieldOfView);
            Assert.Greater(h.HearingRadius, m.HearingRadius);
        }

        [Test]
        public void HardIsMoreTacticalNotJustTougher()
        {
            var m = DifficultyProfile.Medium();
            var h = DifficultyProfile.Hard();

            Assert.Greater(h.FlankChance, m.FlankChance);
            Assert.Greater(h.Coordination, m.Coordination);
            Assert.IsTrue(h.Suppresses);
            Assert.IsFalse(m.Suppresses);
            Assert.IsTrue(h.PredictsMovement);
            Assert.IsFalse(m.PredictsMovement);
        }

        [Test]
        public void StatInflationStaysMild()
        {
            // The design position: difficulty should come from behaviour. If these ever
            // creep up, Hard stops feeling smarter and starts feeling spongy.
            var h = DifficultyProfile.Hard();
            Assert.LessOrEqual(h.HealthMultiplier, 1.5f, "Bullet-sponge enemies are not 'hard'.");
            Assert.LessOrEqual(h.DamageMultiplier, 1.5f);
            Assert.LessOrEqual(h.SpeedMultiplier, 1.3f);
        }

        [Test]
        public void AimErrorIsBoundedByTheProfile()
        {
            var h = DifficultyProfile.Hard();
            var rng = new System.Random(1);
            var ideal = Vector3.forward;

            for (int i = 0; i < 500; i++)
            {
                var actual = h.ApplyAimError(ideal, rng);
                Assert.LessOrEqual(Vector3.Angle(ideal, actual), h.MaxAimError * 1.5f + 0.01f);
                Assert.AreEqual(1f, actual.magnitude, 1e-3f, "Aim direction must stay normalised.");
            }
        }

        [Test]
        public void AccurateProfileLandsMoreShotsOnTheIdealLine()
        {
            var rng1 = new System.Random(7);
            var rng2 = new System.Random(7);
            int mediumExact = 0, hardExact = 0;

            for (int i = 0; i < 400; i++)
            {
                if (Vector3.Angle(Vector3.forward,
                        DifficultyProfile.Medium().ApplyAimError(Vector3.forward, rng1)) < 0.01f) mediumExact++;
                if (Vector3.Angle(Vector3.forward,
                        DifficultyProfile.Hard().ApplyAimError(Vector3.forward, rng2)) < 0.01f) hardExact++;
            }

            Assert.Greater(hardExact, mediumExact, "Hard should place far more aimed shots.");
        }

        [Test]
        public void OnlyHardLeadsAMovingTarget()
        {
            var pos = Vector3.zero;
            var vel = new Vector3(3f, 0f, 0f);

            Assert.AreEqual(pos, DifficultyProfile.Medium().PredictAimPoint(pos, vel, 0.25f),
                "Medium should shoot where you are, not where you will be.");
            Assert.AreNotEqual(pos, DifficultyProfile.Hard().PredictAimPoint(pos, vel, 0.25f),
                "Hard should lead the target, which is what stops strafing working.");
        }
    }

    public class EnemyPerceptionTests
    {
        const float Dt = 1f / 72f;

        static void Advance(EnemyPerception p, float seconds, Vector3 self, Vector3 player, bool los)
        {
            for (float t = 0; t < seconds; t += Dt)
                p.Tick(Dt, self, Vector3.forward, player, Vector3.zero, los);
        }

        [Test]
        public void StartsUnaware()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            Assert.AreEqual(Awareness.Unaware, p.State);
            Assert.IsFalse(p.CanAct);
        }

        [Test]
        public void SeeingThePlayerLeadsToEngagement()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            Advance(p, 0.1f, Vector3.zero, Vector3.forward * 3f, los: true);
            Assert.AreEqual(Awareness.Engaged, p.State);
        }

        [Test]
        public void ReactionDelayGatesActing()
        {
            var profile = DifficultyProfile.Medium();
            var p = new EnemyPerception(profile);

            Advance(p, profile.ReactionTime * 0.5f, Vector3.zero, Vector3.forward * 3f, true);
            Assert.IsFalse(p.CanAct, "Must not fire before the reaction delay has elapsed.");

            Advance(p, profile.ReactionTime, Vector3.zero, Vector3.forward * 3f, true);
            Assert.IsTrue(p.CanAct);
        }

        [Test]
        public void HardActsSoonerThanMediumOnTheSameSighting()
        {
            var med = new EnemyPerception(DifficultyProfile.Medium());
            var hard = new EnemyPerception(DifficultyProfile.Hard());

            Advance(med, 0.4f, Vector3.zero, Vector3.forward * 3f, true);
            Advance(hard, 0.4f, Vector3.zero, Vector3.forward * 3f, true);

            Assert.IsTrue(hard.CanAct);
            Assert.IsFalse(med.CanAct, "Medium is meant to give the player a beat to react.");
        }

        [Test]
        public void SomethingOutsideTheViewConeIsNotSeen()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            // Directly behind, well outside a 100 degree cone.
            p.Tick(Dt, Vector3.zero, Vector3.forward, Vector3.back * 3f, Vector3.zero, true);
            Assert.AreNotEqual(Awareness.Engaged, p.State);
        }

        [Test]
        public void BreakingLineOfSightLeavesThemSearchingNotBlind()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            var seen = Vector3.forward * 3f;
            Advance(p, 1f, Vector3.zero, seen, los: true);

            Advance(p, 0.5f, Vector3.zero, Vector3.forward * 9f, los: false);

            Assert.AreEqual(Awareness.Searching, p.State);
            Assert.AreEqual(seen, p.LastKnownPosition,
                "They should hunt where you were, which is what makes hiding a delay not an escape.");
        }

        [Test]
        public void MemoryEventuallyLapses()
        {
            var profile = DifficultyProfile.Medium();
            var p = new EnemyPerception(profile);
            Advance(p, 1f, Vector3.zero, Vector3.forward * 3f, true);
            Advance(p, profile.MemoryDuration + 1f, Vector3.zero, Vector3.forward * 3f, false);
            Assert.AreEqual(Awareness.Unaware, p.State);
        }

        [Test]
        public void HardRemembersLongerThanMedium()
        {
            var med = new EnemyPerception(DifficultyProfile.Medium());
            var hard = new EnemyPerception(DifficultyProfile.Hard());

            Advance(med, 1f, Vector3.zero, Vector3.forward * 3f, true);
            Advance(hard, 1f, Vector3.zero, Vector3.forward * 3f, true);

            // Long enough that Medium has forgotten and Hard has not.
            Advance(med, 5f, Vector3.zero, Vector3.forward * 3f, false);
            Advance(hard, 5f, Vector3.zero, Vector3.forward * 3f, false);

            Assert.AreEqual(Awareness.Unaware, med.State);
            Assert.AreEqual(Awareness.Searching, hard.State);
        }

        [Test]
        public void AGunshotInRangeIsHeardThroughAWall()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            p.HearNoise(new Vector3(2f, 0f, 0f), Vector3.zero);

            Assert.AreEqual(Awareness.Searching, p.State,
                "Firing from behind cover should still give your position away.");
        }

        [Test]
        public void ADistantGunshotIsIgnored()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            p.HearNoise(new Vector3(500f, 0f, 0f), Vector3.zero);
            Assert.AreEqual(Awareness.Unaware, p.State);
        }

        [Test]
        public void BeingShotRevealsTheShooter()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            var from = new Vector3(4f, 1f, 2f);
            p.TakeHitFrom(from);

            Assert.AreEqual(Awareness.Searching, p.State);
            Assert.AreEqual(from, p.LastKnownPosition);
        }

        [Test]
        public void AimsAtTheRememberedPositionWhenItCannotSee()
        {
            var p = new EnemyPerception(DifficultyProfile.Medium());
            var seen = new Vector3(1f, 0f, 5f);
            Advance(p, 1f, Vector3.zero, seen, true);
            Advance(p, 0.3f, Vector3.zero, Vector3.forward * 20f, false);

            Assert.AreEqual(seen, p.AimTarget(Vector3.forward * 20f),
                "Shooting at a stale position is what makes a miss read as the enemy being wrong.");
        }
    }

    public class SquadBrainTests
    {
        static Vector3 Player => Vector3.zero;

        [Test]
        public void FirstArrivalAlwaysApplesDirectPressure()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 1);
            Assert.AreEqual(SquadRole.Assault, s.Join(0, Vector3.forward * 4f, Player, true),
                "Someone must always be coming at the player.");
        }

        [Test]
        public void OnlyOneSuppressorAtATime()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 3);
            for (int i = 0; i < 8; i++)
                s.Join(i, Quaternion.Euler(0, i * 40f, 0) * Vector3.forward * 4f, Player, true);

            int suppressors = 0;
            foreach (var kv in s.Roles) if (kv.Value == SquadRole.Suppressor) suppressors++;

            Assert.LessOrEqual(suppressors, 1, "Two suppressors would pin the player permanently.");
        }

        [Test]
        public void MediumNeverSuppresses()
        {
            var s = new SquadBrain(DifficultyProfile.Medium(), seed: 4);
            for (int i = 0; i < 8; i++)
                s.Join(i, Quaternion.Euler(0, i * 40f, 0) * Vector3.forward * 4f, Player, true);

            foreach (var kv in s.Roles)
                Assert.AreNotEqual(SquadRole.Suppressor, kv.Value);
        }

        [Test]
        public void FlankersNeverOutnumberTheRest()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 5);
            for (int i = 0; i < 8; i++)
                s.Join(i, Quaternion.Euler(0, i * 40f, 0) * Vector3.forward * 4f, Player, true);

            int flankers = 0;
            foreach (var kv in s.Roles) if (kv.Value == SquadRole.Flanker) flankers++;

            Assert.Less(flankers, s.MemberCount,
                "An all-flanker squad circles an empty room and never attacks.");
        }

        [Test]
        public void CrawlersAreNeverAskedToSuppress()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 6);
            s.Join(0, Vector3.forward * 4f, Player, canSuppress: true);
            for (int i = 1; i < 6; i++)
                s.Join(i, Quaternion.Euler(0, i * 50f, 0) * Vector3.forward * 4f, Player, canSuppress: false);

            for (int i = 1; i < 6; i++)
                Assert.AreNotEqual(SquadRole.Suppressor, s.RoleOf(i),
                    "A melee unit cannot pin anyone from range.");
        }

        [Test]
        public void CoordinationSpreadsAttackersAroundThePlayer()
        {
            // Everyone arrives from nearly the same direction. A coordinated squad should
            // fan out anyway; an uncoordinated one should stay bunched.
            var bunched = Vector3.forward * 4f;

            var hard = new SquadBrain(DifficultyProfile.Hard(), seed: 11);
            var medium = new SquadBrain(DifficultyProfile.Medium(), seed: 11);

            for (int i = 0; i < 4; i++)
            {
                var spot = Quaternion.Euler(0f, i * 4f, 0f) * bunched;
                hard.Join(i, spot, Player, true);
                medium.Join(i, spot, Player, true);
            }

            Assert.Less(hard.LargestUncoveredArc(), medium.LargestUncoveredArc(),
                "Hard should surround the player rather than queue up on one side.");
        }

        [Test]
        public void FullyCoordinatedSquadLeavesNoHugeSafeArc()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 21);
            for (int i = 0; i < 4; i++)
                s.Join(i, Quaternion.Euler(0f, i * 6f, 0f) * Vector3.forward * 4f, Player, true);

            Assert.Less(s.LargestUncoveredArc(), 300f,
                "Four coordinated enemies should not all sit inside one 60 degree wedge.");
        }

        [Test]
        public void LeavingFreesTheBearingForTheNextArrival()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 31);
            s.Join(0, Vector3.forward * 4f, Player, true);
            s.Join(1, Vector3.back * 4f, Player, true);
            Assert.AreEqual(2, s.MemberCount);

            s.Leave(0);
            Assert.AreEqual(1, s.MemberCount);

            s.Join(2, Vector3.forward * 4f, Player, true);
            Assert.AreEqual(2, s.MemberCount);
        }

        [Test]
        public void RejoiningKeepsTheSameRole()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 41);
            var first = s.Join(0, Vector3.forward * 4f, Player, true);
            Assert.AreEqual(first, s.Join(0, Vector3.forward * 4f, Player, true));
        }

        [Test]
        public void AttackPositionSitsAtTheAssignedRangeFromThePlayer()
        {
            var s = new SquadBrain(DifficultyProfile.Hard(), seed: 51);
            s.Join(0, Vector3.forward * 4f, Player, true);

            var pos = s.DesiredAttackPosition(0, Player, 3f);
            Assert.AreEqual(3f, new Vector2(pos.x, pos.z).magnitude, 1e-3f);
        }

        [Test]
        public void BearingMathsIsConsistent()
        {
            Assert.AreEqual(0f, SquadBrain.BearingOf(Vector3.forward, Vector3.zero), 0.5f);
            Assert.AreEqual(90f, SquadBrain.BearingOf(Vector3.right, Vector3.zero), 0.5f);
            Assert.AreEqual(-90f, SquadBrain.BearingOf(Vector3.left, Vector3.zero), 0.5f);
        }
    }

    public class TacticalPositionsTests
    {
        static RoomAnalysis Living() =>
            RoomAnalysis.Build(SyntheticRoomSource.LivingRoom(), Vector3.zero);

        [Test]
        public void FindsAFiringPositionInAFurnishedRoom()
        {
            var a = Living();
            Assert.IsTrue(TacticalPositions.TryFindFiringPosition(
                a, new Vector3(2f, 0f, 1.5f), Vector3.zero, 3f, out var spot));

            Assert.IsTrue(a.Grid.IsWalkable(spot.Position), "Must be somewhere it can stand.");
            Assert.NotNull(spot.Cover, "A firing position should be anchored to real furniture.");
        }

        [Test]
        public void FiringPositionRespectsPreferredRange()
        {
            var a = Living();
            TacticalPositions.TryFindFiringPosition(a, new Vector3(2f, 0f, 1.5f), Vector3.zero, 3f, out var spot);

            float range = new Vector2(spot.Position.x, spot.Position.z).magnitude;
            Assert.Greater(range, 1.2f, "Never picks a spot right on top of the player.");
        }

        [Test]
        public void EmptyRoomYieldsNoCoveredFiringPosition()
        {
            var a = RoomAnalysis.Build(SyntheticRoomSource.EmptyBox(), Vector3.zero);
            Assert.IsFalse(TacticalPositions.TryFindFiringPosition(
                a, Vector3.forward * 2f, Vector3.zero, 3f, out _),
                "With no furniture there is nothing to shoot from behind.");
        }

        [Test]
        public void BearingPositionsAreWalkableAndRoughlyOnBearing()
        {
            var a = Living();
            for (float bearing = -180f; bearing < 180f; bearing += 30f)
            {
                Assert.IsTrue(TacticalPositions.TryFindPositionOnBearing(
                    a, Vector3.zero, bearing, 2.5f, out var pos), $"bearing {bearing} found nothing");
                Assert.IsTrue(a.Grid.IsWalkable(pos), $"bearing {bearing} gave an unwalkable spot");
            }
        }

        [Test]
        public void BearingSearchDegradesGracefullyInACorridor()
        {
            // A 1.5 m corridor cannot honour most bearings. It must still return
            // something standable rather than throwing or returning a wall.
            var a = RoomAnalysis.Build(SyntheticRoomSource.Corridor(), Vector3.zero);
            int found = 0;
            for (float bearing = -180f; bearing < 180f; bearing += 45f)
                if (TacticalPositions.TryFindPositionOnBearing(a, Vector3.zero, bearing, 2f, out var pos)
                    && a.Grid.IsWalkable(pos)) found++;

            Assert.Greater(found, 0, "Even a corridor must yield some usable attack positions.");
        }

        static RoomAnalysis OpenPlan() =>
            RoomAnalysis.Build(SyntheticRoomSource.OpenPlan(), Vector3.zero);

        [Test]
        public void ConcealmentIsHiddenFromThePlayer()
        {
            // Uses the open-plan room deliberately: its furniture stands proud of the
            // walls, so there is somewhere to hide. See the next test for why the
            // ordinary living room is a legitimate no.
            var a = OpenPlan();
            Assert.IsTrue(TacticalPositions.TryFindConcealment(
                a, new Vector3(2.5f, 0f, 2.0f), Vector3.zero, out var spot));

            var eye = new Vector3(0f, a.Room.FloorY + 1.6f, 0f);
            var body = new Vector3(spot.Position.x, a.Room.FloorY + 0.5f, spot.Position.z);
            Assert.IsTrue(RoomAnalysis.SegmentIntersectsVolume(body, eye, spot.Cover.Volume),
                "Concealment must actually be concealed.");
            Assert.IsTrue(a.Grid.IsWalkable(spot.Position), "...and reachable.");
        }

        [Test]
        public void ConcealmentIsAlwaysGenuineWhereverItIsFound()
        {
            // The contract that matters across every room: never claim a hiding place
            // that is outside the room, unreachable, or not actually hidden. Whether a
            // given room offers one at all is a property of the room, not of the search.
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                var a = RoomAnalysis.Build(room, Vector3.zero);
                if (ValidationGate.Evaluate(a).HasBlocker) continue;

                var player = a.InscribedCenter;
                if (!TacticalPositions.TryFindConcealment(a, player + Vector3.forward, player, out var spot))
                    continue;

                Assert.IsTrue(a.Room.IsInsideFloor(spot.Position), $"[{name}] concealment outside the room");
                Assert.IsTrue(a.Grid.IsWalkable(spot.Position), $"[{name}] concealment unreachable");

                var eye = new Vector3(player.x, a.Room.FloorY + 1.6f, player.z);
                var body = new Vector3(spot.Position.x, a.Room.FloorY + 0.5f, spot.Position.z);
                Assert.IsTrue(RoomAnalysis.SegmentIntersectsVolume(body, eye, spot.Cover.Volume),
                    $"[{name}] claimed concealment does not actually block the sightline");
            }
        }

        [Test]
        public void FanningOutFindsSpotsTheNaiveOppositePointMisses()
        {
            // In an ordinary living room every piece of furniture is against a wall, so
            // the single point directly opposite the player falls outside the room every
            // time. Sampling an arc finds the usable spot beside it instead.
            var a = Living();
            Assert.IsTrue(TacticalPositions.TryFindConcealment(
                a, new Vector3(1.5f, 0f, 1.5f), Vector3.zero, out var spot),
                "A furnished room should still offer somewhere to break line of sight.");
            Assert.IsTrue(a.Room.IsInsideFloor(spot.Position));
        }

        [Test]
        public void ConcealmentIgnoresLowFurniture()
        {
            var a = OpenPlan();
            Assert.IsTrue(TacticalPositions.TryFindConcealment(
                a, new Vector3(2.5f, 0f, 2.0f), Vector3.zero, out var spot));
            Assert.AreNotEqual(CoverClass.Low, spot.Cover.Class,
                "A coffee table will not hide a standing enemy.");
        }

        [Test]
        public void ShelterDepthUsesTheApproachDirectionNotTheLongestSide()
        {
            // Regression: taking the largest dimension pushed the shelter point behind a
            // 2 m sofa by a full metre whichever way you came at it, which sent it
            // straight through the wall the sofa was against.
            var a = OpenPlan();
            CoverSpot sofa = null;
            foreach (var c in a.Cover)
                if (c.Volume.Kind == SurfaceKind.Couch) sofa = c;
            Assert.NotNull(sofa);

            float acrossFront = sofa.ExtentAlong(sofa.Volume.Rotation * Vector3.forward);
            float alongLength = sofa.ExtentAlong(sofa.Volume.Rotation * Vector3.right);

            Assert.Less(acrossFront, alongLength,
                "A sofa is shallow from the front and deep from the end.");
            Assert.AreEqual(sofa.Volume.Size.z * 0.5f, acrossFront, 1e-3f);
            Assert.AreEqual(sofa.Volume.Size.x * 0.5f, alongLength, 1e-3f);
        }

        [Test]
        public void BurnedCoverIsNoLongerOffered()
        {
            var a = Living();
            foreach (var c in a.Cover) c.HitsTaken = CoverSpot.BurnThreshold;

            Assert.IsFalse(TacticalPositions.TryFindFiringPosition(
                a, Vector3.forward * 2f, Vector3.zero, 3f, out _));
            Assert.IsFalse(TacticalPositions.TryFindConcealment(
                a, Vector3.forward * 2f, Vector3.zero, out _));
        }

        [Test]
        public void SuppressionPointSitsOnTopOfTheCover()
        {
            var a = Living();
            var cover = a.Cover[0];
            var point = TacticalPositions.SuppressionPoint(cover, Vector3.zero, a.Room.FloorY);

            Assert.AreEqual(a.Room.FloorY + cover.TopHeight, point.y, 1e-3f,
                "Suppressing fire should walk along the top edge of the furniture.");
        }

        [Test]
        public void EveryPlayableRoomSupportsTheAi()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                var a = RoomAnalysis.Build(room, Vector3.zero);
                if (ValidationGate.Evaluate(a).HasBlocker) continue;

                Assert.IsTrue(
                    TacticalPositions.TryFindPositionOnBearing(a, a.InscribedCenter, 0f, 2f, out _),
                    $"[{name}] AI could not find anywhere to attack from.");
            }
        }
    }

    public class DifficultyIntegrationTests
    {
        static RoomAnalysis Living() =>
            RoomAnalysis.Build(SyntheticRoomSource.LivingRoom(), Vector3.zero);

        [Test]
        public void HardSendsMoreThanMedium()
        {
            var med = new WaveDirector(Living(), 1, 0, DifficultyProfile.Medium());
            var hard = new WaveDirector(Living(), 1, 0, DifficultyProfile.Hard());

            Assert.Greater(hard.ScaledBudgetForWave(5), med.ScaledBudgetForWave(5));
            Assert.GreaterOrEqual(hard.ConcurrencyCap(5), med.ConcurrencyCap(5));
        }

        [Test]
        public void DifficultyNeverOverridesTheRoomsPhysicalLimit()
        {
            // The gate that stops Hard cramming eight invaders into a cupboard.
            var small = RoomAnalysis.Build(SyntheticRoomSource.SmallRoom(), Vector3.zero);
            var hard = new WaveDirector(small, 1, 0, DifficultyProfile.Hard());
            var largeMed = new WaveDirector(Living(), 1, 0, DifficultyProfile.Medium());

            Assert.LessOrEqual(hard.ConcurrencyCap(20), largeMed.ConcurrencyCap(20),
                "A tight room on Hard must not exceed a large room on Medium.");
        }

        [Test]
        public void DefaultProfileIsMediumWhenNoneSupplied()
        {
            var explicitMedium = new WaveDirector(Living(), 1, 0, DifficultyProfile.Medium());
            var defaulted = new WaveDirector(Living(), 1, 0);
            Assert.AreEqual(explicitMedium.ScaledBudgetForWave(3), defaulted.ScaledBudgetForWave(3));
        }

        [Test]
        public void BothDifficultiesRunEveryPlayableRoom()
        {
            foreach (var level in new[] { Difficulty.Medium, Difficulty.Hard })
            {
                foreach (var (name, room) in SyntheticRoomSource.AllPresets())
                {
                    var a = RoomAnalysis.Build(room, Vector3.zero);
                    if (ValidationGate.Evaluate(a).HasBlocker) continue;

                    var d = new WaveDirector(a, 1, 1, DifficultyProfile.For(level));
                    d.StartWave(3, Vector3.zero);

                    int spawned = 0;
                    var pending = new List<int>();
                    for (int tick = 0; tick < 20000 && d.Phase != WavePhase.Breathing; tick++)
                    {
                        if (d.Tick(1f / 72f, Vector3.zero).HasValue) { spawned++; pending.Add(tick + 60); }
                        for (int i = pending.Count - 1; i >= 0; i--)
                            if (pending[i] <= tick) { pending.RemoveAt(i); d.NotifyEnemyRemoved(); }
                    }
                    Assert.Greater(spawned, 0, $"[{level}/{name}] spawned nothing.");
                }
            }
        }
    }
}
