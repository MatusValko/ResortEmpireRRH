using UnityEngine;

namespace ResortEmpire.Appearance
{
    /// <summary>
    /// Pool of body mesh variants for the body SkinnedMeshRenderer (e.g. trousers / shorts).
    /// Every mesh must use the same rig (bones and bind poses) as the original body mesh.
    /// </summary>
    [CreateAssetMenu(menuName = "Resort Empire/Appearance/Mesh Pool", fileName = "MeshPool")]
    public sealed class MeshTraitPool : TraitPool<Mesh>
    {
    }
}
