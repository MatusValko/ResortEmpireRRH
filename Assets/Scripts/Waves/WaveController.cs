using System;

namespace ResortEmpire.Waves
{
    public sealed class WaveController : IWaveContext
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public int WaveNumber;
            public WaveState State;
            public WaveState StateBeforePause;
            public double ElapsedSeconds;
            public int SpeedMultiplier;
            public bool IsSequenceComplete;
            public bool ArrivalsComplete;
            public bool RequiresDeparture;
            public bool DepartureComplete;
            public long UnfinishedRequests;
        }


        private readonly WaveCatalog _catalog;

        private WaveState _stateBeforePause;

        private bool _isPublishing;

        private bool _arrivalsComplete;
        private bool _requiresDeparture;
        private bool _departureComplete;

        private long _unfinishedRequests;

        private float _frameDeltaSeconds;

        private float _activeFrameDeltaSeconds;

        private int _frameSpeedMultiplier = 1;


        public int CurrentWaveNumber { get; private set; }

        public WaveDefinition CurrentWave { get; private set; }

        public WaveState State { get; private set; }

        internal WaveState StateBeforePause => _stateBeforePause;

        public double ElapsedSeconds { get; private set; }
        public int SpeedMultiplier { get; private set; } = 1;
        public float SimulationDeltaSeconds => State switch
        {
            WaveState.WaveActive => _activeFrameDeltaSeconds,
            WaveState.WavePaused => 0f,
            _ => _frameDeltaSeconds
        };
        public float SimulationSpeed => State switch
        {
            WaveState.WaveActive => _frameSpeedMultiplier,
            WaveState.WavePaused => 0f,
            _ => 1f
        };

        public bool IsSequenceComplete { get; private set; }

        public bool CanConfirmResult => !_isPublishing && State == WaveState.WaveComplete && !IsSequenceComplete;

        public event Action WaveChanged;

        public event Action<WaveState> StateChanged;

        public event Action WaveStarted;

        public event Action WaveCompleted;

        public event Action SequenceCompleted;


        public WaveController(WaveCatalog catalog)
            : this(catalog, 1)
        {
        }


        internal WaveController(WaveCatalog catalog, int startFromWave)
        {
            if (catalog == null)
                throw new ArgumentNullException(nameof(catalog));

            _catalog = catalog;
            CurrentWave = catalog.GetWave(startFromWave);
            CurrentWaveNumber = startFromWave;
            State = WaveState.AwaitingWave;
        }


        internal Snapshot Capture()
        {
            return new Snapshot
            {
                WaveNumber = CurrentWaveNumber,
                State = State,
                StateBeforePause = _stateBeforePause,
                ElapsedSeconds = ElapsedSeconds,
                SpeedMultiplier = SpeedMultiplier,
                IsSequenceComplete = IsSequenceComplete,
                ArrivalsComplete = _arrivalsComplete,
                RequiresDeparture = _requiresDeparture,
                DepartureComplete = _departureComplete,
                UnfinishedRequests = _unfinishedRequests
            };
        }


        internal void Restore(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.WaveNumber < 1 || snapshot.WaveNumber > WaveCatalog.RequiredWaveCount
                || !Enum.IsDefined(typeof(WaveState), snapshot.State)
                || !Enum.IsDefined(typeof(WaveState), snapshot.StateBeforePause)
                || (snapshot.State == WaveState.WavePaused && snapshot.StateBeforePause == WaveState.WavePaused)
                || !double.IsFinite(snapshot.ElapsedSeconds) || snapshot.ElapsedSeconds < 0d
                || snapshot.SpeedMultiplier is not (1 or 2 or 5) || snapshot.UnfinishedRequests < 0)
                throw new ArgumentException("Invalid wave snapshot.", nameof(snapshot));

            CurrentWave = _catalog.GetWave(snapshot.WaveNumber);
            CurrentWaveNumber = snapshot.WaveNumber;
            State = snapshot.State;
            _stateBeforePause = snapshot.StateBeforePause;
            ElapsedSeconds = snapshot.ElapsedSeconds;
            SpeedMultiplier = snapshot.SpeedMultiplier;
            IsSequenceComplete = snapshot.IsSequenceComplete;
            _arrivalsComplete = snapshot.ArrivalsComplete;
            _requiresDeparture = snapshot.RequiresDeparture;
            _departureComplete = snapshot.DepartureComplete;
            _unfinishedRequests = snapshot.UnfinishedRequests;
            _frameDeltaSeconds = 0f;
            _activeFrameDeltaSeconds = 0f;
            _frameSpeedMultiplier = SpeedMultiplier;
        }


        private bool CanComplete => _arrivalsComplete && _unfinishedRequests == 0
            && (!_requiresDeparture || _departureComplete);


        internal void RequireDeparture()
        {
            _requiresDeparture = true;
        }


        internal bool TryReportDepartureComplete(int waveNumber)
        {
            if (!_requiresDeparture || _departureComplete || !IsRunningWave(waveNumber))
                return false;

            _departureComplete = true;
            CompleteIfReady();

            return true;
        }


        private bool IsRunningWave(int waveNumber)
        {
            return waveNumber == CurrentWaveNumber && (State == WaveState.WaveActive
                || (State == WaveState.WavePaused && _stateBeforePause == WaveState.WaveActive));
        }


        public bool TryStartWave()
        {
            if (_isPublishing || State != WaveState.AwaitingWave || IsSequenceComplete)
                return false;

            _arrivalsComplete = false;
            _departureComplete = false;
            _unfinishedRequests = 0;
            ElapsedSeconds = 0;
            SpeedMultiplier = 1;
            _frameSpeedMultiplier = 1;
            _activeFrameDeltaSeconds = 0f;
            State = WaveState.WaveActive;
            Publish(false, WaveStarted);

            return true;
        }


        public bool TrySetSpeed(int multiplier)
        {
            if (_isPublishing || State != WaveState.WaveActive || multiplier is not (1 or 2 or 5))
                return false;

            SpeedMultiplier = multiplier;
            return true;
        }


        public bool TryReportProgress(WaveProgress progress)
        {
            if (!IsRunningWave(progress.WaveNumber))
                return false;

            if (_arrivalsComplete && (!progress.ArrivalsComplete || progress.UnfinishedRequests > _unfinishedRequests))
                return false;

            _arrivalsComplete = progress.ArrivalsComplete;
            _unfinishedRequests = progress.UnfinishedRequests;
            CompleteIfReady();

            return true;
        }


        public bool TryConfirmResult()
        {
            if (!CanConfirmResult)
                return false;

            if (CurrentWaveNumber == WaveCatalog.RequiredWaveCount)
            {
                IsSequenceComplete = true;
                Publish(false, SequenceCompleted, false);

                return true;
            }

            WaveDefinition nextWave = _catalog.GetWave(CurrentWaveNumber + 1);
            CurrentWave = nextWave;
            CurrentWaveNumber++;
            ElapsedSeconds = 0;
            _arrivalsComplete = false;
            _departureComplete = false;
            _unfinishedRequests = 0;
            State = WaveState.AwaitingWave;
            Publish(true, null);

            return true;
        }


        public bool TryPause()
        {
            if (_isPublishing || IsSequenceComplete
                || (State != WaveState.AwaitingWave && State != WaveState.WaveActive && State != WaveState.WaveComplete))
                return false;

            _stateBeforePause = State;
            _activeFrameDeltaSeconds = 0f;
            State = WaveState.WavePaused;
            Publish(false, null);

            return true;
        }


        public bool TryResume()
        {
            if (_isPublishing || State != WaveState.WavePaused)
                return false;

            bool completedWhilePaused = _stateBeforePause == WaveState.WaveActive && CanComplete;
            if (completedWhilePaused)
                SpeedMultiplier = 1;

            State = completedWhilePaused ? WaveState.WaveComplete : _stateBeforePause;
            Publish(false, completedWhilePaused ? WaveCompleted : null);

            return true;
        }


        public void AdvanceTime(float deltaTime)
        {
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));

            if (_isPublishing)
                return;

            _frameDeltaSeconds = deltaTime;
            if (State != WaveState.WaveActive)
                return;

            // Every consumer in this frame uses the same multiplier even when the selection changes.
            _frameSpeedMultiplier = SpeedMultiplier;
            _activeFrameDeltaSeconds = deltaTime * _frameSpeedMultiplier;
            ElapsedSeconds += _activeFrameDeltaSeconds;
        }


        private void CompleteIfReady()
        {
            if (_isPublishing || State != WaveState.WaveActive || !CanComplete)
                return;

            SpeedMultiplier = 1;
            State = WaveState.WaveComplete;
            Publish(false, WaveCompleted);
        }


        private void Publish(bool waveChanged, Action transitionEvent, bool stateChanged = true)
        {
            _isPublishing = true;
            try
            {
                if (waveChanged)
                    WaveChanged?.Invoke();

                if (stateChanged)
                    StateChanged?.Invoke(State);

                transitionEvent?.Invoke();
            }
            finally
            {
                _isPublishing = false;
            }

            // A source may report progress synchronously from WaveStarted.
            CompleteIfReady();
        }
    }
}
