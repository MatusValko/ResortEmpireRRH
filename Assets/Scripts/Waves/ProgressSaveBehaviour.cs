using System;
using System.Collections.Generic;
using System.IO;

using ResortEmpire.Buildings;
using ResortEmpire.Economy;
using ResortEmpire.Requests;
using ResortEmpire.Services;
using ResortEmpire.Vip;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ResortEmpire.Waves
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)] // Restore after the models and routes are built, before their first Update.
    internal sealed class ProgressSaveBehaviour : MonoBehaviour
    {
        [Serializable]
        private sealed class BuildingSnapshot
        {
            public ServiceType Service;
            public ServiceBuilding.Snapshot State;
        }


        [Serializable]
        private sealed class Snapshot
        {
            public int Version;
            public WaveController.Snapshot Wave;
            public RequestArrivals.Snapshot Arrivals;
            public RequestQueues.Snapshot Queues;
            public bool SuddenRushChecked;
            public EconomyBehaviour.Snapshot Economy;
            public WaveResultsBehaviour.Snapshot Result;
            public WorkersManagers.WorkerSnapshot[] Workers;
            public BuildingSnapshot[] Buildings;
            public EnergyBoostsBehaviour.BoostSnapshot[] Boosts;
            public CustomerArrivalBehaviour.Snapshot Customers;
            public bool HasVip;
            public VipVisit.Snapshot Vip;
        }


        private const int Version = 2;

        private const int LegacyVersion = 1;

        private const float SaveInterval = 10f;

        private static readonly ProfilerMarker CaptureMarker = new("ProgressSave.Capture");

        private static (string ScenePath, string Directory, int RejectedSlots) _pendingRecovery;

        private readonly Dictionary<ServiceType, ServiceBuildingBehaviour> _buildings = new();

        private WaveControllerBehaviour _waves;
        private RequestArrivalsBehaviour _requests;
        private CustomerArrivalBehaviour _customers;
        private EconomyBehaviour _economy;
        private EnergyBoostsBehaviour _boosts;
        private WorkersManagers _workers;
        private BuildingUnlocksBehaviour _unlocks;
        private WaveResultsBehaviour _results;
        private ProgressFile _file;

        private float _secondsUnsaved;
        private float _retryAt;
        private VipVisitState _savedVipState;
        private bool _ready;
        private bool _dirty;
        private bool _initializationAttempted;


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRecovery() => _pendingRecovery = default;


        internal static bool HasPendingRecovery(string scenePath) => !string.IsNullOrEmpty(scenePath) && _pendingRecovery.ScenePath == scenePath;


        internal void InitializeIfNeeded(string directory = null)
        {
            if (_initializationAttempted)
                return;

            _initializationAttempted = true;
            _waves = GetComponent<WaveControllerBehaviour>();
            _requests = FindInScene<RequestArrivalsBehaviour>();
            _customers = FindInScene<CustomerArrivalBehaviour>();
            _economy = FindInScene<EconomyBehaviour>();
            _boosts = FindInScene<EnergyBoostsBehaviour>();
            _workers = FindInScene<WorkersManagers>();
            _unlocks = FindInScene<BuildingUnlocksBehaviour>();
            _results = FindInScene<WaveResultsBehaviour>();
            foreach (ServiceBuildingBehaviour building in FindObjectsByType<ServiceBuildingBehaviour>())
            {
                if (building.gameObject.scene == gameObject.scene && building.Building != null)
                    _buildings.Add(building.Destination.Service, building);
            }

            if (_requests?.Arrivals == null || _customers == null || _economy?.Wallet == null
                || _boosts == null || _workers == null || _results == null || _buildings.Count == 0)
            {
                Debug.LogError($"Could not initialize progress. Check the game scene components. "
                    + $"Arrivals: {_requests?.Arrivals != null}, guests: {_customers != null}, economy: {_economy?.Wallet != null}, "
                    + $"boosts: {_boosts != null}, workers: {_workers != null}, results: {_results != null}, buildings: {_buildings.Count}.", this);
                enabled = false;
                return;
            }

            int rejectedSlots = 0;
            if (HasPendingRecovery(gameObject.scene.path))
            {
                directory = _pendingRecovery.Directory;
                rejectedSlots = _pendingRecovery.RejectedSlots;
                ResetRecovery();
            }
            else if (directory == null)
            {
                directory = Path.Combine(Application.persistentDataPath, "Progress");
#if UNITY_EDITOR
                directory = Path.Combine(directory, "Editor");
#endif
            }
            _file = new ProgressFile(directory);
            Snapshot loaded = _file.Load<Snapshot>(CanRestore, rejectedSlots);
            if (loaded != null)
            {
                try
                {
                    Restore(loaded);
                    _unlocks?.RefreshAfterLoad();
                    _customers.ResumeAfterLoad();
                }
                catch (Exception exception)
                {
                    RecoverInFreshScene(directory, rejectedSlots, exception);
                    return;
                }
            }

            _ready = true;
            _dirty = rejectedSlots != 0 || loaded?.Version == LegacyVersion;
            _savedVipState = _waves.Vip?.State ?? VipVisitState.Unavailable;
            _waves.Controller.StateChanged += OnWaveStateChanged;
            _workers.WorkerAssigned += OnWorkerAssigned;
            if (_waves.Vip != null)
                _waves.Vip.Persist = Save;

            if (loaded == null)
            {
                Save();
                return;
            }

            _economy.RefreshAfterLoad();

            // A reward may have reached disk immediately before the progress-to-next-wave write.
            if (loaded.Result.RewardClaimed && _waves.Controller.CanConfirmResult)
                _results.TryConfirmResult();
            else
                _results.PublishRestoredResult();
        }


        private void LateUpdate()
        {
            if (!_ready)
                return;

            WaveController wave = _waves.Controller;
            bool vipActive = _waves.Vip?.State == VipVisitState.Active;
            if (wave.State == WaveState.WaveActive || vipActive)
                _secondsUnsaved += wave.SimulationDeltaSeconds;

            bool vipChanged = (_waves.Vip?.State ?? VipVisitState.Unavailable) != _savedVipState;
            if ((_dirty || vipChanged || _secondsUnsaved >= SaveInterval) && Time.unscaledTime >= _retryAt)
                Save();
        }


        private void OnDestroy()
        {
            if (!_ready)
                return;

            _waves.Controller.StateChanged -= OnWaveStateChanged;
            _workers.WorkerAssigned -= OnWorkerAssigned;
            if (_waves.Vip != null)
                _waves.Vip.Persist = null;
        }


        internal bool Save()
        {
            if (!_ready)
                return false;

            if (!_file.TryWrite(Capture()))
            {
                _retryAt = Time.unscaledTime + 1f;
                _dirty = true;
                return false;
            }

            _secondsUnsaved = 0f;
            _retryAt = 0f;
            _dirty = false;
            _savedVipState = _waves.Vip?.State ?? VipVisitState.Unavailable;
            return true;
        }


        private T FindInScene<T>() where T : MonoBehaviour
        {
            return Array.Find(FindObjectsByType<T>(), item => item.gameObject.scene == gameObject.scene);
        }


        private void OnWaveStateChanged(WaveState state) => _dirty = true;


        private void OnWorkerAssigned(Worker worker, ServiceBuildingBehaviour previous, ServiceBuildingBehaviour current)
        {
            _dirty = true;
        }


        private Snapshot Capture()
        {
            using var sample = CaptureMarker.Auto();
            List<BuildingSnapshot> buildings = new(_buildings.Count);
            foreach (var pair in _buildings)
                buildings.Add(new BuildingSnapshot { Service = pair.Key, State = pair.Value.Building.Capture() });

            return new Snapshot
            {
                Version = Version,
                Wave = _waves.CaptureProgress(),
                Arrivals = _requests.Arrivals.Capture(),
                Queues = _requests.Queues.Capture(CustomerArrivalBehaviour.GuestId),
                SuddenRushChecked = _requests.SuddenRushChecked,
                Economy = _economy.Capture(),
                Result = _results.Capture(),
                Workers = _workers.Capture(),
                Buildings = buildings.ToArray(),
                Boosts = _boosts.Capture(),
                Customers = _customers.Capture(),
                HasVip = _waves.Vip != null,
                Vip = _waves.Vip?.Capture()
            };
        }


        private bool CanRestore(Snapshot snapshot)
        {
            return (snapshot.Version is Version or LegacyVersion) && HasConsistentWave(snapshot)
                && snapshot.Economy?.IsValid == true && HasSavedBuildings(snapshot.Buildings)
                && snapshot.Boosts != null && _workers.CanRestore(snapshot.Workers, _buildings)
                && _customers.CanRestore(snapshot.Customers)
                && _requests.Queues.CanRestoreBuildingQueues(snapshot.Queues, snapshot.Customers.Guests)
                && (!snapshot.HasVip || _waves.Vip?.CanRestore(snapshot.Vip, snapshot.Version == LegacyVersion) == true);
        }


        private static bool HasConsistentWave(Snapshot snapshot)
        {
            if (snapshot.Wave == null || snapshot.Arrivals == null || snapshot.Queues == null || snapshot.Result == null)
                return false;

            WaveState state = snapshot.Wave.State == WaveState.WavePaused ? snapshot.Wave.StateBeforePause : snapshot.Wave.State;
            int waveNumber = snapshot.Wave.WaveNumber;
            return state switch
            {
                WaveState.WaveActive => snapshot.Customers?.HasVoyage == true
                    && snapshot.Arrivals.WaveNumber == waveNumber && snapshot.Queues.WaveNumber == waveNumber,
                WaveState.WaveComplete => snapshot.Result.HasResult && snapshot.Result.WaveNumber == waveNumber,
                WaveState.AwaitingWave => true,
                _ => false
            };
        }


        private bool HasSavedBuildings(BuildingSnapshot[] buildings)
        {
            if (buildings?.Length != _buildings.Count)
                return false;

            var services = new HashSet<ServiceType>();
            foreach (BuildingSnapshot building in buildings)
            {
                if (building?.State == null || !_buildings.ContainsKey(building.Service) || !services.Add(building.Service))
                    return false;
            }

            return true;
        }


        private void RecoverInFreshScene(string directory, int rejectedSlots, Exception exception)
        {
            Scene scene = gameObject.scene;
            int slot = _file.CurrentSlot;
            Debug.LogWarning($"Could not restore progress slot {slot}: {exception.Message}. Reloading the game scene.", this);

            _pendingRecovery = (scene.path, directory, rejectedSlots | (1 << slot));
            // Stop the partially restored scene before it can tick or write over a saved slot.
            foreach (GameObject root in scene.GetRootGameObjects())
                root.SetActive(false);

            try
            {
                AsyncOperation reload = scene.buildIndex >= 0
                    ? SceneManager.LoadSceneAsync(scene.buildIndex, LoadSceneMode.Single)
                    : SceneManager.LoadSceneAsync(scene.name, LoadSceneMode.Single);
                if (reload == null)
                    throw new InvalidOperationException("Unity did not start loading the scene.");
            }
            catch (Exception loadException)
            {
                ResetRecovery();
                Debug.LogError($"Could not reload the game scene after a failed restore: {loadException.Message}", this);
            }
        }


        private void Restore(Snapshot snapshot)
        {
            _waves.Controller.Restore(snapshot.Wave);
            foreach (var pair in _buildings)
            {
                BuildingSnapshot saved = Array.Find(snapshot.Buildings, item => item != null && item.Service == pair.Key);
                pair.Value.Building.Restore(saved?.State);
                pair.Value.RefreshAfterLoad();
            }

            _boosts.Restore(snapshot.Boosts);
            _customers.Restore(snapshot.Customers);
            _requests.Arrivals.Restore(snapshot.Arrivals);
            _requests.Queues.Restore(snapshot.Queues, _customers.FindGuest);
            _requests.SuddenRushChecked = snapshot.SuddenRushChecked;
            _results.Restore(snapshot.Result);
            _economy.RestoreBalances(snapshot.Economy);
            if (snapshot.HasVip)
                _waves.Vip?.Restore(snapshot.Vip, snapshot.Version == LegacyVersion);

            _workers.Restore(snapshot.Workers, _buildings);
        }
    }
}
