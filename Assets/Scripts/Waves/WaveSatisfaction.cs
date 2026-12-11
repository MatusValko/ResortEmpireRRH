using System;

using ResortEmpire.Requests;
using ResortEmpire.Services;

namespace ResortEmpire.Waves
{
    public sealed class WaveSatisfaction
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public double WeightedDissatisfaction;
            public double TotalWeight;
            public bool HasDelayedRequests;
            public int CompletedRequests;
        }


        internal Snapshot Capture() => new Snapshot
        {
            WeightedDissatisfaction = _weightedDissatisfaction, TotalWeight = _totalWeight,
            HasDelayedRequests = _hasDelayedRequests, CompletedRequests = CompletedRequests
        };


        internal void Restore(Snapshot snapshot)
        {
            if (snapshot == null || !double.IsFinite(snapshot.WeightedDissatisfaction) || snapshot.WeightedDissatisfaction < 0d
                || !double.IsFinite(snapshot.TotalWeight) || snapshot.TotalWeight < 0d || snapshot.CompletedRequests < 0
                || (snapshot.CompletedRequests == 0) != (snapshot.TotalWeight == 0d))
                throw new ArgumentException("Invalid satisfaction snapshot.", nameof(snapshot));

            _weightedDissatisfaction = snapshot.WeightedDissatisfaction;
            _totalWeight = snapshot.TotalWeight;
            _hasDelayedRequests = snapshot.HasDelayedRequests;
            CompletedRequests = snapshot.CompletedRequests;
        }


        private readonly WaveRatingCatalog _catalog;

        private double _weightedDissatisfaction;

        private double _totalWeight;

        private bool _hasDelayedRequests;


        public int CompletedRequests { get; private set; }

        public double Satisfaction => CompletedRequests == 0
            ? _catalog.WaveFloor
            : Math.Max(_catalog.WaveFloor, 100d - _weightedDissatisfaction / _totalWeight);

        public WaveRating Rating
        {
            get
            {
                if (CompletedRequests > 0 && !_hasDelayedRequests)
                    return WaveRating.Perfect;

                double satisfaction = Satisfaction;
                for (WaveRating rating = WaveRating.FiveStars; rating > WaveRating.OneStar; rating--)
                {
                    if (satisfaction >= _catalog.GetRatingThreshold(rating))
                        return rating;
                }

                return WaveRating.OneStar;
            }
        }


        public WaveSatisfaction(WaveRatingCatalog catalog)
        {
            if (catalog == null)
                throw new ArgumentNullException(nameof(catalog));

            if (!catalog.TryValidate(out string error))
                throw new ArgumentException(error, nameof(catalog));

            _catalog = catalog;
        }


        public double CalculateRequestSatisfaction(double waitingSeconds)
        {
            if (double.IsNaN(waitingSeconds) || double.IsInfinity(waitingSeconds) || waitingSeconds < 0d)
                throw new ArgumentOutOfRangeException(nameof(waitingSeconds), "Waiting time must be finite and non-negative.");

            if (waitingSeconds <= _catalog.PatienceGrace)
                return 100d;

            if (waitingSeconds >= _catalog.PatienceLimit)
                return _catalog.UnitFloor;

            double progress = (waitingSeconds - _catalog.PatienceGrace) / ((double)_catalog.PatienceLimit - _catalog.PatienceGrace);

            return 100d - progress * (100d - _catalog.UnitFloor);
        }


        public void AddCompletedRequest(RequestServiceRecord record)
        {
            if (!record.IsCompleted)
                throw new ArgumentException("Only completed requests contribute to wave satisfaction.", nameof(record));

            ServiceType service = record.Queued.Request.Service;
            if (!WaveDefinition.SupportedServices.Contains(service))
                throw new ArgumentOutOfRangeException(nameof(record), "Unknown service type.");

            double waitingSeconds = record.WaitingDurationSeconds;
            double satisfaction = CalculateRequestSatisfaction(waitingSeconds);
            double weight = service == ServiceType.OceanView ? _catalog.OceanViewSatisfactionWeight : 1d;
            _weightedDissatisfaction += (100d - satisfaction) * weight;
            _totalWeight += weight;
            _hasDelayedRequests |= waitingSeconds > _catalog.PatienceGrace;
            CompletedRequests++;
        }


        public void Reset()
        {
            _weightedDissatisfaction = 0d;
            _totalWeight = 0d;
            _hasDelayedRequests = false;
            CompletedRequests = 0;
        }
    }
}
