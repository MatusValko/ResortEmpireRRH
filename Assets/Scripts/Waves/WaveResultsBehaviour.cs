using System;

using ResortEmpire.Economy;
using ResortEmpire.Requests;
using UnityEngine;

namespace ResortEmpire.Waves
{
    [DisallowMultipleComponent]
    public sealed class WaveResultsBehaviour : MonoBehaviour
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public bool HasResult;
            public int WaveNumber;
            public long PlannedRequests;
            public long CompletedRequests;
            public double Satisfaction;
            public WaveRating Rating;
            public long CoinsReward;
            public long EnergyReward;
            public long ResortValueReward;
            public bool RewardClaimed;
            public WaveSatisfaction.Snapshot SatisfactionState;
        }


        internal Snapshot Capture()
        {
            Snapshot snapshot = new Snapshot { RewardClaimed = _rewardClaimed, SatisfactionState = _satisfaction.Capture() };
            if (Result is WaveResult result)
            {
                snapshot.HasResult = true;
                snapshot.WaveNumber = result.WaveNumber;
                snapshot.PlannedRequests = result.PlannedRequests;
                snapshot.CompletedRequests = result.CompletedRequests;
                snapshot.Satisfaction = result.Satisfaction;
                snapshot.Rating = result.Rating;
                snapshot.CoinsReward = result.CoinsReward;
                snapshot.EnergyReward = result.EnergyReward;
                snapshot.ResortValueReward = result.ResortValueReward;
            }
            return snapshot;
        }


        internal void Restore(Snapshot snapshot)
        {
            if (snapshot == null || (snapshot.RewardClaimed && !snapshot.HasResult))
                throw new ArgumentException("Invalid result snapshot.", nameof(snapshot));
            if (snapshot.HasResult && (snapshot.WaveNumber < 1 || snapshot.WaveNumber > WaveCatalog.RequiredWaveCount
                || snapshot.PlannedRequests < 0 || snapshot.CompletedRequests < 0 || snapshot.CompletedRequests > snapshot.PlannedRequests
                || !double.IsFinite(snapshot.Satisfaction) || snapshot.Satisfaction < 0d || snapshot.Satisfaction > 100d
                || !Enum.IsDefined(typeof(WaveRating), snapshot.Rating) || snapshot.CoinsReward < 0
                || snapshot.EnergyReward < 0 || snapshot.ResortValueReward < 0))
                throw new ArgumentException("Invalid result snapshot.", nameof(snapshot));

            _satisfaction.Restore(snapshot.SatisfactionState);
            Result = snapshot.HasResult
                ? new WaveResult(snapshot.WaveNumber, snapshot.PlannedRequests, snapshot.CompletedRequests,
                    snapshot.Satisfaction, snapshot.Rating, snapshot.CoinsReward, snapshot.EnergyReward, snapshot.ResortValueReward)
                : null;
            _rewardClaimed = snapshot.RewardClaimed;
        }


        internal void PublishRestoredResult()
        {
            if (!_rewardClaimed && _wave.State == WaveState.WaveComplete
                && Result is WaveResult result && result.WaveNumber == _wave.CurrentWaveNumber)
                ResultReady?.Invoke(result);
        }


        [SerializeField] private WaveRatingCatalog Catalog;

        [SerializeField] private WaveControllerBehaviour Waves;

        [SerializeField] private RequestArrivalsBehaviour Requests;

        [SerializeField] private EconomyBehaviour Economy;


        private WaveController _wave;

        private RequestQueues _queues;

        private WaveSatisfaction _satisfaction;

        private bool _rewardClaimed;

        private bool _isConfirming;


        public WaveResult? Result { get; private set; }

        public event Action<WaveResult> ResultReady;


        private void Start()
        {
            if (Catalog == null || !Catalog.TryValidate(out _)
                || Waves == null || Waves.Controller == null || Requests == null
                || Requests.Queues == null || Requests.Arrivals == null
                || Economy == null || Economy.Earnings == null || Economy.Wallet == null)
            {
                Debug.LogError($"{nameof(WaveResultsBehaviour)} on '{name}': Assign a valid rating catalog and initialized Waves, Requests and Economy.", this);
                enabled = false;

                return;
            }

            _satisfaction = new WaveSatisfaction(Catalog);
            _wave = Waves.Controller;
            _queues = Requests.Queues;
            Subscribe();
            Synchronize();
        }


        private void OnEnable()
        {
            if (_wave == null)
                return;

            Subscribe();
            Synchronize();
        }


        private void OnDisable()
        {
            if (_wave == null)
                return;

            _wave.WaveStarted -= OnWaveStarted;
            _wave.WaveCompleted -= OnWaveCompleted;
            _queues.RequestCompleted -= OnRequestCompleted;
        }


        public bool TryConfirmResult()
        {
            if (!isActiveAndEnabled || _isConfirming || _wave == null || !_wave.CanConfirmResult
                || !Result.HasValue || Result.Value.WaveNumber != _wave.CurrentWaveNumber)
                return false;

            _isConfirming = true;
            try
            {
                if (!_rewardClaimed)
                {
                    var economyBefore = Economy.Capture();
                    if (!Economy.TryClaimWaveReward(Result.Value, notify: false))
                        return false;

                    _rewardClaimed = true;
                    if (!Waves.SaveProgress())
                    {
                        _rewardClaimed = false;
                        Economy.RestoreBalances(economyBefore);
                        return false;
                    }
                    Economy.RefreshAfterLoad();
                }

                WaveResult result = Result.Value;
                if (!_wave.TryConfirmResult())
                    return false;

                if (result.CompletedRequests > 0 && result.Rating >= WaveRating.ThreeStars)
                    Waves.Vip?.RecordSuccessfulWave(Economy.Reputation);

                Waves.SaveProgress();
                return true;
            }
            finally
            {
                _isConfirming = false;
            }
        }


        private void Subscribe()
        {
            _wave.WaveStarted -= OnWaveStarted;
            _wave.WaveStarted += OnWaveStarted;
            _wave.WaveCompleted -= OnWaveCompleted;
            _wave.WaveCompleted += OnWaveCompleted;
            _queues.RequestCompleted -= OnRequestCompleted;
            _queues.RequestCompleted += OnRequestCompleted;
        }


        private void Synchronize()
        {
            if (Result.HasValue && Result.Value.WaveNumber != _wave.CurrentWaveNumber)
                OnWaveStarted();

            RebuildSatisfaction();

            if (_wave.State == WaveState.WaveComplete)
                OnWaveCompleted();
        }


        private void OnWaveStarted()
        {
            _satisfaction.Reset();
            Result = null;
            _rewardClaimed = false;
        }


        private void OnRequestCompleted(RequestServiceRecord record)
        {
            if (_satisfaction.CompletedRequests < _queues.TotalCompleted)
                _satisfaction.AddCompletedRequest(record);
        }


        private void OnWaveCompleted()
        {
            if (Result.HasValue && Result.Value.WaveNumber == _wave.CurrentWaveNumber)
                return;

            RebuildSatisfaction();
            WaveRating rating = _satisfaction.Rating;
            WaveResult result = new(_wave.CurrentWaveNumber, Requests.Arrivals.TotalPlanned,
                _satisfaction.CompletedRequests, _satisfaction.Satisfaction, rating, Economy.GetWaveReward(rating),
                Economy.GetWaveEnergyReward(rating), Economy.GetWaveResortValueReward(rating));
            Result = result;
            ResultReady?.Invoke(result);
        }


        private void RebuildSatisfaction()
        {
            _satisfaction.Reset();
            if (_queues.WaveNumber != _wave.CurrentWaveNumber)
                return;

            foreach (RequestServiceRecord record in _queues.GetCompletedRecords())
                _satisfaction.AddCompletedRequest(record);
        }
    }
}
