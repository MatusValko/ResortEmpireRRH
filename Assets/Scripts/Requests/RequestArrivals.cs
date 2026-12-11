using System;
using System.Collections.ObjectModel;

using ResortEmpire.Services;
using ResortEmpire.Waves;

namespace ResortEmpire.Requests
{
    public sealed class RequestArrivals
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public int[] BasePlanned;
            public int[] BaseGenerated;
            public double Duration;
            public long BaseTotal;
            public int RushServiceIndex;
            public int RushCount;
            public int RushGenerated;
            public double RushStart;
            public double RushDuration;
            public double LastTime;
            public long LastRequestId;
            public int WaveNumber;
            public long TotalPlanned;
            public long TotalGenerated;
            public bool ArrivalsComplete;
        }


        private static readonly ReadOnlyCollection<ServiceType> Services = WaveDefinition.SupportedServices;

        private readonly IWaveContext _wave;

        private readonly Func<ServiceType, bool> _isAvailable;

        private readonly Func<int, int> _chooseIndex;

        private readonly int[] _basePlanned = new int[Services.Count];

        private readonly int[] _baseGenerated = new int[Services.Count];

        private double _duration;

        private long _baseTotal;

        private int _rushServiceIndex;

        private int _rushCount;

        private int _rushGenerated;

        private double _rushStart;

        private double _rushDuration;

        private double _lastTime;

        private long _lastRequestId;

        private bool _isUpdating;


        public int WaveNumber { get; private set; }

        public long TotalPlanned { get; private set; }

        public long TotalGenerated { get; private set; }

        public bool ArrivalsComplete { get; private set; }

        // Emission is counted before notification; handlers must not throw. There is no delivery acknowledgement or retry.
        public event Action<RequestArrival> RequestCreated;

        public event Action ArrivalsFinished;


        public RequestArrivals(IWaveContext wave, Func<ServiceType, bool> isAvailable, Func<int, int> chooseIndex = null)
        {
            _wave = wave ?? throw new ArgumentNullException(nameof(wave));
            _isAvailable = isAvailable ?? throw new ArgumentNullException(nameof(isAvailable));
            _chooseIndex = chooseIndex ?? new Random().Next;
        }


        internal Snapshot Capture()
        {
            if (_isUpdating)
                throw new InvalidOperationException("Cannot capture arrivals during an update.");

            return new Snapshot
            {
                BasePlanned = (int[])_basePlanned.Clone(),
                BaseGenerated = (int[])_baseGenerated.Clone(),
                Duration = _duration,
                BaseTotal = _baseTotal,
                RushServiceIndex = _rushServiceIndex,
                RushCount = _rushCount,
                RushGenerated = _rushGenerated,
                RushStart = _rushStart,
                RushDuration = _rushDuration,
                LastTime = _lastTime,
                LastRequestId = _lastRequestId,
                WaveNumber = WaveNumber,
                TotalPlanned = TotalPlanned,
                TotalGenerated = TotalGenerated,
                ArrivalsComplete = ArrivalsComplete
            };
        }


        internal void Restore(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.BasePlanned == null || snapshot.BaseGenerated == null
                || snapshot.BasePlanned.Length != Services.Count || snapshot.BaseGenerated.Length != Services.Count
                || snapshot.WaveNumber < 0 || snapshot.LastRequestId < 0
                || snapshot.RushServiceIndex < 0 || snapshot.RushServiceIndex >= Services.Count
                || snapshot.RushCount < 0 || snapshot.RushGenerated < 0 || snapshot.RushGenerated > snapshot.RushCount
                || !double.IsFinite(snapshot.Duration) || snapshot.Duration < 0d
                || !double.IsFinite(snapshot.RushStart) || snapshot.RushStart < 0d
                || !double.IsFinite(snapshot.RushDuration) || snapshot.RushDuration < 0d
                || !double.IsFinite(snapshot.LastTime) || snapshot.LastTime < 0d)
                throw new ArgumentException("Invalid arrivals snapshot.", nameof(snapshot));

            long planned = 0;
            long generated = 0;
            for (int i = 0; i < Services.Count; i++)
            {
                if (snapshot.BasePlanned[i] < 0 || snapshot.BaseGenerated[i] < 0
                    || snapshot.BaseGenerated[i] > snapshot.BasePlanned[i])
                    throw new ArgumentException("Invalid arrivals snapshot.", nameof(snapshot));
                planned += snapshot.BasePlanned[i];
                generated += snapshot.BaseGenerated[i];
            }
            if (snapshot.BaseTotal != planned || snapshot.TotalPlanned != planned + snapshot.RushCount
                || snapshot.TotalGenerated != generated + snapshot.RushGenerated
                || snapshot.LastRequestId < snapshot.TotalGenerated)
                throw new ArgumentException("Inconsistent arrivals snapshot.", nameof(snapshot));

            Array.Copy(snapshot.BasePlanned, _basePlanned, Services.Count);
            Array.Copy(snapshot.BaseGenerated, _baseGenerated, Services.Count);
            _duration = snapshot.Duration;
            _baseTotal = snapshot.BaseTotal;
            _rushServiceIndex = snapshot.RushServiceIndex;
            _rushCount = snapshot.RushCount;
            _rushGenerated = snapshot.RushGenerated;
            _rushStart = snapshot.RushStart;
            _rushDuration = snapshot.RushDuration;
            _lastTime = snapshot.LastTime;
            _lastRequestId = snapshot.LastRequestId;
            WaveNumber = snapshot.WaveNumber;
            TotalPlanned = snapshot.TotalPlanned;
            TotalGenerated = snapshot.TotalGenerated;
            ArrivalsComplete = snapshot.ArrivalsComplete;
        }


        public bool TryBeginWave()
        {
            if (_isUpdating || _wave.State != WaveState.WaveActive || _wave.ElapsedSeconds != 0
                || _wave.CurrentWaveNumber <= WaveNumber || (WaveNumber != 0 && !ArrivalsComplete))
                return false;

            WaveDefinition definition = _wave.CurrentWave;
            if (definition == null)
                throw new InvalidOperationException("The current wave definition is invalid.");

            if (!definition.TryValidate(out string error))
                throw new InvalidOperationException(error);

            int[] planned = new int[Services.Count];
            long total = 0;
            for (int i = 0; i < Services.Count; i++)
            {
                planned[i] = _isAvailable(Services[i]) ? definition.GetRequestCount(Services[i]) : 0;
                total += planned[i];
            }

            Array.Copy(planned, _basePlanned, planned.Length);
            Array.Clear(_baseGenerated, 0, _baseGenerated.Length);
            _duration = definition.ArrivalDurationSeconds;
            _baseTotal = total;
            _rushCount = 0;
            _rushGenerated = 0;
            _lastTime = 0;
            WaveNumber = _wave.CurrentWaveNumber;
            TotalPlanned = total;
            TotalGenerated = 0;
            ArrivalsComplete = false;

            return true;
        }


        public int GetPlannedCount(ServiceType service)
        {
            int index = Services.IndexOf(service);
            if (index < 0)
                throw new ArgumentOutOfRangeException(nameof(service));

            return _basePlanned[index] + (index == _rushServiceIndex ? _rushCount : 0);
        }


        public int GetGeneratedCount(ServiceType service)
        {
            int index = Services.IndexOf(service);
            if (index < 0)
                throw new ArgumentOutOfRangeException(nameof(service));

            return _baseGenerated[index] + (index == _rushServiceIndex ? _rushGenerated : 0);
        }


        internal bool TryScheduleRush(ServiceType service, int count, float duration)
        {
            int index = Services.IndexOf(service);
            if (_isUpdating || ArrivalsComplete || !IsActiveWave() || _rushCount != 0 || index < 0
                || count is < 1 or > WaveDefinition.MaxRequestsPerService
                || _basePlanned[index] + count > WaveDefinition.MaxRequestsPerService
                || !float.IsFinite(duration) || duration <= 0f || !_isAvailable(service))
                return false;

            _rushServiceIndex = index;
            _rushCount = count;
            _rushStart = _wave.ElapsedSeconds;
            _rushDuration = duration;
            TotalPlanned += count;

            return true;
        }


        public void Tick(bool waitingForRush = false)
        {
            if (_isUpdating || ArrivalsComplete || !IsActiveWave())
                return;

            double elapsed = _wave.ElapsedSeconds;
            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < _lastTime)
                throw new InvalidOperationException("Wave time must be finite and must not move backwards.");

            _lastTime = elapsed;
            _isUpdating = true;
            try
            {
                while (IsActiveWave() && TotalGenerated < TotalPlanned)
                {
                    long baseNext = TotalGenerated - _rushGenerated + 1;
                    double baseTime = baseNext <= _baseTotal ? _duration * baseNext / _baseTotal : double.PositiveInfinity;
                    double rushTime = _rushGenerated < _rushCount
                        ? _rushStart + _rushDuration * (_rushGenerated + 1) / _rushCount
                        : double.PositiveInfinity;
                    double nextTime = Math.Min(baseTime, rushTime);
                    if (nextTime > elapsed)
                        break;

                    int nextService;
                    if (baseTime <= rushTime)
                    {
                        nextService = ChooseService();
                        _baseGenerated[nextService]++;
                    }
                    else
                    {
                        nextService = _rushServiceIndex;
                        _rushGenerated++;
                    }

                    TotalGenerated++;
                    _lastRequestId++;
                    RequestCreated?.Invoke(new RequestArrival(_lastRequestId, WaveNumber, Services[nextService], nextTime));
                }

                if (!waitingForRush && IsActiveWave() && elapsed >= _duration && TotalGenerated == TotalPlanned)
                {
                    ArrivalsComplete = true;
                    ArrivalsFinished?.Invoke();
                }
            }
            finally
            {
                _isUpdating = false;
            }
        }


        private int ChooseService()
        {
            Span<int> eligible = stackalloc int[Services.Count];
            int count = 0;
            for (int i = 0; i < Services.Count; i++)
            {
                if (_baseGenerated[i] < _basePlanned[i])
                    eligible[count++] = i;
            }

            int choice = _chooseIndex(count);
            return eligible.Slice(0, count)[choice];
        }


        private bool IsActiveWave()
        {
            return WaveNumber != 0 && _wave.CurrentWaveNumber == WaveNumber && _wave.State == WaveState.WaveActive;
        }
    }
}
