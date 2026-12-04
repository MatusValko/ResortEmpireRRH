using UnityEngine;

namespace ResortEmpire.Buildings
{
    /// <summary>
    /// Geometry shared by the runtime construction-site swap and the editor generator:
    /// fits a plot to a building footprint and keeps it on the island.
    /// </summary>
    public static class ConstructionSitePlacement
    {
        private const float LandTolerance = 0.12f;
        private const int LandFitSteps = 48;
        private const int SamplesPerEdge = 5;


        /// <summary>
        /// World pose of a site and the size of its plot in metres: the plot covers <c>FootprintFill</c> of the model's
        /// footprint (at least <see cref="ConstructionSiteLayout.Settings.MinPlotSize"/>). The site itself is never scaled.
        /// </summary>
        public static bool TryComputeFrame(Transform model, ConstructionSiteLayout.Settings layout,
            out Vector3 position, out Quaternion rotation, out Vector2 plotSize)
        {
            position = default;
            plotSize = layout.PlotSize;
            float yaw = (layout.AlignToModelYaw && model != null ? model.eulerAngles.y : 0f) + layout.YawOffset;
            rotation = Quaternion.Euler(0f, yaw, 0f);
            if (model == null)
                return false;

            Quaternion toFrame = Quaternion.Inverse(rotation);
            Vector3 min = Vector3.positiveInfinity;
            Vector3 max = Vector3.negativeInfinity;
            bool found = false;
            var corners = new Vector3[8];
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer.name == "Grass")
                    continue;

                GetCorners(renderer, corners);
                foreach (Vector3 corner in corners)
                {
                    Vector3 local = toFrame * corner;
                    min = Vector3.Min(min, local);
                    max = Vector3.Max(max, local);
                }

                found = true;
            }

            if (!found)
                return false;

            Vector3 middle = (min + max) * 0.5f;
            position = rotation * new Vector3(middle.x, 0f, middle.z);
            position.y = min.y;
            Vector2 minimum = ConstructionSiteLayout.Settings.MinPlotSize;
            plotSize = new Vector2(
                Mathf.Max(minimum.x, (max.x - min.x) * layout.FootprintFill),
                Mathf.Max(minimum.y, (max.z - min.z) * layout.FootprintFill));
            return true;
        }


        /// <summary>Height of the island (colliders named Grass/Island) under a point, ignoring the building's own colliders.</summary>
        public static bool TryGetGroundHeight(Vector3 point, Transform ignore, out float height)
        {
            height = float.NegativeInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(point.x, point.y + 5f, point.z), Vector3.down, 12f))
            {
                if (IsIslandCollider(hit.collider, ignore))
                    height = Mathf.Max(height, hit.point.y);
            }

            return !float.IsNegativeInfinity(height);
        }


        /// <summary>
        /// Moves the plot towards the island and, if needed, makes it smaller until its whole outline stands on land.
        /// Only the plot area changes, never the size of the props. Does nothing when there is no island under the
        /// plot centre (tests, scenes without island colliders).
        /// </summary>
        public static bool FitOnLand(ref Vector3 position, Quaternion rotation, ref Vector2 plotSize, Transform ignore)
        {
            if (!TryGetGroundHeight(position, ignore, out float ground))
                return false;

            for (int step = 0; step < LandFitSteps; step++)
            {
                Vector3 push = Vector3.zero;
                int misses = 0;
                foreach (Vector3 sample in GetOutlineSamples(plotSize))
                {
                    Vector3 world = position + rotation * sample;
                    if (IsLand(world, ground, ignore))
                        continue;

                    misses++;
                    push += position - world;
                }

                if (misses == 0)
                    return true;

                push.y = 0f;
                if (push.sqrMagnitude > 1e-6f)
                    position += push.normalized * (Mathf.Min(plotSize.x, plotSize.y) * 0.05f);

                if (step % 4 == 3)
                    plotSize *= 0.96f;

                if (TryGetGroundHeight(position, ignore, out float newGround))
                {
                    position.y = newGround;
                    ground = newGround;
                }
            }

            return false;
        }


        /// <summary>Corners and edge points of the plot rectangle in site-local space.</summary>
        public static Vector3[] GetOutlineSamples(Vector2 plotSize)
        {
            float halfW = plotSize.x * 0.5f;
            float halfD = plotSize.y * 0.5f;
            var samples = new Vector3[4 * (SamplesPerEdge + 1)];
            int index = 0;
            for (int i = 0; i <= SamplesPerEdge; i++)
            {
                float t = (float)i / (SamplesPerEdge + 1);
                samples[index++] = new Vector3(Mathf.Lerp(-halfW, halfW, t), 0f, -halfD);
                samples[index++] = new Vector3(halfW, 0f, Mathf.Lerp(-halfD, halfD, t));
                samples[index++] = new Vector3(Mathf.Lerp(halfW, -halfW, t), 0f, halfD);
                samples[index++] = new Vector3(-halfW, 0f, Mathf.Lerp(halfD, -halfD, t));
            }

            return samples;
        }


        public static bool IsLand(Vector3 world, float ground, Transform ignore)
        {
            return TryGetGroundHeight(world, ignore, out float height) && height >= ground - LandTolerance;
        }


        private static bool IsIslandCollider(Collider collider, Transform ignore)
        {
            return collider.name is "Grass" or "Island" && (ignore == null || !collider.transform.IsChildOf(ignore));
        }


        private static void GetCorners(Renderer renderer, Vector3[] corners)
        {
            Bounds bounds;
            Matrix4x4 matrix;
            if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                bounds = filter.sharedMesh.bounds;
                matrix = renderer.transform.localToWorldMatrix;
            }
            else
            {
                bounds = renderer.bounds;
                matrix = Matrix4x4.identity;
            }

            Vector3 c = bounds.center;
            Vector3 e = bounds.extents;
            int i = 0;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                corners[i++] = matrix.MultiplyPoint3x4(c + Vector3.Scale(e, new Vector3(x, y, z)));
        }
    }
}
