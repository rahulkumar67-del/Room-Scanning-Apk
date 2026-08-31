using Arena.Core.Room;
using Arena.Sim;
using NUnit.Framework;
using UnityEngine;

namespace Arena.Tests
{
    public class ValidationGateTests
    {
        static ValidationResult Gate(ArenaRoom room) =>
            ValidationGate.Evaluate(RoomAnalysis.Build(room, Vector3.zero));

        [Test]
        public void LivingRoom_IsFullyPlayable()
        {
            var r = Gate(SyntheticRoomSource.LivingRoom());
            Assert.IsFalse(r.HasBlocker, "The reference living room must pass every gate.");
            Assert.IsTrue(r.CanPlaySolo);
            Assert.IsTrue(r.CanPlayCoop);
            Assert.IsFalse(r.TightSpaceMode);
        }

        [Test]
        public void Cupboard_IsBlockedForBeingTooSmall()
        {
            var r = Gate(SyntheticRoomSource.Cupboard());
            Assert.IsTrue(r.HasBlocker);
            Assert.IsFalse(r.CanPlaySolo);
            StringAssert.Contains("too small", r.PrimaryMessage);
        }

        [Test]
        public void LowCeiling_IsBlocked()
        {
            var r = Gate(SyntheticRoomSource.LowCeiling());
            Assert.IsTrue(r.HasBlocker);
            Assert.IsFalse(r.CanPlaySolo);
            StringAssert.Contains("ceiling", r.PrimaryMessage.ToLowerInvariant());
        }

        [Test]
        public void EmptyBox_IsBlockedForHavingNowhereToRestock()
        {
            var r = Gate(SyntheticRoomSource.EmptyBox());
            Assert.IsTrue(r.HasBlocker, "A room with no table or shelf cannot support the ammo loop.");
            StringAssert.Contains("restock", r.PrimaryMessage);
        }

        [Test]
        public void SmallRoom_PlaysInTightSpaceModeRatherThanBeingBlocked()
        {
            var r = Gate(SyntheticRoomSource.SmallRoom());
            Assert.IsFalse(r.HasBlocker, "A small but legal room should degrade, not refuse to play.");
            Assert.IsTrue(r.TightSpaceMode);
            Assert.IsTrue(r.CanPlaySolo);
            Assert.IsFalse(r.CanPlayCoop, "Two people do not fit in a room this size.");
        }

        [Test]
        public void MeleeIsDisabledWhenThereIsNoRoomToSwing()
        {
            var r = Gate(SyntheticRoomSource.Corridor());
            Assert.IsFalse(r.MeleeAllowed,
                "A 1.5 m wide corridor must not let the player throw punches.");
        }

        [Test]
        public void MeleeIsAllowedInTheLivingRoom()
        {
            var a = RoomAnalysis.Build(SyntheticRoomSource.LivingRoom(), Vector3.zero);
            Assert.IsTrue(ValidationGate.Evaluate(a).MeleeAllowed,
                $"The reference living room must support melee. Largest clear circle was " +
                $"{a.InscribedRadius:0.000} m against a threshold of {ValidationGate.MinMeleeRadius:0.000} m.");
        }

        [Test]
        public void WallMountedScreen_DoesNotEatFloorSpace()
        {
            // Regression: a television has a wide footprint but hangs at 1.25 m. Treating
            // it as furniture underfoot shrank the clear floor and killed the melee gate.
            var room = SyntheticRoomSource.LivingRoom();
            var withScreen = RoomAnalysis.Build(room, Vector3.zero);

            var stripped = SyntheticRoomSource.LivingRoom();
            var keep = new System.Collections.Generic.List<RoomVolume>();
            foreach (var v in stripped.Volumes)
                if (v.Kind != SurfaceKind.Screen) keep.Add(v);
            stripped.Volumes = keep.ToArray();

            var withoutScreen = RoomAnalysis.Build(stripped, Vector3.zero);

            Assert.AreEqual(withoutScreen.ClearFloorArea, withScreen.ClearFloorArea, 0.05f,
                "A wall-mounted screen must not reduce the usable floor.");
            Assert.AreEqual(withoutScreen.Cover.Count, withScreen.Cover.Count,
                "A wall-mounted screen is not something you can hide behind.");
        }

        [Test]
        public void EveryBlockerCarriesAPlayerReadableMessage()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                var r = Gate(room);
                foreach (var issue in r.Issues)
                {
                    Assert.IsNotEmpty(issue.Message, $"[{name}] every issue needs a player-facing message");
                    Assert.IsNotEmpty(issue.Detail, $"[{name}] every issue needs a debug detail");
                    Assert.IsFalse(issue.Message.Contains("m2"),
                        $"[{name}] player-facing copy must not leak raw metrics: {issue.Message}");
                }
            }
        }

        [Test]
        public void CoopAlwaysImpliesSolo()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                var r = Gate(room);
                if (r.CanPlayCoop)
                    Assert.IsTrue(r.CanPlaySolo, $"[{name}] a room good enough for two must be good enough for one.");
            }
        }
    }

    /// <summary>
    /// The sweep that stops the demo dying in a room nobody has seen. Every preset must
    /// either be playable or be refused with a clear reason - never crash, never hang,
    /// and never return a half-built analysis.
    /// </summary>
    public class RoomRobustnessSweepTests
    {
        [Test]
        public void EveryPreset_AnalysesWithoutThrowing()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                RoomAnalysis a = null;
                Assert.DoesNotThrow(() => a = RoomAnalysis.Build(room, Vector3.zero),
                    $"[{name}] analysis threw");

                Assert.NotNull(a.Grid, $"[{name}] no floor grid");
                Assert.Greater(a.FloorArea, 0f, $"[{name}] zero floor area");
                Assert.GreaterOrEqual(a.ClearFloorArea, 0f, $"[{name}] negative clear area");
                Assert.LessOrEqual(a.ClearFloorArea, a.FloorArea + 0.5f,
                    $"[{name}] clear floor cannot exceed total floor");
                Assert.GreaterOrEqual(a.InscribedRadius, 0f, $"[{name}] negative inscribed radius");
            }
        }

        [Test]
        public void EveryPreset_ReachesAVerdict()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                var a = RoomAnalysis.Build(room, Vector3.zero);
                var r = ValidationGate.Evaluate(a);

                if (r.HasBlocker)
                    Assert.IsNotNull(r.PrimaryMessage, $"[{name}] blocked with no explanation");
                else
                    Assert.IsTrue(r.CanPlaySolo, $"[{name}] not blocked but also not playable");
            }
        }

        [Test]
        public void PlayableRooms_AlwaysOfferBreachesAndSupplies()
        {
            foreach (var (name, room) in SyntheticRoomSource.AllPresets())
            {
                var a = RoomAnalysis.Build(room, Vector3.zero);
                if (ValidationGate.Evaluate(a).HasBlocker) continue;

                Assert.GreaterOrEqual(a.Breaches.Count, 2, $"[{name}] playable but under two breach sites");
                Assert.GreaterOrEqual(a.Supplies.Count, 1, $"[{name}] playable but nowhere to restock");
                Assert.GreaterOrEqual(a.SelectBreaches(2, Vector3.zero).Count, 1,
                    $"[{name}] breach selection returned nothing");
            }
        }
    }
}
