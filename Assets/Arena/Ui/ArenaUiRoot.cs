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

            Hud = NewScreen<PlayHud>("PlayHud", canvasRoot);
            Hud.Build(Hud.transform, match);

            Results = NewScreen<ResultsScreen>("ResultsScreen", canvasRoot);
            Results.Build(Results.transform);

            // Keep the match's difficulty and the home screen's selection in step from
            // the start, rather than relying on both happening to default the same way.
            if (_match != null) _match.Difficulty = Home.Selected;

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
            Hud.gameObject.SetActive(false);
            Results.SetVisible(false);
        }

        void ShowHud()
        {
            Home.SetVisible(false);
            Hud.gameObject.SetActive(true);
            Results.SetVisible(false);
        }

        void ShowResults()
        {
            Home.SetVisible(false);
            Hud.gameObject.SetActive(false);
            Results.SetVisible(true);
            Results.Show(_match.Score, _match.Difficulty, _restartHint);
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
