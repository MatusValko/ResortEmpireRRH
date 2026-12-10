using System;
using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Hands out per-NPC seeds for each profile during a run. With a fixed master seed the n-th NPC
    /// of a kind gets the same seed every run; otherwise a new master seed is picked (and logged,
    /// so a run can be reproduced by copying it into the profile).
    /// </summary>
    public static class AppearanceSeeds
    {
        private sealed class Sequence
        {
            public int MasterSeed;
            public int Next;
        }

        private static readonly Dictionary<AppearanceProfile, Sequence> Sequences = new();

        public static int NextSeed(AppearanceProfile profile)
        {
            if (profile == null)
                return CreateRandomSeed();

            if (!Sequences.TryGetValue(profile, out Sequence sequence))
            {
                bool isFixed = profile.Mode == AppearanceSeedMode.FixedMasterSeed;
                sequence = new Sequence { MasterSeed = isFixed ? profile.FixedMasterSeed : CreateRandomSeed() };
                Sequences.Add(profile, sequence);
                if (!isFixed && Application.isPlaying)
                    Debug.Log($"Appearance '{profile.Kind}': master seed {sequence.MasterSeed} for this run (set Fixed Master Seed to reproduce it).", profile);
            }

            // The kind is mixed in so Guest and Worker profiles with the same master seed do not produce twins.
            int kindSalt = unchecked((int)AppearanceRandom.StableHash(profile.Kind));
            return AppearanceRandom.SequenceSeed(sequence.MasterSeed ^ kindSalt, sequence.Next++);
        }

        /// <summary>Restarts every sequence (each Play session starts from NPC #0).</summary>
        public static void ResetAll()
        {
            Sequences.Clear();
        }

        // Works with "Enter Play Mode Options" (no domain reload) too.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            ResetAll();
        }

        private static int CreateRandomSeed()
        {
            return unchecked((int)AppearanceRandom.Mix((ulong)DateTime.UtcNow.Ticks ^ (ulong)Guid.NewGuid().GetHashCode()));
        }
    }
}
