using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Gives an NPC (guest or worker) its generated look when it spawns: hair shape attached to the
    /// head bone, hair/shirt/trousers colours and body mesh variant. Colours use
    /// MaterialPropertyBlocks on the shared model material, so no material is duplicated per NPC.
    /// Implements <see cref="IAppearanceSaveable"/> for a future save system.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcAppearance : MonoBehaviour, IAppearanceSaveable
    {
        public const int ShirtSubMesh = 1;
        public const int PantsSubMesh = 2;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [Tooltip("Appearance profile of this NPC kind (Assets/Data/Appearance).")]
        [SerializeField] private AppearanceProfile Profile;

        [Tooltip("Generate a look in Awake, i.e. right when the NPC is spawned.")]
        [SerializeField] private bool GenerateOnSpawn = true;

        [Tooltip("Use Fixed Seed for this NPC instead of the profile's seed sequence.")]
        [SerializeField] private bool UseFixedSeed;

        [SerializeField] private int FixedSeed;

        [Tooltip("Read-only: last applied appearance (for debugging).")]
        [SerializeField, TextArea(1, 6)] private string CurrentAppearance;

        private readonly List<string> _warnings = new();
        private AppearanceData _data;
        private bool _bound;
        private Transform _head;
        private SkinnedMeshRenderer _body;
        private Renderer _builtInHair;
        private Mesh _originalBodyMesh;
        private Material[] _originalBodyMaterials;
        private GameObject _hair;
        private MaterialPropertyBlock _block;

        public AppearanceProfile AppearanceProfile => Profile;
        public bool HasAppearance => _data != null;
        public int Seed => _data?.seed ?? 0;
        public GameObject HairInstance => _hair;

        private void Awake()
        {
            if (GenerateOnSpawn && _data == null)
                Generate();
        }

        /// <summary>Sets the profile from code (tests, tools) before generating.</summary>
        public void SetProfile(AppearanceProfile profile)
        {
            Profile = profile;
        }

        /// <summary>New look from the fixed seed or the profile's seed sequence.</summary>
        public void Generate()
        {
            if (Profile == null || !Profile.IsEnabled)
                return;

            Generate(UseFixedSeed ? FixedSeed : AppearanceSeeds.NextSeed(Profile));
        }

        /// <summary>Look of an explicit NPC seed (same seed = same look).</summary>
        public void Generate(int seed)
        {
            if (Profile == null || !Profile.IsEnabled)
                return;

            Apply(AppearanceGenerator.Generate(Profile, seed));
        }

        public AppearanceData Capture()
        {
            return _data?.Clone();
        }

        public void Apply(AppearanceData data)
        {
            if (Profile == null || !Profile.IsEnabled || data == null)
                return;

            _warnings.Clear();
            List<ResolvedTrait> traits = AppearanceGenerator.Resolve(Profile, data, _warnings);
            foreach (string warning in _warnings)
                Debug.LogWarning($"{nameof(NpcAppearance)} on '{name}': {warning}", this);

            ApplyVisuals(traits);
            _data = AppearanceGenerator.ToData(Profile, data.seed, traits);
            CurrentAppearance = Describe(_data);
        }

        private void ApplyVisuals(List<ResolvedTrait> traits)
        {
            Bind();
            ResetVisuals();

            bool hasHairSlot = false;
            GameObject hairPrefab = null;
            Mesh bodyMesh = null;
            Color? hairColor = null, shirtColor = null, pantsColor = null;
            foreach (ResolvedTrait trait in traits)
            {
                switch (trait.Slot.Target)
                {
                    case AppearanceSlotTarget.Hair:
                        hasHairSlot = true;
                        hairPrefab = trait.Payload as GameObject;
                        break;
                    case AppearanceSlotTarget.HairColor when trait.HasColor:
                        hairColor = trait.Color;
                        break;
                    case AppearanceSlotTarget.ShirtColor when trait.HasColor:
                        shirtColor = trait.Color;
                        break;
                    case AppearanceSlotTarget.PantsColor when trait.HasColor:
                        pantsColor = trait.Color;
                        break;
                    case AppearanceSlotTarget.BodyMesh:
                        bodyMesh = trait.Payload as Mesh;
                        break;
                }
            }

            if (hasHairSlot)
            {
                if (_builtInHair != null)
                    _builtInHair.enabled = false;

                if (hairPrefab != null && _head != null)
                {
                    _hair = Instantiate(hairPrefab, _head, false);
                    _hair.name = hairPrefab.name;
                    SetLayer(_hair.transform, gameObject.layer);
                }
                else if (hairPrefab != null)
                {
                    Debug.LogWarning($"{nameof(NpcAppearance)} on '{name}': head bone '{Profile.HeadBone}' not found, hair skipped.", this);
                }
            }

            if (hairColor.HasValue)
            {
                if (_hair != null)
                {
                    foreach (Renderer hairRenderer in _hair.GetComponentsInChildren<Renderer>(true))
                        Tint(hairRenderer, -1, hairColor.Value);
                }
                else if (!hasHairSlot && _builtInHair != null)
                {
                    Tint(_builtInHair, -1, hairColor.Value);
                }
            }

            if (_body == null)
                return;

            if (bodyMesh != null)
            {
                // Every extra sub-mesh reuses the model's own material; colours come from property blocks.
                _body.sharedMesh = bodyMesh;
                var materials = new Material[bodyMesh.subMeshCount];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = _originalBodyMaterials is { Length: > 0 }
                        ? _originalBodyMaterials[Mathf.Min(i, _originalBodyMaterials.Length - 1)]
                        : null;
                }

                _body.sharedMaterials = materials;
            }

            int subMeshes = _body.sharedMesh != null ? _body.sharedMesh.subMeshCount : 0;
            if (shirtColor.HasValue && subMeshes > ShirtSubMesh)
                Tint(_body, ShirtSubMesh, shirtColor.Value);

            if (pantsColor.HasValue && subMeshes > PantsSubMesh)
                Tint(_body, PantsSubMesh, pantsColor.Value);
        }

        private void Bind()
        {
            if (_bound)
                return;

            _bound = true;
            _block = new MaterialPropertyBlock();
            _head = FindDeep(transform, Profile.HeadBone);
            foreach (SkinnedMeshRenderer skinned in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skinned.name == Profile.BodyRenderer && _body == null)
                    _body = skinned;
                else if (skinned.name == Profile.BuiltInHairRenderer && _builtInHair == null)
                    _builtInHair = skinned;
            }

            if (_body != null)
            {
                _originalBodyMesh = _body.sharedMesh;
                _originalBodyMaterials = _body.sharedMaterials;
            }
        }

        private void ResetVisuals()
        {
            if (_hair != null)
            {
                if (Application.isPlaying)
                    Destroy(_hair);
                else
                    DestroyImmediate(_hair);

                _hair = null;
            }

            if (_builtInHair != null)
            {
                _builtInHair.enabled = true;
                _builtInHair.SetPropertyBlock(null);
            }

            if (_body != null)
            {
                for (int i = 0; i < _body.sharedMaterials.Length; i++)
                    _body.SetPropertyBlock(null, i);

                _body.SetPropertyBlock(null);
                _body.sharedMesh = _originalBodyMesh;
                _body.sharedMaterials = _originalBodyMaterials;
            }
        }

        private void Tint(Renderer target, int materialIndex, Color color)
        {
            _block.Clear();
            _block.SetColor(BaseColorId, color);
            _block.SetColor(ColorId, color);
            if (materialIndex < 0)
                target.SetPropertyBlock(_block);
            else
                target.SetPropertyBlock(_block, materialIndex);
        }

        private static Transform FindDeep(Transform root, string childName)
        {
            if (string.IsNullOrEmpty(childName))
                return null;

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == childName)
                    return child;
            }

            return null;
        }

        private static void SetLayer(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            foreach (Transform child in root)
                SetLayer(child, layer);
        }

        private static string Describe(AppearanceData data)
        {
            var parts = new List<string> { $"seed {data.seed}" };
            foreach (AppearanceTraitRecord trait in data.traits)
                parts.Add(trait.ToString());

            return string.Join("\n", parts);
        }
    }
}
