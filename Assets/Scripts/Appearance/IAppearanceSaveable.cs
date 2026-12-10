using System.Collections.Generic;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Contract for a future save system: capture an NPC appearance as a small record and apply it back.
    /// </summary>
    public interface IAppearanceSaveable
    {
        /// <summary>Copy of the current appearance record, or null when nothing was generated yet.</summary>
        AppearanceData Capture();

        /// <summary>Restores an appearance from a record (unknown ids fall back, see AppearanceGenerator.Resolve).</summary>
        void Apply(AppearanceData data);
    }

    /// <summary>Tiny JSON helpers a SaveService can call; it decides where the JSON goes (persistentDataPath).</summary>
    public static class AppearanceSaveUtility
    {
        public static string ToJson(IAppearanceSaveable npc)
        {
            return npc?.Capture()?.ToJson();
        }

        public static void FromJson(IAppearanceSaveable npc, string json)
        {
            AppearanceData data = AppearanceData.FromJson(json);
            if (npc != null && data != null)
                npc.Apply(data);
        }

        public static List<AppearanceData> CaptureAll(IEnumerable<IAppearanceSaveable> npcs)
        {
            var result = new List<AppearanceData>();
            if (npcs == null)
                return result;

            foreach (IAppearanceSaveable npc in npcs)
            {
                AppearanceData data = npc?.Capture();
                if (data != null)
                    result.Add(data);
            }

            return result;
        }
    }
}
