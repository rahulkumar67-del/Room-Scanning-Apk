using Arena.Core.Room;
using Arena.Sim;
using NUnit.Framework;
using UnityEngine;

namespace Arena.Tests
{
    public class FloorGridTests
    {
        [Test]
        public void Build_MarksOpenFloorWalkable()
        {
            var grid = FloorGrid.Build(SyntheticRoomSource.EmptyBox());
            Assert.Greater(grid.WalkableCount, 0);
            Assert.IsTrue(grid.IsWalkable(new Vector3(0f, 0f, 0f)), "The centre of an empty room is walkable.");
        }

        [Test]
        public void Build_MarksOutsideTheRoomUnwalkable()
        {
            var grid = FloorGrid.Build(SyntheticRoomSource.EmptyBox());
            Assert.IsFalse(grid.IsWalkable(new Vector3(10f, 0f, 10f)));
        }

        [Test]
        public void Build_CarvesFurnitureOutOfTheWalkableArea()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var grid = FloorGrid.Build(room);

            // Dead centre of the sofa.
            Assert.IsFalse(grid.IsWalkable(new Vector3(-0.6f, 0f, -1.55f)),
                "Enemies must not path straight through the sofa.");
        }

        [Test]
        public void EmptyRoom_HasMoreWalkableCellsThanFurnishedOne()
        {
            var empty = FloorGrid.Build(SyntheticRoomSource.EmptyBox());
            var full = FloorGrid.Build(SyntheticRoomSource.LivingRoom());
            Assert.Greater(empty.WalkableCount / (float)(empty.Width * empty.Height),
                           full.WalkableCount / (float)(full.Width * full.Height));
        }

        [Test]
        public void WorldToCell_RoundTripsThroughCellToWorld()
        {
            var grid = FloorGrid.Build(SyntheticRoomSource.LivingRoom());
            Assert.IsTrue(grid.WorldToCell(new Vector3(1.0f, 0f, 0.5f), out int x, out int y));

            var back = grid.CellToWorld(x, y);
            Assert.AreEqual(1.0f, back.x, grid.Cell);
            Assert.AreEqual(0.5f, back.z, grid.Cell);
        }

        [Test]
        public void NearestWalkable_EscapesFromInsideFurniture()
        {
            var grid = FloorGrid.Build(SyntheticRoomSource.LivingRoom());
            Assert.IsTrue(grid.NearestWalkable(new Vector3(-0.6f, 0f, -1.55f), out int x, out int y),
                "A spawn that lands inside the sofa must be nudged out, not left stuck.");
            Assert.IsTrue(grid.IsWalkable(x, y));
        }

        [Test]
        public void FlowField_ReachesAcrossAnOpenRoom()
        {
            var room = SyntheticRoomSource.EmptyBox();
            var grid = FloorGrid.Build(room);
            var field = grid.BuildFlowField(new Vector3(1.5f, 0f, 1.5f));

            Assert.IsTrue(grid.WorldToCell(new Vector3(-1.5f, 0f, -1.5f), out int x, out int y));
            Assert.Less(field[y * grid.Width + x], int.MaxValue,
                "The far corner of an open room must be reachable.");
        }

        [Test]
        public void StepDownhill_MovesTowardTheGoal()
        {
            var room = SyntheticRoomSource.EmptyBox();
            var grid = FloorGrid.Build(room);
            var goal = new Vector3(1.5f, 0f, 1.5f);
            var field = grid.BuildFlowField(goal);

            var pos = new Vector3(-1.5f, 0f, -1.5f);
            float before = Vector3.Distance(pos, goal);

            Assert.IsTrue(grid.StepDownhill(field, pos, out var next));
            Assert.Less(Vector3.Distance(next, goal), before,
                "Each step down the flow field must close the distance.");
        }

        [Test]
        public void StepDownhill_WalksAllTheWayToTheGoal()
        {
            var room = SyntheticRoomSource.LivingRoom();
            var grid = FloorGrid.Build(room);
            var goal = new Vector3(1.5f, 0f, 1.2f);
            var field = grid.BuildFlowField(goal);

            var pos = new Vector3(-1.8f, 0f, -0.2f);
            int steps = 0;
            while (grid.StepDownhill(field, pos, out var next) && steps < 500)
            {
                pos = next;
                steps++;
            }

            Assert.Less(steps, 500, "Pathing must terminate, not loop.");
            Assert.Less(Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(goal.x, 0f, goal.z)), 0.5f,
                "Following the field around real furniture must arrive at the goal.");
        }

        [Test]
        public void StepDownhill_ReportsFailureAtTheGoal()
        {
            var grid = FloorGrid.Build(SyntheticRoomSource.EmptyBox());
            var goal = new Vector3(0f, 0f, 0f);
            var field = grid.BuildFlowField(goal);
            Assert.IsFalse(grid.StepDownhill(field, goal, out _),
                "Standing on the goal there is nowhere further to go.");
        }
    }

    public class RoomJsonTests
    {
        [Test]
        public void RoundTrip_PreservesGeometry()
        {
            var original = SyntheticRoomSource.LivingRoom();
            string json = RoomJson.Serialize(original);

            Assert.IsTrue(RoomJson.TryDeserialize(json, out var copy, out var err), err);

            Assert.AreEqual(original.Id, copy.Id);
            Assert.AreEqual(original.FloorY, copy.FloorY, 1e-4f);
            Assert.AreEqual(original.CeilingY, copy.CeilingY, 1e-4f);
            Assert.AreEqual(original.FloorPolygon.Length, copy.FloorPolygon.Length);
            Assert.AreEqual(original.Planes.Length, copy.Planes.Length);
            Assert.AreEqual(original.Volumes.Length, copy.Volumes.Length);

            for (int i = 0; i < original.Volumes.Length; i++)
            {
                Assert.AreEqual(original.Volumes[i].Kind, copy.Volumes[i].Kind);
                Assert.Less(Vector3.Distance(original.Volumes[i].Center, copy.Volumes[i].Center), 1e-3f);
                Assert.Less(Vector3.Distance(original.Volumes[i].Size, copy.Volumes[i].Size), 1e-3f);
            }
        }

        [Test]
        public void RoundTrip_PreservesAnalysisOutcome()
        {
            // The real requirement: a replayed room must play identically to the original.
            var original = SyntheticRoomSource.LivingRoom();
            RoomJson.TryDeserialize(RoomJson.Serialize(original), out var copy, out _);

            var a = RoomAnalysis.Build(original, Vector3.zero);
            var b = RoomAnalysis.Build(copy, Vector3.zero);

            Assert.AreEqual(a.Cover.Count, b.Cover.Count);
            Assert.AreEqual(a.Breaches.Count, b.Breaches.Count);
            Assert.AreEqual(a.Supplies.Count, b.Supplies.Count);
            Assert.AreEqual(a.ClearFloorArea, b.ClearFloorArea, 0.05f);
            Assert.AreEqual(a.MaxConcurrentEnemies, b.MaxConcurrentEnemies);
        }

        [Test]
        public void EveryPreset_SurvivesARoundTrip()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                Assert.IsTrue(RoomJson.TryDeserialize(RoomJson.Serialize(room), out var copy, out var err),
                    $"[{name}] {err}");
                Assert.AreEqual(room.Volumes.Length, copy.Volumes.Length, $"[{name}] volume count changed");
            }
        }

        [Test]
        public void Deserialize_RejectsGarbageWithoutThrowing()
        {
            Assert.IsFalse(RoomJson.TryDeserialize("", out _, out var e1));
            Assert.IsNotEmpty(e1);

            Assert.IsFalse(RoomJson.TryDeserialize("{ not json", out _, out var e2));
            Assert.IsNotEmpty(e2);

            Assert.IsFalse(RoomJson.TryDeserialize("{\"version\":1}", out _, out var e3),
                "A payload with no floor polygon is not a room.");
            Assert.IsNotEmpty(e3);
        }

        [Test]
        public void Deserialize_RejectsAFutureFormatVersion()
        {
            string json = RoomJson.Serialize(SyntheticRoomSource.LivingRoom())
                .Replace("\"version\": 1", "\"version\": 99");
            Assert.IsFalse(RoomJson.TryDeserialize(json, out _, out var err));
            StringAssert.Contains("99", err);
        }

        [Test]
        public void SerializedRoomSource_LoadsThroughTheInterface()
        {
            string json = RoomJson.Serialize(SyntheticRoomSource.LivingRoom());
            var src = new SerializedRoomSource(json, "test");

            ArenaRoom loaded = null;
            string failure = null;
            src.BeginLoad(r => loaded = r, e => failure = e);

            Assert.IsNull(failure);
            Assert.IsNotNull(loaded);
            Assert.AreEqual("living-room", loaded.Id);
        }

        [Test]
        public void SerializedRoomSource_ReportsFailureRatherThanThrowing()
        {
            string failure = null;
            new SerializedRoomSource("rubbish").BeginLoad(_ => { }, e => failure = e);
            Assert.IsNotEmpty(failure);
        }
    }
}
