using System;

using ResortEmpire.Economy;
using ResortEmpire.Services;

namespace ResortEmpire.Vip
{
    public enum VipVisitState
    {
        Unavailable,
        Offered,
        Deferred,
        Active,
        Completed
    }

    public sealed class VipVisit
    {
        private readonly VipRequest[] _requests;

        private readonly VipRequestTuning _requestTuning;

        private readonly int _successfulWavesRequired;

        private readonly int _baseCoins;

        private readonly int _startingMaterials;

        private readonly int _perfectStayBonusCoins;

        private readonly bool _chefAvailable;

        private int _successfulWaves;

        private bool _paused;

        private bool _walletTransactionInProgress;


        internal ReadOnlySpan<VipRequest> Requests => _requests;
        internal int Materials { get; private set; }
        internal int MaterialRefillCoins { get; }
        internal int BonusCoins { get; }
        internal int EnergyCost => _requestTuning.EnergyCost;
        internal bool ChefAvailable => _chefAvailable;
        internal bool AllRequiredCompleted => Array.TrueForAll(_requests, request =>
            request.IsBonus || request.State == VipRequestState.Completed);
        public float DurationSeconds { get; }
        public float RemainingSeconds { get; private set; }
        public long MinimumCoins { get; }
        public long MaximumCoins { get; }
        public VipVisitState State { get; private set; }
        public bool HasOffer => State is VipVisitState.Offered or VipVisitState.Deferred;
        public VipResult? Result { get; private set; }
        public bool RewardClaimed { get; private set; }


        public VipVisit(int successfulWavesRequired, float durationSeconds, int baseCoins, int startingMaterials = 1,
            int materialRefillCoins = 30, int bonusCoins = 150, bool chefAvailable = true, int perfectStayBonusCoins = 0)
            : this(successfulWavesRequired, durationSeconds, baseCoins, startingMaterials, materialRefillCoins,
                bonusCoins, chefAvailable, perfectStayBonusCoins, new VipRequestTuning())
        {
        }


        internal VipVisit(int successfulWavesRequired, float durationSeconds, int baseCoins, int startingMaterials,
            int materialRefillCoins, int bonusCoins, bool chefAvailable, int perfectStayBonusCoins, VipRequestTuning requestTuning)
        {
            if (successfulWavesRequired < 1)
                throw new ArgumentOutOfRangeException(nameof(successfulWavesRequired));
            if (!float.IsFinite(durationSeconds) || durationSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            if (startingMaterials < 0)
                throw new ArgumentOutOfRangeException(nameof(startingMaterials));
            if (materialRefillCoins < 1)
                throw new ArgumentOutOfRangeException(nameof(materialRefillCoins));

            _successfulWavesRequired = successfulWavesRequired;
            _baseCoins = baseCoins;
            _startingMaterials = startingMaterials;
            _perfectStayBonusCoins = perfectStayBonusCoins;
            _chefAvailable = chefAvailable;
            _requestTuning = requestTuning;
            _requests = requestTuning.CreateRequests();
            Materials = startingMaterials;
            MaterialRefillCoins = materialRefillCoins;
            BonusCoins = bonusCoins;
            DurationSeconds = durationSeconds;
            MinimumCoins = VipResult.Calculate(stackalloc decimal[] { 0m }, baseCoins).Coins;
            MaximumCoins = VipResult.Calculate(stackalloc decimal[] { 100m }, baseCoins, bonusCoins, perfectStayBonusCoins).TotalCoins;
            RefreshMaterialReadiness();
        }


        public void RecordSuccessfulWave()
        {
            bool waitingForGuest = State == VipVisitState.Unavailable || (State == VipVisitState.Completed && RewardClaimed);
            if (!waitingForGuest || _walletTransactionInProgress)
                return;

            if (++_successfulWaves < _successfulWavesRequired)
                return;

            _successfulWaves = 0;
            RemainingSeconds = 0f;
            Result = null;
            RewardClaimed = false;
            Materials = _startingMaterials;
            foreach (VipRequest request in _requests)
                request.Reset();

            RefreshMaterialReadiness();
            State = VipVisitState.Offered;
        }


        public bool TryDefer()
        {
            if (!HasOffer)
                return false;

            State = VipVisitState.Deferred;
            return true;
        }


        public bool TryDecline()
        {
            if (!HasOffer)
                return false;

            State = VipVisitState.Unavailable;
            return true;
        }


        public bool TryAccept(Func<ServiceType, bool> isBuildingAvailable)
        {
            if (_paused || !HasOffer)
                return false;

            foreach (VipRequest request in _requests)
                request.AssessReadiness(isBuildingAvailable(request.Service), _chefAvailable, _requestTuning.QualityCap);

            RemainingSeconds = DurationSeconds;
            State = VipVisitState.Active;
            return true;
        }


        internal void SetPaused(bool paused)
        {
            _paused = paused;
        }


        internal bool TryFix(VipRequest request, CoinWallet coins)
        {
            if (!CanActOn(request) || request.State != VipRequestState.Missing)
                return false;

            if (!TrySpend(coins, MaterialRefillCoins))
                return false;

            Materials++;
            RefreshMaterialReadiness();
            return true;
        }


        internal bool TryStart(VipRequest request)
        {
            if (!CanActOn(request) || request.State != VipRequestState.Ready)
                return false;

            if (request.UsesMaterials)
                Materials--;

            request.Start();
            RefreshMaterialReadiness();
            return true;
        }


        internal void ServeAll()
        {
            foreach (VipRequest request in _requests)
                TryStart(request);
        }


        private void RefreshMaterialReadiness()
        {
            int available = Materials;
            // Reserve stock in board order. Required requests come before the bonus.
            foreach (VipRequest request in _requests)
            {
                if (!request.UsesMaterials || request.State is VipRequestState.InProgress or VipRequestState.Completed)
                    continue;

                request.SetMaterialsReady(available > 0);
                if (available > 0)
                    available--;
            }
        }


        internal bool TryBoost(VipRequest request, CoinWallet energy)
        {
            if (!CanActOn(request) || (!request.CanBoostQuality && !request.CanSpeedUp)
                || !TrySpend(energy, EnergyCost))
                return false;

            if (request.State == VipRequestState.Ready)
                request.BoostQuality(_requestTuning.QualityIncrease);
            else
                request.SpeedUp(_requestTuning.SpeedMultiplier);

            return true;
        }


        private bool CanActOn(VipRequest request)
        {
            return !_paused && !_walletTransactionInProgress && State == VipVisitState.Active && Array.IndexOf(_requests, request) >= 0;
        }


        private bool TrySpend(CoinWallet wallet, int amount)
        {
            _walletTransactionInProgress = true;
            try
            {
                return wallet != null && wallet.TrySpend(amount);
            }
            finally
            {
                _walletTransactionInProgress = false;
            }
        }


        public void AdvanceTime(float simulationDeltaSeconds)
        {
            if (_paused || _walletTransactionInProgress || State != VipVisitState.Active || simulationDeltaSeconds <= 0f)
                return;

            float visitDelta = Math.Min(RemainingSeconds, simulationDeltaSeconds);
            foreach (VipRequest request in _requests)
                request.AdvanceTime(visitDelta);

            RemainingSeconds -= visitDelta;
            if (RemainingSeconds == 0f)
                TryFinish();
        }


        internal VipResult GetResultPreview()
        {
            Span<decimal> requiredQualities = stackalloc decimal[_requests.Length];
            int requiredCount = 0;
            int bonusCoins = 0;
            foreach (VipRequest request in _requests)
            {
                if (!request.IsBonus)
                    requiredQualities[requiredCount++] = request.CompletedQuality;
                else if (request.State == VipRequestState.Completed)
                    bonusCoins = BonusCoins;
            }

            return VipResult.Calculate(requiredQualities[..requiredCount], _baseCoins, bonusCoins, _perfectStayBonusCoins);
        }


        public bool TryFinish()
        {
            if (_paused || _walletTransactionInProgress || State != VipVisitState.Active)
                return false;

            Result = GetResultPreview();
            RemainingSeconds = 0f;
            State = VipVisitState.Completed;
            return true;
        }


        internal bool TryClaimReward(CoinWallet wallet)
        {
            if (RewardClaimed || Result is not VipResult result || wallet == null
                || result.TotalCoins > long.MaxValue - wallet.Balance)
                return false;

            // BalanceChanged listeners can call back into the visit before TryAdd returns.
            RewardClaimed = true;
            _walletTransactionInProgress = true;
            try
            {
                if (result.TotalCoins == 0 || wallet.TryAdd(result.TotalCoins))
                    return true;

                RewardClaimed = false;
                return false;
            }
            finally
            {
                _walletTransactionInProgress = false;
            }
        }
    }
}
