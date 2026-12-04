using UnityEngine;

namespace ResortEmpire.Buildings
{
    /// <summary>
    /// Marks how a part of a construction-site prefab follows the plot size of its building.
    /// Parts without this component keep their size; only their position follows the plot.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConstructionSiteStretch : MonoBehaviour
    {
        public enum StretchMode
        {
            /// <summary>
            /// Stretches along its longer horizontal axis only. Not used for tape and outline any more: they keep a fixed
            /// segment length, see <see cref="ConstructionSiteStrip"/>.
            /// </summary>
            LongAxis,

            /// <summary>Stretches along both horizontal axes (the sand plot).</summary>
            BothAxes,

            /// <summary>Keeps its size; its children are laid out over the plot like direct children of the site.</summary>
            LayoutGroup
        }

        [SerializeField] private StretchMode Mode = StretchMode.LongAxis;


        public StretchMode Value => Mode;


        public static void Set(GameObject target, StretchMode mode)
        {
            ConstructionSiteStretch stretch = target.GetComponent<ConstructionSiteStretch>() ?? target.AddComponent<ConstructionSiteStretch>();
            stretch.Mode = mode;
        }
    }
}
