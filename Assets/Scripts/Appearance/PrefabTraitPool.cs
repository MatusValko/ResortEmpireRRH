using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Pool of prefabs attached to a bone (hair shapes; later hats, glasses, ...).
    /// An empty prefab field is a valid item meaning "nothing" (e.g. bald).
    /// </summary>
    [CreateAssetMenu(menuName = "Resort Empire/Appearance/Prefab Pool", fileName = "PrefabPool")]
    public sealed class PrefabTraitPool : TraitPool<GameObject>
    {
    }
}
