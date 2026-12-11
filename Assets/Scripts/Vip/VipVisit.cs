using System;
using System.Collections.Generic;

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
        private VipRequest[] _requests;

        private readonly VipRequestTuning _requestTuning;

        private readonly VipCatalog _catalog;

        private readonly VipServiceRegistry _registry;

        private readonly VipStaffPrices _staffPrices;

        private readonly HashSet<VipStaffRole> _staff = new();

        private readonly int _successfulWavesRequired;

        private readonly int _wavesBetweenVisits;

        private int _baseCoins;

        private readonly int _startingMaterials;

        private int _perfectStayBonusCoins;

        private VipDefinition _guest;

        private int _nextGuestIndex;

        private int _successfulWaves;

        private bool _paused;

        private bool _walletTransactionInProgress;


        internal ReadOnlySpan<VipRequest> Requests => _requests;
        internal long Materials { get; private set; }
        internal int MaterialRefillCoins { get; }
        internal int BonusCoins { get; private set; }
        internal int EnergyCost => _requestTuning.EnergyCost;
        internal bool HasCatalog => _catalog != null;
        internal string GuestName => _guest != null ? _guest.DisplayName : "Travel Blogger";
        internal string Difficulty => _guest != null ? _guest.DifficultyLabel : "Nízka náročnosť";
        internal int ReputationReward => _guest != null ? _guest.Rewards.ReputationGain : 0;
        internal bool AllRequiredCompleted => Array.TrueForAll(_requests, request =>
            request.IsBonus || request.State == VipRequestState.Completed);
        public float DurationSeconds { get; private set; }
        public float RemainingSeconds { get; private set; }
        public long MinimumCoins { get; private set; }
        public long MaximumCoins { get; private set; }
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
            if (chefAvailable)
                _staff.Add(VipStaffRole.Chef);

            _requestTuning = requestTuning;
            _staffPrices = new VipStaffPrices();
            _requests = requestTuning.CreateRequests();
            _wavesBetweenVisits = successfulWavesRequired;
            Materials = startingMaterials;
            MaterialRefillCoins = materialRefillCoins;
            BonusCoins = bonusCoins;
            DurationSeconds = durationSeconds;
            UpdateRewardRange();
            RefreshMaterialReadiness();
        }


        internal VipVisit(int firstWaves, int wavesBetweenVisits, int startingMaterials, int materialRefillCoins,
            VipRequestTuning tuning, VipCatalog catalog, VipServiceRegistry registry, VipStaffPrices staffPrices)
        {
            _successfulWavesRequired = firstWaves;
            _wavesBetweenVisits = wavesBetweenVisits;
            _catalog = catalog;
            _registry = registry;
            _staffPrices = staffPrices;
            _requestTuning = tuning;
            Materials = startingMaterials;
            MaterialRefillCoins = materialRefillCoins;
            _requests = Array.Empty<VipRequest>();
        }


        public void RecordSuccessfulWave(long reputation = 0)
        {
            bool waitingForGuest = State == VipVisitState.Unavailable || (State == VipVisitState.Completed && RewardClaimed);
            if (!waitingForGuest || _walletTransactionInProgress)
                return;

            int requiredWaves = _guest != null ? _wavesBetweenVisits : _successfulWavesRequired;
            if (_successfulWaves < requiredWaves)
                _successfulWaves++;
            if (_successfulWaves < requiredWaves)
                return;

            if (_catalog != null)
            {
                VipDefinition guest = _catalog.SelectGuest(reputation, ref _nextGuestIndex);
                if (guest == null)
                    return;

                _guest = guest;
                _requests = guest.CreateRequests(_registry);
                DurationSeconds = guest.DurationSeconds;
                _baseCoins = guest.Coins;
                BonusCoins = Array.Exists(_requests, request => request.IsBonus) ? guest.OptionalCoins : 0;
                _perfectStayBonusCoins = guest.PerfectCoins;
                UpdateRewardRange();
            }
            else
            {
                Materials = _startingMaterials;
                foreach (VipRequest request in _requests)
                    request.Reset();
            }

            _successfulWaves = 0;
            RemainingSeconds = 0f;
            Result = null;
            RewardClaimed = false;
            RefreshMaterialReadiness();
            State = VipVisitState.Offered;
        }


        private void UpdateRewardRange()
        {
            MinimumCoins = VipResult.Calculate(stackalloc decimal[] { 0m }, _baseCoins).Coins;
            MaximumCoins = VipResult.Calculate(stackalloc decimal[] { 100m }, _baseCoins, BonusCoins, _perfectStayBonusCoins).TotalCoins;
        }


        internal int? NextReputationThreshold(long reputation) => _catalog?.NextReputationThreshold(reputation);


        internal bool HasStaff(VipStaffRole role) => role == VipStaffRole.None || _staff.Contains(role);


        internal int HirePrice(VipStaffRole role) => _staffPrices.GetCost(role);


        internal bool TryHire(VipStaffRole role, CoinWallet coins)
        {
            int price = HirePrice(role);
            if (_paused || _walletTransactionInProgress || State == VipVisitState.Active || HasStaff(role)
                || price <= 0 || !TrySpend(coins, price))
                return false;

            return _staff.Add(role);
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
                request.AssessReadiness(isBuildingAvailable(request.Service), HasStaff(request.StaffRole), _requestTuning.QualityCap);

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

            return TryBuyMaterial(coins);
        }


        internal bool TryBuyMaterial(CoinWallet coins)
        {
            if (_paused || _walletTransactionInProgress || Materials == long.MaxValue || !TrySpend(coins, MaterialRefillCoins))
                return false;

            AddMaterials(1);
            return true;
        }


        internal void AddMaterials(int amount)
        {
            Materials += amount;
            RefreshMaterialReadiness();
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
            long available = Materials;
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

            VipAdditionalRewards extra = _guest != null ? _guest.Rewards : default;
            return VipResult.Calculate(requiredQualities[..requiredCount], _baseCoins, bonusCoins, _perfectStayBonusCoins, extra);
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
            return TryGrantReward(result => wallet != null && (result.TotalCoins == 0 || wallet.TryAdd(result.TotalCoins)));
        }


        internal bool TryGrantReward(Func<VipResult, bool> grant)
        {
            if (_walletTransactionInProgress || RewardClaimed || Result is not VipResult result)
                return false;

            // BalanceChanged listeners can call back into the visit before TryAdd returns.
            RewardClaimed = true;
            _walletTransactionInProgress = true;
            try
            {
                if (grant(result))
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
