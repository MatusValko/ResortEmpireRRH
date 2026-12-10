using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>The chosen item of one slot after resolving ids against the current pools.</summary>
    public readonly struct ResolvedTrait
    {
        public readonly AppearanceSlot Slot;
        /// <summary>Pool index, or -1 when the pool is empty or the saved colour is used as a fallback.</summary>
        public readonly int Index;
        public readonly string Id;
        public readonly bool HasColor;
        public readonly Color Color;
        public readonly object Payload;

        public ResolvedTrait(AppearanceSlot slot, int index, string id, bool hasColor, Color color, object payload)
        {
            Slot = slot;
            Index = index;
            Id = id;
            HasColor = hasColor;
            Color = color;
            Payload = payload;
        }
    }

    /// <summary>
    /// Deterministic appearance generator. Same profile + same seed = same appearance.
    /// Each slot draws from its own random stream derived from (seed, slot id).
    /// </summary>
    public static class AppearanceGenerator
    {
        /// <summary>Bump when the rolling algorithm changes in a way that changes results for a seed.</summary>
        public const int Version = 1;

        public static AppearanceData Generate(AppearanceProfile profile, int seed)
        {
            var data = new AppearanceData
            {
                npcKind = profile != null ? profile.Kind : string.Empty,
                generatorVersion = Version,
                seed = seed
            };

            if (profile == null)
                return data;

            foreach (AppearanceSlot slot in profile.TraitSlots)
            {
                if (slot == null || slot.Pool == null || string.IsNullOrEmpty(slot.Id))
                    continue;

                int index = Roll(profile, slot, seed);
                if (index >= 0)
                    data.traits.Add(CreateRecord(slot, index));
            }

            return data;
        }

        /// <summary>Batch generation: the next NPC seed is taken from <paramref name="random"/>.</summary>
        public static AppearanceData Generate(AppearanceProfile profile, ref AppearanceRandom random)
        {
            return Generate(profile, random.NextSeed());
        }

        /// <summary>Pool index rolled for a slot from an NPC seed, or -1 for an empty pool.</summary>
        public static int Roll(AppearanceProfile profile, AppearanceSlot slot, int seed)
        {
            if (slot?.Pool == null || slot.Pool.Count == 0)
                return -1;

            AppearanceRandom random = AppearanceRandom.ForSlot(seed, slot.Id);
            return RarityMath.PickIndex(slot.Pool.GetProbabilities(), random.NextDouble());
        }

        /// <summary>
        /// Maps saved ids back to the current pools. Fallbacks (each adds a warning):
        /// unknown colour id -> the saved colour value; unknown other id -> re-roll from the saved seed.
        /// A slot missing from the save (added to the profile later) is rolled from the seed silently.
        /// </summary>
        public static List<ResolvedTrait> Resolve(AppearanceProfile profile, AppearanceData data, List<string> warnings)
        {
            var result = new List<ResolvedTrait>();
            if (profile == null || data == null)
                return result;

            if (!string.IsNullOrEmpty(data.npcKind) && data.npcKind != profile.Kind)
                warnings?.Add($"Saved appearance is for '{data.npcKind}', applying it with profile '{profile.Kind}'.");

            foreach (AppearanceSlot slot in profile.TraitSlots)
            {
                if (slot == null || slot.Pool == null || string.IsNullOrEmpty(slot.Id))
                    continue;

                AppearanceTraitRecord record = data.Find(slot.Id);
                int index;
                if (record == null)
                {
                    index = Roll(profile, slot, data.seed);
                }
                else
                {
                    index = slot.Pool.IndexOf(record.id);
                    if (index < 0 && record.hasColor && slot.Pool.PayloadType == typeof(Color))
                    {
                        warnings?.Add($"{profile.Kind}: '{record.id}' is no longer in pool '{slot.Pool.name}' ({slot.Id}); using the saved colour.");
                        result.Add(new ResolvedTrait(slot, -1, record.id, true, record.color, record.color));
                        continue;
                    }

                    if (index < 0)
                    {
                        index = Roll(profile, slot, data.seed);
                        string replacement = index >= 0 ? slot.Pool.GetId(index) : "nothing";
                        warnings?.Add($"{profile.Kind}: '{record.id}' is no longer in pool '{slot.Pool.name}' ({slot.Id}); re-rolled '{replacement}' from seed {data.seed}.");
                    }
                }

                if (index >= 0)
                    result.Add(ToResolved(slot, index));
            }

            return result;
        }

        /// <summary>Save record of resolved traits (ids as resolved now, so re-saving is stable).</summary>
        public static AppearanceData ToData(AppearanceProfile profile, int seed, IEnumerable<ResolvedTrait> traits)
        {
            var data = new AppearanceData { npcKind = profile != null ? profile.Kind : string.Empty, generatorVersion = Version, seed = seed };
            foreach (ResolvedTrait trait in traits)
            {
                data.traits.Add(new AppearanceTraitRecord
                {
                    slot = trait.Slot.Id,
                    id = trait.Id,
                    hasColor = trait.HasColor,
                    color = trait.HasColor ? trait.Color : default
                });
            }

            return data;
        }

        private static AppearanceTraitRecord CreateRecord(AppearanceSlot slot, int index)
        {
            ResolvedTrait trait = ToResolved(slot, index);
            return new AppearanceTraitRecord
            {
                slot = slot.Id,
                id = trait.Id,
                hasColor = trait.HasColor,
                color = trait.HasColor ? trait.Color : default
            };
        }

        private static ResolvedTrait ToResolved(AppearanceSlot slot, int index)
        {
            object payload = slot.Pool.GetPayload(index);
            bool hasColor = payload is Color;
            Color color = hasColor ? (Color)payload : default;
            return new ResolvedTrait(slot, index, slot.Pool.GetId(index), hasColor, color, payload);
        }
    }
}
