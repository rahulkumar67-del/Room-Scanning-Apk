using Arena.Core.AI;
using Arena.Core.Combat;
using TMPro;
using UnityEngine;

namespace Arena.Ui
{
    /// <summary>
    /// The end of a run.
    ///
    /// Waves and score are the obvious numbers. Distance walked and times in cover are
    /// the ones worth putting at the same size, because they are the only two that could
    /// not appear in a game played on a screen - they are the evidence that this happened
    /// in the player's actual room, and they are what makes a clip legible to someone who
    /// was not there.
    /// </summary>
    public sealed class ResultsScreen : MonoBehaviour
    {
        TextMeshProUGUI _verdict;
        TextMeshProUGUI _difficulty;
        TextMeshProUGUI _wave;
        TextMeshProUGUI _score;
        TextMeshProUGUI _kills;
        TextMeshProUGUI _accuracy;
        TextMeshProUGUI _walked;
        TextMeshProUGUI _cover;
        TextMeshProUGUI _restart;

        public void Build(Transform canvasRoot)
        {
            var page = UiBuilder.Fill(UiBuilder.NewRect("ResultsPage", canvasRoot));
            var panel = UiBuilder.Fill(UiBuilder.Panel("Panel", page, ArenaTheme.Surface));

            var content = UiBuilder.NewRect("Content", panel);
            content.anchorMin = new Vector2(0.5f, 0.5f);
            content.anchorMax = new Vector2(0.5f, 0.5f);
            content.pivot = new Vector2(0.5f, 0.5f);
            content.sizeDelta = new Vector2(1180f, 0f);
            UiBuilder.Column(content, ArenaTheme.Space4);
            UiBuilder.FitHeight(content);

            var head = UiBuilder.NewRect("Head", content);
            UiBuilder.Column(head, ArenaTheme.Space1 * 0.5f);
            UiBuilder.FitHeight(head);

            _difficulty = UiBuilder.Label("Difficulty", head, "medium", ArenaTheme.Accent);
            _verdict = UiBuilder.Text("Verdict", head, "THE ROOM HELD", ArenaTheme.SizeDisplay,
                ArenaTheme.Ink, FontWeight.Black, tracking: ArenaTheme.TrackingDisplay);

            UiBuilder.Rule("Rule1", content, ArenaTheme.RuleStrong);

            // Headline numbers.
            var top = UiBuilder.NewRect("Top", content);
            var tr = UiBuilder.Row(top, ArenaTheme.Space6);
            tr.childForceExpandWidth = true;
            UiBuilder.FitHeight(top);

            _wave = UiBuilder.StatTile(top, "Waves survived", "0", ArenaTheme.Ink, ArenaTheme.SizeTitle);
            _score = UiBuilder.StatTile(top, "Score", "0", ArenaTheme.Accent, ArenaTheme.SizeTitle);

            UiBuilder.Rule("Rule2", content, ArenaTheme.Rule);

            var mid = UiBuilder.NewRect("Mid", content);
            var mr = UiBuilder.Row(mid, ArenaTheme.Space6);
            mr.childForceExpandWidth = true;
            UiBuilder.FitHeight(mid);

            _kills = UiBuilder.StatTile(mid, "Kills", "0", ArenaTheme.Ink, ArenaTheme.SizeHeading);
            _accuracy = UiBuilder.StatTile(mid, "Accuracy", "0%", ArenaTheme.Ink, ArenaTheme.SizeHeading);

            UiBuilder.Rule("Rule3", content, ArenaTheme.Rule);

            // The two that only mean anything in a real room.
            var roomBlock = UiBuilder.NewRect("RoomStats", content);
            UiBuilder.Column(roomBlock, ArenaTheme.Space2);
            UiBuilder.FitHeight(roomBlock);

            UiBuilder.Label("Heading", roomBlock, "In your room", ArenaTheme.Good);

            var bottom = UiBuilder.NewRect("Bottom", roomBlock);
            var br = UiBuilder.Row(bottom, ArenaTheme.Space6);
            br.childForceExpandWidth = true;
            UiBuilder.FitHeight(bottom);

            _walked = UiBuilder.StatTile(bottom, "Distance walked", "0.0 m", ArenaTheme.Good, ArenaTheme.SizeHeading);
            _cover = UiBuilder.StatTile(bottom, "Times in cover", "0", ArenaTheme.Good, ArenaTheme.SizeHeading);

            _restart = UiBuilder.Text("Restart", content, "", ArenaTheme.SizeHeading,
                ArenaTheme.Accent, FontWeight.Bold, TextAlignmentOptions.TopLeft, 6f);
            _restart.enableWordWrapping = false;
        }

        public void Show(ScoreKeeper score, Difficulty difficulty, string restartHint)
        {
            var profile = DifficultyProfile.For(difficulty);
            _difficulty.text = profile.Name;
            _difficulty.color = difficulty == Difficulty.Hard ? ArenaTheme.Alert : ArenaTheme.Accent;

            // The wording earns its keep: reaching wave 5 on Hard deserves different
            // language from being overrun in wave 1.
            _verdict.text =
                score.WavesSurvived >= 8 ? "THE ROOM HELD" :
                score.WavesSurvived >= 4 ? "PUSHED BACK" :
                score.WavesSurvived >= 1 ? "OVERRUN" : "BREACHED";

            _wave.text = ArenaTheme.Figures(score.WavesSurvived);
            _score.text = ArenaTheme.Figures(score.Score.ToString("N0"));
            _kills.text = ArenaTheme.Figures(score.Kills);
            _accuracy.text = ArenaTheme.Figures($"{score.Accuracy * 100f:0}", "%");
            _walked.text = ArenaTheme.Figures($"{score.DistanceWalked:0.0}", "m");
            _cover.text = ArenaTheme.Figures(score.TimesTookCover);

            _restart.text = restartHint;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
    }
}
