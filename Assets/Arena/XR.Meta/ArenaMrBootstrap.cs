using System;
using System.IO;
using Arena.Core.Room;
using Arena.Game;
using Arena.Room.Mruk;
using UnityEngine;

namespace Arena.XR.Meta
{
    /// <summary>
    /// Boot sequence on a headset: enable passthrough, read the room the user scanned in
    /// Space Setup, analyse it, run the validation gate, and either start a match or show
    /// a readable reason why this room will not work.
    ///
    /// The failure path matters as much as the success path. This will be tried in rooms
    /// nobody has seen, and "your space is too small" is the difference between a
    /// considered prototype and a client watching the arena spawn inside a wardrobe.
    /// </summary>
    public sealed class ArenaMrBootstrap : MonoBehaviour
    {
        public enum Stage { Loading, Blocked, Ready, Playing }

        [Header("Wiring")]
        public MetaPlayerRig Rig;
        public MatchRunner Match;
        public RoomEffectMesh EffectMesh;
        public Arena.Ui.ArenaUiRoot Ui;

        [Tooltip("The world-space UI panel, placed in front of the player once the room is known.")]
        public Transform UiPanel;

        [Header("Panel placement")]
        [Tooltip("Metres in front of the player the menu panel is planted.")]
        public float PanelDistance = 1.6f;
        public float PanelHeight = 1.35f;

        [Header("Options")]
        [Tooltip("Write the scanned room to JSON on load so it can be pulled with adb " +
                 "and replayed in the desktop simulator for tuning.")]
        public bool ExportRoomOnLoad = true;

        public Stage Current { get; private set; } = Stage.Loading;
        public RoomAnalysis Analysis { get; private set; }
        public ValidationResult Validation { get; private set; }
        public string Message { get; private set; } = "Reading your room...";

        void Start()
        {
            EnablePassthrough();
            LoadRoom();
        }

        bool _gripWasHeld;

        void Update()
        {
            if (Rig == null || Match == null) return;

            // Grip toggles difficulty while standing at the menu. Edge-triggered, and
            // refused mid-match so a run cannot be softened halfway through.
            bool grip = Rig.GripHeld;
            if (grip && !_gripWasHeld && Current != Stage.Playing) Ui?.ToggleDifficulty();
            _gripWasHeld = grip;

            if (Current == Stage.Ready && Rig.FireHeld) StartMatch();

            // A finished run returns to the menu, so the panel needs replanting wherever
            // the player has ended up rather than where they started.
            if (Current == Stage.Playing && Match.State == MatchState.Over)
            {
                Current = Stage.Ready;
                PlacePanelInFrontOfPlayer();
            }
        }

        /// <summary>
        /// Passthrough has to be on before the first frame renders, or the player gets a
        /// black void where their living room should be.
        /// </summary>
        void EnablePassthrough()
        {
#if ARENA_HAS_META_CORE
            if (OVRManager.instance == null)
            {
                Debug.LogWarning("[Arena] No OVRManager; passthrough cannot be enabled.");
                return;
            }

            if (!OVRManager.IsInsightPassthroughSupported())
            {
                Debug.LogWarning("[Arena] Passthrough is not supported on this device.");
                return;
            }

            OVRManager.instance.isInsightPassthroughEnabled = true;
            Debug.Log("[Arena] Passthrough enabled.");
#endif
        }

        void LoadRoom()
        {
            Current = Stage.Loading;
            Message = "Reading your room...";

            // RequestScanIfMissing sends the user through system Space Setup when the
            // headset has never been scanned, and we pick up the result on return.
            var source = new MrukRoomSource { RequestScanIfMissing = true };
            source.BeginLoad(OnRoomLoaded, OnRoomFailed);
        }

        void OnRoomLoaded(ArenaRoom room)
        {
            if (ExportRoomOnLoad) TryExportRoom(room);

            var start = Rig != null ? Rig.HeadPosition : room.FloorCenter;
            Analysis = RoomAnalysis.Build(room, start);
            Validation = ValidationGate.Evaluate(Analysis);

            if (EffectMesh != null) EffectMesh.Build(Analysis);

            PlacePanelInFrontOfPlayer();
            Ui?.ShowRoom(Analysis, Validation);

            Debug.Log(
                $"[Arena] Room '{room.Id}' | floor {Analysis.FloorArea:0.0} m2 " +
                $"(clear {Analysis.ClearFloorArea:0.0}) | ceiling {Analysis.CeilingHeight:0.00} m | " +
                $"cover {Analysis.Cover.Count} | breaches {Analysis.Breaches.Count} | " +
                $"supplies {Analysis.Supplies.Count} | melee={Validation.MeleeAllowed} | " +
                $"playable={!Validation.HasBlocker}");

            if (Validation.HasBlocker)
            {
                Current = Stage.Blocked;
                Message = Validation.PrimaryMessage;
                return;
            }

            Current = Stage.Ready;
            Message = Validation.PrimaryMessage != null
                ? Validation.PrimaryMessage + "\n\nPull a trigger to begin."
                : "Your room is ready.\n\nPull a trigger to begin.";
        }

        void OnRoomFailed(string error)
        {
            Current = Stage.Blocked;
            Message = error;
            PlacePanelInFrontOfPlayer();

            // Pass the real reason through. "No scene permission", "no rooms found" and
            // "could not read the scan" need different actions from the player, and
            // collapsing them into one generic line leaves someone stuck with no idea
            // which of the three they are looking at.
            Ui?.ShowFailure(error);
            Debug.LogWarning("[Arena] " + error);
        }

        /// <summary>
        /// Plants the menu panel in the room ahead of the player, at eye level, once -
        /// then leaves it there.
        ///
        /// Deliberately world-locked rather than following the head. A panel that chases
        /// your gaze cannot be looked away from, is uncomfortable at reading distance,
        /// and stops the player walking around their own room to see it, which is the one
        /// thing this game is asking them to do.
        /// </summary>
        void PlacePanelInFrontOfPlayer()
        {
            if (Ui == null || Rig == null || Rig.CenterEye == null) return;
            Ui.PlacePanelInFrontOf(Rig.CenterEye, PanelDistance, PanelHeight, Analysis?.Room);
        }

        public void StartMatch()
        {
            if (Current != Stage.Ready || Analysis == null) return;
            Match.Begin(Analysis, Rig, Validation);
            Current = Stage.Playing;
        }

        /// <summary>
        /// Dumps the scanned room next to the app's data so it can be pulled with
        /// adb and replayed on a desktop. This is what lets wave balance be tuned
        /// against rooms that actually exist rather than only invented ones.
        /// </summary>
        void TryExportRoom(ArenaRoom room)
        {
            try
            {
                string path = Path.Combine(Application.persistentDataPath, "scanned-room.json");
                File.WriteAllText(path, RoomJson.Serialize(room));
                Debug.Log("[Arena] Room exported to " + path);
            }
            catch (Exception e)
            {
                // Never let a debug convenience stop someone playing.
                Debug.LogWarning("[Arena] Room export failed: " + e.Message);
            }
        }
    }
}
