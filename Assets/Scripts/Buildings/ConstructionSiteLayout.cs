using UnityEngine;

namespace ResortEmpire.Buildings
{
    /// <summary>
    /// Placement data of a construction-site prefab. The prefab is authored in world units (metres) for the plot size
    /// <see cref="PlotSize"/>; at runtime only the plot area follows the building footprint: the sand, the outline and
    /// the barrier tape follow it (the sand stretches, see <see cref="ConstructionSiteStretch"/>; tape and outline get
    /// more segments of the same length, see <see cref="ConstructionSiteStrip"/>) and every other part keeps its size and only
    /// moves with the plot. Prefabs without this component use <see cref="Settings.Default"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConstructionSiteLayout : MonoBehaviour
    {
        /// <summary>Child of a site prefab marking where the lock label stands (top of the sign post).</summary>
        public const string MarkerAnchorName = "MarkerAnchor";

        [Tooltip("Plot width (X) and depth (Z) in metres the prefab is authored for; the front of the plot faces -Z.")]
        [SerializeField] private Vector2 PlotSize = new(Settings.DefaultWidth, Settings.DefaultDepth);

        [Tooltip("Share of the building footprint covered by the plot.")]
        [SerializeField, Range(0.2f, 1f)] private float FootprintFill = Settings.DefaultFill;

        [Tooltip("Turn the plot with the building model (e.g. the pool) instead of keeping it world-aligned.")]
        [SerializeField] private bool AlignToModelYaw;

        [Tooltip("Extra yaw in degrees, added to the model yaw or to the world axes.")]
        [SerializeField] private float YawOffset;


        public readonly struct Settings
        {
            public const float DefaultWidth = 4.6f;
            public const float DefaultDepth = 2.99f;
            public const float DefaultFill = 0.8f;

            /// <summary>Smallest plot in metres, so the fixed-size props still fit on it.</summary>
            public static readonly Vector2 MinPlotSize = new(3.2f, 2.2f);

            public static Settings Default => new(new Vector2(DefaultWidth, DefaultDepth), DefaultFill, false, 0f);

            public readonly Vector2 PlotSize;
            public readonly float FootprintFill;
            public readonly bool AlignToModelYaw;
            public readonly float YawOffset;

            public Settings(Vector2 plotSize, float footprintFill, bool alignToModelYaw, float yawOffset)
            {
                PlotSize = new Vector2(Mathf.Max(0.1f, plotSize.x), Mathf.Max(0.1f, plotSize.y));
                FootprintFill = Mathf.Clamp(footprintFill, 0.2f, 1f);
                AlignToModelYaw = alignToModelYaw;
                YawOffset = yawOffset;
            }
        }


        public Settings ToSettings() => new(PlotSize, FootprintFill, AlignToModelYaw, YawOffset);


        public static Settings Resolve(GameObject site)
        {
            return site != null && site.TryGetComponent(out ConstructionSiteLayout layout) ? layout.ToSettings() : Settings.Default;
        }


        /// <summary>
        /// Re-lays a site authored for plot <paramref name="from"/> onto plot <paramref name="to"/> (metres):
        /// positions of the site's children (and of children of layout groups) follow the plot proportionally,
        /// stretch-marked parts change their length, everything else keeps its world size.
        /// </summary>
        public static void ApplyPlotSize(Transform site, Vector2 from, Vector2 to)
        {
            if (site == null || from.x <= 0f || from.y <= 0f)
                return;

            float kx = to.x / from.x;
            float kz = to.y / from.y;
            if (Mathf.Approximately(kx, 1f) && Mathf.Approximately(kz, 1f))
                return;

            foreach (Transform child in site)
            {
                Remap(child, kx, kz);
                if (child.TryGetComponent(out ConstructionSiteStretch group) && group.Value == ConstructionSiteStretch.StretchMode.LayoutGroup)
                {
                    foreach (Transform item in child)
                        Remap(item, kx, kz);
                }
            }
        }


        private static void Remap(Transform part, float kx, float kz)
        {
            Vector3 position = part.localPosition;
            part.localPosition = new Vector3(position.x * kx, position.y, position.z * kz);
            if (part.TryGetComponent(out ConstructionSiteStrip strip))
            {
                // Tape and outline keep their segment length: a longer side gets more segments.
                strip.Relayout(kx, kz);
                return;
            }

            if (!part.TryGetComponent(out ConstructionSiteStretch stretch))
                return;

            Vector3 scale = part.localScale;
            switch (stretch.Value)
            {
                case ConstructionSiteStretch.StretchMode.BothAxes:
                    scale.x *= kx;
                    scale.z *= kz;
                    break;
                case ConstructionSiteStretch.StretchMode.LongAxis when scale.x >= scale.z:
                    scale.x *= kx;
                    break;
                case ConstructionSiteStretch.StretchMode.LongAxis:
                    scale.z *= kz;
                    break;
            }

            part.localScale = scale;
        }
    }
}
