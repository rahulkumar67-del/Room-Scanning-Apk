using Arena.Core.AI;
using Arena.Core.Room;
using Arena.Game;
using UnityEngine;

namespace Arena.Ui
{
    /// <summary>
    /// Owns the three screens and decides which one is up.
    ///
    /// The screens themselves know nothing about each other or about how the match is
    /// started - they raise events and render what they are given. This sits between them
    /// and the match, so the same screens serve the desktop simulator and the headset with
    /// only the input wiring differing.
    /// </summary>
    public sealed class ArenaUiRoot : MonoBehaviour
    {
        [Header("Wiring")]
        [Tooltip("Assigned by the scene builder.")]
        public MatchRunner Match;

        [Header("Layout")]
        public HudLayout Layout = HudLayout.Screen;

        [Tooltip("VR only: small canvas on the off hand carrying health, ammo, wave and score.")]
        public Transform WristCanvas;

        [Tooltip("VR only: head-referenced canvas carrying transient cues and nothing else.")]
        public Transform HeadCanvas;

        [Header("Copy")]
        public string StartHint = "PRESS SPACE TO BEGIN";
        public string RestartHint = "PRESS SPACE TO RUN IT AGAIN";

        public HomeScreen Home { get; private set; }
        public PlayHud Hud { get; private set; }
        public ResultsScreen Results { get; private set; }

        MatchRunner _match;
        MatchState _lastState = MatchState.Waiting;
        string _startHint = "";
        string _restartHint = "";

        /// <summary>
        /// The screens are constructed at runtime rather than baked into the scene.
        ///
        /// They are still defined entirely in code either way, but building them here
        /// avoids every serialization trap: the screens cache dozens of references to
        /// their own labels, and edit-time construction would save the hierarchy while
        /// leaving all of those null when the scene is loaded.
        /// </summary>
        void Awake() => Build(transform, Match, StartHint, RestartHint);

        /// <summary>
        /// Builds all three screens under one canvas.
        /// <paramref name="canvasRoot"/> is a screen canvas on desktop and a world-space
        /// panel on a headset; nothing below here needs to know which.
        /// </summary>
        public void Build(Transform canvasRoot, MatchRunner match, string startHint, string restartHint)
        {
            _match = match;
            _startHint = startHint;
            _restartHint = restartHint;

            Home = NewScreen<HomeScreen>("HomeScreen", canvasRoot);
            Home.Build(Home.transform);
            Home.OnDifficultyChanged += level =>
            {
                if (_match != null) _match.Difficulty = level;
            };

            // The HUD is the one screen whose home differs between the two builds. Home
            // and results stay on the panel in both cases, because the player is standing
            // still reading them; the HUD has to follow the body around the room.
            if (Layout == HudLayout.Vr && WristCanvas != null && HeadCanvas != null)
            {
                Hud = WristCanvas.gameObject.AddComponent<PlayHud>();
                Hud.BuildVr(WristCanvas, HeadCanvas, match);
            }
            else
            {
                Hud = NewScreen<PlayHud>("PlayHud", canvasRoot);
                Hud.Build(Hud.transform, match);
            }

            Results = NewScreen<ResultsScreen>("ResultsScreen", canvasRoot);
            Results.Build(Results.transform);

            // Keep the match's difficulty and the home screen's selection in step from
            // the start, rather than relying on both happening to default the same way.
            if (_match != null) _match.Difficulty = Home.Selected;

            if (Layout == HudLayout.Vr)
            {
                // The menu and the wrist readout are surfaces the player reads, so they
                // draw over the room. The head cues are deliberately left alone: the
                // damage marker sitting behind a real wall is correct, because that is
                // where the shot came from.
                UiBuilder.MakeDrawOnTop(GetComponent<Canvas>());
                if (WristCanvas != null)
                    UiBuilder.MakeDrawOnTop(WristCanvas.GetComponent<Canvas>(), sortingOrder: 110);
            }

            ShowHome();
        }

        T NewScreen<T>(string name, Transform parent) where T : Component
        {
            var rt = UiBuilder.Fill(UiBuilder.NewRect(name, parent));
            return rt.gameObject.AddComponent<T>();
        }

        /// <summary>Refreshes the room readout on the home screen.</summary>
        public void ShowRoom(RoomAnalysis analysis, ValidationResult validation) =>
            Home.ShowRoom(analysis, validation, _startHint);

        /// <summary>Shows why the room could not be read at all, in the player's words.</summary>
        public void ShowFailure(string reason) => Home.ShowFailure(reason);

        /// <summary>
        /// Plants the menu panel in the room ahead of the player, at eye level, and leaves
        /// it there.
        ///
        /// Deliberately world-locked rather than following the head: a panel that chases
        /// your gaze cannot be looked away from, is uncomfortable at reading distance, and
        /// discourages the player from walking around their own room - which is the one
        /// thing this game is asking them to do.
        ///
        /// Lives here rather than in the MR bootstrap so the VR preview scene places it
        /// identically. A preview that positions its panel differently from the real build
        /// is not previewing anything.
        /// </summary>
        public void PlacePanelInFrontOf(
            Transform head, float distance = 1.6f, float height = 1.35f, ArenaRoom room = null)
        {
            if (head == null) return;

            var forward = head.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();

            var origin = head.position;
            float d = distance;

            // Pull the panel in until it is inside the room.
            //
            // Planting it a fixed distance ahead puts it straight through the wall
            // whenever the player happens to be facing one - which, in a room barely
            // larger than the minimum, is most of the time. In passthrough the result is
            // a menu hidden behind a real wall with nothing on screen to explain why.
            if (room != null)
            {
                const float margin = 0.25f;
                while (d > MinPanelDistance && !room.IsInsideFloor(origin + forward * (d + margin)))
                    d -= 0.1f;
            }

            transform.position = origin + forward * d + Vector3.up * (height - origin.y);
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            // Shrink with the distance so the panel keeps the same angular size. Pulling
            // it closer without this makes a 1.6 m panel overflow the field of view, and
            // the player ends up reading a menu whose bottom half is off the side of
            // their head.
            if (_basePanelScale <= 0f) _basePanelScale = transform.localScale.x;
            transform.localScale = Vector3.one * (_basePanelScale * (d / distance));
        }

        float _basePanelScale;

        /// <summary>Closer than this and the panel is uncomfortable to focus on.</summary>
        const float MinPanelDistance = 0.7f;

        void Update()
        {
            if (_match == null) return;
            if (_match.State == _lastState) return;

            _lastState = _match.State;
            switch (_match.State)
            {
                case MatchState.Waiting: ShowHome(); break;
                case MatchState.Playing: ShowHud(); break;
                case MatchState.Over: ShowResults(); break;
            }
        }

        void ShowHome()
        {
            Home.SetVisible(true);
            SetHudVisible(false);
            Results.SetVisible(false);
        }

        void ShowHud()
        {
            Home.SetVisible(false);
            SetHudVisible(true);
            Results.SetVisible(false);
        }

        void ShowResults()
        {
            Home.SetVisible(false);
            SetHudVisible(false);
            Results.SetVisible(true);
            Results.Show(_match.Score, _match.Difficulty, _restartHint);
        }

        /// <summary>
        /// In VR the HUD spans two canvases on different transforms, so both have to be
        /// toggled. Missing the head one would leave the damage vignette and cover cue
        /// floating in front of the player while they read the results screen.
        /// </summary>
        void SetHudVisible(bool visible)
        {
            if (Layout == HudLayout.Vr)
            {
                if (WristCanvas != null) WristCanvas.gameObject.SetActive(visible);
                if (HeadCanvas != null) HeadCanvas.gameObject.SetActive(visible);
                return;
            }

            if (Hud != null) Hud.gameObject.SetActive(visible);
        }

        /// <summary>Difficulty can only change outside a match, so the run stays honest.</summary>
        public void ToggleDifficulty()
        {
            if (_match != null && _match.State == MatchState.Playing) return;
            Home.ToggleDifficulty();
        }

        public Difficulty SelectedDifficulty => Home != null ? Home.Selected : Difficulty.Medium;
    }
}
