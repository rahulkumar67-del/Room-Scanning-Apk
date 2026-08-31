using Arena.Core.Room;
using Arena.Sim;
using NUnit.Framework;
using UnityEngine;

namespace Arena.Tests
{
    public class RoomAnalysisTests
    {
        static RoomAnalysis Analyse(ArenaRoom room) => RoomAnalysis.Build(room, Vector3.zero);

        // ---- Cover classification ------------------------------------------------

        [Test]
        public void Classify_MapsHeightsToCoverBands()
        {
            Assert.AreEqual(CoverClass.None, RoomAnalysis.Classify(0.1f));
            Assert.AreEqual(CoverClass.Low, RoomAnalysis.Classify(0.42f), "A coffee table is low cover.");
            Assert.AreEqual(CoverClass.Mid, RoomAnalysis.Classify(0.84f), "A sofa back is mid cover.");
            Assert.AreEqual(CoverClass.High, RoomAnalysis.Classify(1.2f), "A shelf unit is full cover.");
        }

        [Test]
        public void Classify_BoundariesAreStable()
        {
            Assert.AreEqual(CoverClass.Low, RoomAnalysis.Classify(0.49f));
            Assert.AreEqual(CoverClass.Mid, RoomAnalysis.Classify(0.50f));
            Assert.AreEqual(CoverClass.Mid, RoomAnalysis.Classify(1.10f));
            Assert.AreEqual(CoverClass.High, RoomAnalysis.Classify(1.11f));
        }

        [Test]
        public void LivingRoom_FindsSofaTableAndShelfAsCover()
        {
            var a = Analyse(SyntheticRoomSource.LivingRoom());
            Assert.AreEqual(3, a.Cover.Count,
                "Sofa, coffee table and shelf are cover; the wall screen is too thin to hide behind.");

            CollectionAssert.Contains(CoverClasses(a), CoverClass.Low);
            CollectionAssert.Contains(CoverClasses(a), CoverClass.Mid);
            CollectionAssert.Contains(CoverClasses(a), CoverClass.High);
        }

        static System.Collections.Generic.List<CoverClass> CoverClasses(RoomAnalysis a)
        {
            var l = new System.Collections.Generic.List<CoverClass>();
            foreach (var c in a.Cover) l.Add(c.Class);
            return l;
        }

        [Test]
        public void EmptyBox_HasNoCover()
        {
            var a = Analyse(SyntheticRoomSource.EmptyBox());
            Assert.AreEqual(0, a.Cover.Count);
        }

        // ---- Breaches ------------------------------------------------------------

        [Test]
        public void LivingRoom_ProducesUsableBreachSites()
        {
            var a = Analyse(SyntheticRoomSource.LivingRoom());
            Assert.GreaterOrEqual(a.Breaches.Count, 2, "Need at least two ways in.");
            foreach (var b in a.Breaches)
                Assert.GreaterOrEqual(b.Clearance, 0.8f,
                    "Every breach must have standing room in front of it.");
        }

        [Test]
        public void Breaches_AreSortedByScoreDescending()
        {
            var a = Analyse(SyntheticRoomSource.LivingRoom());
            for (int i = 1; i < a.Breaches.Count; i++)
                Assert.GreaterOrEqual(a.Breaches[i - 1].Score, a.Breaches[i].Score);
        }

        [Test]
        public void SelectBreaches_RespectsMinimumSpread()
        {
            var a = Analyse(SyntheticRoomSource.LivingRoom());
            var chosen = a.SelectBreaches(3, Vector3.zero, minSpread: 1.5f);
            Assert.GreaterOrEqual(chosen.Count, 2);

            for (int i = 0; i < chosen.Count; i++)
            {
                for (int j = i + 1; j < chosen.Count; j++)
                {
                    var p = chosen[i].Position;
                    var q = chosen[j].Position;
                    float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(q.x, q.z));
                    Assert.GreaterOrEqual(d, 1.5f - 1e-3f,
                        "Two breaches opened closer than the spread would funnel every wave into one corner.");
                }
            }
        }

        [Test]
        public void SelectBreaches_NeverSpawnsOnTopOfThePlayer()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var a = RoomAnalysis.Build(room, Vector3.zero);

            // Stand hard against the +X wall, where the shelf is.
            var playerAtWall = new Vector3(2.2f, 0f, 0f);
            foreach (var b in a.SelectBreaches(3, playerAtWall))
            {
                float d = Vector2.Distance(
                    new Vector2(b.Position.x, b.Position.z),
                    new Vector2(playerAtWall.x, playerAtWall.z));
                Assert.GreaterOrEqual(d, 1.2f,
                    "A breach must never open within arms reach of the player.");
            }
        }

        [Test]
        public void SelectBreaches_InCorridor_StillReturnsSomething()
        {
            var a = Analyse(SyntheticRoomSource.Corridor());
            var chosen = a.SelectBreaches(2, Vector3.zero);
            Assert.GreaterOrEqual(chosen.Count, 1,
                "Even a bad room must yield at least one breach rather than spawning nothing.");
        }

        // ---- Supplies ------------------------------------------------------------

        [Test]
        public void LivingRoom_PutsSuppliesOnRealSurfaces()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var a = RoomAnalysis.Build(room, Vector3.zero);
            Assert.GreaterOrEqual(a.Supplies.Count, 2, "Table, shelf and sofa seat are all restock points.");

            foreach (var s in a.Supplies)
            {
                Assert.IsTrue(s.Kind.IsSupplySurface());
                var v = room.Volumes[s.VolumeIndex];
                Assert.AreEqual(v.TopY, s.Position.y, 0.06f,
                    "A cache must sit on the top face of the furniture, not float or sink.");
            }
        }

        [Test]
        public void EmptyBox_HasNoSupplies()
        {
            Assert.AreEqual(0, Analyse(SyntheticRoomSource.EmptyBox()).Supplies.Count);
        }

        // ---- Size classification -------------------------------------------------

        [Test]
        public void SizeClass_ScalesEnemyCountWithSpace()
        {
            var small = Analyse(SyntheticRoomSource.SmallRoom());
            var living = Analyse(SyntheticRoomSource.LivingRoom());

            Assert.Less(small.MaxConcurrentEnemies, living.MaxConcurrentEnemies,
                "A cramped room must not get the same number of enemies as a large one.");
        }

        [Test]
        public void MaxOpenBreaches_IsThreeOnlyInLargeRooms()
        {
            Assert.AreEqual(2, Analyse(SyntheticRoomSource.SmallRoom()).MaxOpenBreaches);
            Assert.AreEqual(3, Analyse(SyntheticRoomSource.LivingRoom()).MaxOpenBreaches);
        }

        // ---- Line of sight through cover ----------------------------------------

        [Test]
        public void CoverProtecting_FindsSofaBetweenPlayerAndThreat()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var a = RoomAnalysis.Build(room, Vector3.zero);

            // Crouched just behind the sofa, threat on the far side of it.
            var head = new Vector3(-0.6f, 0.75f, -2.1f);
            var threat = new Vector3(-0.6f, 1.2f, 1.0f);

            Assert.IsNotNull(a.CoverProtecting(head, threat),
                "Crouching behind the sofa must register as being in cover.");
        }

        [Test]
        public void CoverProtecting_ReturnsNullWhenStandingTall()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var a = RoomAnalysis.Build(room, Vector3.zero);

            // Same spot, but standing up so the head clears the sofa back.
            var head = new Vector3(-0.6f, 1.65f, -2.1f);
            var threat = new Vector3(-0.6f, 1.2f, 1.0f);

            Assert.IsNull(a.CoverProtecting(head, threat),
                "Standing up behind a sofa must not count as cover.");
        }

        [Test]
        public void CoverProtecting_IgnoresBurnedCover()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var a = RoomAnalysis.Build(room, Vector3.zero);

            var head = new Vector3(-0.6f, 0.75f, -2.1f);
            var threat = new Vector3(-0.6f, 1.2f, 1.0f);

            var spot = a.CoverProtecting(head, threat);
            Assert.IsNotNull(spot);

            spot.HitsTaken = CoverSpot.BurnThreshold;
            Assert.IsTrue(spot.IsBurned);
            Assert.IsNull(a.CoverProtecting(head, threat),
                "Cover that has been shot to pieces must stop protecting the player.");
        }

        [Test]
        public void SegmentIntersectsVolume_RespectsRotation()
        {
            // A long thin board rotated 90 degrees about Y.
            var v = SyntheticRoomSource.Volume(
                SurfaceKind.Storage, new Vector3(0f, 0.5f, 0f), new Vector3(2f, 1f, 0.2f), yaw: 90f);

            // Yawing 90 degrees swings the 2 m extent onto world Z and the 0.2 m
            // thickness onto world X, so the board now occupies x +/-0.1, z +/-1.

            // A ray along Z at x = 0 goes through the thickness.
            Assert.IsTrue(RoomAnalysis.SegmentIntersectsVolume(
                new Vector3(0f, 0.5f, -2f), new Vector3(0f, 0.5f, 2f), v));

            // A ray along X at z = 0.9 is still within the 2 m span, so it is blocked.
            Assert.IsTrue(RoomAnalysis.SegmentIntersectsVolume(
                new Vector3(-2f, 0.5f, 0.9f), new Vector3(2f, 0.5f, 0.9f), v));

            // Past the end of the board it passes freely - this is what proves the
            // rotation was applied rather than the box being treated as axis-aligned.
            Assert.IsFalse(RoomAnalysis.SegmentIntersectsVolume(
                new Vector3(-2f, 0.5f, 1.5f), new Vector3(2f, 0.5f, 1.5f), v));

            // Without the yaw the same ray at z = 1.5 would also miss, so check the
            // complementary case: unrotated, the board spans X and a Z-ray at x = 0.9 hits.
            var unrotated = SyntheticRoomSource.Volume(
                SurfaceKind.Storage, new Vector3(0f, 0.5f, 0f), new Vector3(2f, 1f, 0.2f), yaw: 0f);
            Assert.IsTrue(RoomAnalysis.SegmentIntersectsVolume(
                new Vector3(0.9f, 0.5f, -2f), new Vector3(0.9f, 0.5f, 2f), unrotated));
            Assert.IsFalse(RoomAnalysis.SegmentIntersectsVolume(
                new Vector3(1.5f, 0.5f, -2f), new Vector3(1.5f, 0.5f, 2f), unrotated));
        }
    }
}
