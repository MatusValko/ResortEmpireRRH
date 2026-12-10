using System;
using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// A rarity category of one trait pool (e.g. "Common 80"). Every pool has its own list, so each
    /// section (hair colours, shirts, ...) sets its own weights and can have any number of categories.
    /// The weight is relative (normalised over the non-empty categories) and split evenly among its items.
    /// </summary>
    [Serializable]
    public sealed class TraitCategory
    {
        [Tooltip("Stable internal id; items refer to it, so renaming the category is safe.")]
        [HideInInspector] public string Id;

        public string Name;

        [Tooltip("Relative weight, e.g. 80 / 18 / 2. Split evenly among the items of this category.")]
        [Min(0f)] public float Weight;

        public TraitCategory()
        {
        }

        public TraitCategory(string id, string name, float weight)
        {
            Id = id;
            Name = name;
            Weight = weight;
        }

        /// <summary>Negative, NaN and infinite weights count as zero.</summary>
        public static float Sanitize(float weight)
        {
            return float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f ? 0f : weight;
        }

        public static TraitCategory[] Defaults() => new[]
        {
            new TraitCategory("common", "Common", 60f),
            new TraitCategory("rare", "Rare", 30f),
            new TraitCategory("exotic", "Exotic", 10f)
        };
    }

    /// <summary>Marks a string field that holds a <see cref="TraitCategory.Id"/>; drawn as a dropdown.</summary>
    public sealed class TraitCategoryRefAttribute : PropertyAttribute
    {
    }
}
