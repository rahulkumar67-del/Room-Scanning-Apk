using System.Collections.Generic;
using UnityEngine;

namespace Arena.Core.Room
{
    public enum GateSeverity { Warning, Block }

    public readonly struct GateIssue
    {
        public readonly GateSeverity Severity;
        /// <summary>Shown to the player. Must be plain English, never a metric dump.</summary>
        public readonly string Message;
        /// <summary>Shown in the debug overlay only.</summary>
        public readonly string Detail;

        public GateIssue(GateSeverity severity, string message, string detail)
        {
            Severity = severity;
            Message = message;
            Detail = detail;
        }
    }

    public sealed class ValidationResult
    {
        public readonly List<GateIssue> Issues = new List<GateIssue>();
        public bool CanPlaySolo = true;
        public bool CanPlayCoop = true;
        public bool MeleeAllowed = true;
        public bool TightSpaceMode;

        public bool HasBlocker
        {
            get
            {
                foreach (var i in Issues) if (i.Severity == GateSeverity.Block) return true;
                return false;
            }
        }

        /// <summary>The single most important thing to tell the player. Null when the room is fine.</summary>
        public string PrimaryMessage
        {
            get
            {
                foreach (var i in Issues) if (i.Severity == GateSeverity.Block) return i.Message;
                foreach (var i in Issues) if (i.Severity == GateSeverity.Warning) return i.Message;
                return null;
            }
        }
    }

    /// <summary>
    /// Decides whether a room is playable before a match can start.
    ///
    /// This exists because the demo will be tested in rooms nobody has seen. A graceful
    /// "your space is too small" is the difference between a considered prototype and a
    /// client watching the arena spawn inside a wardrobe.
    /// </summary>
    public static class ValidationGate
    {
        public const float MinClearFloorArea = 6f;
        public const float MinCeilingHeight = 2.0f;
        public const int MinWallFaces = 2;
        public const int MinSupplySurfaces = 1;
        public const float TightSpaceThreshold = 8f;
        public const float MinCoopArea = 10f;

        /// <summary>
        /// Clear radius required before the gauntlet is offered at all.
        ///
        /// Derived, not guessed: an adult arm plus a held controller reaches about 0.9 m,
        /// and 0.1 m of margin on top gives 1.0 m - a 2 m clear circle the player can
        /// fully extend inside. Anything under this and the room never offers a safe
        /// swing anywhere, so melee is withheld rather than made conditional.
        ///
        /// This is deliberately a coarse, whole-room gate. It says "this room could
        /// support melee somewhere", not "you are safe right now" - the latter is the
        /// job of the runtime furniture-proximity monitor, which tracks where the player
        /// actually is. Setting this higher (a 3 m circle, say) would disable melee in
        /// essentially every furnished living room, which defeats the mechanic.
        /// </summary>
        public const float MinMeleeRadius = 1.0f;

        public static ValidationResult Evaluate(RoomAnalysis a)
        {
            var r = new ValidationResult();

            if (a.ClearFloorArea < MinClearFloorArea)
            {
                r.CanPlaySolo = false;
                r.CanPlayCoop = false;
                r.Issues.Add(new GateIssue(GateSeverity.Block,
                    "Your space is too small for this mode. Clear some floor and try again.",
                    $"Clear floor {a.ClearFloorArea:0.0} m2, need {MinClearFloorArea:0.0} m2"));
            }

            if (a.CeilingHeight < MinCeilingHeight)
            {
                r.CanPlaySolo = false;
                r.CanPlayCoop = false;
                r.Issues.Add(new GateIssue(GateSeverity.Block,
                    "The ceiling here is too low to play safely.",
                    $"Ceiling {a.CeilingHeight:0.00} m, need {MinCeilingHeight:0.00} m"));
            }

            int wallFaces = 0;
            foreach (var p in a.Room.Planes) if (p.Kind == SurfaceKind.WallFace) wallFaces++;
            if (wallFaces < MinWallFaces || a.Breaches.Count < MinWallFaces)
            {
                r.CanPlaySolo = false;
                r.CanPlayCoop = false;
                r.Issues.Add(new GateIssue(GateSeverity.Block,
                    "We could not find enough open wall to break through. Try scanning the room again.",
                    $"{wallFaces} wall faces, {a.Breaches.Count} usable breach sites"));
            }

            if (a.Supplies.Count < MinSupplySurfaces)
            {
                r.CanPlaySolo = false;
                r.CanPlayCoop = false;
                r.Issues.Add(new GateIssue(GateSeverity.Block,
                    "This room has no table or shelf to restock from. Add one and rescan.",
                    "No horizontal surface between 0.25 m and 1.4 m high"));
            }

            if (a.ClearFloorArea >= MinClearFloorArea && a.ClearFloorArea < TightSpaceThreshold)
            {
                r.TightSpaceMode = true;
                r.Issues.Add(new GateIssue(GateSeverity.Warning,
                    "Tight space. Fewer enemies at once, and take it slowly.",
                    $"Clear floor {a.ClearFloorArea:0.0} m2 is under {TightSpaceThreshold:0.0} m2"));
            }

            if (a.ClearFloorArea < MinCoopArea)
            {
                r.CanPlayCoop = false;
                r.Issues.Add(new GateIssue(GateSeverity.Warning,
                    "Not enough room for two players. Solo only in this space.",
                    $"Co-op needs {MinCoopArea:0.0} m2, this room has {a.ClearFloorArea:0.0} m2"));
            }

            if (a.InscribedRadius < MinMeleeRadius)
            {
                r.MeleeAllowed = false;
                r.Issues.Add(new GateIssue(GateSeverity.Warning,
                    "Melee is off - there is not enough clear space to swing safely.",
                    $"Largest clear circle {a.InscribedRadius:0.00} m, need {MinMeleeRadius:0.00} m"));
            }

            return r;
        }
    }
}
