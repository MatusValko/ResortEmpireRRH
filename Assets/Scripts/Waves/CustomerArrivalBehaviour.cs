using System;
using System.Collections;
using System.Collections.Generic;

using ResortEmpire.Buildings;
using ResortEmpire.Requests;
using ResortEmpire.Services;
using UnityEngine;

namespace ResortEmpire.Waves
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-90)]
    public sealed class CustomerArrivalBehaviour : MonoBehaviour
    {
        internal enum VoyagePhase { SailingIn, Docked, SailingOut, Done }


        [Serializable]
        internal sealed class GuestSnapshot
        {
            public CustomerWalk.Snapshot Walk;
            public int Service = -1;
            public bool IsServedByRoute;
            public int BoardingSpot = -1;
            public bool IsBoarding;
        }


        [Serializable]
        internal sealed class BoardingEntry
        {
            public int Guest;
            public int Spot;
            public double ReadyAt;
        }


        [Serializable]
        internal sealed class BeachEntry
        {
            public int Guest;
            public Vector3 Entrance;
        }


        [Serializable]
        internal sealed class Snapshot
        {
            public bool HasVoyage;
            public VoyagePhase Phase;
            public GuestSnapshot[] Guests;
            public int[] ReadyGuests;
            public RequestArrival.Snapshot[] WaitingRequests;
            public ShoreWaitingArea.SpotSnapshot[] ShoreSpots;
            public BeachEntry[] BeachQueue;
            public BoardingEntry[] ReadyToBoard;
            public BoardingEntry[] PendingBoarding;
            public Vector3[] BoardingAisles;
            public Vector3[] BoardingSpots;
            public int Ashore;
            public int Assigned;
            public int Returning;
            public int Staged;
            public int DirectBoarding;
            public int BoardingCapacity;
            public int Boarded;
            public bool BoardingGroup;
            public bool GroupInitialized;
            public int GroupStayOnBeach;
            public int GroupApproachingRamp;
            public int GroupDirectCount;
            public int PreviousDirectGuest;
            public double NextBoarding;
            public double NextDirectStart;
            public double NextUnload;
            public Vector3 ShipPosition;
            public Quaternion ShipRotation;
            public bool ShipVisible;
            public int SailStep;
            public bool Sailing;
            public float SailElapsed;
            public Vector3 SailOrigin;
            public Quaternion SailRotation;
        }


        [Serializable]
        private sealed class Route
        {
            [SerializeField] private ServiceDestination Destination;
            [SerializeField] private Transform[] Waypoints;
            [SerializeField] private Transform QueueLine;
            [SerializeField] private Transform ServicePoint;

            private readonly List<CustomerWalk> _customers = new();
            private BuildingQueue _queue;
            private Vector3[] _approach;
            private Vector3[] _serviceApproach;
            private Vector3[] _queueBypass;
            private Vector3[] _returnPath;
            private Vector3? _beachEntrance;

            public ServiceType Service => Destination.Service;
            public bool CanAdmit => _queue.HasRoom;
            public IReadOnlyList<CustomerWalk> Customers => _customers;
            public BuildingGuestSeats Seats => Destination.GetComponent<ServiceBuildingBehaviour>().GuestSeats;
            public bool IsConfigured => Destination != null && Waypoints is { Length: > 0 }
                && Array.TrueForAll(Waypoints, point => point != null)
                && QueueLine != null && QueueLine.childCount > 0 && ServicePoint != null
                && Destination.GetComponent<ServiceBuildingBehaviour>()?.Building != null;

            public void RegisterQueue(RequestQueues queues)
            {
                Transform[] slots = new Transform[QueueLine.childCount];
                for (int i = 0; i < slots.Length; i++)
                    slots[i] = QueueLine.GetChild(i);

                _queue = queues.RegisterBuilding(Destination, slots, ServicePoint);
                _serviceApproach = GetServiceApproach();
                _queueBypass = GetQueueBypass();
                _returnPath = new Vector3[Waypoints.Length - 1];
                for (int i = 0; i < _returnPath.Length; i++)
                    _returnPath[i] = Waypoints[^(i + 2)].position;
            }

            public void FollowFootpath(Transform footpath, Vector3 shoreAccess, Vector3 shoreExit,
                Vector3 plaza, Vector3 boardingPathAccess)
            {
                Vector3 a = PathEnd(footpath, -0.5f);
                Vector3 b = PathEnd(footpath, 0.5f);
                Vector3 laneEntry = (a - plaza).sqrMagnitude < (b - plaza).sqrMagnitude ? a : b;
                Vector3 laneEnd = ProjectOntoPath(footpath, QueueLine.GetChild(QueueLine.childCount - 1).position);

                _approach = OffsetPath(new[] { shoreAccess, shoreExit, plaza, laneEntry, laneEnd }, LaneOffset);
                Vector3[] exit = OffsetPath(new[] { boardingPathAccess, shoreExit, plaza, laneEntry, laneEnd }, -LaneOffset);
                Vector3 exitQueueEdge = Vector3.MoveTowards(exit[4], exit[3], QueueBypassOffset);

                _queueBypass = new[] { _queueBypass[0], _queueBypass[1], exitQueueEdge };
                _returnPath = new[] { exit[3], exit[2], exit[1] };
                _beachEntrance = exit[0];
            }


            private Vector3[] GetQueueBypass()
            {
                Vector3 head = QueueLine.GetChild(0).position;
                Vector3 tail = QueueLine.GetChild(QueueLine.childCount - 1).position;
                Vector3 outward = head == tail ? head - Waypoints[^1].position : tail - head;
                Vector3 side = RightOf(outward) * QueueBypassOffset;

                return new[] { head + side, tail + side };
            }


            public void Return(CustomerWalk customer, Func<CustomerWalk, Vector3?, IEnumerator> waitForBoardingSpot)
            {
                customer.BeginReturn(_queueBypass, _returnPath, _beachEntrance, waitForBoardingSpot);
            }


            public void ResumeReturn(CustomerWalk customer, Func<CustomerWalk, Vector3?, IEnumerator> waitForBoardingSpot)
            {
                customer.ResumeReturn(_queueBypass, _returnPath, _beachEntrance, waitForBoardingSpot);
            }


            public void RestoreGuest(CustomerWalk customer, CustomerWalk.Snapshot snapshot,
                IWaveContext wave, ShoreWaitingArea shore)
            {
                _customers.Add(customer);
                customer.SendToBuilding(snapshot.RequestId, Waypoints, _queue, _approach, _serviceApproach);
                customer.Restore(snapshot, wave, shore, Seats?.FindSeat(snapshot.Seat), ServicePoint);
            }


            private Vector3[] GetServiceApproach()
            {
                Transform stair = Destination.transform.Find("boongalo_RRH/Cube.058");
                if (Service == ServiceType.OceanView && stair != null)
                {
                    // Centre of the imported staircase, measured in the stair mesh's local coordinates.
                    return new[]
                    {
                        stair.TransformPoint(0f, -0.45f, 3.50f),
                        stair.TransformPoint(0f, -0.322f, 2.95f),
                        stair.TransformPoint(0f, -0.138f, 2.67f),
                        stair.TransformPoint(0f, 0.083f, 2.28f),
                        stair.TransformPoint(0f, 0.083f, 1.90f),
                        stair.TransformPoint(0f, 0.083f, 0.35f),
                        stair.TransformPoint(0f, 0.083f, -0.55f)
                    };
                }

                Vector3 head = QueueLine.GetChild(0).position;
                Vector3 entrance = Waypoints[^1].position;
                Vector3 service = ServicePoint.position;
                Vector3 forward = entrance - head;
                return Vector3.Dot(service - entrance, forward) < 0f
                    ? new[] { service }
                    : new[] { entrance, service };
            }

            public void Assign(CustomerWalk customer, RequestArrival request)
            {
                _customers.Add(customer);
                customer.SendToBuilding(request.Id, Waypoints, _queue, _approach, _serviceApproach);
                _queue.Add(request, customer);
            }

            public void Clear()
            {
                _customers.Clear();
                _queue.Clear();
            }
        }


        [SerializeField] private WaveControllerBehaviour Waves;

        [SerializeField] private RequestArrivalsBehaviour Requests;

        [SerializeField] private Transform Ship;

        [SerializeField] private Transform ShipExit;

        [SerializeField, Tooltip("Optional. Starting position and rotation of the ship before it sails in.")]
        private Transform ShipSpawn;

        [SerializeField, Tooltip("Optional. A waypoint in open water between the spawn and the dock.")]
        private Transform ShipApproach;

        [SerializeField, Tooltip("Optional. The ship's position and rotation while unloading.")]
        private Transform Dock;

        [SerializeField, Tooltip("Optional. Final position and rotation of the ship when departing. The wave ends here.")]
        private Transform BoatExit;

        [SerializeField] private Transform Shore;

        [SerializeField, Tooltip("Centre and orientation of the passengers' waiting area.")]
        private Transform StagingArea;

        [SerializeField, Tooltip("Width and depth of the waiting area in metres.")]
        private Vector2 WaitingAreaSize = new(3.4f, 3f);

        [SerializeField, Min(0)] private int MaxWaitingGuests = 8;

        [SerializeField] private CustomerWalk CustomerPrefab;

        [SerializeField] private Route[] Routes = Array.Empty<Route>();

        [SerializeField, Min(0.1f)] private float ShipSpeed = 4f;

        [SerializeField, Min(0.01f)] private float UnloadingInterval = 0.16f;


        private const float LaneOffset = 0.20f;
        private const float QueueBypassOffset = 0.46f;
        private const int MaxBoardingGuests = 4;
        private const float BoardingWaitSeconds = 2.5f;
        private const float BoardingInterval = 0.32f;
        private const float BeachQueueSpacing = 0.40f;

        private static readonly Vector3 BoardingAccessOffset = new(-0.695f, 0f, -0.392f);
        private static readonly Vector3 BoardingAisleOffset = new(-1.875f, 0f, -0.672f);

        // Offset the far spots between the nearer ones to keep their access paths clear.
        private static readonly Vector2[] BoardingSpotOffsets =
        {
            new(-0.20f, 0.73f), new(-1.26f, 0.64f), new(-2.28f, 0.84f),
            new(-0.72f, 1.64f), new(-1.78f, 1.48f), new(-2.78f, 1.59f)
        };

        private static readonly Vector3 StartPosition = new(11.52f, -1.6f, 14.68f);
        private static readonly Vector3 DockPosition = new(5.36f, -1.6f, -6.26f);
        private static readonly Vector3 ExitPosition = new(-6.5f, -1.6f, -14.22f);
        private static readonly Quaternion StartRotation = Quaternion.Euler(0f, -85f, 0f);
        private static readonly Quaternion DockRotation = Quaternion.Euler(0f, -34f, 0f);

        private readonly Dictionary<ServiceType, Route> _routes = new();
        private readonly Queue<CustomerWalk> _readyCustomers = new();
        private readonly Queue<RequestArrival> _waitingRequests = new();
        private readonly Dictionary<long, CustomerWalk> _servingGuests = new();
        private readonly LinkedList<(CustomerWalk Guest, Vector3 Entrance)> _beachQueue = new();
        private readonly Queue<(CustomerWalk Guest, int Spot, double ReadyAt)> _boardingGuests = new();
        private readonly (Vector3 Aisle, Vector3 Position)[] _boardingSpots = new (Vector3, Vector3)[BoardingSpotOffsets.Length];
        private readonly bool[] _occupiedBoardingSpots = new bool[BoardingSpotOffsets.Length];
        private WaveController _wave;
        private RequestArrivals _arrivals;
        private Transform _customers;
        private int _spawned;
        private int _ashore;
        private int _assigned;
        private Transform _shorePath;
        private ShoreWaitingArea _waitingArea;
        private Vector3[] _boardingPath;
        private int _returningGuests;
        private int _stagedGuests;
        private int _directBoardingGuests;
        private int _boardingCapacity;
        private bool _boardingGroup;
        private int _boarded;

        private readonly Dictionary<CustomerWalk, Route> _customerRoutes = new();
        private readonly Dictionary<CustomerWalk, int> _stagingGuests = new();
        private readonly Dictionary<CustomerWalk, int> _boardingInFlight = new();
        private readonly Queue<(CustomerWalk Guest, int Spot)> _pendingBoarding = new();
        private VoyagePhase _voyagePhase;
        private bool _groupInitialized;
        private int _groupStayOnBeach;
        private int _groupApproachingRamp;
        private int _groupDirectCount;
        private CustomerWalk _previousDirectGuest;
        private double _nextBoarding;
        private double _nextDirectStart;
        private double _nextUnload;
        private int _sailStep;
        private bool _sailing;
        private float _sailElapsed;
        private Vector3 _sailOrigin;
        private Quaternion _sailRotation;


        internal static int GuestId(CustomerWalk guest) => guest != null ? guest.transform.GetSiblingIndex() + 1 : 0;


        internal CustomerWalk FindGuest(int id)
        {
            return _customers != null && id > 0 && id <= _customers.childCount
                ? _customers.GetChild(id - 1).GetComponent<CustomerWalk>() : null;
        }


        internal Snapshot Capture()
        {
            Snapshot snapshot = new()
            {
                HasVoyage = _customers != null,
                Phase = _voyagePhase,
                Guests = new GuestSnapshot[_spawned],
                ReadyGuests = Array.ConvertAll(_readyCustomers.ToArray(), GuestId),
                WaitingRequests = Array.ConvertAll(_waitingRequests.ToArray(), request => request.Capture()),
                ShoreSpots = _waitingArea.Capture(),
                BeachQueue = new BeachEntry[_beachQueue.Count],
                ReadyToBoard = Array.ConvertAll(_boardingGuests.ToArray(), entry => new BoardingEntry
                    { Guest = GuestId(entry.Guest), Spot = entry.Spot, ReadyAt = entry.ReadyAt }),
                PendingBoarding = Array.ConvertAll(_pendingBoarding.ToArray(), entry => new BoardingEntry
                    { Guest = GuestId(entry.Guest), Spot = entry.Spot }),
                BoardingAisles = Array.ConvertAll(_boardingSpots, spot => spot.Aisle),
                BoardingSpots = Array.ConvertAll(_boardingSpots, spot => spot.Position),
                Ashore = _ashore,
                Assigned = _assigned,
                Returning = _returningGuests,
                Staged = _stagedGuests,
                DirectBoarding = _directBoardingGuests,
                BoardingCapacity = _boardingCapacity,
                Boarded = _boarded,
                BoardingGroup = _boardingGroup,
                GroupInitialized = _groupInitialized,
                GroupStayOnBeach = _groupStayOnBeach,
                GroupApproachingRamp = _groupApproachingRamp,
                GroupDirectCount = _groupDirectCount,
                PreviousDirectGuest = GuestId(_previousDirectGuest),
                NextBoarding = _nextBoarding,
                NextDirectStart = _nextDirectStart,
                NextUnload = _nextUnload,
                ShipPosition = Ship.position,
                ShipRotation = Ship.rotation,
                ShipVisible = Ship.gameObject.activeSelf,
                SailStep = _sailStep,
                Sailing = _sailing,
                SailElapsed = _sailElapsed,
                SailOrigin = _sailOrigin,
                SailRotation = _sailRotation
            };

            for (int i = 0; i < snapshot.Guests.Length; i++)
            {
                CustomerWalk guest = FindGuest(i + 1);
                _customerRoutes.TryGetValue(guest, out Route route);
                snapshot.Guests[i] = new GuestSnapshot
                {
                    Walk = guest.Capture(_waitingArea, route?.Seats),
                    Service = route != null ? (int)route.Service : -1,
                    IsServedByRoute = _servingGuests.ContainsKey(guest.RequestId),
                    BoardingSpot = _stagingGuests.TryGetValue(guest, out int spot) ? spot : -1,
                    IsBoarding = _boardingInFlight.ContainsKey(guest)
                };
            }

            int beachIndex = 0;
            foreach (var entry in _beachQueue)
                snapshot.BeachQueue[beachIndex++] = new BeachEntry { Guest = GuestId(entry.Guest), Entrance = entry.Entrance };

            return snapshot;
        }


        internal bool CanRestore(Snapshot snapshot)
        {
            if (snapshot?.Guests == null || snapshot.ShoreSpots == null || snapshot.ReadyGuests == null
                || snapshot.WaitingRequests == null || snapshot.BeachQueue == null || snapshot.ReadyToBoard == null
                || snapshot.PendingBoarding == null || snapshot.BoardingAisles?.Length != _boardingSpots.Length
                || snapshot.BoardingSpots?.Length != _boardingSpots.Length || snapshot.Ashore < 0
                || snapshot.Ashore > snapshot.Guests.Length || snapshot.Assigned < 0 || snapshot.Assigned > snapshot.Ashore
                || snapshot.Boarded < 0 || snapshot.Boarded > snapshot.Ashore
                || (!snapshot.HasVoyage && snapshot.Guests.Length != 0)
                || (snapshot.Phase == VoyagePhase.Docked && snapshot.BoardingCapacity is < 1 or > MaxBoardingGuests)
                || !Enum.IsDefined(typeof(VoyagePhase), snapshot.Phase))
                return false;

            bool IsGuest(int id) => id > 0 && id <= snapshot.Guests.Length;
            bool IsBoardingEntry(BoardingEntry entry) => entry != null && IsGuest(entry.Guest)
                && entry.Spot >= 0 && entry.Spot < _boardingSpots.Length
                && snapshot.Guests[entry.Guest - 1].BoardingSpot == entry.Spot;

            return Array.TrueForAll(snapshot.ShoreSpots, spot => spot != null)
                && Array.TrueForAll(snapshot.WaitingRequests, request => request != null && _routes.ContainsKey(request.Service))
                && Array.TrueForAll(snapshot.Guests, guest => CanRestoreGuest(guest, snapshot.ShoreSpots.Length))
                && Array.TrueForAll(snapshot.ReadyGuests, IsGuest)
                && Array.TrueForAll(snapshot.BeachQueue, entry => entry != null && IsGuest(entry.Guest))
                && Array.TrueForAll(snapshot.ReadyToBoard, IsBoardingEntry)
                && Array.TrueForAll(snapshot.PendingBoarding, IsBoardingEntry)
                && (snapshot.PreviousDirectGuest == 0 || IsGuest(snapshot.PreviousDirectGuest));
        }


        private bool CanRestoreGuest(GuestSnapshot guest, int shoreSpotCount)
        {
            CustomerWalk.Snapshot walk = guest?.Walk;
            if (walk == null || !Enum.IsDefined(typeof(CustomerWalk.JourneyPhase), walk.Phase) || walk.Step < 0
                || guest.Service < -1 || guest.BoardingSpot < -1 || guest.BoardingSpot >= _boardingSpots.Length
                || walk.ShoreSpot < -1 || walk.ShoreSpot >= shoreSpotCount || walk.Seat < -1 || walk.SeatWaypoints < 0)
                return false;

            Route route = null;
            if (guest.Service >= 0 && !_routes.TryGetValue((ServiceType)guest.Service, out route))
                return false;

            bool needsRoute = guest.IsServedByRoute || walk.Phase >= CustomerWalk.JourneyPhase.StagingExit;
            if (needsRoute && (route == null || walk.RequestId <= 0))
                return false;

            if ((walk.Phase is CustomerWalk.JourneyPhase.StagingApproach or CustomerWalk.JourneyPhase.StagingWait
                    or CustomerWalk.JourneyPhase.StagingExit) && walk.ShoreSpot < 0)
                return false;

            if ((walk.Phase is CustomerWalk.JourneyPhase.BoardingSpot or CustomerWalk.JourneyPhase.BoardingWait)
                && guest.BoardingSpot < 0)
                return false;

            BuildingGuestSeats.Seat seat = route?.Seats?.FindSeat(walk.Seat);
            return walk.Seat >= 0
                ? seat?.Approach != null && seat.Pose != null && seat.Path != null
                    && walk.SeatWaypoints <= seat.Path.Length && Array.TrueForAll(seat.Path, waypoint => waypoint != null)
                : walk.Phase != CustomerWalk.JourneyPhase.Seat && !walk.Seated;
        }


        internal void Restore(Snapshot snapshot)
        {
            ClearArrival();
            if (!snapshot.HasVoyage)
                return;

            CreateGuestRoot();
            _waitingArea.Restore(snapshot.ShoreSpots);
            for (int i = 0; i < _boardingSpots.Length; i++)
                _boardingSpots[i] = (snapshot.BoardingAisles[i], snapshot.BoardingSpots[i]);

            foreach (GuestSnapshot state in snapshot.Guests)
            {
                CustomerWalk guest = Instantiate(CustomerPrefab, state.Walk.Position, state.Walk.Rotation, _customers);
                if (state.Service >= 0)
                {
                    Route route = _routes[(ServiceType)state.Service];
                    _customerRoutes.Add(guest, route);
                    route.RestoreGuest(guest, state.Walk, _wave, _waitingArea);
                }
                else
                    guest.Restore(state.Walk, _wave, _waitingArea, null, null);

                if (state.IsServedByRoute)
                    _servingGuests.Add(state.Walk.RequestId, guest);

                if (state.BoardingSpot >= 0)
                {
                    _stagingGuests.Add(guest, state.BoardingSpot);
                    _occupiedBoardingSpots[state.BoardingSpot] = true;
                }

                if (state.IsBoarding)
                    _boardingInFlight.Add(guest, state.BoardingSpot);
            }

            foreach (int id in snapshot.ReadyGuests)
                _readyCustomers.Enqueue(FindGuest(id));
            foreach (RequestArrival.Snapshot entry in snapshot.WaitingRequests)
                _waitingRequests.Enqueue(RequestArrival.Restore(entry));
            foreach (BeachEntry entry in snapshot.BeachQueue)
                _beachQueue.AddLast((FindGuest(entry.Guest), entry.Entrance));
            foreach (BoardingEntry entry in snapshot.ReadyToBoard)
                _boardingGuests.Enqueue((FindGuest(entry.Guest), entry.Spot, entry.ReadyAt));
            foreach (BoardingEntry entry in snapshot.PendingBoarding)
                _pendingBoarding.Enqueue((FindGuest(entry.Guest), entry.Spot));

            _voyagePhase = snapshot.Phase;
            _spawned = snapshot.Guests.Length;
            _ashore = snapshot.Ashore;
            _assigned = snapshot.Assigned;
            _returningGuests = snapshot.Returning;
            _stagedGuests = snapshot.Staged;
            _directBoardingGuests = snapshot.DirectBoarding;
            _boardingCapacity = snapshot.BoardingCapacity;
            _boarded = snapshot.Boarded;
            _boardingGroup = snapshot.BoardingGroup;
            _groupInitialized = snapshot.GroupInitialized;
            _groupStayOnBeach = snapshot.GroupStayOnBeach;
            _groupApproachingRamp = snapshot.GroupApproachingRamp;
            _groupDirectCount = snapshot.GroupDirectCount;
            _previousDirectGuest = FindGuest(snapshot.PreviousDirectGuest);
            _nextBoarding = snapshot.NextBoarding;
            _nextDirectStart = snapshot.NextDirectStart;
            _nextUnload = snapshot.NextUnload;
            _sailStep = snapshot.SailStep;
            _sailing = snapshot.Sailing;
            _sailElapsed = snapshot.SailElapsed;
            _sailOrigin = snapshot.SailOrigin;
            _sailRotation = snapshot.SailRotation;
            Ship.SetPositionAndRotation(snapshot.ShipPosition, snapshot.ShipRotation);
            Ship.gameObject.SetActive(snapshot.ShipVisible);
        }


        internal void ResumeAfterLoad()
        {
            if (_customers == null || _voyagePhase == VoyagePhase.Done)
                return;

            Vector3? access = _shorePath != null ? ProjectOntoPath(_shorePath, Shore.position) : null;
            for (var node = _beachQueue.First; node != null; node = node.Next)
                StartCoroutine(ResumeBeachQueue(node));

            for (int id = 1; id <= _spawned; id++)
            {
                CustomerWalk guest = FindGuest(id);
                if (_boardingInFlight.TryGetValue(guest, out int savedSpot))
                {
                    StartCoroutine(BoardGuest(guest, savedSpot >= 0 ? savedSpot : null, savedSpot >= 0 ? OnRampEntry : null));
                    continue;
                }

                if (guest.Phase < CustomerWalk.JourneyPhase.AtService)
                {
                    guest.ResumeInbound(Shore.position, access, OnCustomerAshore, OnCustomerReady);
                    continue;
                }

                switch (guest.Phase)
                {
                    case CustomerWalk.JourneyPhase.ReturnSeat or CustomerWalk.JourneyPhase.ReturnExit or CustomerWalk.JourneyPhase.ReturnPath:
                        _customerRoutes[guest].ResumeReturn(guest, WaitForBoardingSpot);
                        break;
                    case CustomerWalk.JourneyPhase.BoardingSpot or CustomerWalk.JourneyPhase.BoardingWait:
                        int index = _stagingGuests[guest];
                        var spot = _boardingSpots[index];
                        guest.ResumeBoardingSpot(_boardingPath, spot.Aisle, spot.Position,
                            () => _boardingGuests.Enqueue((guest, index, _wave.ElapsedSeconds)));
                        break;
                }
            }

            StartCoroutine(RunVoyage(_wave.CurrentWaveNumber));
        }


        internal (int Aboard, int Ashore, int Walking, int AtBuilding) GetCustomerLocations(ServiceType service)
        {
            if (_customers == null || _arrivals.WaveNumber != _wave.CurrentWaveNumber
                || !_routes.TryGetValue(service, out Route route))
                return default;

            int walking = 0;
            int atBuilding = 0;
            foreach (CustomerWalk customer in route.Customers)
            {
                if (!customer.IsAshore || customer.IsReturning)
                    continue;

                if (!customer.IsAtBuilding && !customer.WaitingSinceSeconds.HasValue)
                    walking++;
                else if (customer.IsAtBuilding && (!Requests.Queues.TryGetServiceRecord(customer.RequestId, out RequestServiceRecord record)
                    || !record.IsCompleted))
                    atBuilding++;
            }

            return ((int)_arrivals.TotalPlanned - _ashore + _boarded, _ashore - _assigned, walking, atBuilding);
        }


        private void Start()
        {
            if (BoatExit == null)
                BoatExit = transform.Find(nameof(BoatExit));

            if (Waves == null || Waves.Controller == null || Requests == null || Requests.Arrivals == null || Requests.Queues == null
                || Ship == null || transform.IsChildOf(Ship) || ShipExit == null || Shore == null
                || (ShipSpawn != null && ShipSpawn.IsChildOf(Ship))
                || (ShipApproach != null && ShipApproach.IsChildOf(Ship))
                || (Dock != null && Dock.IsChildOf(Ship))
                || (BoatExit != null && BoatExit.IsChildOf(Ship))
                || StagingArea == null || CustomerPrefab == null || Routes == null || Routes.Length == 0
                || !(ShipSpeed > 0f) || !(UnloadingInterval > 0f))
            {
                DisableWithError("Assign the wave, arrivals, ship, dock points, customer prefab and routes.");
                return;
            }

            foreach (Route route in Routes)
            {
                if (route == null || !route.IsConfigured || !_routes.TryAdd(route.Service, route))
                {
                    DisableWithError("Assign one route, queue line and service point per configured service.");
                    return;
                }
            }

            Vector3 boardingAccess = OnBeachGround(Shore.position + BoardingAccessOffset);
            Vector3 boardingAisle = OnBeachGround(Shore.position + BoardingAisleOffset);
            _boardingPath = new[]
            {
                boardingAccess,
                OnBeachGround(Shore.position + new Vector3(-1.455f, 0f, -0.672f)),
                boardingAisle
            };
            for (int i = 0; i < BoardingSpotOffsets.Length; i++)
            {
                Vector2 offset = BoardingSpotOffsets[i];
                Vector3 aisle = OnBeachGround(boardingAisle + Vector3.right * offset.x);
                _boardingSpots[i] = (aisle, OnBeachGround(aisle + Vector3.forward * offset.y));
            }

            foreach (Route route in Routes)
                route.RegisterQueue(Requests.Queues);

            Transform resort = BindFootpaths();
            _waitingArea = new ShoreWaitingArea(StagingArea, WaitingAreaSize, _shorePath, Shore, resort);

            _wave = Waves.Controller;
            _arrivals = Requests.Arrivals;
            _wave.RequireDeparture();
            ResetShip();
            Subscribe();
        }


        private Transform BindFootpaths()
        {
            Transform resort = transform.root;
            Transform paths = resort.Find("Environment/Footpaths");
            if (paths == null)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    paths = root.transform.Find("Environment/Footpaths");
                    if (paths == null)
                        continue;

                    resort = root.transform;
                    break;
                }
            }

            if (paths == null)
                return resort;

            Transform plaza = paths.Find("Round Plaza");
            Transform shorePath = paths.Find("Shore Path");
            if (plaza == null || shorePath == null)
                return resort;

            _shorePath = shorePath;
            Vector3 endA = PathEnd(_shorePath, -0.5f);
            Vector3 endB = PathEnd(_shorePath, 0.5f);
            Vector3 shoreExit = (endA - plaza.position).sqrMagnitude < (endB - plaza.position).sqrMagnitude ? endA : endB;
            Vector3 shoreAccess = ProjectOntoPath(_shorePath, Shore.position);
            Vector3 boardingPathAccess = ProjectOntoPath(_shorePath, _boardingPath[0]);
            foreach (Transform footpath in paths)
            {
                ServiceType? service = footpath.name.TrimEnd() switch
                {
                    "Reception Path" => ServiceType.Rooms,
                    "Restaurant Path" => ServiceType.Food,
                    "Beach Bar Path" => ServiceType.Drinks,
                    "Pool Path" => ServiceType.Relax,
                    "Bungalows Path" => ServiceType.OceanView,
                    _ => null
                };
                if (service.HasValue && _routes.TryGetValue(service.Value, out Route route))
                    route.FollowFootpath(footpath, shoreAccess, shoreExit, plaza.position, boardingPathAccess);
            }

            return resort;
        }


        private static Vector3 ProjectOntoPath(Transform path, Vector3 position)
        {
            float z = Mathf.Clamp(path.InverseTransformPoint(position).z, -0.5f, 0.5f);
            return PathEnd(path, z);
        }


        private static Vector3 RightOf(Vector3 direction)
        {
            return Vector3.Cross(Vector3.up, direction).normalized;
        }


        private static Vector3[] OffsetPath(Vector3[] points, float offset)
        {
            Vector3[] result = new Vector3[points.Length];
            Vector3 previous = RightOf(points[1] - points[0]);
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 next = i < points.Length - 1 ? RightOf(points[i + 1] - points[i]) : previous;
                Vector3 side = (previous + next).normalized;
                float alignment = Mathf.Max(0.8f, Vector3.Dot(side, next));
                result[i] = points[i] + side * (offset / alignment);
                previous = next;
            }

            return result;
        }


        private static Vector3 PathEnd(Transform path, float end)
        {
            return path.TransformPoint(0f, 0.5f, end);
        }


        // Keep the wave's guests and subscriptions alive if this component is temporarily disabled.
        private void OnDestroy()
        {
            if (_wave == null)
                return;

            _wave.WaveStarted -= OnWaveStarted;
            _arrivals.RequestCreated -= OnRequestCreated;
            Requests.Queues.RequestCompleted -= OnRequestCompleted;
            ClearArrival();
        }


        private void Subscribe()
        {
            _wave.WaveStarted += OnWaveStarted;
            _arrivals.RequestCreated += OnRequestCreated;
            Requests.Queues.RequestCompleted += OnRequestCompleted;
        }


        private void OnWaveStarted()
        {
            ClearArrival();
            _boardingCapacity = PickBoardingCount(1, MaxBoardingGuests);
            CreateGuestRoot();
            StartCoroutine(RunVoyage(_wave.CurrentWaveNumber));
        }


        private void CreateGuestRoot()
        {
            _customers = new GameObject("Wave Customers").transform;
            _customers.SetParent(transform, false);
        }


        private void OnRequestCreated(RequestArrival request)
        {
            if (_customers == null || !_routes.ContainsKey(request.Service))
                return;

            _waitingRequests.Enqueue(request);
            AssignReadyCustomers();
        }


        private void OnRequestCompleted(RequestServiceRecord record)
        {
            RequestArrival request = record.Queued.Request;
            if (request.WaveNumber != _wave.CurrentWaveNumber || !_servingGuests.Remove(request.Id, out CustomerWalk customer))
                return;

            _returningGuests++;
            _routes[request.Service].Return(customer, WaitForBoardingSpot);
        }


        private void OnCustomerAshore(CustomerWalk customer)
        {
            _ashore++;
            if (customer.RequestId != 0)
                _assigned++;
        }


        private void OnCustomerReady(CustomerWalk customer)
        {
            _readyCustomers.Enqueue(customer);
            AssignReadyCustomers();
        }


        private void Update()
        {
            if (_wave?.State != WaveState.WaveActive)
                return;

            AssignReadyCustomers();
            AssignBoardingSpot();
        }


        private void AssignReadyCustomers()
        {
            while (_readyCustomers.TryPeek(out CustomerWalk customer) && TryTakeRequest(out RequestArrival request))
            {
                _readyCustomers.Dequeue();
                Assign(customer, request);
            }
        }


        private bool TryTakeRequest(out RequestArrival request)
        {
            bool found = false;
            request = default;
            int count = _waitingRequests.Count;
            for (int i = 0; i < count; i++)
            {
                RequestArrival candidate = _waitingRequests.Dequeue();
                if (!found && _routes[candidate.Service].CanAdmit)
                {
                    request = candidate;
                    found = true;
                }
                else
                    _waitingRequests.Enqueue(candidate);
            }

            return found;
        }


        private void Assign(CustomerWalk customer, RequestArrival request)
        {
            Route route = _routes[request.Service];
            route.Assign(customer, request);
            _customerRoutes.Add(customer, route);
            _servingGuests.Add(request.Id, customer);
            if (customer.IsAshore)
                _assigned++;
        }


        private IEnumerator RunVoyage(int waveNumber)
        {
            if (_voyagePhase == VoyagePhase.SailingIn)
            {
                yield return SailToDock();
                _waitingArea.Generate(MaxWaitingGuests, _boardingPath[^1].x + QueueBypassOffset);
                _voyagePhase = VoyagePhase.Docked;
                _sailStep = 0;
            }

            if (_voyagePhase == VoyagePhase.Docked)
            {
                StartCoroutine(UnloadGuests());
                while (!_arrivals.ArrivalsComplete || _boarded < _arrivals.TotalPlanned || _boardingGroup)
                {
                    if (!_boardingGroup && !CanBoardGroup())
                    {
                        yield return null;
                        continue;
                    }

                    _boardingGroup = true;
                    // Let anyone already on the ramp finish disembarking before boarding starts.
                    while (_wave.State != WaveState.WaveActive || _ashore < _spawned)
                        yield return null;

                    yield return BoardGuests();
                    _boardingCapacity = PickBoardingCount(Mathf.Min(_stagedGuests + 1, MaxBoardingGuests), MaxBoardingGuests);
                    _boardingGroup = false;
                    _groupInitialized = false;
                }

                _voyagePhase = VoyagePhase.SailingOut;
            }

            yield return RunDeparture();

            Ship.gameObject.SetActive(false);
            _voyagePhase = VoyagePhase.Done;
            _wave.TryReportDepartureComplete(waveNumber);
        }


        private IEnumerator SailToDock()
        {
            Ship.gameObject.SetActive(true);
            Vector3 dock = Dock != null ? Dock.position : DockPosition;
            Quaternion heading = Dock != null ? Dock.rotation : DockRotation;
            if (_sailStep == 0 && ShipApproach != null)
            {
                yield return SailTo(ShipApproach.position, ShipApproach.rotation);
                _sailStep = 1;
            }

            bool useDefaultRoute = ShipSpawn == null && ShipApproach == null && Dock == null;
            yield return SailTo(dock, heading, eastClearance: useDefaultRoute ? 6f : 0f);
        }


        private IEnumerator UnloadGuests()
        {
            Vector3? shoreAccess = _shorePath != null ? ProjectOntoPath(_shorePath, Shore.position) : null;
            while (!_arrivals.ArrivalsComplete || _spawned < _arrivals.TotalPlanned)
            {
                CustomerWalk lastGuest = FindGuest(_spawned);
                if (_spawned == _arrivals.TotalPlanned || _wave.ElapsedSeconds < _nextUnload
                    || (lastGuest != null && !lastGuest.IsAshore
                        && (lastGuest.transform.position - ShipExit.position).sqrMagnitude < 0.36f * 0.36f))
                {
                    yield return null;
                    continue;
                }

                RequestArrival request = default;
                ShoreWaitingArea.Spot spot = null;
                bool direct = false;
                while (!direct && spot == null)
                {
                    if (_wave.State == WaveState.WaveActive && !_boardingGroup)
                    {
                        AssignReadyCustomers();
                        direct = TryTakeRequest(out request);
                        if (!direct)
                            spot = _waitingArea.Reserve();
                    }

                    if (!direct && spot == null)
                        yield return null;
                }

                CustomerWalk guest = Instantiate(CustomerPrefab, ShipExit.position, ShipExit.rotation, _customers);
                _spawned++;
                _nextUnload = _wave.ElapsedSeconds + UnloadingInterval;
                if (direct)
                    Assign(guest, request);

                guest.Begin(_wave, Shore.position, shoreAccess, spot, OnCustomerAshore, OnCustomerReady);
            }
        }


        private IEnumerator WaitForBoardingSpot(CustomerWalk customer, Vector3? beachEntrance)
        {
            _returningGuests--;
            var node = _beachQueue.AddLast((customer, beachEntrance ?? _boardingPath[0]));
            yield return ResumeBeachQueue(node);
        }


        private static IEnumerator ResumeBeachQueue(LinkedListNode<(CustomerWalk Guest, Vector3 Entrance)> node)
        {
            return node.Value.Guest.FollowBeachQueue(node.Value.Entrance, () => GetBeachQueueDistance(node));
        }


        private static float GetBeachQueueDistance(LinkedListNode<(CustomerWalk Guest, Vector3 Entrance)> node)
        {
            if (node.List == null)
                return -1f;

            return node.Previous == null
                ? 0f
                : Vector3.Distance(node.Previous.Value.Guest.transform.position, node.Value.Entrance) + BeachQueueSpacing;
        }


        private void AssignBoardingSpot()
        {
            if (_boardingGroup || HasCrowdedReturn() || AllGuestsServed() || _stagedGuests >= _boardingCapacity
                || !TryGetGuestAtBeachEntrance(out CustomerWalk guest))
                return;

            int index = UnityEngine.Random.Range(0, _boardingSpots.Length);
            while (_occupiedBoardingSpots[index])
                index = (index + 1) % _boardingSpots.Length;

            _beachQueue.RemoveFirst();
            Vector2 offset = BoardingSpotOffsets[index];
            offset.x += UnityEngine.Random.Range(-0.02f, 0.02f);
            offset.y += UnityEngine.Random.Range(-0.28f, 0.28f);
            Vector3 aisle = OnBeachGround(_boardingPath[^1] + Vector3.right * offset.x);
            var spot = (Aisle: aisle, Position: OnBeachGround(aisle + Vector3.forward * offset.y));
            _boardingSpots[index] = spot;
            _occupiedBoardingSpots[index] = true;
            _stagingGuests.Add(guest, index);
            _stagedGuests++;
            guest.WalkToBoardingSpot(_boardingPath, spot.Aisle, spot.Position,
                () => _boardingGuests.Enqueue((guest, index, _wave.ElapsedSeconds)));
        }


        private bool TryGetGuestAtBeachEntrance(out CustomerWalk guest)
        {
            guest = null;
            if (_beachQueue.First is not { } head)
                return false;

            var entry = head.Value;
            guest = entry.Guest;
            return (guest.transform.position - entry.Entrance).sqrMagnitude <= 0.0001f;
        }


        private bool CanBoardGroup()
        {
            if (_wave.State != WaveState.WaveActive)
                return false;

            if (HasCrowdedReturn() && _beachQueue.Count > 0)
                return true;

            if (_boardingGuests.Count != _stagedGuests)
                return false;

            if (AllGuestsServed())
                return _boardingGuests.Count > 0 || _beachQueue.Count > 0;

            if (_boardingGuests.Count < _boardingCapacity || !_boardingGuests.TryPeek(out var first))
                return false;

            bool guestsApproaching = _returningGuests > 0 || _beachQueue.Count > 0;
            return guestsApproaching || _wave.ElapsedSeconds >= first.ReadyAt + BoardingWaitSeconds;
        }


        private bool HasCrowdedReturn()
        {
            return _returningGuests + _beachQueue.Count > MaxBoardingGuests;
        }


        private bool AllGuestsServed()
        {
            return _arrivals.ArrivalsComplete && Requests.Queues.TotalUnfinished == 0;
        }


        private static int PickBoardingCount(int minimum, int maximum)
        {
            // Smaller groups still occur, while fuller groups keep boarding moving during large waves.
            return Mathf.Max(UnityEngine.Random.Range(minimum, maximum + 1),
                UnityEngine.Random.Range(minimum, maximum + 1));
        }


        private static Vector3 OnBeachGround(Vector3 point)
        {
            if (Physics.Raycast(point + Vector3.up * 0.35f, Vector3.down, out RaycastHit ground, 0.60f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                point.y = ground.point.y;

            return point;
        }


        private IEnumerator BoardGuests()
        {
            if (!_groupInitialized)
                BeginBoardingGroup();

            while (_pendingBoarding.TryPeek(out var entry))
            {
                if (_wave.State != WaveState.WaveActive || _wave.ElapsedSeconds < _nextBoarding)
                {
                    yield return null;
                    continue;
                }

                _pendingBoarding.Dequeue();
                StartCoroutine(BoardGuest(entry.Guest, entry.Spot, OnRampEntry));
                _nextBoarding = _wave.ElapsedSeconds + BoardingInterval;
            }

            while (true)
            {
                // Leave time for disembarking between groups while the ship is still unloading.
                CustomerWalk guest = _beachQueue.First?.Value.Guest;
                bool canJoin = (_groupDirectCount < MaxBoardingGuests || _spawned == _arrivals.TotalPlanned)
                    && guest != null;
                if (_wave.State == WaveState.WaveActive)
                {
                    if (canJoin && _groupApproachingRamp == 0 && _wave.ElapsedSeconds >= _nextDirectStart
                        && HasDirectBoardingSpace(guest, _previousDirectGuest))
                    {
                        _beachQueue.RemoveFirst();
                        _directBoardingGuests++;
                        _groupDirectCount++;
                        _previousDirectGuest = guest;
                        _nextDirectStart = _wave.ElapsedSeconds + BoardingInterval;
                        StartCoroutine(BoardGuest(guest, null, null));
                    }
                    else if (!canJoin && _stagedGuests == _groupStayOnBeach && _directBoardingGuests == 0)
                    {
                        yield break;
                    }
                }

                yield return null;
            }
        }


        private void BeginBoardingGroup()
        {
            int count = HasCrowdedReturn() && _beachQueue.Count > 0 ? 0 : _boardingGuests.Count;
            if (count > 0 && !AllGuestsServed())
                count = PickBoardingCount(Mathf.Clamp(_beachQueue.Count, 1, count), count);

            _groupStayOnBeach = _stagedGuests - count;
            List<(CustomerWalk Guest, int Spot, float Distance)> group = new(count);
            for (int i = 0; i < count; i++)
            {
                var entry = _boardingGuests.Dequeue();
                Vector3 aisle = _boardingSpots[entry.Spot].Aisle;
                float distance = Vector3.Distance(entry.Guest.transform.position, aisle)
                    + Vector3.Distance(aisle, _boardingPath[^1]);
                group.Add((entry.Guest, entry.Spot, distance));
            }

            // Start the closest guests first so they merge onto the shared aisle in the same order.
            group.Sort((first, second) => first.Distance.CompareTo(second.Distance));
            foreach (var entry in group)
                _pendingBoarding.Enqueue((entry.Guest, entry.Spot));

            _nextBoarding = _wave.ElapsedSeconds;
            _nextDirectStart = _nextBoarding;
            _groupApproachingRamp = count;
            _groupDirectCount = 0;
            _previousDirectGuest = null;
            _groupInitialized = true;
        }


        private void OnRampEntry()
        {
            _groupApproachingRamp--;
            _nextDirectStart = _wave.ElapsedSeconds + BoardingInterval;
        }


        private static bool HasDirectBoardingSpace(CustomerWalk guest, CustomerWalk previous)
        {
            return previous == null || !previous.IsAshore
                || (previous.transform.position - guest.transform.position).sqrMagnitude >= BeachQueueSpacing * BeachQueueSpacing;
        }


        private IEnumerator BoardGuest(CustomerWalk guest, int? spot, Action onRampEntry)
        {
            _boardingInFlight[guest] = spot ?? -1;
            guest.PrepareBoarding();
            Vector3? aisle = spot.HasValue ? _boardingSpots[spot.Value].Aisle : null;
            yield return guest.WalkAboard(aisle, _boardingPath, Shore.position, ShipExit.position, onRampEntry);
            if (spot.HasValue)
            {
                _occupiedBoardingSpots[spot.Value] = false;
                _stagingGuests.Remove(guest);
                _stagedGuests--;
            }
            else
            {
                _directBoardingGuests--;
            }

            _boardingInFlight.Remove(guest);
            _boarded++;
            guest.gameObject.SetActive(false);
        }


        private IEnumerator RunDeparture()
        {
            if (BoatExit != null)
            {
                yield return SailTo(BoatExit.position, BoatExit.rotation);
                yield break;
            }

            Quaternion turn = Quaternion.Euler(0f, 180f, 0f);
            if (_sailStep == 0 && ShipApproach != null)
            {
                yield return SailTo(ShipApproach.position, ShipApproach.rotation * turn);
                _sailStep = 1;
            }

            Vector3 exit = ShipSpawn != null ? ShipSpawn.position : ExitPosition;
            Quaternion heading = (ShipSpawn != null ? ShipSpawn.rotation : StartRotation) * turn;
            yield return SailTo(exit, heading);
        }


        private IEnumerator SailTo(Vector3 destination, Quaternion heading, float eastClearance = 0f)
        {
            if (!_sailing)
            {
                _sailOrigin = Ship.position;
                _sailRotation = Ship.rotation;
                _sailElapsed = 0f;
                _sailing = true;
            }

            float duration = (Vector3.Distance(_sailOrigin, destination) + eastClearance) / ShipSpeed;
            while (_sailElapsed < duration)
            {
                yield return null;
                if (_wave.State == WaveState.WavePaused)
                    continue;

                _sailElapsed += _wave.SimulationDeltaSeconds;
                float progress = Mathf.Clamp01(_sailElapsed / duration);
                Vector3 position = Vector3.Lerp(_sailOrigin, destination, progress);
                position.x += 4f * eastClearance * progress * (1f - progress);
                Ship.SetPositionAndRotation(position,
                    Quaternion.Slerp(_sailRotation, heading, progress));
            }

            Ship.SetPositionAndRotation(destination, heading);
            _sailing = false;
        }


        private void OnDrawGizmosSelected()
        {
            if (ShipSpawn != null || ShipApproach != null)
            {
                Gizmos.color = Color.cyan;
                Vector3 spawn = ShipSpawn != null ? ShipSpawn.position : StartPosition;
                Vector3 dock = Dock != null ? Dock.position : DockPosition;
                Vector3 next = ShipApproach != null ? ShipApproach.position : dock;
                Gizmos.DrawSphere(spawn, 0.18f);
                Gizmos.DrawLine(spawn, next);
                if (ShipApproach != null)
                {
                    Gizmos.DrawSphere(next, 0.18f);
                    Gizmos.DrawLine(next, dock);
                }
            }

            if (Dock != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawSphere(Dock.position, 0.18f);
                Gizmos.DrawRay(Dock.position, Dock.forward);
            }

            Transform departure = BoatExit != null ? BoatExit : transform.Find(nameof(BoatExit));
            if (departure != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(Dock != null ? Dock.position : DockPosition, departure.position);
                Gizmos.DrawSphere(departure.position, 0.18f);
            }

            if (StagingArea == null)
                return;

            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(StagingArea.position, StagingArea.rotation, Vector3.one);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(WaitingAreaSize.x, 0.05f, WaitingAreaSize.y));
            Gizmos.matrix = previous;
        }


        private void ClearArrival()
        {
            StopAllCoroutines();
            ResetShip();
            if (_customers != null)
            {
                _customers.gameObject.SetActive(false);
                Destroy(_customers.gameObject);
                _customers = null;
            }

            _readyCustomers.Clear();
            _waitingRequests.Clear();
            _servingGuests.Clear();
            _beachQueue.Clear();
            _boardingGuests.Clear();
            _customerRoutes.Clear();
            _stagingGuests.Clear();
            _boardingInFlight.Clear();
            _pendingBoarding.Clear();
            _previousDirectGuest = null;
            _groupInitialized = false;
            _voyagePhase = VoyagePhase.SailingIn;
            _sailing = false;
            _sailStep = 0;
            _nextUnload = 0d;
            Array.Clear(_occupiedBoardingSpots, 0, _occupiedBoardingSpots.Length);
            _returningGuests = 0;
            _stagedGuests = 0;
            _directBoardingGuests = 0;
            _boardingGroup = false;
            _boarded = 0;
            _spawned = 0;
            _ashore = 0;
            _assigned = 0;
            foreach (Route route in _routes.Values)
                route.Clear();
        }


        private void ResetShip()
        {
            if (Ship == null)
                return;

            Ship.gameObject.SetActive(false);
            if (ShipSpawn != null)
                Ship.SetPositionAndRotation(ShipSpawn.position, ShipSpawn.rotation);
            else
                Ship.SetPositionAndRotation(StartPosition, StartRotation);
        }


        private void DisableWithError(string message)
        {
            Debug.LogError($"{nameof(CustomerArrivalBehaviour)} on '{name}': {message}", this);
            enabled = false;
        }
    }
}
