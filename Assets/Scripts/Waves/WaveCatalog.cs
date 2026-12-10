using System;

using UnityEngine;

namespace ResortEmpire.Waves
{
    [CreateAssetMenu(fileName = "WaveCatalog", menuName = "Resort Empire/Wave Catalog")]
    public sealed class WaveCatalog : ScriptableObject
    {
        [SerializeField] private WaveDefinition[] Waves = Array.Empty<WaveDefinition>();

        [Header("Sudden Rush (Wave 2)")]
        [SerializeField, Min(0f)] private float SuddenRushStartSeconds = 45f;

        [SerializeField, Range(1, WaveDefinition.MaxRequestsPerService)] private int SuddenRushRequestCount = 6;

        [SerializeField, Min(0.01f)] private float SuddenRushDurationSeconds = 10f;


        public const int RequiredWaveCount = 8;

        internal (float StartSeconds, int RequestCount, float DurationSeconds) SuddenRush =>
            (SuddenRushStartSeconds, SuddenRushRequestCount, SuddenRushDurationSeconds);


        public WaveDefinition GetWave(int waveNumber)
        {
            if (waveNumber < 1 || waveNumber > RequiredWaveCount)
                throw new ArgumentOutOfRangeException(nameof(waveNumber), waveNumber, $"Wave numbers range from 1 to {RequiredWaveCount}.");

            if (!TryValidate(out string error))
                throw new InvalidOperationException(error);

            return Waves[waveNumber - 1];
        }


        public bool TryValidate(out string error)
        {
            if (Waves == null || Waves.Length != RequiredWaveCount)
            {
                error = $"The catalog must contain exactly {RequiredWaveCount} waves.";

                return false;
            }

            for (int i = 0; i < Waves.Length; i++)
            {
                if (Waves[i] == null)
                {
                    error = $"Wave {i + 1} is missing.";

                    return false;
                }

                if (!Waves[i].TryValidate(out error))
                {
                    error = $"Wave {i + 1}: {error}";

                    return false;
                }
            }

            if (float.IsNaN(SuddenRushStartSeconds) || float.IsInfinity(SuddenRushStartSeconds) || SuddenRushStartSeconds < 0f
                || SuddenRushRequestCount is < 1 or > WaveDefinition.MaxRequestsPerService
                || float.IsNaN(SuddenRushDurationSeconds) || float.IsInfinity(SuddenRushDurationSeconds) || SuddenRushDurationSeconds <= 0f)
            {
                error = "Sudden Rush requires a finite, non-negative start time, a valid request count, and a finite, positive duration.";

                return false;
            }

            error = null;

            return true;
        }
    }
}
