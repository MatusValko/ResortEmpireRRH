using System;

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
        private static readonly ServiceType[] TrialRequests = { ServiceType.Food, ServiceType.Drinks };

        // shortcut: the trial starts with unfinished requests, S7 will supply their completed qualities.
        private readonly decimal[] _requiredQualities = new decimal[TrialRequests.Length];

        private readonly int _successfulWavesRequired;

        private readonly int _baseCoins;

        private int _successfulWaves;

        private bool _paused;


        public static ReadOnlySpan<ServiceType> RequiredServices => TrialRequests;
        public float DurationSeconds { get; }
        public float RemainingSeconds { get; private set; }
        public long MinimumCoins { get; }
        public long MaximumCoins { get; }
        public VipVisitState State { get; private set; }
        public bool HasOffer => State is VipVisitState.Offered or VipVisitState.Deferred;
        public VipResult? Result { get; private set; }


        public VipVisit(int successfulWavesRequired, float durationSeconds, int baseCoins)
        {
            if (successfulWavesRequired < 1)
                throw new ArgumentOutOfRangeException(nameof(successfulWavesRequired));
            if (!float.IsFinite(durationSeconds) || durationSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));

            _successfulWavesRequired = successfulWavesRequired;
            _baseCoins = baseCoins;
            DurationSeconds = durationSeconds;
            MinimumCoins = VipResult.Calculate(stackalloc decimal[] { 0m }, baseCoins).Coins;
            MaximumCoins = VipResult.Calculate(stackalloc decimal[] { 100m }, baseCoins).Coins;
        }


        public void RecordSuccessfulWave()
        {
            if (State != VipVisitState.Unavailable)
                return;

            if (++_successfulWaves < _successfulWavesRequired)
                return;

            _successfulWaves = 0;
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


        public bool TryAccept()
        {
            if (!HasOffer)
                return false;

            RemainingSeconds = DurationSeconds;
            State = VipVisitState.Active;
            return true;
        }


        internal void SetPaused(bool paused)
        {
            _paused = paused;
        }


        public void AdvanceTime(float simulationDeltaSeconds)
        {
            if (_paused || State != VipVisitState.Active || simulationDeltaSeconds <= 0f)
                return;

            RemainingSeconds = Math.Max(0f, RemainingSeconds - simulationDeltaSeconds);
            if (RemainingSeconds == 0f)
                TryFinish();
        }


        public bool TryFinish()
        {
            if (State != VipVisitState.Active)
                return false;

            Result = VipResult.Calculate(_requiredQualities, _baseCoins);
            RemainingSeconds = 0f;
            State = VipVisitState.Completed;
            return true;
        }
    }
}
