using System;
using Arena.Core.Room;
using UnityEngine;

namespace Arena.Sim
{
    /// <summary>Which procedural room the simulator should load.</summary>
    public enum SimRoomPreset
    {
        LivingRoom,
        SmallRoom,
        Corridor,
        LowCeiling,
        Cupboard,
        EmptyBox,
        OneSurface,
        LShaped,
        CapturedJson,
    }

    /// <summary>
    /// Boots the desktop simulator: pick a room, analyse it, build stand-in geometry,
    /// drop the player in, and report what the validation gate decided.
    ///
    /// This is the harness that lets the whole game be developed and demonstrated without
    /// a headset. Press 1-8 in play mode to hot-swap rooms, which is the fastest way to
    /// see how the analysis copes with an awkward space.
    /// </summary>
    public sealed class ArenaSimBootstrap : MonoBehaviour
    {
        [Header("Room")]
        public SimRoomPreset Preset = SimRoomPreset.LivingRoom;

        [Tooltip("Room JSON exported from a headset. Used when Preset is CapturedJson.")]
        [TextArea(3, 10)]
        public string CapturedRoomJson = "";

        [Header("Debug")]
        public bool ShowOverlay = true;
        public bool ShowHud = true;

        public RoomAnalysis Analysis { get; private set; }
        public ValidationResult Validation { get; private set; }
        public string LoadError { get; private set; }

        RoomVisualizer _visualizer;
        DesktopRig _rig;
        GUIStyle _hudStyle;

        void Start()
        {
            _visualizer = GetComponentInChildren<RoomVisualizer>();
            if (_visualizer == null)
            {
                var go = new GameObject("RoomVisualizer");
                go.transform.SetParent(transform, false);
                _visualizer = go.AddComponent<RoomVisualizer>();
            }

            _rig = FindAnyObjectByType<DesktopRig>();
            Load(Preset);
        }

        void Update()
        {
            // Number keys hot-swap the room, so awkward spaces are one keypress away.
            for (int i = 0; i < 8; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    Load((SimRoomPreset)i);
                    break;
                }
            }
        }

        public void Load(SimRoomPreset preset)
        {
            Preset = preset;
            LoadError = null;

            IRoomSource source = preset == SimRoomPreset.CapturedJson
                ? new SerializedRoomSource(CapturedRoomJson, "captured")
                : new SyntheticRoomSource(preset.ToString(), () => Factory(preset));

            source.BeginLoad(OnRoomLoaded, OnRoomFailed);
        }

        void OnRoomLoaded(ArenaRoom room)
        {
            var start = room.FloorCenter;
            Analysis = RoomAnalysis.Build(room, start);
            Validation = ValidationGate.Evaluate(Analysis);

            _visualizer.ShowAnalysisOverlay = ShowOverlay;
            _visualizer.Rebuild(Analysis);

            if (_rig != null)
            {
                // Drop the player at the middle of the largest clear circle - the one spot
                // guaranteed not to be inside the sofa.
                var spawn = Analysis.InscribedRadius > 0.3f ? Analysis.InscribedCenter : start;
                MovePlayerTo(spawn + Vector3.up * 0.05f);
            }

            Debug.Log(
                $"[Arena] Loaded '{room.Id}' | floor {Analysis.FloorArea:0.0} m2 " +
                $"(clear {Analysis.ClearFloorArea:0.0}) | ceiling {Analysis.CeilingHeight:0.00} m | " +
                $"cover {Analysis.Cover.Count} | breaches {Analysis.Breaches.Count} | " +
                $"supplies {Analysis.Supplies.Count} | circle r={Analysis.InscribedRadius:0.00} m | " +
                $"size {Analysis.SizeClass} | playable={!Validation.HasBlocker}");
        }

        void OnRoomFailed(string error)
        {
            LoadError = error;
            Analysis = null;
            Validation = null;
            _visualizer.Clear();
            Debug.LogWarning("[Arena] Room load failed: " + error);
        }

        void MovePlayerTo(Vector3 position)
        {
            // CharacterController fights direct transform writes; disable it briefly.
            var cc = _rig.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            _rig.transform.position = position;
            if (cc != null) cc.enabled = true;
        }

        static ArenaRoom Factory(SimRoomPreset p) => p switch
        {
            SimRoomPreset.LivingRoom => SyntheticRoomSource.LivingRoom(),
            SimRoomPreset.SmallRoom => SyntheticRoomSource.SmallRoom(),
            SimRoomPreset.Corridor => SyntheticRoomSource.Corridor(),
            SimRoomPreset.LowCeiling => SyntheticRoomSource.LowCeiling(),
            SimRoomPreset.Cupboard => SyntheticRoomSource.Cupboard(),
            SimRoomPreset.EmptyBox => SyntheticRoomSource.EmptyBox(),
            SimRoomPreset.OneSurface => SyntheticRoomSource.OneSurface(),
            SimRoomPreset.LShaped => SyntheticRoomSource.LShaped(),
            _ => throw new ArgumentOutOfRangeException(nameof(p)),
        };

        void OnGUI()
        {
            if (!ShowHud) return;

            _hudStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                richText = true,
                padding = new RectOffset(10, 10, 6, 6),
            };

            GUILayout.BeginArea(new Rect(12, 12, 520, 340), GUI.skin.box);

            if (LoadError != null)
            {
                GUILayout.Label("<b>Room failed to load</b>\n" + LoadError, _hudStyle);
            }
            else if (Analysis != null)
            {
                var a = Analysis;
                GUILayout.Label(
                    $"<b>{a.Room.Id}</b>   <i>[1-8] switch room</i>\n" +
                    $"floor {a.FloorArea:0.0} m2, clear {a.ClearFloorArea:0.0} m2, {a.SizeClass}\n" +
                    $"ceiling {a.CeilingHeight:0.00} m, clear circle r = {a.InscribedRadius:0.00} m\n" +
                    $"cover {a.Cover.Count}   breaches {a.Breaches.Count}   supplies {a.Supplies.Count}\n" +
                    $"max enemies {a.MaxConcurrentEnemies}, max breaches open {a.MaxOpenBreaches}",
                    _hudStyle);

                if (Validation != null)
                {
                    string verdict = Validation.HasBlocker
                        ? "<color=#ff6b6b><b>BLOCKED</b></color>"
                        : "<color=#6bcf7f><b>PLAYABLE</b></color>";
                    GUILayout.Label(
                        $"{verdict}   solo {Tick(Validation.CanPlaySolo)}  " +
                        $"co-op {Tick(Validation.CanPlayCoop)}  melee {Tick(Validation.MeleeAllowed)}",
                        _hudStyle);

                    foreach (var issue in Validation.Issues)
                    {
                        string colour = issue.Severity == GateSeverity.Block ? "#ff6b6b" : "#e0b34a";
                        GUILayout.Label($"<color={colour}>* {issue.Message}</color>\n   <i>{issue.Detail}</i>",
                            _hudStyle);
                    }
                }
            }

            if (_rig != null)
                GUILayout.Label(
                    $"walked {_rig.DistanceWalked:0.0} m   {(_rig.IsCrouching ? "crouched" : "standing")}",
                    _hudStyle);

            GUILayout.EndArea();
        }

        static string Tick(bool b) => b ? "<color=#6bcf7f>yes</color>" : "<color=#ff6b6b>no</color>";
    }
}
