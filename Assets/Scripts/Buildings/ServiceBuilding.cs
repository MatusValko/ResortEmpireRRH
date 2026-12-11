using System;
using System.Collections.Generic;

using ResortEmpire.Economy;
using ResortEmpire.Requests;
using ResortEmpire.Services;
using UnityEngine;

namespace ResortEmpire.Buildings
{
    public sealed class ServiceBuilding
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public int Level;
            public bool WorkerAssigned;
            public float EnergyMultiplier;
            public bool Unlocked;
            public bool Paused;
            public ServiceSlot.Snapshot[] Slots;
        }


        internal Snapshot Capture()
        {
            ServiceSlot.Snapshot[] slots = new ServiceSlot.Snapshot[_slots.Length];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = _slots[i].Capture();

            return new Snapshot
            {
                Level = _level, WorkerAssigned = _workerAssigned, EnergyMultiplier = _energyMultiplier,
                Unlocked = _unlocked, Paused = _paused, Slots = slots
            };
        }


        internal void Restore(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.Level < 1 || snapshot.Level > _definition.MaxLevel
                || !float.IsFinite(snapshot.EnergyMultiplier) || snapshot.EnergyMultiplier < 1f
                || snapshot.Slots == null || snapshot.Slots.Length != _slots.Length)
                throw new ArgumentException("Invalid building snapshot.", nameof(snapshot));

            int seatCount = _definition.GetSeatsForLevel(snapshot.Level);
            ServiceSlot[] restored = new ServiceSlot[_slots.Length];
            int reserved = 0;
            int inService = 0;
            for (int i = 0; i < restored.Length; i++)
            {
                restored[i] = new ServiceSlot();
                restored[i].Restore(snapshot.Slots[i]);
                if (!restored[i].IsFree && (i >= seatCount || restored[i].Request.Request.Service != ServedService))
                    throw new ArgumentException("Invalid building slot.", nameof(snapshot));
                if (restored[i].IsReserved)
                    reserved++;
                else if (!restored[i].IsFree)
                    inService++;
            }

            _level = snapshot.Level;
            _workerAssigned = snapshot.WorkerAssigned;
            _energyMultiplier = snapshot.EnergyMultiplier;
            _unlocked = snapshot.Unlocked;
            _paused = snapshot.Paused;
            Array.Copy(restored, _slots, restored.Length);
            ReservedCount = reserved;
            InServiceCount = inService;
        }


        private readonly BuildingDefinition _definition;

        private readonly ServiceSlot[] _slots;

        private int _level = 1;

        private bool _workerAssigned;

        private float _energyMultiplier = 1f;

        private bool _unlocked;

        private bool _paused;


        public event Action<ServiceBuilding> StateChanged;

        public event Action<ServiceBuilding, QueuedRequest> ServiceStarted;

        public event Action<ServiceBuilding, QueuedRequest> ServiceCompleted;

        public event Action<ServiceBuilding> Upgraded;


        public ServiceBuilding(BuildingDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));

            if (!definition.TryValidate(out string error))
                throw new ArgumentException(error, nameof(definition));

            _definition = definition;
            _unlocked = definition.IsUnlockedFromStart;

            // Seats never decrease between levels (checked by TryValidate), so the last level
            // has the most seats. Slots above TotalSeats stay unused until an upgrade.
            _slots = new ServiceSlot[definition.GetSeatsForLevel(definition.MaxLevel)];

            for (int i = 0; i < _slots.Length; i++)
                _slots[i] = new ServiceSlot();
        }


        public string Name => _definition.Name;

        public ServiceType ServedService => _definition.ServedService;

        public bool IsUnlocked => _unlocked;

        public bool IsPaused => _paused;

        public int CurrentLevel => _level;

        public int MaxLevel => _definition.MaxLevel;

        public bool IsMaxLevel => _level >= _definition.MaxLevel;

        // Zero when the building is at its last level
        public int NextUpgradeCost => IsMaxLevel ? 0 : _definition.GetUpgradeCost(_level + 1);

        public int NextLevelSeats => IsMaxLevel ? TotalSeats : _definition.GetSeatsForLevel(_level + 1);

        public bool HasWorker => _workerAssigned;

        public float EnergyMultiplier => _energyMultiplier;

        // Total seats at the current level
        public int TotalSeats => _definition.GetSeatsForLevel(_level);

        // Requests being served right now, that is seats in use
        public int InServiceCount { get; private set; }

        public int ReservedCount { get; private set; }

        // Seats available for the next request. Zero means the request keeps waiting
        public int FreeSeats => TotalSeats - InServiceCount - ReservedCount;

        public float Utilization => _workerAssigned
            ? _definition.StaffedUtilizationFactor
            : _definition.UnstaffedUtilizationFactor;

        // Average throughput in requests per second. For forecasts, not for the simulation itself
        public float FillRate => TotalSeats * Utilization * _energyMultiplier / _definition.ServiceTimeSeconds;


        public bool TryStartService(QueuedRequest request)
        {
            ServiceSlot slot = FindFreeSlot(request);
            if (slot == null)
                return false;

            slot.Occupy(request);
            PublishServiceStarted(request);

            return true;
        }


        internal bool TryReserveService(QueuedRequest request)
        {
            ServiceSlot slot = FindFreeSlot(request);
            if (slot == null)
                return false;

            slot.Reserve(request);
            ReservedCount++;
            StateChanged?.Invoke(this);

            return true;
        }


        internal bool TryStartReservedService(long requestId)
        {
            if (_paused || !_unlocked)
                return false;

            for (int i = 0; i < TotalSeats; i++)
            {
                ServiceSlot slot = _slots[i];
                if (!slot.IsReserved || slot.Request.Request.Id != requestId)
                    continue;

                slot.StartReserved();
                ReservedCount--;
                PublishServiceStarted(slot.Request);

                return true;
            }

            return false;
        }


        public void AdvanceTime(float deltaTime)
        {
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime), deltaTime, "Delta time must be finite and not negative.");

            if (_paused || !_unlocked || InServiceCount == 0 || deltaTime == 0f)
                return;

            float progressPerSecond = Utilization * _energyMultiplier / _definition.ServiceTimeSeconds;
            List<QueuedRequest> completed = null;

            for (int i = 0; i < TotalSeats; i++)
            {
                if (_slots[i].IsFree || _slots[i].IsReserved)
                    continue;

                _slots[i].Advance(progressPerSecond * deltaTime);

                if (!_slots[i].IsFinished)
                    continue;

                completed ??= new List<QueuedRequest>();
                completed.Add(_slots[i].Release());
                InServiceCount--;
            }

            if (completed == null)
                return;

            // Events fire after the loop: a handler may seat the next request right away,
            // and that request must not get progress from this same frame.
            foreach (QueuedRequest request in completed)
                ServiceCompleted?.Invoke(this, request);

            StateChanged?.Invoke(this);
        }


        private ServiceSlot FindFreeSlot(QueuedRequest request)
        {
            if (request.Request.Service != ServedService)
                throw new ArgumentException($"{Name} does not serve {request.Request.Service}.", nameof(request));

            if (!_unlocked || _paused || FreeSeats == 0)
                return null;

            for (int i = 0; i < TotalSeats; i++)
            {
                if (_slots[i].IsFree)
                    return _slots[i];
            }

            return null;
        }


        private void PublishServiceStarted(QueuedRequest request)
        {
            InServiceCount++;
            ServiceStarted?.Invoke(this, request);
            StateChanged?.Invoke(this);
        }


        public void SetPaused(bool paused)
        {
            if (_paused == paused)
                return;

            _paused = paused;

            StateChanged?.Invoke(this);
        }


        public void SetWorkerAssigned(bool assigned)
        {
            if (_workerAssigned == assigned)
                return;

            _workerAssigned = assigned;

            StateChanged?.Invoke(this);
        }


        // 1 is the normal rate; higher values are an energy boost. Use 1 to remove the boost.
        public void SetEnergyMultiplier(float multiplier)
        {
            SetEnergyMultiplier(multiplier, notify: true);
        }


        internal void SetEnergyMultiplier(float multiplier, bool notify)
        {
            if (float.IsNaN(multiplier) || float.IsInfinity(multiplier) || multiplier < 1f)
                throw new ArgumentOutOfRangeException(nameof(multiplier), multiplier, "Multiplier must be finite and not lower than 1 (the normal working rate).");

            if (Mathf.Approximately(_energyMultiplier, multiplier))
                return;

            _energyMultiplier = multiplier;
            if (notify)
                StateChanged?.Invoke(this);
        }


        internal void PublishStateChanged()
        {
            StateChanged?.Invoke(this);
        }


        public void Unlock()
        {
            if (_unlocked)
                return;

            _unlocked = true;

            StateChanged?.Invoke(this);
        }


        public bool CanAffordUpgrade(CoinWallet wallet)
        {
            return !IsMaxLevel && wallet != null && wallet.CanAfford(NextUpgradeCost);
        }

        public bool TryUpgrade(CoinWallet wallet)
        {
            return TryUpgrade(wallet, null);
        }


        internal bool TryUpgrade(CoinWallet wallet, Func<bool> persist)
        {
            if (!CanAffordUpgrade(wallet))
                return false;

            int cost = NextUpgradeCost;
            long previousBalance = wallet.Balance;
            if (cost > 0 && !wallet.TrySpend(cost, notify: false))
                return false;

            _level++;
            bool committed = false;
            try
            {
                committed = persist == null || persist();
            }
            finally
            {
                if (!committed)
                {
                    _level--;
                    wallet.RestoreBalance(previousBalance);
                }
            }
            if (!committed)
                return false;

            if (cost > 0)
                wallet.PublishBalance();
            Upgraded?.Invoke(this);
            StateChanged?.Invoke(this);

            return true;
        }
    }
}
