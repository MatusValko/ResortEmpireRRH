using System;

using ResortEmpire.Services;

namespace ResortEmpire.Vip
{
    internal enum VipRequestState
    {
        Missing,
        Ready,
        InProgress,
        Completed
    }

    internal sealed class VipRequest
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public string Name;
            public ServiceType Service;
            public VipRequestState State;
            public int Quality;
            public float RemainingSeconds;
            public bool MissingBuilding;
            public bool MissingStaff;
            public bool SpeedBoostUsed;
            public bool QualityBoostUsed;
        }


        private readonly float _durationSeconds;

        private bool _speedBoostUsed;

        private bool _qualityBoostUsed;


        public string Name { get; }
        public ServiceType Service { get; }
        public bool IsBonus { get; }
        public bool UsesMaterials { get; }
        public VipStaffRole StaffRole { get; }
        public bool IsMissingBuilding { get; private set; }
        public bool IsMissingStaff { get; private set; }
        public int QualityCap { get; private set; } = 100;
        public int CompletedQuality => State == VipRequestState.Completed ? QualityCap : 0;
        public float RemainingSeconds { get; private set; }
        public VipRequestState State { get; private set; } = VipRequestState.Ready;
        public bool CanBoostQuality => State == VipRequestState.Ready && QualityCap < 99 && !_qualityBoostUsed;
        public bool CanSpeedUp => State == VipRequestState.InProgress && !_speedBoostUsed;


        internal Snapshot Capture() => new()
        {
            Name = Name,
            Service = Service,
            State = State,
            Quality = QualityCap,
            RemainingSeconds = RemainingSeconds,
            MissingBuilding = IsMissingBuilding,
            MissingStaff = IsMissingStaff,
            SpeedBoostUsed = _speedBoostUsed,
            QualityBoostUsed = _qualityBoostUsed
        };


        internal bool CanRestore(Snapshot snapshot)
        {
            return snapshot != null && snapshot.Name == Name && snapshot.Service == Service
                && Enum.IsDefined(typeof(VipRequestState), snapshot.State) && snapshot.Quality is >= 0 and <= 100
                && float.IsFinite(snapshot.RemainingSeconds) && snapshot.RemainingSeconds >= 0f;
        }


        internal void Restore(Snapshot snapshot)
        {
            State = snapshot.State;
            QualityCap = snapshot.Quality;
            RemainingSeconds = snapshot.RemainingSeconds;
            IsMissingBuilding = snapshot.MissingBuilding;
            IsMissingStaff = snapshot.MissingStaff;
            _speedBoostUsed = snapshot.SpeedBoostUsed;
            _qualityBoostUsed = snapshot.QualityBoostUsed;
        }


        public VipRequest(string name, ServiceType service, float durationSeconds, bool usesMaterials = false,
            VipStaffRole staffRole = VipStaffRole.None, bool isBonus = false)
        {
            Name = name;
            Service = service;
            _durationSeconds = durationSeconds;
            UsesMaterials = usesMaterials;
            StaffRole = staffRole;
            IsBonus = isBonus;
        }


        internal void AssessReadiness(bool buildingAvailable, bool staffAvailable, int missingReadinessCap)
        {
            IsMissingBuilding = !buildingAvailable;
            IsMissingStaff = StaffRole != VipStaffRole.None && !staffAvailable;
            QualityCap = IsMissingBuilding || IsMissingStaff ? missingReadinessCap : 100;
        }


        internal void Reset()
        {
            _speedBoostUsed = false;
            _qualityBoostUsed = false;
            IsMissingBuilding = false;
            IsMissingStaff = false;
            QualityCap = 100;
            RemainingSeconds = 0f;
            State = VipRequestState.Ready;
        }


        internal void SetMaterialsReady(bool ready)
        {
            State = ready ? VipRequestState.Ready : VipRequestState.Missing;
        }


        internal void Start()
        {
            RemainingSeconds = _durationSeconds;
            State = VipRequestState.InProgress;
        }


        internal void BoostQuality(int increase)
        {
            _qualityBoostUsed = true;
            QualityCap = Math.Min(99, QualityCap + increase);
        }


        internal void SpeedUp(float remainingTimeMultiplier)
        {
            _speedBoostUsed = true;
            RemainingSeconds *= remainingTimeMultiplier;
        }


        internal void AdvanceTime(float deltaSeconds)
        {
            if (State != VipRequestState.InProgress)
                return;

            RemainingSeconds = Math.Max(0f, RemainingSeconds - deltaSeconds);
            if (RemainingSeconds == 0f)
                State = VipRequestState.Completed;
        }
    }
}
