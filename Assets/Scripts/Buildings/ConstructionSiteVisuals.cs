using System;
using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Buildings
{
    /// <summary>
    /// Shows a construction-site prefab in place of a locked building and restores the building model on unlock.
    /// Each building may use its own site variant; otherwise the shared site is used.
    /// A missing or broken prefab never throws: the building model then simply stays visible.
    /// </summary>
    internal sealed class BuildingConstructionSiteVisuals : IDisposable
    {
        internal const string SiteObjectName = "ConstructionSite";
        internal const string MarkerAnchorName = ConstructionSiteLayout.MarkerAnchorName;

        private sealed class BuildingVisualState
        {
            public Renderer[] Renderers;
            public bool[] WasEnabled;
            public GameObject ConstructionSite;
        }

        private readonly GameObject _sharedSitePrefab;
        private readonly Dictionary<Transform, BuildingVisualState> _states = new();
        private bool _reportedFailure;

        internal BuildingConstructionSiteVisuals(GameObject sharedSitePrefab)
        {
            _sharedSitePrefab = IsUsablePrefab(sharedSitePrefab) ? sharedSitePrefab : null;
        }

        /// <summary>
        /// True only for a live GameObject. Unity can deserialize a reference of another type into a GameObject
        /// field (e.g. a broken scene reference), and Instantiate would then throw InvalidCastException.
        /// </summary>
        internal static bool IsUsablePrefab(GameObject prefab)
        {
            object reference = prefab;
            return reference != null && reference.GetType() == typeof(GameObject) && prefab != null;
        }

        /// <summary>The building's own site variant when it is usable, otherwise the shared site (may be null).</summary>
        internal static GameObject SelectPrefab(GameObject variant, GameObject shared)
        {
            if (IsUsablePrefab(variant))
                return variant;

            return IsUsablePrefab(shared) ? shared : null;
        }

        /// <summary>World point where the lock label should stand: the top of the site's sign post.</summary>
        internal bool TryGetMarkerAnchor(Transform model, out Vector3 anchor)
        {
            anchor = default;
            GameObject site = GetSite(model);
            if (site == null)
                return false;

            Transform marker = site.transform.Find(MarkerAnchorName);
            if (marker != null)
            {
                anchor = marker.position;
                return true;
            }

            if (!TryGetRendererBounds(site.transform, out Bounds bounds))
                return false;

            anchor = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            return true;
        }

        internal GameObject GetSite(Transform model)
        {
            return model != null && _states.TryGetValue(model, out BuildingVisualState state) ? state.ConstructionSite : null;
        }

        internal void SetLocked(Transform model, Transform buildingRoot, bool locked, GameObject siteVariant = null,
            Transform furniture = null)
        {
            if (model == null || buildingRoot == null)
                return;

            if (!locked)
            {
                Restore(model);
                return;
            }

            GameObject prefab = SelectPrefab(siteVariant, _sharedSitePrefab);
            ConstructionSiteLayout.Settings layout = ConstructionSiteLayout.Resolve(prefab);
            if (_states.ContainsKey(model) || prefab == null
                || !ConstructionSitePlacement.TryComputeFrame(model, layout, out Vector3 position, out Quaternion rotation, out Vector2 plotSize))
                return;

            GameObject site;
            try
            {
                site = UnityEngine.Object.Instantiate(prefab, buildingRoot);
            }
            catch (Exception exception)
            {
                if (!_reportedFailure)
                    Debug.LogWarning($"Construction site could not be created, locked buildings stay visible: {exception.Message}");

                _reportedFailure = true;
                return;
            }

            site.name = SiteObjectName;
            Place(site.transform, buildingRoot, model, layout, position, rotation, plotSize);

            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (furniture != null && !furniture.IsChildOf(model))
            {
                Renderer[] furnitureRenderers = furniture.GetComponentsInChildren<Renderer>(true);
                int modelRendererCount = renderers.Length;
                Array.Resize(ref renderers, modelRendererCount + furnitureRenderers.Length);
                furnitureRenderers.CopyTo(renderers, modelRendererCount);
            }

            _states.Add(model, new BuildingVisualState
            {
                Renderers = renderers,
                WasEnabled = Array.ConvertAll(renderers, renderer => renderer != null && renderer.enabled),
                ConstructionSite = site
            });

            foreach (Renderer renderer in renderers)
            {
                if (renderer != null)
                    renderer.enabled = false;
            }
        }

        private static void Place(Transform site, Transform buildingRoot, Transform model, ConstructionSiteLayout.Settings layout,
            Vector3 position, Quaternion rotation, Vector2 plotSize)
        {
            // Stand on the island surface: models such as the pool reach below it, so the footprint bottom is too low.
            if (ConstructionSitePlacement.TryGetGroundHeight(position, model, out float ground))
                position.y = ground;

            // No part of the plot may hang over the water (e.g. the bungalows stand at the island edge).
            ConstructionSitePlacement.FitOnLand(ref position, rotation, ref plotSize, model);

            // The site keeps world scale 1, so props have the same size on every building; only the plot is re-laid.
            site.SetPositionAndRotation(position + Vector3.up * 0.01f, rotation);
            Vector3 parentScale = buildingRoot.lossyScale;
            site.localScale = new Vector3(1f / SafeScale(parentScale.x), 1f / SafeScale(parentScale.y), 1f / SafeScale(parentScale.z));
            ConstructionSiteLayout.ApplyPlotSize(site, layout.PlotSize, plotSize);
        }

        private static float SafeScale(float value) => Mathf.Abs(value) < 0.001f ? 1f : value;

        private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool found = false;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled)
                    continue;

                if (found)
                    bounds.Encapsulate(renderer.bounds);
                else
                {
                    bounds = renderer.bounds;
                    found = true;
                }
            }

            return found;
        }

        private void Restore(Transform model)
        {
            if (!_states.Remove(model, out BuildingVisualState state))
                return;

            int count = Mathf.Min(state.Renderers.Length, state.WasEnabled.Length);
            for (int i = 0; i < count; i++)
            {
                if (state.Renderers[i] != null)
                    state.Renderers[i].enabled = state.WasEnabled[i];
            }

            DestroyObject(state.ConstructionSite);
        }

        private static void DestroyObject(GameObject instance)
        {
            if (instance == null)
                return;

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(instance);
            else
                UnityEngine.Object.DestroyImmediate(instance);
        }

        public void Dispose()
        {
            var models = new List<Transform>(_states.Keys);
            foreach (Transform model in models)
                Restore(model);
        }
    }
}
