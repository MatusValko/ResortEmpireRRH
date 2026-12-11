using System;

using ResortEmpire.Buildings;
using ResortEmpire.Services;
using ResortEmpire.Waves;
using UnityEngine;

namespace ResortEmpire.Requests
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)] // Subscribe before default-order Start methods can launch a wave.
    public sealed class RequestArrivalsBehaviour : MonoBehaviour
    {
        [SerializeField] private WaveControllerBehaviour Waves;

        [SerializeField] private ServiceDestination[] Destinations = Array.Empty<ServiceDestination>();

        [SerializeField] private WorkersManagers Workers;


        private WaveController _wave;

        private bool _suddenRushChecked;


        internal bool SuddenRushChecked
        {
            get => _suddenRushChecked;
            set => _suddenRushChecked = value;
        }


        public RequestArrivals Arrivals { get; private set; }

        public RequestQueues Queues { get; private set; }

        public event Action<ServiceBuildingBehaviour, int, float> SuddenRushStarted;


        private void OnEnable()
        {
            if (_wave != null)
            {
                Subscribe();
                OnWaveStateChanged(_wave.State);
            }
        }


        private void Start()
        {
            if (Waves == null || Waves.Controller == null)
            {
                DisableWithError("WaveController is not assigned or initialized.");

                return;
            }

            if (Destinations == null || Destinations.Length == 0)
            {
                DisableWithError("At least one service destination must be assigned.");

                return;
            }

            if (Array.Exists(Destinations, destination => destination == null))
            {
                DisableWithError("Service destinations contain an unassigned reference.");

                return;
            }

            // Application pause may arrive before Start; a missed active wave is checked in LateUpdate.
            if (Waves.Controller.State != WaveState.AwaitingWave && Waves.Controller.State != WaveState.WavePaused)
            {
                DisableWithError("Connect arrivals before starting a wave.");

                return;
            }

            _wave = Waves.Controller;
            Arrivals = new RequestArrivals(_wave, IsAvailable);
            Queues = new RequestQueues(_wave, TryDeliver);
            Subscribe();
        }


        private void LateUpdate()
        {
            if (_wave == null)
                return;

            if (_wave.State == WaveState.WaveActive && Arrivals.WaveNumber != _wave.CurrentWaveNumber)
            {
                DisableWithError("A wave start was missed; arrivals cannot join a wave in progress.");

                return;
            }

            TryStartSuddenRush();
            Arrivals.Tick(waitingForRush: _wave.CurrentWaveNumber == 2 && !_suddenRushChecked);
            Queues.DispatchBuildingQueues();

            if (_wave.State == WaveState.WaveActive)
                _wave.TryReportProgress(new WaveProgress(_wave.CurrentWaveNumber, Arrivals.ArrivalsComplete, Queues.TotalUnfinished));
        }


        private void OnDisable()
        {
            if (_wave == null)
                return;

            _wave.WaveStarted -= OnWaveStarted;
            _wave.StateChanged -= OnWaveStateChanged;
            Arrivals.RequestCreated -= OnRequestCreated;
            foreach (ServiceDestination destination in Destinations)
            {
                if (destination != null)
                    destination.CapacityAvailable -= OnCapacityAvailable;
            }
        }


        private void OnWaveStarted()
        {
            _suddenRushChecked = false;
            if (!Queues.TryBeginWave() || !Arrivals.TryBeginWave())
                DisableWithError("Could not begin arrivals for the selected wave.");
        }


        private void TryStartSuddenRush()
        {
            if (_suddenRushChecked || _wave.CurrentWaveNumber != 2 || _wave.State != WaveState.WaveActive)
                return;

            var rush = Waves.Settings.SuddenRush;
            if (_wave.ElapsedSeconds < rush.StartSeconds)
                return;

            _suddenRushChecked = true;
            if (Workers == null)
            {
                Debug.LogWarning("Sudden Rush skipped: Workers is not assigned on RequestArrivalsBehaviour.", this);
                return;
            }

            ServiceBuildingBehaviour target = Workers.GetAvailableBuilding();
            if (target == null)
                return;

            if (target.Destination == null)
            {
                Debug.LogWarning($"Sudden Rush skipped: '{target.name}' has no service destination.", target);
                return;
            }

            ServiceType service = target.Destination.Service;
            if (!Arrivals.TryScheduleRush(service, rush.RequestCount, rush.DurationSeconds))
            {
                Debug.LogWarning($"Sudden Rush skipped at '{target.name}': could not schedule {rush.RequestCount} extra "
                    + $"{service} requests over {rush.DurationSeconds:g}s (per-service limit: {WaveDefinition.MaxRequestsPerService}).", target);
                return;
            }

            Debug.Log($"Sudden Rush started at {target.name} ({_wave.ElapsedSeconds:F1}s).", target);
            SuddenRushStarted?.Invoke(target, rush.RequestCount, rush.DurationSeconds);
        }


        private void Subscribe()
        {
            _wave.WaveStarted += OnWaveStarted;
            _wave.StateChanged += OnWaveStateChanged;
            Arrivals.RequestCreated += OnRequestCreated;
            foreach (ServiceDestination destination in Destinations)
            {
                if (destination != null)
                    destination.CapacityAvailable += OnCapacityAvailable;
            }
        }


        private void OnRequestCreated(RequestArrival request)
        {
            bool accepted = Queues.HasBuildingQueues ? Queues.TryTrackIncoming(request) : Queues.TryEnqueue(request);
            if (!accepted)
                throw new InvalidOperationException("The generated request could not be tracked.");
        }


        private void OnCapacityAvailable(ServiceType service)
        {
            Queues.Dispatch(service);
        }


        private void OnWaveStateChanged(WaveState state)
        {
            if (state != WaveState.WaveActive || Queues.WaveNumber != _wave.CurrentWaveNumber)
                return;

            foreach (ServiceDestination destination in Destinations)
            {
                if (destination != null)
                    Queues.Dispatch(destination.Service);
            }
        }


        private bool TryDeliver(ServiceType service, QueuedRequest request)
        {
            return Array.Exists(Destinations, destination => destination != null
                && destination.Service == service && destination.TryAccept(request));
        }


        private bool IsAvailable(ServiceType service)
        {
            return Array.Exists(Destinations, destination => destination != null
                && destination.IsAvailable && destination.Service == service);
        }


        private void DisableWithError(string message)
        {
            Debug.LogError($"{nameof(RequestArrivalsBehaviour)} on '{name}': {message}", this);
            enabled = false;
        }
    }
}
