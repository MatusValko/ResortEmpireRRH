using System;
using System.Collections.Generic;

using ResortEmpire.Buildings;
using ResortEmpire.Services;
using ResortEmpire.Waves;
using UnityEngine;

namespace ResortEmpire.Requests
{
    internal sealed class BuildingQueue
    {
        [Serializable]
        internal sealed class EntrySnapshot
        {
            public RequestArrival.Snapshot Request;
            public QueuedRequest.Snapshot Queued;
            public int CustomerId;
            public double ReservedAt;
        }


        [Serializable]
        internal sealed class Snapshot
        {
            public EntrySnapshot[] Line;
            public EntrySnapshot[] Overflow;
            public EntrySnapshot[] Reserved;
            public int[] Leaving;
            public int UsingEntrance;
        }


        internal Snapshot Capture(Func<CustomerWalk, int> customerId)
        {
            if (customerId == null)
                throw new ArgumentNullException(nameof(customerId));

            var line = new List<EntrySnapshot>();
            foreach (var entry in _line)
                line.Add(new EntrySnapshot { Request = entry.Request.Capture(), CustomerId = customerId(entry.Customer) });
            var overflow = new List<EntrySnapshot>();
            foreach (var entry in _overflow)
                overflow.Add(new EntrySnapshot { Request = entry.Request.Capture(), CustomerId = customerId(entry.Customer) });
            var reserved = new List<EntrySnapshot>();
            foreach (var entry in _reserved)
                reserved.Add(new EntrySnapshot { Queued = entry.Request.Capture(), CustomerId = customerId(entry.Customer), ReservedAt = entry.ReservedAt });
            var leaving = new List<int>();
            foreach (CustomerWalk customer in _leaving)
                leaving.Add(customerId(customer));

            return new Snapshot
            {
                Line = line.ToArray(), Overflow = overflow.ToArray(), Reserved = reserved.ToArray(),
                Leaving = leaving.ToArray(), UsingEntrance = _usingEntrance == null ? 0 : customerId(_usingEntrance)
            };
        }


        internal void Restore(Snapshot snapshot, Func<int, CustomerWalk> customerById, bool validateOnly = false)
        {
            if (customerById == null || !HasValidEntries(snapshot))
                throw new ArgumentException("Invalid building queue snapshot.", nameof(snapshot));

            var line = new List<(RequestArrival Request, CustomerWalk Customer)>();
            var overflow = new Queue<(RequestArrival Request, CustomerWalk Customer)>();
            var reserved = new Queue<(QueuedRequest Request, CustomerWalk Customer, double ReservedAt)>();
            var leaving = new Queue<CustomerWalk>();
            foreach (EntrySnapshot entry in snapshot.Line)
                line.Add((RequestArrival.Restore(entry.Request), ResolveCustomer(entry.CustomerId, customerById)));
            foreach (EntrySnapshot entry in snapshot.Overflow)
                overflow.Enqueue((RequestArrival.Restore(entry.Request), ResolveCustomer(entry.CustomerId, customerById)));
            foreach (EntrySnapshot entry in snapshot.Reserved)
            {
                if (!double.IsFinite(entry.ReservedAt) || entry.ReservedAt < 0d)
                    throw new ArgumentException("Invalid reservation time.", nameof(snapshot));
                reserved.Enqueue((QueuedRequest.Restore(entry.Queued), ResolveCustomer(entry.CustomerId, customerById), entry.ReservedAt));
            }
            foreach (int id in snapshot.Leaving)
                leaving.Enqueue(ResolveCustomer(id, customerById));
            CustomerWalk entrance = snapshot.UsingEntrance == 0 ? null : ResolveCustomer(snapshot.UsingEntrance, customerById);
            if (validateOnly)
                return;

            Clear();
            _line.AddRange(line);
            foreach (var entry in overflow)
                _overflow.Enqueue(entry);
            foreach (var entry in reserved)
                _reserved.Enqueue(entry);
            foreach (CustomerWalk customer in leaving)
                _leaving.Enqueue(customer);
            _usingEntrance = entrance;
            for (int i = 0; i < _line.Count; i++)
                _line[i].Customer.MoveToQueueSlot(_slots[i]);
            foreach (var entry in _reserved)
                entry.Customer.GoToServicePoint(_servicePoint);
        }


        internal bool CanRestore(Snapshot snapshot, int guestCount, int waveNumber)
        {
            if (!HasValidEntries(snapshot))
                return false;

            bool IsGuest(int id) => id > 0 && id <= guestCount;
            bool IsRequest(RequestArrival.Snapshot request) => request.Id > 0 && request.WaveNumber == waveNumber
                && request.Service == Destination.Service;
            bool IsWaiting(EntrySnapshot entry) => IsGuest(entry.CustomerId) && IsRequest(entry.Request);

            return Array.TrueForAll(snapshot.Line, IsWaiting) && Array.TrueForAll(snapshot.Overflow, IsWaiting)
                && Array.TrueForAll(snapshot.Reserved, entry => IsGuest(entry.CustomerId) && IsRequest(entry.Queued.Request))
                && Array.TrueForAll(snapshot.Leaving, IsGuest)
                && (snapshot.UsingEntrance == 0 || IsGuest(snapshot.UsingEntrance));
        }


        private bool HasValidEntries(Snapshot snapshot)
        {
            return snapshot?.Line != null && snapshot.Line.Length <= _slots.Length && snapshot.Overflow != null
                && snapshot.Reserved != null && snapshot.Leaving != null
                && Array.TrueForAll(snapshot.Line, entry => entry?.Request != null)
                && Array.TrueForAll(snapshot.Overflow, entry => entry?.Request != null)
                && Array.TrueForAll(snapshot.Reserved, entry => entry?.Queued?.Request != null);
        }


        private static CustomerWalk ResolveCustomer(int id, Func<int, CustomerWalk> customerById)
        {
            CustomerWalk customer = id > 0 ? customerById(id) : null;
            return customer != null ? customer : throw new ArgumentException("Unknown customer in building queue snapshot.");
        }


        private readonly Transform[] _slots;

        private readonly Transform _servicePoint;

        private readonly ServiceBuildingBehaviour _building;

        private readonly float _spacingSquared;

        private readonly List<(RequestArrival Request, CustomerWalk Customer)> _line = new();

        private readonly Queue<(RequestArrival Request, CustomerWalk Customer)> _overflow = new();

        private readonly Queue<(QueuedRequest Request, CustomerWalk Customer, double ReservedAt)> _reserved = new();
        private readonly Queue<CustomerWalk> _leaving = new();
        private CustomerWalk _usingEntrance;


        internal ServiceDestination Destination { get; }

        internal bool HasRoom => _line.Count < _slots.Length;


        internal BuildingQueue(ServiceDestination destination, Transform[] slots, Transform servicePoint)
        {
            Destination = destination;
            _slots = slots;
            _servicePoint = servicePoint;
            _building = destination != null ? destination.GetComponent<ServiceBuildingBehaviour>() : null;
            _spacingSquared = slots.Length > 1 ? (slots[1].position - slots[0].position).sqrMagnitude : 0f;
        }


        internal void Add(RequestArrival request, CustomerWalk customer)
        {
            _overflow.Enqueue((request, customer));
            AdmitNext();
        }


        internal int GetWaitingCount()
        {
            int count = 0;
            foreach (var entry in _line)
            {
                if (entry.Customer.WaitingSinceSeconds.HasValue)
                    count++;
            }

            return count;
        }


        internal bool TryGetOldest(out QueuedRequest oldest)
        {
            oldest = default;
            double earliest = double.PositiveInfinity;
            foreach (var entry in _line)
            {
                if (entry.Customer.WaitingSinceSeconds is double waitingSince && waitingSince < earliest)
                {
                    earliest = waitingSince;
                    oldest = new QueuedRequest(entry.Request, waitingSince);
                }
            }

            return earliest < double.PositiveInfinity;
        }


        internal bool TryGetWaitingHead(out Transform guest, out double waitingSince)
        {
            guest = null;
            waitingSince = 0d;
            if (_line.Count == 0 || _line[0].Customer.WaitingSinceSeconds is not double since)
                return false;

            guest = _line[0].Customer.transform;
            waitingSince = since;
            return true;
        }


        internal bool CanEnterLane(CustomerWalk customer)
        {
            for (int i = 0; i < _line.Count; i++)
            {
                if (_line[i].Customer != customer)
                    continue;

                if (i == 0)
                    return true;

                CustomerWalk predecessor = _line[i - 1].Customer;
                return predecessor.IsOnQueueLane
                    && (predecessor.transform.position - customer.transform.position).sqrMagnitude >= _spacingSquared;
            }

            return false;
        }


        internal bool TryGetReadyHead(out QueuedRequest request)
        {
            request = default;
            if (_line.Count == 0)
                return false;

            var head = _line[0];
            if (!head.Customer.IsAtQueueSlot || head.Customer.WaitingSinceSeconds is not double waitingSince)
                return false;

            request = new QueuedRequest(head.Request, waitingSince);
            return true;
        }


        internal void ReserveHead(QueuedRequest request, double reservedAt)
        {
            if (_usingEntrance != null || _leaving.Count != 0)
                return;

            if (!Destination.IsAvailable || !_building.isActiveAndEnabled || !_building.Building.TryReserveService(request))
                return;

            CustomerWalk first = _line[0].Customer;
            _line.RemoveAt(0);
            _reserved.Enqueue((request, first, reservedAt));
            _usingEntrance = first;
            first.GoToServicePoint(_servicePoint);

            for (int i = 0; i < _line.Count; i++)
                _line[i].Customer.MoveToQueueSlot(_slots[i]);

            AdmitNext();
        }


        internal BuildingGuestSeats.Seat ReserveGuestSeat()
        {
            return _building.GuestSeats?.ReserveFreeSeat();
        }


        internal void EnqueueExit(CustomerWalk customer)
        {
            _leaving.Enqueue(customer);
        }


        internal bool TryEnterExit(CustomerWalk customer)
        {
            if (_usingEntrance != null || !_leaving.TryPeek(out CustomerWalk next) || next != customer)
                return false;

            _leaving.Dequeue();
            _usingEntrance = customer;

            return true;
        }


        internal void ReleaseEntrance(CustomerWalk customer)
        {
            if (_usingEntrance == customer)
                _usingEntrance = null;
        }


        internal bool TryStartArrivedGuest(out QueuedRequest request, out double reservedAt)
        {
            request = default;
            reservedAt = 0d;
            if (!_reserved.TryPeek(out var arrival) || !arrival.Customer.IsAtBuilding
                || !Destination.IsAvailable || !_building.isActiveAndEnabled
                || !_building.Building.TryStartReservedService(arrival.Request.Request.Id))
                return false;

            _reserved.Dequeue();
            request = arrival.Request;
            reservedAt = arrival.ReservedAt;
            return true;
        }


        internal void Clear()
        {
            _line.Clear();
            _overflow.Clear();
            _reserved.Clear();
            _leaving.Clear();
            _usingEntrance = null;
        }


        private void AdmitNext()
        {
            if (_line.Count == _slots.Length || !_overflow.TryDequeue(out var entry))
                return;

            entry.Customer.MoveToQueueSlot(_slots[_line.Count]);
            _line.Add(entry);
        }
    }
}
