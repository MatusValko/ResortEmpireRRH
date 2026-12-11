using System;

using ResortEmpire.Waves;
using UnityEngine;

namespace ResortEmpire.Buildings
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)] // WorkersManager must initialize before a test wave can open buildings.
    public sealed class BuildingUnlocksBehaviour : MonoBehaviour
    {
        // The lock label sits on the construction site's sign post (its centre is about this high above the post top).
        private const float MarkerHeightAbovePost = 0.45f;

        [Serializable]
        private sealed class UnlockEntry
        {
            [SerializeField] private ServiceBuildingBehaviour Building;

            [SerializeField, Min(2)] private int FirstWave;

            [SerializeField] private GameObject LockMarker;

            [Tooltip("Optional construction site of this building; empty = the shared construction site.")]
            [SerializeField] private GameObject ConstructionSiteVariant;

            public bool IsConfigured => Building != null && Building.Building != null
                && FirstWave >= 2 && FirstWave <= WaveCatalog.RequiredWaveCount && LockMarker != null;


            public void ConfigurePresentation(BuildingUpgradeEffect preset)
            {
                if (Building.TryGetModelBounds(out Bounds bounds))
                    LockMarker.transform.position = new Vector3(bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);

                BuildingUpgradeEffect.AttachToModel(Building, preset);
            }


            public bool Refresh(int waveNumber, WorkersManagers workers, BuildingConstructionSiteVisuals visuals)
            {
                if (waveNumber >= FirstWave && !Building.Building.IsUnlocked)
                    workers.TryOpenWithWorker(Building);

                bool locked = !Building.Building.IsUnlocked;
                LockMarker.SetActive(locked);
                Transform model = Building.FindModel();
                visuals.SetLocked(model, Building.transform, locked, ConstructionSiteVariant, Building.GuestSeats?.Furniture);
                if (locked && visuals.TryGetMarkerAnchor(model, out Vector3 anchor))
                    LockMarker.transform.position = anchor + Vector3.up * MarkerHeightAbovePost;

                return locked;
            }
        }


        [SerializeField] private WaveControllerBehaviour Waves;

        [SerializeField] private WorkersManagers Workers;

        [SerializeField] private GameObject ConstructionSitePrefab;

        [SerializeField] private UnlockEntry[] Entries = Array.Empty<UnlockEntry>();


        private WaveController _wave;

        private BuildingConstructionSiteVisuals _visuals;


        private void Start()
        {
            if (Waves == null || Waves.Controller == null || Workers == null
                || Entries == null || Array.Exists(Entries, entry => entry == null || !entry.IsConfigured))
            {
                Debug.LogError($"{nameof(BuildingUnlocksBehaviour)} on '{name}': Assign the wave controller, worker manager and unlock entries.", this);
                enabled = false;

                return;
            }

            // A missing site prefab is cosmetic only: unlocking keeps working and locked buildings stay visible.
            if (!BuildingConstructionSiteVisuals.IsUsablePrefab(ConstructionSitePrefab))
                Debug.LogWarning($"{nameof(BuildingUnlocksBehaviour)} on '{name}': Construction-site prefab is missing or invalid; locked buildings are shown without a site.", this);

            _wave = Waves.Controller;
            BuildingUpgradeEffect preset = FindFirstObjectByType<BuildingUpgradeEffect>();
            foreach (UnlockEntry entry in Entries)
                entry.ConfigurePresentation(preset);

            Subscribe();
        }


        private void OnEnable()
        {
            if (_wave != null)
                Subscribe();
        }


        private void OnDisable()
        {
            if (_wave != null)
                _wave.WaveChanged -= Refresh;
        }


        private void OnDestroy()
        {
            _visuals?.Dispose();
        }


        private void Subscribe()
        {
            _wave.WaveChanged += Refresh;
            Refresh();
        }


        private void Refresh()
        {
            _visuals ??= new BuildingConstructionSiteVisuals(ConstructionSitePrefab);
            bool anyLocked = false;
            foreach (UnlockEntry entry in Entries)
                anyLocked |= entry.Refresh(_wave.CurrentWaveNumber, Workers, _visuals);

            if (!anyLocked)
            {
                _visuals.Dispose();
                _visuals = null;
            }
        }


        internal void RefreshAfterLoad()
        {
            if (_wave != null)
                Refresh();
        }
    }
}
