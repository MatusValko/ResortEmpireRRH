using System;
using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>One item of a trait pool: a stable id (used by saves), its category and its payload.</summary>
    [Serializable]
    public class TraitEntry<T>
    {
        [Tooltip("Stable id stored in saves. Never rename an id that shipped; add a new item instead.")]
        public string Id;

        [Tooltip("Category of this item (one of the pool's categories).")]
        [TraitCategoryRef] public string Category;

        public T Value;

        public TraitEntry()
        {
        }

        public TraitEntry(string id, string categoryId, T value)
        {
            Id = id;
            Category = categoryId;
            Value = value;
        }
    }

    /// <summary>
    /// Non-generic view of a trait pool, used by the generator, profiles and editors. Owns the pool's
    /// categories (name + weight, any number), so every section sets its own split, e.g. 80 / 18 / 2.
    /// Concrete pools derive from <see cref="TraitPool{T}"/> (Unity cannot serialise open generics).
    /// </summary>
    public abstract class TraitPoolBase : ScriptableObject
    {
        [Tooltip("Categories of this pool and their weights (normalised; each weight is split evenly among the category's items).")]
        [SerializeField] private List<TraitCategory> Categories = new(TraitCategory.Defaults());

        public abstract int Count { get; }

        public abstract string GetId(int index);

        /// <summary><see cref="TraitCategory.Id"/> of an item.</summary>
        public abstract string GetCategoryId(int index);

        public abstract object GetPayload(int index);

        /// <summary>Payload type, e.g. Color, GameObject or Mesh.</summary>
        public abstract Type PayloadType { get; }

        public IReadOnlyList<TraitCategory> CategoryList => Categories;

        public int CategoryIndexOf(string categoryId)
        {
            if (string.IsNullOrEmpty(categoryId))
                return -1;

            for (int c = 0; c < Categories.Count; c++)
            {
                if (Categories[c] != null && string.Equals(Categories[c].Id, categoryId, StringComparison.Ordinal))
                    return c;
            }

            return -1;
        }

        /// <summary>Display name of an item's category ("?" when it is unknown).</summary>
        public string GetCategoryName(int index)
        {
            int c = CategoryIndexOf(GetCategoryId(index));
            return c >= 0 ? Categories[c].Name : "?";
        }

        public int[] GetItemCategoryIndices()
        {
            var result = new int[Count];
            for (int i = 0; i < result.Length; i++)
                result[i] = CategoryIndexOf(GetCategoryId(i));

            return result;
        }

        public float[] GetCategoryWeights()
        {
            var result = new float[Categories.Count];
            for (int c = 0; c < result.Length; c++)
                result[c] = Categories[c]?.Weight ?? 0f;

            return result;
        }

        public string[] GetCategoryNames()
        {
            var result = new string[Categories.Count];
            for (int c = 0; c < result.Length; c++)
                result[c] = Categories[c]?.Name;

            return result;
        }

        public int IndexOf(string id)
        {
            if (string.IsNullOrEmpty(id))
                return -1;

            for (int i = 0; i < Count; i++)
            {
                if (string.Equals(GetId(i), id, StringComparison.Ordinal))
                    return i;
            }

            return -1;
        }

        /// <summary>Probability (0..1) of every item.</summary>
        public double[] GetProbabilities()
        {
            return RarityMath.ComputeItemProbabilities(GetItemCategoryIndices(), GetCategoryWeights());
        }

        /// <summary>Effective share (0..1) of every category after normalisation and redistribution.</summary>
        public double[] GetCategoryShares()
        {
            return RarityMath.ComputeCategoryShares(GetItemCategoryIndices(), GetCategoryWeights());
        }

        /// <summary>Replaces the categories (editor tooling and tests).</summary>
        public void SetCategories(IEnumerable<TraitCategory> categories)
        {
            Categories = new List<TraitCategory>(categories);
            EnsureCategoryIds();
        }

        /// <summary>Id, category and weight problems as readable messages.</summary>
        public List<string> Validate()
        {
            var messages = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Count; i++)
            {
                string id = GetId(i);
                if (string.IsNullOrWhiteSpace(id))
                    messages.Add($"Item #{i} has no id: saves cannot refer to it.");
                else if (!seen.Add(id))
                    messages.Add($"Id '{id}' is used more than once: ids must be unique.");

                if (CategoryIndexOf(GetCategoryId(i)) < 0)
                    messages.Add($"Item '{id}' has no valid category: it never appears.");
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (TraitCategory category in Categories)
            {
                if (category == null || string.IsNullOrWhiteSpace(category.Name))
                    messages.Add("A category has no name.");
                else if (!names.Add(category.Name))
                    messages.Add($"Category name '{category.Name}' is used twice.");
            }

            messages.AddRange(RarityMath.Validate(GetItemCategoryIndices(), GetCategoryWeights(), GetCategoryNames()));
            return messages;
        }

        protected virtual void OnValidate()
        {
            EnsureCategoryIds();
        }

        /// <summary>Gives new or duplicated categories (the Inspector "+" copies the last one) a unique id.</summary>
        protected void EnsureCategoryIds()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (TraitCategory category in Categories)
            {
                if (category == null)
                    continue;

                if (string.IsNullOrEmpty(category.Id) || !ids.Add(category.Id))
                {
                    category.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
                    ids.Add(category.Id);
                }
            }
        }
    }

    /// <summary>Generic trait pool. Make a concrete subclass per payload type.</summary>
    public abstract class TraitPool<T> : TraitPoolBase
    {
        [SerializeField] private List<TraitEntry<T>> Items = new();

        public IReadOnlyList<TraitEntry<T>> Entries => Items;

        public override int Count => Items.Count;

        public override Type PayloadType => typeof(T);

        public override string GetId(int index) => Items[index]?.Id;

        public override string GetCategoryId(int index) => Items[index]?.Category;

        public override object GetPayload(int index) => Items[index] != null ? Items[index].Value : default(T);

        public T GetValue(int index) => Items[index] != null ? Items[index].Value : default;

        /// <summary>Replaces all items (editor tooling and tests).</summary>
        public void SetEntries(IEnumerable<TraitEntry<T>> entries)
        {
            Items = new List<TraitEntry<T>>(entries);
        }

        protected override void OnValidate()
        {
            base.OnValidate();

            // A new item without a category goes to the first category.
            string first = CategoryList.Count > 0 ? CategoryList[0]?.Id : null;
            foreach (TraitEntry<T> item in Items)
            {
                if (item != null && string.IsNullOrEmpty(item.Category) && first != null)
                    item.Category = first;
            }
        }
    }
}
