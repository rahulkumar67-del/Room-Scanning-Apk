using System;
using Arena.Core.Combat;
using Arena.Core.Room;
using Arena.Game;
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
        GUIStyle _hudStyle;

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
                if (arg == "-arena-soak") AutoStart = true;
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
            SimRoomPreset.OpenPlan => SyntheticRoomSource.OpenPlan(),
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

            DrawMatchHud();
            GUILayout.EndArea();
        }

        void DrawMatchHud()
        {
            if (_match == null) return;

            if (_match.State == MatchState.Waiting)
            {
                GUILayout.Label(
                    "<b>[Space]</b> start   <b>LMB</b> shoot   <b>F/R</b> punch   " +
                    "<b>Ctrl</b> crouch   <b>E</b> grab", _hudStyle);
                return;
            }

            var s = _match.Score;

            if (_match.State == MatchState.Over)
            {
                GUILayout.Label(
                    "<b><color=#ff6b6b>RUN OVER</color></b>   <i>[Space] again</i>\n" +
                    s.Summary().Replace("\n", "\n"), _hudStyle);
                return;
            }

            string cover = _match.InCover
                ? "<color=#6bb8ff><b>SHIELDED</b></color>"
                : "<color=#8b93a0>exposed</color>";

            GUILayout.Label(
                $"<b>Wave {_match.Director.Wave}</b>  {_match.Director.Phase}   {cover}\n" +
                $"health {_match.Health.Current:0}/{_match.Health.RegenCeiling:0}   " +
                $"ammo {_match.Sidearm.Ammo}   enemies {_match.Director.AliveCount}\n" +
                $"score {s.Score:N0}   x{s.ComboMultiplier:0.0}   " +
                $"acc {s.Accuracy * 100f:0}%   cover {s.TimesTookCover}   " +
                $"<i>{_match.LastEvent}</i>",
                _hudStyle);

            if (_match.Health.State == LifeState.Downed)
                GUILayout.Label(
                    $"<color=#ff6b6b><b>DOWN</b> - bleeding out {_match.Health.BleedRemaining:0.0}s</color>",
                    _hudStyle);
        }

        static string Tick(bool b) => b ? "<color=#6bcf7f>yes</color>" : "<color=#ff6b6b>no</color>";
    }
}
