using Arena.Core.Combat;
using Arena.Core.Waves;
using Arena.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arena.Ui
{
    /// <summary>
    /// The in-match readout.
    ///
    /// Restraint is the whole design here. This is drawn over someone's living room, and
    /// every pixel of HUD is a pixel of their room they cannot see - so it lives in the
    /// corners, carries four numbers, and gets out of the way. The two things that are
    /// allowed to take the centre are the ones the player must not miss: the cover cue
    /// and the direction they are being shot from.
    /// </summary>
    public sealed class PlayHud : MonoBehaviour
    {
        MatchRunner _match;

        // Top left: the run.
        TextMeshProUGUI _waveValue;
        TextMeshProUGUI _wavePhase;
        TextMeshProUGUI _scoreValue;
        TextMeshProUGUI _comboValue;

        // Bottom left: the body.
        Image[] _healthSegments;
        TextMeshProUGUI _healthValue;

        // Bottom right: the weapon.
        TextMeshProUGUI _ammoValue;
        TextMeshProUGUI _ammoLabel;

        // Centre: only when it matters.
        TextMeshProUGUI _coverCue;
        TextMeshProUGUI _toast;
        Image _damageVignette;
        RectTransform _damageArc;
        Image _downedFill;
        GameObject _downedGroup;
        TextMeshProUGUI _downedText;

        float _toastUntil;
        string _lastEvent = "";
        float _damageFlash;
        Vector3 _damageFrom;

        public void Build(Transform canvasRoot, MatchRunner match)
        {
            _match = match;

            var root = UiBuilder.Fill(UiBuilder.NewRect("HudRoot", canvasRoot));

            BuildDamageVignette(root);
            BuildRunPanel(root);
            BuildBodyPanel(root);
            BuildWeaponPanel(root);
            BuildCentre(root);

            if (_match != null)
            {
                _match.Health.OnDamaged += OnDamaged;
            }
        }

        void OnDestroy()
        {
            if (_match != null) _match.Health.OnDamaged -= OnDamaged;
        }

        void OnDamaged(float amount, Vector3 from)
        {
            _damageFlash = 1f;
            _damageFrom = from;
        }

        // ---- Construction ------------------------------------------------------

        /// <summary>
        /// A red edge vignette rather than a full-screen flash. A flash over passthrough
        /// briefly blinds someone standing in a room full of real furniture, which is a
        /// safety problem as much as a taste one.
        /// </summary>
        void BuildDamageVignette(Transform parent)
        {
            var rt = UiBuilder.Fill(UiBuilder.Panel("DamageVignette", parent, ArenaTheme.Alert.WithAlpha(0f)));
            _damageVignette = rt.GetComponent<Image>();
            _damageVignette.raycastTarget = false;

            // A short bar that rotates to point at whatever hit you.
            _damageArc = UiBuilder.Panel("DamageArc", parent, ArenaTheme.Alert.WithAlpha(0f));
            UiBuilder.Anchor(_damageArc, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(16f, 150f));
            _damageArc.GetComponent<Image>().raycastTarget = false;
        }

        void BuildRunPanel(Transform parent)
        {
            var panel = UiBuilder.NewRect("Run", parent);
            UiBuilder.Anchor(panel, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(ArenaTheme.Space4, -ArenaTheme.Space4), new Vector2(430f, 0f));
            UiBuilder.Column(panel, ArenaTheme.Space2);
            UiBuilder.FitHeight(panel);

            var top = UiBuilder.NewRect("WaveRow", panel);
            var r = UiBuilder.Row(top, ArenaTheme.Space3);
            r.childForceExpandWidth = true;
            UiBuilder.FitHeight(top);

            _waveValue = UiBuilder.StatTile(top, "Wave", "1", ArenaTheme.Ink);
            _scoreValue = UiBuilder.StatTile(top, "Score", "0", ArenaTheme.Ink);

            UiBuilder.Rule("Rule", panel, ArenaTheme.Rule);

            var meta = UiBuilder.NewRect("Meta", panel);
            var mr = UiBuilder.Row(meta, ArenaTheme.Space2);
            mr.childForceExpandWidth = true;
            UiBuilder.FitHeight(meta);

            _wavePhase = UiBuilder.Label("Phase", meta, "incoming");
            _comboValue = UiBuilder.Label("Combo", meta, "", ArenaTheme.Accent);
        }

        void BuildBodyPanel(Transform parent)
        {
            var panel = UiBuilder.NewRect("Body", parent);
            UiBuilder.Anchor(panel, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(ArenaTheme.Space4, ArenaTheme.Space4), new Vector2(430f, 0f));
            UiBuilder.Column(panel, ArenaTheme.Space1);
            UiBuilder.FitHeight(panel);

            var header = UiBuilder.NewRect("Header", panel);
            var hr = UiBuilder.Row(header, ArenaTheme.Space2);
            hr.childForceExpandWidth = true;
            UiBuilder.FitHeight(header);

            UiBuilder.Label("Label", header, "Condition");
            _healthValue = UiBuilder.Text("Value", header, ArenaTheme.Figures(100),
                ArenaTheme.SizeLabel, ArenaTheme.Ink, FontWeight.Bold,
                TextAlignmentOptions.TopRight);
            _healthValue.enableWordWrapping = false;

            _healthSegments = UiBuilder.SegmentBar(panel, Health.SegmentCount, 16f);
        }

        void BuildWeaponPanel(Transform parent)
        {
            var panel = UiBuilder.NewRect("Weapon", parent);
            UiBuilder.Anchor(panel, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-ArenaTheme.Space4, ArenaTheme.Space4), new Vector2(300f, 0f));
            UiBuilder.Column(panel, 0f);
            UiBuilder.FitHeight(panel);

            _ammoLabel = UiBuilder.Label("Label", panel, "Rounds");
            _ammoLabel.alignment = TextAlignmentOptions.TopRight;

            _ammoValue = UiBuilder.Text("Value", panel, ArenaTheme.Figures(12),
                ArenaTheme.SizeDisplay, ArenaTheme.Ink, FontWeight.Black,
                TextAlignmentOptions.TopRight, tracking: -4f);
            _ammoValue.enableWordWrapping = false;
        }

        void BuildCentre(Transform parent)
        {
            _coverCue = UiBuilder.Text("CoverCue", parent, "", ArenaTheme.SizeLabel,
                ArenaTheme.Accent, FontWeight.Bold, TextAlignmentOptions.Center,
                ArenaTheme.TrackingLabel);
            UiBuilder.Anchor((RectTransform)_coverCue.transform,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 190f), new Vector2(520f, 32f));

            _toast = UiBuilder.Text("Toast", parent, "", ArenaTheme.SizeTitle,
                ArenaTheme.Ink, FontWeight.Bold, TextAlignmentOptions.Center);
            UiBuilder.Anchor((RectTransform)_toast.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -230f), new Vector2(760f, 70f));

            // Downed state gets the centre of the view, because nothing else matters then.
            // The whole group is toggled rather than just its contents: the progress
            // track is an opaque block, so leaving it mounted paints a bar across the
            // middle of the player's room for the entire match.
            var downed = UiBuilder.NewRect("Downed", parent);
            UiBuilder.Anchor(downed, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 0f), new Vector2(680f, 120f));
            UiBuilder.Column(downed, ArenaTheme.Space2);
            _downedGroup = downed.gameObject;
            _downedGroup.SetActive(false);

            _downedText = UiBuilder.Text("DownedText", downed, "", ArenaTheme.SizeTitle,
                ArenaTheme.Alert, FontWeight.Black, TextAlignmentOptions.Center, 6f);

            var track = UiBuilder.Panel("Track", downed, ArenaTheme.SurfaceSunken);
            var tle = track.gameObject.AddComponent<LayoutElement>();
            tle.minHeight = 10f;
            tle.preferredHeight = 10f;

            var fill = UiBuilder.Panel("Fill", track, ArenaTheme.Alert);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(1f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            _downedFill = fill.GetComponent<Image>();
            _downedFill.type = Image.Type.Filled;
            _downedFill.fillMethod = Image.FillMethod.Horizontal;
        }

        // ---- Per-frame ---------------------------------------------------------

        void Update()
        {
            if (_match == null || _match.State != MatchState.Playing) return;

            float dt = Time.deltaTime;
            UpdateRun();
            UpdateBody();
            UpdateWeapon();
            UpdateCover();
            UpdateToast(dt);
            UpdateDamage(dt);
            UpdateDowned();
        }

        void UpdateRun()
        {
            var d = _match.Director;
            _waveValue.text = ArenaTheme.Figures(d.Wave);
            _scoreValue.text = ArenaTheme.Figures(_match.Score.Score.ToString("N0"));

            _wavePhase.text = d.Phase switch
            {
                WavePhase.Active => $"INCOMING · {d.AliveCount}",
                WavePhase.Clearing => $"CLEARING · {d.AliveCount}",
                WavePhase.Breathing => "REGROUP",
                _ => "",
            };
            _wavePhase.color = d.Phase == WavePhase.Breathing ? ArenaTheme.Good : ArenaTheme.InkMuted;

            float combo = _match.Score.ComboMultiplier;
            _comboValue.text = combo > 1.01f ? $"×{combo:0.0}" : "";
        }

        void UpdateBody()
        {
            var h = _match.Health;
            float perSegment = Health.SegmentSize;

            _healthValue.text = ArenaTheme.Figures(Mathf.CeilToInt(h.Current));
            _healthValue.color = ArenaTheme.HealthColour(h.Current / 100f);

            for (int i = 0; i < _healthSegments.Length; i++)
            {
                float segmentFloor = i * perSegment;
                bool burned = i >= Health.SegmentCount - h.SegmentsLost;
                float filled = Mathf.Clamp01((h.Current - segmentFloor) / perSegment);

                // A burned segment is drawn as a dark, deliberately dead block: the player
                // should be able to see the ceiling they can no longer reach.
                _healthSegments[i].color =
                    burned ? ArenaTheme.AlertDim
                    : filled > 0.01f ? ArenaTheme.HealthColour(h.Current / 100f).WithAlpha(0.35f + 0.65f * filled)
                    : ArenaTheme.SurfaceSunken;
            }
        }

        void UpdateWeapon()
        {
            int ammo = _match.Sidearm.Ammo;
            _ammoValue.text = ArenaTheme.Figures(ammo);
            _ammoValue.color = ArenaTheme.AmmoColour(ammo);
            _ammoLabel.text = ammo == 0 ? "FIND A CACHE" : "ROUNDS";
            _ammoLabel.color = ammo == 0 ? ArenaTheme.Alert : ArenaTheme.InkMuted;
        }

        /// <summary>
        /// The cover cue. Players do not otherwise notice that their real sofa is doing
        /// something, so it has to be said out loud - this line is what turns a physical
        /// crouch into a understood mechanic.
        /// </summary>
        void UpdateCover()
        {
            bool shielded = _match.InCover;
            _coverCue.text = shielded ? "SHIELDED BY YOUR ROOM" : "";
            if (!shielded) return;

            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 5f);
            _coverCue.color = ArenaTheme.Accent.WithAlpha(pulse);
        }

        void UpdateToast(float dt)
        {
            if (_match.LastEvent != _lastEvent)
            {
                _lastEvent = _match.LastEvent;
                _toast.text = _lastEvent;
                _toastUntil = Time.time + ArenaTheme.ToastDuration;
            }

            float remaining = _toastUntil - Time.time;
            if (remaining <= 0f) { _toast.color = _toast.color.WithAlpha(0f); return; }

            float a = Mathf.Clamp01(remaining / ArenaTheme.FadeNormal);
            _toast.color = ArenaTheme.Ink.WithAlpha(a);
        }

        void UpdateDamage(float dt)
        {
            _damageFlash = Mathf.Max(0f, _damageFlash - dt * 2.2f);

            // Capped low: this sits over a real room the player needs to keep seeing.
            _damageVignette.color = ArenaTheme.Alert.WithAlpha(_damageFlash * 0.18f);

            if (_damageFlash <= 0.01f)
            {
                _damageArc.GetComponent<Image>().color = ArenaTheme.Alert.WithAlpha(0f);
                return;
            }

            var cam = Camera.main;
            if (cam == null) return;

            // Point the marker at the source in the player's own frame of reference.
            var local = cam.transform.InverseTransformPoint(_damageFrom);
            float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;

            _damageArc.localRotation = Quaternion.Euler(0f, 0f, -angle);
            _damageArc.anchoredPosition =
                new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad)) * 360f;
            _damageArc.GetComponent<Image>().color = ArenaTheme.Alert.WithAlpha(_damageFlash * 0.9f);
        }

        void UpdateDowned()
        {
            bool downed = _match.Health.State == LifeState.Downed;
            if (_downedGroup.activeSelf != downed) _downedGroup.SetActive(downed);
            if (!downed) return;

            _downedText.text = "DOWN — STAY LOW";
            _downedFill.fillAmount = _match.Health.BleedFraction;
            _downedFill.color = ArenaTheme.Alert;
        }
    }
}
