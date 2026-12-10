using System;
using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Save record of one NPC appearance. Stores the seed AND the chosen item ids (+ colour values),
    /// never list indices, so editing the pools later does not corrupt old saves.
    /// Plain [Serializable] class: works with JsonUtility.
    /// </summary>
    [Serializable]
    public sealed class AppearanceData
    {
        public string npcKind;
        public int generatorVersion;
        public int seed;
        public List<AppearanceTraitRecord> traits = new();

        public AppearanceTraitRecord Find(string slotId)
        {
            if (traits == null)
                return null;

            foreach (AppearanceTraitRecord trait in traits)
            {
                if (trait != null && string.Equals(trait.slot, slotId, StringComparison.Ordinal))
                    return trait;
            }

            return null;
        }

        public AppearanceData Clone()
        {
            var copy = new AppearanceData { npcKind = npcKind, generatorVersion = generatorVersion, seed = seed };
            if (traits != null)
            {
                foreach (AppearanceTraitRecord trait in traits)
                {
                    if (trait != null)
                        copy.traits.Add(trait.Clone());
                }
            }

            return copy;
        }

        public string ToJson(bool pretty = false)
        {
            return JsonUtility.ToJson(this, pretty);
        }

        public static AppearanceData FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            AppearanceData data = JsonUtility.FromJson<AppearanceData>(json);
            if (data != null && data.traits == null)
                data.traits = new List<AppearanceTraitRecord>();

            return data;
        }

        /// <summary>Same kind, seed and traits (version is ignored).</summary>
        public bool SameAppearance(AppearanceData other)
        {
            if (other == null || npcKind != other.npcKind || seed != other.seed
                || (traits?.Count ?? 0) != (other.traits?.Count ?? 0))
                return false;

            for (int i = 0; i < traits.Count; i++)
            {
                if (!traits[i].Equals(other.traits[i]))
                    return false;
            }

            return true;
        }
    }

    /// <summary>The chosen item of one slot. <see cref="color"/> is only meaningful when <see cref="hasColor"/>.</summary>
    [Serializable]
    public sealed class AppearanceTraitRecord : IEquatable<AppearanceTraitRecord>
    {
        public string slot;
        public string id;
        public bool hasColor;
        public Color color;

        public AppearanceTraitRecord Clone()
        {
            return new AppearanceTraitRecord { slot = slot, id = id, hasColor = hasColor, color = color };
        }

        public bool Equals(AppearanceTraitRecord other)
        {
            return other != null && slot == other.slot && id == other.id && hasColor == other.hasColor
                && (!hasColor || ((Vector4)color - (Vector4)other.color).sqrMagnitude < 1e-8f);
        }

        public override bool Equals(object obj) => Equals(obj as AppearanceTraitRecord);

        public override int GetHashCode() => HashCode.Combine(slot, id);

        public override string ToString() => hasColor ? $"{slot}={id} #{ColorUtility.ToHtmlStringRGB(color)}" : $"{slot}={id}";
    }
}
