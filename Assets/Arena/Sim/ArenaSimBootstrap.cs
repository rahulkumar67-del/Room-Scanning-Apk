using System;
using Arena.Core.Room;
using Arena.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        OpenPlan,
        CapturedJson,
    }

    /// <summary>
    /// Boots the desktop simulator: pick a room, analyse it, build stand-in geometry,
    /// drop the player in, and report what the validation gate decided.
    ///
    /// This is the harness that lets the whole game be developed and demonstrated without
    /// a headset. Press 1-9 in play mode to hot-swap rooms, which is the fastest way to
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
        MatchRunner _match;
        Ui.ArenaUiRoot _ui;

        [Header("Soak testing")]
        [Tooltip("Start a match immediately and log its progress. Also enabled by the " +
                 "-arena-soak command line flag, which is how the loop is verified in CI.")]
        public bool AutoStart;
        public float SoakLogInterval = 5f;

        float _soakTimer;
        int _soakLoggedWave;

        void Start()
        {
            _match = GetComponentInChildren<MatchRunner>();

            foreach (var arg in Environment.GetCommandLineArgs())
            {
                if (arg == "-arena-soak") AutoStart = true;

                // Hop into the headset-layout preview. The scene is otherwise identical,
                // so this is the cheapest way to look at the VR UI without hardware.
                if (arg == "-arena-vrpreview" && SceneManager.GetActiveScene().name != "Arena_VrPreview")
                {
                    SceneManager.LoadScene("Arena_VrPreview");
                    return;
                }
            }
            _visualizer = GetComponentInChildren<RoomVisualizer>();
            if (_visualizer == null)
            {
                var go = new GameObject("RoomVisualizer");
                go.transform.SetParent(transform, false);
                _visualizer = go.AddComponent<RoomVisualizer>();
            }

            _rig = FindAnyObjectByType<DesktopRig>();
            _ui = FindAnyObjectByType<Ui.ArenaUiRoot>();
            Load(Preset);
        }

        void Update()
        {
            // Number keys hot-swap the room, so awkward spaces are one keypress away.
            for (int i = 0; i < 9; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    Load((SimRoomPreset)i);
                    return;
                }
            }

            // Space starts a match, or restarts one that has ended.
            if (Input.GetKeyDown(KeyCode.Space)) StartMatch();

            // Tab switches difficulty. Ignored mid-match so a run cannot be softened
            // halfway through and still count.
            if (Input.GetKeyDown(KeyCode.Tab)) _ui?.ToggleDifficulty();

            if (AutoStart) TickSoak();
        }

        /// <summary>
        /// Unattended run used to verify the match loop actually turns over: enemies
        /// spawn, path around real furniture, reach the player and do damage. Nobody is
        /// holding the controls, so the player is expected to lose - what is being checked
        /// is that the loop advances rather than stalling or throwing.
        /// </summary>
        void TickSoak()
        {
            if (_match == null) return;

            if (_match.State == MatchState.Waiting)
            {
                StartMatch();
                Debug.Log("[Soak] Match started in '" + Analysis?.Room.Id + "'");
                return;
            }

            if (_match.State == MatchState.Over)
            {
                Debug.Log("[Soak] Finished. " + _match.Score.Summary().Replace("\n", " | "));
                AutoStart = false;
                return;
            }

            PilotAimAndFire();

            if (_match.Director.Wave != _soakLoggedWave)
            {
                _soakLoggedWave = _match.Director.Wave;
                Debug.Log($"[Soak] Wave {_soakLoggedWave} began");
            }

            _soakTimer -= Time.deltaTime;
            if (_soakTimer > 0f) return;
            _soakTimer = SoakLogInterval;

            Debug.Log(
                $"[Soak] w{_match.Director.Wave} {_match.Director.Phase} " +
                $"alive={_match.Director.AliveCount} spawned={_match.Enemies.Count} " +
                $"hp={_match.Health.Current:0} ammo={_match.Sidearm.Ammo} " +
                $"caches={_match.Caches.Count} kills={_match.Score.Kills} " +
                $"score={_match.Score.Score} acc={_match.Score.Accuracy * 100f:0}% " +
                $"cover={_match.InCover}");
        }

        /// <summary>
        /// A crude autopilot: point at the nearest living enemy and hold the trigger.
        /// Only good enough to exercise the shooting path end to end - raycast, damage,
        /// kill, score, wave advance - which is the part a soak run otherwise never
        /// touches because nobody is holding the controls.
        /// </summary>
        void PilotAimAndFire()
        {
            if (_rig == null) return;
            _rig.BotControlled = true;

            Transform nearest = null;
            float best = float.MaxValue;
            foreach (var e in _match.Enemies)
            {
                if (e == null || !e.IsAlive) continue;
                float d = Vector3.SqrMagnitude(e.transform.position - _rig.HeadPosition);
                if (d < best) { best = d; nearest = e.transform; }
            }

            if (nearest == null)
            {
                _rig.BotFire = false;
                return;
            }

            // Aim slightly high so shots land on the body rather than the floor.
            var target = nearest.position + Vector3.up * 0.2f;
            _rig.BotAimDirection = (target - _rig.AimOrigin).normalized;
            _rig.BotFire = true;
        }

        public void StartMatch()
        {
            if (_match == null || Analysis == null) return;
            if (Validation != null && Validation.HasBlocker)
            {
                LoadError = "This room cannot be played: " + Validation.PrimaryMessage;
                return;
            }
            _match.Begin(Analysis, _rig, Validation);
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
            // Swapping rooms mid-match would leave enemies pathing against stale geometry.
            if (_match != null) _match.Abandon();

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

            // In the VR preview the menu panel is world-locked exactly as it is on a
            // headset, so it has to be planted relative to the player rather than left
            // at whatever position the scene was authored with.
            if (_ui != null && _ui.Layout == Ui.HudLayout.Vr && _rig != null)
                _ui.PlacePanelInFrontOf(_rig.Eye.transform, room: room);

            _ui?.ShowRoom(Analysis, Validation);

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
            _ui?.ShowRoom(null, null);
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
            SimRoomPreset.OpenPlan => SyntheticRoomSource.OpenPlan(),
            _ => throw new ArgumentOutOfRangeException(nameof(p)),
        };

    }
}
