using System;
using Arena.Core.AI;
using Arena.Core.Room;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arena.Ui
{
    /// <summary>
    /// The screen you see before a match: what this is, what your room scored, how hard
    /// you want it, and how to start.
    ///
    /// It is doing real work, not just decoration. The room readout is the honest answer
    /// to "will this play in your space", and putting it on the front screen means a
    /// client learns their room is too small before they put the headset on rather than
    /// thirty seconds into a broken match.
    /// </summary>
    public sealed class HomeScreen : MonoBehaviour
    {
        public event Action<Difficulty> OnDifficultyChanged;
        public event Action OnStartRequested;

        public Difficulty Selected { get; private set; } = Difficulty.Medium;

        OptionChip _mediumChip;
        OptionChip _hardChip;
        TextMeshProUGUI _roomHeadline;
        TextMeshProUGUI _roomDetail;
        TextMeshProUGUI _statusLine;
        TextMeshProUGUI _startHint;
        RectTransform _statsRow;
        readonly System.Collections.Generic.List<TextMeshProUGUI> _statValues =
            new System.Collections.Generic.List<TextMeshProUGUI>();

        bool _canStart;

        public void Build(Transform canvasRoot)
        {
            var page = UiBuilder.Fill(UiBuilder.NewRect("HomePage", canvasRoot));

            // A single wide column, generously inset. Centring everything in a narrow
            // measure is what stops a menu looking like a settings dialog.
            var panel = UiBuilder.Panel("Panel", page, ArenaTheme.Surface);
            UiBuilder.Fill(panel);

            var content = UiBuilder.NewRect("Content", panel);
            content.anchorMin = new Vector2(0.5f, 0.5f);
            content.anchorMax = new Vector2(0.5f, 0.5f);
            content.pivot = new Vector2(0.5f, 0.5f);
            content.sizeDelta = new Vector2(1180f, 0f);

            UiBuilder.Column(content, ArenaTheme.Space4);
            UiBuilder.FitHeight(content);

            BuildMasthead(content);
            UiBuilder.Rule("Rule1", content, ArenaTheme.RuleStrong);
            BuildRoomCard(content);
            BuildDifficulty(content);
            UiBuilder.Rule("Rule2", content, ArenaTheme.Rule);
            BuildFooter(content);

            ApplySelection();
        }

        void BuildMasthead(Transform parent)
        {
            var head = UiBuilder.NewRect("Masthead", parent);
            UiBuilder.Column(head, ArenaTheme.Space1 * 0.5f);
            UiBuilder.FitHeight(head);

            UiBuilder.Label("Eyebrow", head, "Mixed reality  ·  Quest 3", ArenaTheme.Accent);

            var title = UiBuilder.Text("Title", head, "THE LIVING\nROOM ARENA",
                ArenaTheme.SizeDisplay, ArenaTheme.Ink, FontWeight.Black,
                tracking: ArenaTheme.TrackingDisplay);
            title.lineSpacing = -18f;

            UiBuilder.Text("Standfirst", head,
                "Something is coming through your walls. Your furniture is the only cover you get.",
                ArenaTheme.SizeBody, ArenaTheme.InkMuted);
        }

        /// <summary>
        /// The room readout. Four numbers that say whether this space will actually work,
        /// in the same visual language as the rest of the screen.
        /// </summary>
        void BuildRoomCard(Transform parent)
        {
            var card = UiBuilder.NewRect("RoomCard", parent);
            UiBuilder.Column(card, ArenaTheme.Space2);
            UiBuilder.FitHeight(card);

            UiBuilder.Label("Heading", card, "Your space");

            _roomHeadline = UiBuilder.Text("Headline", card, "Reading your room...",
                ArenaTheme.SizeHeading, ArenaTheme.Ink, FontWeight.SemiBold);

            _statsRow = UiBuilder.NewRect("Stats", card);
            var row = UiBuilder.Row(_statsRow, ArenaTheme.Space6);
            row.childForceExpandWidth = true;
            UiBuilder.FitHeight(_statsRow);

            _statValues.Add(UiBuilder.StatTile(_statsRow, "Floor", "--", ArenaTheme.Ink, ArenaTheme.SizeHeading));
            _statValues.Add(UiBuilder.StatTile(_statsRow, "Cover", "--", ArenaTheme.Ink, ArenaTheme.SizeHeading));
            _statValues.Add(UiBuilder.StatTile(_statsRow, "Ways in", "--", ArenaTheme.Ink, ArenaTheme.SizeHeading));
            _statValues.Add(UiBuilder.StatTile(_statsRow, "Restock", "--", ArenaTheme.Ink, ArenaTheme.SizeHeading));

            _roomDetail = UiBuilder.Text("Detail", card, "", ArenaTheme.SizeMicro, ArenaTheme.InkFaint);
        }

        void BuildDifficulty(Transform parent)
        {
            var block = UiBuilder.NewRect("Difficulty", parent);
            UiBuilder.Column(block, ArenaTheme.Space2);
            UiBuilder.FitHeight(block);

            UiBuilder.Label("Heading", block, "Difficulty");

            var chips = UiBuilder.NewRect("Chips", block);
            UiBuilder.Row(chips, ArenaTheme.Space2);
            UiBuilder.FitHeight(chips);

            var med = DifficultyProfile.Medium();
            var hard = DifficultyProfile.Hard();

            _mediumChip = UiBuilder.Chip(chips, med.Name, med.Blurb);
            _hardChip = UiBuilder.Chip(chips, hard.Name, hard.Blurb);
        }

        void BuildFooter(Transform parent)
        {
            var footer = UiBuilder.NewRect("Footer", parent);
            UiBuilder.Column(footer, ArenaTheme.Space1);
            UiBuilder.FitHeight(footer);

            _statusLine = UiBuilder.Text("Status", footer, "", ArenaTheme.SizeBody, ArenaTheme.InkMuted);

            _startHint = UiBuilder.Text("Start", footer, "", ArenaTheme.SizeHeading,
                ArenaTheme.Accent, FontWeight.Bold, tracking: 6f);
            _startHint.enableWordWrapping = false;
        }

        // ---- State -------------------------------------------------------------

        public void SetDifficulty(Difficulty level)
        {
            Selected = level;
            ApplySelection();
            OnDifficultyChanged?.Invoke(level);
        }

        public void ToggleDifficulty() =>
            SetDifficulty(Selected == Difficulty.Medium ? Difficulty.Hard : Difficulty.Medium);

        void ApplySelection()
        {
            if (_mediumChip == null) return;
            // Hard is flagged in the alert colour, so the choice carries a warning without
            // needing a sentence to say so.
            _mediumChip.SetSelected(Selected == Difficulty.Medium, ArenaTheme.Accent);
            _hardChip.SetSelected(Selected == Difficulty.Hard, ArenaTheme.Alert);
        }

        /// <summary>
        /// The room could not be read at all - no permission, no scan, or a load
        /// failure. Distinct from a room that was read and rejected, because the player
        /// has to do something different about it.
        /// </summary>
        public void ShowFailure(string reason)
        {
            _roomHeadline.text = "Cannot read your room";
            _roomHeadline.color = ArenaTheme.Alert;

            foreach (var v in _statValues) v.text = ArenaTheme.Figures("--");

            _statusLine.text = reason;
            _statusLine.color = ArenaTheme.Alert;
            _roomDetail.text = "";
            _startHint.text = "";
            _canStart = false;
        }

        /// <summary>Feeds the room card from the analysis and the gate's verdict.</summary>
        public void ShowRoom(RoomAnalysis analysis, ValidationResult validation, string startHint)
        {
            if (analysis == null)
            {
                _roomHeadline.text = "No room yet";
                _roomHeadline.color = ArenaTheme.InkMuted;
                _statusLine.text = "Scan your room in Space Setup, then come back.";
                _startHint.text = "";
                _canStart = false;
                return;
            }

            _statValues[0].text = ArenaTheme.Figures($"{analysis.ClearFloorArea:0.0}", "m²");
            _statValues[1].text = ArenaTheme.Figures(analysis.Cover.Count);
            _statValues[2].text = ArenaTheme.Figures(Mathf.Min(analysis.Breaches.Count, 9));
            _statValues[3].text = ArenaTheme.Figures(analysis.Supplies.Count);

            bool blocked = validation != null && validation.HasBlocker;
            _canStart = !blocked;

            if (blocked)
            {
                _roomHeadline.text = "This room will not work";
                _roomHeadline.color = ArenaTheme.Alert;
                _statusLine.text = validation.PrimaryMessage;
                _statusLine.color = ArenaTheme.Alert;
                _startHint.text = "";
            }
            else
            {
                _roomHeadline.text = SizeHeadline(analysis);
                _roomHeadline.color = ArenaTheme.Ink;

                _statusLine.text = validation?.PrimaryMessage ?? "";
                _statusLine.color = string.IsNullOrEmpty(_statusLine.text)
                    ? ArenaTheme.InkMuted : ArenaTheme.Warn;

                _startHint.text = startHint;
            }

            _roomDetail.text =
                $"ceiling {analysis.CeilingHeight:0.00} m   ·   clear circle {analysis.InscribedRadius:0.00} m   " +
                $"·   up to {analysis.MaxConcurrentEnemies} at once" +
                (validation != null && !validation.MeleeAllowed ? "   ·   melee off, too tight to swing" : "");
        }

        static string SizeHeadline(RoomAnalysis a) => a.SizeClass switch
        {
            RoomSizeClass.Tight => "Tight, but playable",
            RoomSizeClass.Small => "Compact arena",
            RoomSizeClass.Medium => "Good arena",
            _ => "Excellent arena",
        };

        public bool CanStart => _canStart;

        public void SetVisible(bool visible) => gameObject.SetActive(visible);

        void Update()
        {
            // A slow pulse on the start prompt. Enough to draw the eye in a headset,
            // not enough to be a distraction while someone reads the room card.
            if (_startHint == null || string.IsNullOrEmpty(_startHint.text)) return;
            float t = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 3f);
            _startHint.color = ArenaTheme.Accent.WithAlpha(t);
        }
    }
}
