using System;
using System.Collections.Generic;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Probability rules of the category system (pure C#, no Unity state):
    /// P(item) = share(category) / itemCount(category), where share(category) is the category weight
    /// divided by the sum of the weights of all NON-EMPTY categories. So the weight of an empty category
    /// is redistributed over the non-empty ones proportionally to their own weights.
    /// If every non-empty category has weight 0, all items are equally likely.
    /// Items whose category index is invalid (-1) never appear.
    /// </summary>
    public static class RarityMath
    {
        /// <param name="itemCategories">Category index of every item (-1 = unknown category).</param>
        /// <param name="weights">Weight of every category.</param>
        public static double[] ComputeCategoryShares(IReadOnlyList<int> itemCategories, IReadOnlyList<float> weights)
        {
            int categoryCount = weights?.Count ?? 0;
            int[] counts = CountItems(itemCategories, categoryCount, out int validItems);
            var shares = new double[categoryCount];
            double total = 0d;
            for (int c = 0; c < categoryCount; c++)
            {
                if (counts[c] > 0)
                    total += TraitCategory.Sanitize(weights[c]);
            }

            for (int c = 0; c < categoryCount; c++)
            {
                if (counts[c] == 0)
                    continue;

                shares[c] = total > 0d ? TraitCategory.Sanitize(weights[c]) / total : (double)counts[c] / validItems;
            }

            return shares;
        }

        /// <summary>Probability (0..1) of every item, in list order. Sums to 1 when any item is valid.</summary>
        public static double[] ComputeItemProbabilities(IReadOnlyList<int> itemCategories, IReadOnlyList<float> weights)
        {
            int count = itemCategories?.Count ?? 0;
            var result = new double[count];
            int categoryCount = weights?.Count ?? 0;
            if (count == 0 || categoryCount == 0)
                return result;

            int[] counts = CountItems(itemCategories, categoryCount, out _);
            double[] shares = ComputeCategoryShares(itemCategories, weights);
            for (int i = 0; i < count; i++)
            {
                int c = itemCategories[i];
                if (c >= 0 && c < categoryCount)
                    result[i] = shares[c] / counts[c];
            }

            return result;
        }

        /// <summary>Picks an item index from a uniform number <paramref name="u"/> in [0, 1). -1 if nothing can be picked.</summary>
        public static int PickIndex(IReadOnlyList<double> probabilities, double u)
        {
            if (probabilities == null)
                return -1;

            u = Math.Clamp(u, 0d, 1d);
            double cumulative = 0d;
            int lastPossible = -1;
            for (int i = 0; i < probabilities.Count; i++)
            {
                if (probabilities[i] <= 0d)
                    continue;

                lastPossible = i;
                cumulative += probabilities[i];
                if (u < cumulative)
                    return i;
            }

            // Rounding: u is just below 1 and the sum is just below 1.
            return lastPossible;
        }

        public static int PickIndex(IReadOnlyList<int> itemCategories, IReadOnlyList<float> weights, double u)
        {
            return PickIndex(ComputeItemProbabilities(itemCategories, weights), u);
        }

        /// <summary>Human-readable problems (empty categories, zero weights). Empty list = fine.</summary>
        public static List<string> Validate(IReadOnlyList<int> itemCategories, IReadOnlyList<float> weights, IReadOnlyList<string> names)
        {
            var messages = new List<string>();
            int categoryCount = weights?.Count ?? 0;
            if ((itemCategories?.Count ?? 0) == 0)
            {
                messages.Add("The pool has no items: this trait is skipped.");
                return messages;
            }

            if (categoryCount == 0)
            {
                messages.Add("The pool has no categories: nothing can be picked.");
                return messages;
            }

            int[] counts = CountItems(itemCategories, categoryCount, out int validItems);
            double total = 0d;
            for (int c = 0; c < categoryCount; c++)
            {
                string name = names != null && c < names.Count && !string.IsNullOrEmpty(names[c]) ? names[c] : $"Category #{c}";
                float weight = TraitCategory.Sanitize(weights[c]);
                if (counts[c] == 0 && weight > 0f)
                    messages.Add($"{name} has no items: its weight ({weight:0.##}) is shared by the other categories proportionally.");
                else if (counts[c] > 0 && weight <= 0f)
                    messages.Add($"{name} has items but weight 0: they never appear.");

                if (counts[c] > 0)
                    total += weight;
            }

            if (total <= 0d && validItems > 0)
                messages.Add("All used categories have weight 0: every item is equally likely.");

            return messages;
        }

        private static int[] CountItems(IReadOnlyList<int> itemCategories, int categoryCount, out int validItems)
        {
            var counts = new int[categoryCount];
            validItems = 0;
            if (itemCategories == null)
                return counts;

            foreach (int c in itemCategories)
            {
                if (c < 0 || c >= categoryCount)
                    continue;

                counts[c]++;
                validItems++;
            }

            return counts;
        }
    }
}
