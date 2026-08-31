using Arena.Core.Waves;
using UnityEngine;

namespace Arena.Core.Combat
{
    /// <summary>
    /// Scoring, plus the two statistics that make a social post legible.
    ///
    /// Kills and accuracy are ordinary. Distance walked and times taken cover are the ones
    /// worth showing, because they are only meaningful in a game played in a real room -
    /// they are the numbers that say "this happened in my living room" rather than
    /// "this happened in a level".
    /// </summary>
    public sealed class ScoreKeeper
    {
        public const float ComboWindow = 4f;
        public const float ComboStep = 0.1f;
        public const float MaxCombo = 3f;
        public const int FlawlessWaveBonus = 500;
        public const int WaveClearBase = 200;
        public const float HeadshotMultiplier = 1.5f;
        public const float MeleeMultiplier = 2f;

        float _sinceLastKill = float.MaxValue;

        public int Score { get; private set; }
        public int Kills { get; private set; }
        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }
        public int WavesSurvived { get; private set; }

        /// <summary>Metres the player physically walked. An MR-specific brag stat.</summary>
        public float DistanceWalked { get; private set; }
        /// <summary>Distinct occasions the player got behind real furniture under fire.</summary>
        public int TimesTookCover { get; private set; }

        /// <summary>Reset each wave; drives the no-damage bonus.</summary>
        public bool TookDamageThisWave { get; private set; }

        public float ComboMultiplier { get; private set; } = 1f;
        public float Accuracy => ShotsFired == 0 ? 0f : ShotsHit / (float)ShotsFired;

        public void Reset()
        {
            Score = 0;
            Kills = 0;
            ShotsFired = 0;
            ShotsHit = 0;
            WavesSurvived = 0;
            DistanceWalked = 0f;
            TimesTookCover = 0;
            ComboMultiplier = 1f;
            _sinceLastKill = float.MaxValue;
            TookDamageThisWave = false;
        }

        public void Tick(float deltaTime, float metresMoved)
        {
            DistanceWalked += Mathf.Max(0f, metresMoved);

            if (_sinceLastKill >= ComboWindow) return;
            _sinceLastKill += deltaTime;
            if (_sinceLastKill >= ComboWindow) ComboMultiplier = 1f;
        }

        public void NoteShotFired() => ShotsFired++;
        public void NoteShotHit() => ShotsHit++;
        public void NoteTookDamage() => TookDamageThisWave = true;
        public void NoteTookCover() => TimesTookCover++;

        /// <summary>Awards a kill and returns the points granted, so the HUD can pop them.</summary>
        public int AwardKill(EnemyArchetype archetype, bool headshot, bool melee)
        {
            // The combo chains only while kills keep landing inside the window.
            ComboMultiplier = _sinceLastKill < ComboWindow
                ? Mathf.Min(MaxCombo, ComboMultiplier + ComboStep)
                : 1f;
            _sinceLastKill = 0f;

            float points = EnemyStats.For(archetype).Score;
            if (headshot) points *= HeadshotMultiplier;
            if (melee) points *= MeleeMultiplier;
            points *= ComboMultiplier;

            int awarded = Mathf.RoundToInt(points);
            Score += awarded;
            Kills++;
            return awarded;
        }

        /// <summary>Called when a wave is cleared. Returns the bonus awarded.</summary>
        public int CompleteWave(int waveNumber)
        {
            WavesSurvived = Mathf.Max(WavesSurvived, waveNumber);

            int bonus = WaveClearBase * waveNumber;
            if (!TookDamageThisWave) bonus += FlawlessWaveBonus;

            Score += bonus;
            TookDamageThisWave = false;
            return bonus;
        }

        /// <summary>End-of-run summary, in the order it should be read out on screen.</summary>
        public string Summary() =>
            $"Waves survived  {WavesSurvived}\n" +
            $"Score           {Score:N0}\n" +
            $"Kills           {Kills}\n" +
            $"Accuracy        {Accuracy * 100f:0}%\n" +
            $"Distance walked {DistanceWalked:0.0} m\n" +
            $"Times in cover  {TimesTookCover}";
    }
}
