using System.Collections.Generic;
using ResortEmpire.Appearance;
using UnityEditor;
using UnityEngine;

namespace ResortEmpire.EditorTools
{
    internal static class AppearanceInspectorGui
    {
        /// <summary>Read-only table: every category with its total and per-item %, then every item with its %.</summary>
        public static void DrawProbabilities(TraitPoolBase pool)
        {
            if (pool == null)
                return;

            int[] itemCategories = pool.GetItemCategoryIndices();
            double[] shares = pool.GetCategoryShares();
            double[] items = pool.GetProbabilities();
            IReadOnlyList<TraitCategory> categories = pool.CategoryList;
            var counts = new int[categories.Count];
            foreach (int c in itemCategories)
            {
                if (c >= 0)
                    counts[c]++;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                for (int c = 0; c < categories.Count; c++)
                {
                    string perItem = counts[c] > 0 ? $"{shares[c] / counts[c] * 100d:0.##}% each" : "empty";
                    string name = string.IsNullOrEmpty(categories[c]?.Name) ? $"#{c}" : categories[c].Name;
                    EditorGUILayout.LabelField(name, $"{shares[c] * 100d:0.##}% total  ({counts[c]} items, {perItem})");
                }

                EditorGUILayout.Space(2f);
                for (int i = 0; i < items.Length; i++)
                {
                    string id = string.IsNullOrEmpty(pool.GetId(i)) ? $"#{i} (no id)" : pool.GetId(i);
                    EditorGUILayout.LabelField($"{id}  [{pool.GetCategoryName(i)}]", $"{items[i] * 100d:0.###}%");
                }
            }
        }

        public static void DrawMessages(IEnumerable<string> messages)
        {
            foreach (string message in messages)
                EditorGUILayout.HelpBox(message, MessageType.Warning);
        }
    }

    /// <summary>Category of a pool item as a dropdown of the pool's category names.</summary>
    [CustomPropertyDrawer(typeof(TraitCategoryRefAttribute))]
    internal sealed class TraitCategoryRefDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.String
                || property.serializedObject.targetObject is not TraitPoolBase pool)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            IReadOnlyList<TraitCategory> categories = pool.CategoryList;
            var names = new List<string>();
            int selected = -1;
            for (int c = 0; c < categories.Count; c++)
            {
                names.Add(string.IsNullOrEmpty(categories[c]?.Name) ? $"#{c}" : categories[c].Name);
                if (categories[c] != null && categories[c].Id == property.stringValue)
                    selected = c;
            }

            if (selected < 0)
            {
                names.Add("(missing category)");
                selected = names.Count - 1;
            }

            EditorGUI.BeginProperty(position, label, property);
            int chosen = EditorGUI.Popup(position, label.text, selected, names.ToArray());
            if (chosen != selected && chosen < categories.Count)
                property.stringValue = categories[chosen].Id;

            EditorGUI.EndProperty();
        }
    }

    [CustomEditor(typeof(TraitPoolBase), true)]
    internal sealed class TraitPoolEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var pool = (TraitPoolBase)target;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Probabilities", EditorStyles.boldLabel);
            AppearanceInspectorGui.DrawProbabilities(pool);
            AppearanceInspectorGui.DrawMessages(pool.Validate());
        }
    }

    [CustomEditor(typeof(AppearanceProfile))]
    internal sealed class AppearanceProfileEditor : UnityEditor.Editor
    {
        private readonly Dictionary<int, bool> _expanded = new();

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var profile = (AppearanceProfile)target;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Resulting probabilities (weights are set in each pool)", EditorStyles.boldLabel);
            for (int i = 0; i < profile.TraitSlots.Count; i++)
            {
                AppearanceSlot slot = profile.TraitSlots[i];
                if (slot == null || slot.Pool == null)
                    continue;

                _expanded.TryGetValue(i, out bool open);
                open = EditorGUILayout.Foldout(open, $"{slot.Id} ({slot.Target}, {slot.Pool.name})", true);
                _expanded[i] = open;
                if (open)
                    AppearanceInspectorGui.DrawProbabilities(slot.Pool);
            }

            AppearanceInspectorGui.DrawMessages(profile.Validate());
        }
    }
}
