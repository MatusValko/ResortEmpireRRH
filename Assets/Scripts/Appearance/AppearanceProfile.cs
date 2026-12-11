using System;
using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>What a slot changes on the NPC model.</summary>
    public enum AppearanceSlotTarget
    {
        /// <summary>Prefab pool: instantiated under the head bone; hides the model's built-in hair.</summary>
        Hair = 0,
        /// <summary>Colour pool: tint of the hair prefab.</summary>
        HairColor = 1,
        /// <summary>Colour pool: tint of the shirt sub-mesh (index 1) of the body mesh.</summary>
        ShirtColor = 2,
        /// <summary>Colour pool: tint of the trousers sub-mesh (index 2) of the body mesh.</summary>
        PantsColor = 3,
        /// <summary>Mesh pool: replaces the body mesh (e.g. trousers / shorts variants).</summary>
        BodyMesh = 4
    }

    public enum AppearanceSeedMode
    {
        /// <summary>A new master seed every run; every NPC differs between runs.</summary>
        RandomEachRun = 0,
        /// <summary>The same master seed every run: the n-th NPC of this kind always looks the same.</summary>
        FixedMasterSeed = 1
    }

    /// <summary>One trait of an NPC kind: a stable slot id, what it changes and where its items come from.</summary>
    [Serializable]
    public sealed class AppearanceSlot
    {
        [Tooltip("Stable slot id stored in saves (e.g. hair_shape). Do not rename after release.")]
        public string Id;

        public AppearanceSlotTarget Target;

        [Tooltip("Pool of items; its categories and weights decide the probabilities.")]
        public TraitPoolBase Pool;

        public AppearanceSlot()
        {
        }

        public AppearanceSlot(string id, AppearanceSlotTarget target, TraitPoolBase pool)
        {
            Id = id;
            Target = target;
            Pool = pool;
        }
    }

    /// <summary>
    /// Appearance configuration of one NPC kind (Guest, Worker): used trait slots (pools) and seed mode.
    /// Category weights live in each pool. Probabilities are shown live in the Inspector.
    /// </summary>
    [CreateAssetMenu(menuName = "Resort Empire/Appearance/NPC Appearance Profile", fileName = "AppearanceProfile")]
    public sealed class AppearanceProfile : ScriptableObject
    {
        [Tooltip("Stable NPC kind name stored in saves, e.g. Guest or Worker.")]
        [SerializeField] private string NpcKind = "Guest";

        [Tooltip("Turn appearance generation for this NPC kind on or off.")]
        [SerializeField] private bool Enabled = true;

        [Header("Seed")]
        [SerializeField] private AppearanceSeedMode SeedMode = AppearanceSeedMode.RandomEachRun;

        [Tooltip("Master seed used when Seed Mode is Fixed Master Seed.")]
        [SerializeField] private int MasterSeed = 12345;

        [Header("Traits")]
        [SerializeField] private List<AppearanceSlot> Slots = new();

        [Header("Model binding")]
        [Tooltip("Bone that hair (and later hats) is attached to.")]
        [SerializeField] private string HeadBoneName = "spine.006";

        [Tooltip("SkinnedMeshRenderer whose mesh/sub-meshes are recoloured or replaced.")]
        [SerializeField] private string BodyRendererName = "Body";

        [Tooltip("Model's own hair renderer; hidden when the profile has a Hair slot.")]
        [SerializeField] private string BuiltInHairRendererName = "Hiar";

        public string Kind => NpcKind;
        public bool IsEnabled => Enabled;
        public AppearanceSeedMode Mode => SeedMode;
        public int FixedMasterSeed => MasterSeed;
        public IReadOnlyList<AppearanceSlot> TraitSlots => Slots;
        public string HeadBone => HeadBoneName;
        public string BodyRenderer => BodyRendererName;
        public string BuiltInHairRenderer => BuiltInHairRendererName;

        public AppearanceSlot FindSlot(string id)
        {
            foreach (AppearanceSlot slot in Slots)
            {
                if (slot != null && string.Equals(slot.Id, id, StringComparison.Ordinal))
                    return slot;
            }

            return null;
        }

        /// <summary>Configures the profile from code (editor tooling and tests).</summary>
        public void Configure(string kind, AppearanceSeedMode mode, int masterSeed, IEnumerable<AppearanceSlot> slots)
        {
            NpcKind = kind;
            SeedMode = mode;
            MasterSeed = masterSeed;
            Slots = new List<AppearanceSlot>(slots);
        }

        public void SetSeedMode(AppearanceSeedMode mode, int masterSeed)
        {
            SeedMode = mode;
            MasterSeed = masterSeed;
        }

        /// <summary>Configuration problems as readable messages (shown in the Inspector).</summary>
        public List<string> Validate()
        {
            var messages = new List<string>();
            if (string.IsNullOrWhiteSpace(NpcKind))
                messages.Add("NPC kind is empty.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (AppearanceSlot slot in Slots)
            {
                if (slot == null)
                    continue;

                string label = string.IsNullOrWhiteSpace(slot.Id) ? "(no id)" : slot.Id;
                if (string.IsNullOrWhiteSpace(slot.Id))
                    messages.Add("A slot has no id: saves cannot refer to it.");
                else if (!ids.Add(slot.Id))
                    messages.Add($"Slot id '{slot.Id}' is used twice.");

                if (slot.Pool == null)
                {
                    messages.Add($"Slot '{label}' has no pool.");
                    continue;
                }

                Type expected = ExpectedPayload(slot.Target);
                if (slot.Pool.PayloadType != expected)
                    messages.Add($"Slot '{label}' ({slot.Target}) needs a {expected.Name} pool, not {slot.Pool.PayloadType.Name}.");

                foreach (string message in slot.Pool.Validate())
                    messages.Add($"Slot '{label}': {message}");
            }

            return messages;
        }

        public static Type ExpectedPayload(AppearanceSlotTarget target)
        {
            return target switch
            {
                AppearanceSlotTarget.Hair => typeof(GameObject),
                AppearanceSlotTarget.BodyMesh => typeof(Mesh),
                _ => typeof(Color)
            };
        }
    }
}
