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
            _customers = new GameObject("Wave Customers").transform;
            _customers.SetParent(transform, false);
            StartCoroutine(RunVoyage(_wave.CurrentWaveNumber));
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
            _routes[request.Service].Assign(customer, request);
            _servingGuests.Add(request.Id, customer);
            if (customer.IsAshore)
                _assigned++;
        }


        private IEnumerator RunVoyage(int waveNumber)
        {
            yield return SailToDock();

            StartCoroutine(UnloadGuests());
            while (!_arrivals.ArrivalsComplete || _boarded < _arrivals.TotalPlanned)
            {
                if (!CanBoardGroup())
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
            }

            yield return RunDeparture();

            Ship.gameObject.SetActive(false);
            _wave.TryReportDepartureComplete(waveNumber);
        }


        private IEnumerator SailToDock()
        {
            Ship.gameObject.SetActive(true);
            Vector3 dock = Dock != null ? Dock.position : DockPosition;
            Quaternion heading = Dock != null ? Dock.rotation : DockRotation;
            if (ShipApproach != null)
                yield return SailTo(ShipApproach.position, ShipApproach.rotation);

            bool useDefaultRoute = ShipSpawn == null && ShipApproach == null && Dock == null;
            yield return SailTo(dock, heading, eastClearance: useDefaultRoute ? 6f : 0f);
        }


        private IEnumerator UnloadGuests()
        {
            _waitingArea.Generate(MaxWaitingGuests, _boardingPath[^1].x + QueueBypassOffset);
            Vector3? shoreAccess = _shorePath != null ? ProjectOntoPath(_shorePath, Shore.position) : null;
            while (!_arrivals.ArrivalsComplete || _spawned < _arrivals.TotalPlanned)
            {
                if (_spawned == _arrivals.TotalPlanned)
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

                CustomerWalk lastCustomer = Instantiate(CustomerPrefab, ShipExit.position, ShipExit.rotation, _customers);
                _spawned++;
                if (direct)
                    Assign(lastCustomer, request);

                lastCustomer.Begin(_wave, Shore.position, shoreAccess, spot, OnCustomerAshore, OnCustomerReady);

                if (_arrivals.ArrivalsComplete && _spawned == _arrivals.TotalPlanned)
                    break;

                float interval = 0f;
                while (interval < UnloadingInterval
                    || (lastCustomer.transform.position - ShipExit.position).sqrMagnitude < 0.36f * 0.36f)
                {
                    yield return null;
                    interval += _wave.SimulationDeltaSeconds;
                }
            }
        }


        private IEnumerator WaitForBoardingSpot(CustomerWalk customer, Vector3? beachEntrance)
        {
            _returningGuests--;
            var node = _beachQueue.AddLast((customer, beachEntrance ?? _boardingPath[0]));
            yield return customer.FollowBeachQueue(node.Value.Entrance, () => GetBeachQueueDistance(node));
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
            int count = HasCrowdedReturn() && _beachQueue.Count > 0 ? 0 : _boardingGuests.Count;
            if (count > 0 && !AllGuestsServed())
                count = PickBoardingCount(Mathf.Clamp(_beachQueue.Count, 1, count), count);

            int guestsStayingOnBeach = _stagedGuests - count;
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
            double nextBoarding = _wave.ElapsedSeconds;
            double nextDirectStart = nextBoarding;
            int approachingRamp = count;
            void OnRampEntry()
            {
                approachingRamp--;
                nextDirectStart = _wave.ElapsedSeconds + BoardingInterval;
            }

            foreach (var entry in group)
            {
                while (_wave.State != WaveState.WaveActive || _wave.ElapsedSeconds < nextBoarding)
                    yield return null;

                StartCoroutine(BoardGuest(entry.Guest, entry.Spot, OnRampEntry));
                nextBoarding = _wave.ElapsedSeconds + BoardingInterval;
            }

            int directCount = 0;
            CustomerWalk previousDirectGuest = null;
            while (true)
            {
                // Leave time for disembarking between groups while the ship is still unloading.
                CustomerWalk guest = _beachQueue.First?.Value.Guest;
                bool canJoin = (directCount < MaxBoardingGuests || _spawned == _arrivals.TotalPlanned)
                    && guest != null;
                if (_wave.State == WaveState.WaveActive)
                {
                    if (canJoin && approachingRamp == 0 && _wave.ElapsedSeconds >= nextDirectStart
                        && HasDirectBoardingSpace(guest, previousDirectGuest))
                    {
                        _beachQueue.RemoveFirst();
                        _directBoardingGuests++;
                        directCount++;
                        previousDirectGuest = guest;
                        nextDirectStart = _wave.ElapsedSeconds + BoardingInterval;
                        StartCoroutine(BoardGuest(guest, null, null));
                    }
                    else if (!canJoin && _stagedGuests == guestsStayingOnBeach && _directBoardingGuests == 0)
                    {
                        yield break;
                    }
                }

                yield return null;
            }
        }


        private static bool HasDirectBoardingSpace(CustomerWalk guest, CustomerWalk previous)
        {
            return previous == null || !previous.IsAshore
                || (previous.transform.position - guest.transform.position).sqrMagnitude >= BeachQueueSpacing * BeachQueueSpacing;
        }


        private IEnumerator BoardGuest(CustomerWalk guest, int? spot, Action onRampEntry)
        {
            Vector3? aisle = spot.HasValue ? _boardingSpots[spot.Value].Aisle : null;
            yield return guest.WalkAboard(aisle, _boardingPath, Shore.position, ShipExit.position, onRampEntry);
            if (spot.HasValue)
            {
                _occupiedBoardingSpots[spot.Value] = false;
                _stagedGuests--;
            }
            else
            {
                _directBoardingGuests--;
            }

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
            if (ShipApproach != null)
                yield return SailTo(ShipApproach.position, ShipApproach.rotation * turn);

            Vector3 exit = ShipSpawn != null ? ShipSpawn.position : ExitPosition;
            Quaternion heading = (ShipSpawn != null ? ShipSpawn.rotation : StartRotation) * turn;
            yield return SailTo(exit, heading);
        }


        private IEnumerator SailTo(Vector3 destination, Quaternion heading, float eastClearance = 0f)
        {
            Vector3 origin = Ship.position;
            Quaternion rotation = Ship.rotation;
            float duration = (Vector3.Distance(origin, destination) + eastClearance) / ShipSpeed;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                yield return null;
                if (_wave.State == WaveState.WavePaused)
                    continue;

                elapsed += _wave.SimulationDeltaSeconds;
                float progress = Mathf.Clamp01(elapsed / duration);
                Vector3 position = Vector3.Lerp(origin, destination, progress);
                position.x += 4f * eastClearance * progress * (1f - progress);
                Ship.SetPositionAndRotation(position,
                    Quaternion.Slerp(rotation, heading, progress));
            }

            Ship.SetPositionAndRotation(destination, heading);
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
