using Arena.Core.Room;
using NUnit.Framework;
using UnityEngine;

namespace Arena.Tests
{
    public class RoomGeometryTests
    {
        static readonly Vector2[] Square4x4 = RoomGeometry.Rectangle(4f, 4f);

        [Test]
        public void Rectangle_IsCounterClockwise()
        {
            Assert.Greater(RoomGeometry.SignedArea(Square4x4), 0f,
                "Rectangle() must wind CCW - wall normals depend on it.");
        }

        [Test]
        public void Area_MatchesWidthTimesDepth()
        {
            Assert.AreEqual(20f, RoomGeometry.Area(RoomGeometry.Rectangle(5f, 4f)), 1e-3f);
        }

        [Test]
        public void Area_OfDegeneratePolygon_IsZero()
        {
            Assert.AreEqual(0f, RoomGeometry.Area(new[] { Vector2.zero, Vector2.one }), 1e-6f);
            Assert.AreEqual(0f, RoomGeometry.Area(null), 1e-6f);
        }

        [Test]
        public void PointInPolygon_DistinguishesInsideFromOutside()
        {
            Assert.IsTrue(RoomGeometry.PointInPolygon(Vector2.zero, Square4x4));
            Assert.IsTrue(RoomGeometry.PointInPolygon(new Vector2(1.9f, 1.9f), Square4x4));
            Assert.IsFalse(RoomGeometry.PointInPolygon(new Vector2(2.1f, 0f), Square4x4));
            Assert.IsFalse(RoomGeometry.PointInPolygon(new Vector2(0f, -5f), Square4x4));
        }

        [Test]
        public void PointInPolygon_HandlesConcaveShape()
        {
            var room = Sim.SyntheticRoomSource.LShaped();
            // Inside the long arm.
            Assert.IsTrue(RoomGeometry.PointInPolygon(new Vector2(-1.5f, -1f), room.FloorPolygon));
            // Inside the short arm.
            Assert.IsTrue(RoomGeometry.PointInPolygon(new Vector2(-1.5f, 1.5f), room.FloorPolygon));
            // In the notch that was cut out - must NOT be inside.
            Assert.IsFalse(RoomGeometry.PointInPolygon(new Vector2(1.5f, 1.5f), room.FloorPolygon),
                "The missing corner of an L-shaped room must read as outside.");
        }

        [Test]
        public void DistanceToBoundary_IsHalfWidthAtCentre()
        {
            Assert.AreEqual(2f, RoomGeometry.DistanceToBoundary(Vector2.zero, Square4x4), 1e-3f);
        }

        [Test]
        public void SignedClearance_IsNegativeOutside()
        {
            Assert.Less(RoomGeometry.SignedClearance(new Vector2(3f, 0f), Square4x4), 0f);
            Assert.Greater(RoomGeometry.SignedClearance(Vector2.zero, Square4x4), 0f);
        }

        [Test]
        public void LargestInscribedCircle_InEmptySquare_IsHalfWidth()
        {
            float r = RoomGeometry.LargestInscribedCircle(Square4x4, null, out var c);
            Assert.AreEqual(2f, r, 0.06f);
            Assert.AreEqual(0f, c.magnitude, 0.15f, "Centre of an empty square should be near the origin.");
        }

        [Test]
        public void LargestInscribedCircle_ShrinksWhenFurnitureIsAdded()
        {
            float empty = RoomGeometry.LargestInscribedCircle(Square4x4, null, out _);

            // A big block dead centre must reduce the largest free circle.
            var blocked = new[]
            {
                Sim.SyntheticRoomSource.Volume(
                    SurfaceKind.Storage, new Vector3(0f, 0.5f, 0f), new Vector3(2f, 1f, 2f)),
            };
            float withBlock = RoomGeometry.LargestInscribedCircle(Square4x4, blocked, out _);

            Assert.Less(withBlock, empty,
                "Furniture in the middle of the room must reduce the largest clear circle.");
        }

        [Test]
        public void ClearFloorArea_EqualsFullAreaWhenEmpty()
        {
            float a = RoomGeometry.ClearFloorArea(RoomGeometry.Rectangle(4f, 3f), null, 0.05f);
            Assert.AreEqual(12f, a, 0.3f);
        }

        [Test]
        public void ClearFloorArea_SubtractsFurnitureFootprint()
        {
            var poly = RoomGeometry.Rectangle(4f, 4f);
            var vols = new[]
            {
                Sim.SyntheticRoomSource.Volume(
                    SurfaceKind.Couch, new Vector3(0f, 0.4f, 0f), new Vector3(2f, 0.8f, 1f)),
            };
            float a = RoomGeometry.ClearFloorArea(poly, vols, 0.05f);
            // 16 m2 total minus a 2 x 1 sofa footprint.
            Assert.AreEqual(14f, a, 0.4f);
        }

        [Test]
        public void ClearFloorArea_IgnoresWallMountedItems()
        {
            var poly = RoomGeometry.Rectangle(4f, 4f);
            var screen = new[]
            {
                Sim.SyntheticRoomSource.Volume(
                    SurfaceKind.WindowFrame, new Vector3(0f, 1.2f, 1.9f), new Vector3(1.2f, 1f, 0.1f)),
            };
            float a = RoomGeometry.ClearFloorArea(poly, screen, 0.05f);
            Assert.AreEqual(16f, a, 0.4f,
                "A window frame is flush with the wall and must not eat floor area.");
        }
    }
}
