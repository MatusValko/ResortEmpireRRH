using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

using NUnit.Framework;
using ResortEmpire.Buildings;
using ResortEmpire.Requests;
using ResortEmpire.Services;
using ResortEmpire.Waves;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ResortEmpire.Tests
{
    public sealed class CustomerArrivalTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;


        [Test]
        public void RequestsAssignRoutesToReadyCustomersInOrder()
        {
            var host = new GameObject("Customer Arrivals");
            try
            {
                var presentation = host.AddComponent<CustomerArrivalBehaviour>();
                Type presentationType = typeof(CustomerArrivalBehaviour);
                Type routeType = presentationType.GetNestedType("Route", BindingFlags.NonPublic);
                object drinks = Activator.CreateInstance(routeType, nonPublic: true);
                object food = Activator.CreateInstance(routeType, nonPublic: true);
                var routes = (IDictionary)presentationType.GetField("_routes", PrivateInstance).GetValue(presentation);
                routes.Add(ServiceType.Drinks, drinks);
                routes.Add(ServiceType.Food, food);
                var drinksPath = new[] { new GameObject("Drinks entrance").transform };
                var foodPath = new[] { new GameObject("Food entrance").transform };
                drinksPath[0].SetParent(host.transform);
                foodPath[0].SetParent(host.transform);
                var waypoints = routeType.GetField("Waypoints", PrivateInstance);
                waypoints.SetValue(drinks, drinksPath);
                waypoints.SetValue(food, foodPath);
                var queueField = routeType.GetField("_queue", PrivateInstance);
                void SetQueue(object route, Transform[] slots)
                {
                    var queue = Activator.CreateInstance(queueField.FieldType, PrivateInstance, null,
                        new object[] { null, slots, slots[0] }, null);
                    queueField.SetValue(route, queue);
                }
                SetQueue(drinks, drinksPath);
                SetQueue(food, foodPath);
                presentationType.GetField("_customers", PrivateInstance).SetValue(presentation, host.transform);
                var send = presentationType.GetMethod("OnRequestCreated", PrivateInstance);
                var ready = presentationType.GetMethod("OnCustomerReady", PrivateInstance);
                var requestId = typeof(CustomerWalk).GetProperty("RequestId", PrivateInstance);
                var path = typeof(CustomerWalk).GetField("_path", PrivateInstance);
                var requestConstructor = typeof(RequestArrival).GetConstructor(PrivateInstance, null,
                    new[] { typeof(long), typeof(int), typeof(ServiceType), typeof(double) }, null);

                void Send(ServiceType service, long id)
                {
                    object request = requestConstructor.Invoke(new object[] { id, 1, service, 0d });
                    send.Invoke(presentation, new[] { request });
                }

                CustomerWalk CreateCustomer()
                {
                    var guest = new GameObject("Guest").AddComponent<CustomerWalk>();
                    guest.transform.SetParent(host.transform);
                    return guest;
                }

                var first = CreateCustomer();
                var second = CreateCustomer();
                var third = CreateCustomer();
                Send(ServiceType.Drinks, 1);
                Assert.That(requestId.GetValue(first), Is.EqualTo(0L));
                Assert.That(path.GetValue(first), Is.Null);
                ready.Invoke(presentation, new object[] { first });
                Assert.That(requestId.GetValue(first), Is.EqualTo(1L));
                Assert.That(path.GetValue(first), Is.SameAs(drinksPath));

                ready.Invoke(presentation, new object[] { second });
                ready.Invoke(presentation, new object[] { third });
                Assert.That(requestId.GetValue(second), Is.EqualTo(0L));
                Send(ServiceType.Drinks, 3);
                Assert.That(requestId.GetValue(second), Is.EqualTo(0L));
                Send(ServiceType.Food, 2);
                Assert.That(requestId.GetValue(second), Is.EqualTo(2L));
                Assert.That(path.GetValue(second), Is.SameAs(foodPath));
                Assert.That(requestId.GetValue(third), Is.EqualTo(0L));

                queueField.FieldType.GetMethod("Clear", PrivateInstance).Invoke(queueField.GetValue(drinks), null);
                presentationType.GetMethod("AssignReadyCustomers", PrivateInstance).Invoke(presentation, null);
                Assert.That(requestId.GetValue(third), Is.EqualTo(3L));
                Assert.That(path.GetValue(third), Is.SameAs(drinksPath));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }


        [Test]
        public void BeachQueueUsesCurrentPredecessorAndReleasesRemovedGuests()
        {
            var host = new GameObject("Beach Queue");
            try
            {
                var queue = new LinkedList<(CustomerWalk Guest, Vector3 Entrance)>();
                var first = queue.AddLast((MakeGuest(1f), Vector3.zero));
                var second = queue.AddLast((MakeGuest(2f), Vector3.zero));
                var third = queue.AddLast((MakeGuest(3f), Vector3.zero));
                var getDistance = typeof(CustomerArrivalBehaviour).GetMethod("GetBeachQueueDistance",
                    BindingFlags.Static | BindingFlags.NonPublic);

                CustomerWalk MakeGuest(float x)
                {
                    var guest = new GameObject("Guest").AddComponent<CustomerWalk>();
                    guest.transform.SetParent(host.transform);
                    guest.transform.position = Vector3.right * x;
                    return guest;
                }

                float Distance(LinkedListNode<(CustomerWalk Guest, Vector3 Entrance)> node)
                {
                    return (float)getDistance.Invoke(null, new object[] { node });
                }

                Assert.That(Distance(first), Is.Zero);
                Assert.That(Distance(second), Is.EqualTo(1.40f).Within(0.001f));
                first.Value.Guest.transform.position = Vector3.right * 0.5f;
                Assert.That(Distance(second), Is.EqualTo(0.90f).Within(0.001f));
                queue.RemoveFirst();
                Assert.That(Distance(first), Is.LessThan(0f));
                Assert.That(Distance(second), Is.Zero);
                Assert.That(Distance(third), Is.EqualTo(2.40f).Within(0.001f));
                queue.Clear();
                Assert.That(Distance(third), Is.LessThan(0f));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }


        [Test]
        public void BoardingBatchCanUseAnyWaitingAreaSize()
        {
            var pick = typeof(CustomerArrivalBehaviour).GetMethod("PickBoardingCount", BindingFlags.Static | BindingFlags.NonPublic);
            var randomState = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(120);
                var sizes = new HashSet<int>();
                for (int i = 0; i < 128; i++)
                    sizes.Add((int)pick.Invoke(null, new object[] { 1, 4 }));

                Assert.That(sizes, Is.EquivalentTo(new[] { 1, 2, 3, 4 }));
            }
            finally
            {
                UnityEngine.Random.state = randomState;
            }
        }


        [UnityTest]
        public IEnumerator LateSuddenRushUnloadsAndBoardsSixMoreGuestsAfterTheBaseManifest()
        {
            yield return new EnterPlayMode();

            WaveCatalog catalog = null;
            var startField = typeof(WaveCatalog).GetField("SuddenRushStartSeconds", PrivateInstance);
            void StartAtSecondWave(Scene scene, LoadSceneMode mode)
            {
                var waves = Object.FindFirstObjectByType<WaveControllerBehaviour>();
                var catalogField = typeof(WaveControllerBehaviour).GetField("Catalog", PrivateInstance);
                catalog = Object.Instantiate((WaveCatalog)catalogField.GetValue(waves));
                startField.SetValue(catalog, float.MaxValue);
                catalogField.SetValue(waves, catalog);
                var controller = (WaveController)Activator.CreateInstance(typeof(WaveController), PrivateInstance, null,
                    new object[] { catalog, 2 }, null);
                typeof(WaveControllerBehaviour).GetProperty(nameof(WaveControllerBehaviour.Controller)).SetValue(waves, controller);
            }

            float previousCaptureDelta = Time.captureDeltaTime;
            try
            {
                SceneManager.sceneLoaded += StartAtSecondWave;
                yield return SceneManager.LoadSceneAsync("Game");
                SceneManager.sceneLoaded -= StartAtSecondWave;
                yield return null;

                Time.captureDeltaTime = 0.02f;
                var wave = Object.FindFirstObjectByType<WaveControllerBehaviour>().Controller;
                var requests = Object.FindFirstObjectByType<RequestArrivalsBehaviour>();
                var presentation = Object.FindFirstObjectByType<CustomerArrivalBehaviour>();
                var results = Object.FindFirstObjectByType<WaveResultsBehaviour>();
                var spawned = typeof(CustomerArrivalBehaviour).GetField("_spawned", PrivateInstance);
                var boarded = typeof(CustomerArrivalBehaviour).GetField("_boarded", PrivateInstance);
                var workers = Object.FindFirstObjectByType<WorkersManagers>();
                var vacancy = workers.GetAvailableBuilding();
                Assert.That(vacancy, Is.Not.Null);
                requests.SuddenRushStarted += (target, _, _) => target.HasWorker = true;

                Assert.That(wave.TryStartWave(), Is.True);
                Assert.That(wave.TrySetSpeed(5), Is.True);
                const int baseGuests = 38;
                for (int frame = 0; frame < 6000 && ((int)spawned.GetValue(presentation) < baseGuests
                    || requests.Arrivals.TotalGenerated < baseGuests); frame++)
                    yield return null;

                Assert.That(spawned.GetValue(presentation), Is.EqualTo(baseGuests));
                Assert.That(requests.Arrivals.TotalGenerated, Is.EqualTo(baseGuests));
                Assert.That(requests.Arrivals.ArrivalsComplete, Is.False);
                startField.SetValue(catalog, (float)wave.ElapsedSeconds);

                for (int frame = 0; frame < 6000 && wave.State != WaveState.WaveComplete; frame++)
                    yield return null;

                Assert.That(wave.State, Is.EqualTo(WaveState.WaveComplete));
                Assert.That(spawned.GetValue(presentation), Is.EqualTo(44));
                Assert.That(boarded.GetValue(presentation), Is.EqualTo(44));
                Assert.That(results.Result?.PlannedRequests, Is.EqualTo(44));
                Assert.That(results.Result?.CompletedRequests, Is.EqualTo(44));
            }
            finally
            {
                SceneManager.sceneLoaded -= StartAtSecondWave;
                Time.captureDeltaTime = previousCaptureDelta;
                if (catalog != null)
                    Object.Destroy(catalog);
            }

            yield return new ExitPlayMode();
        }


        [UnityTest]
        public IEnumerator LateWavesWaitForAllGuestsAndForTheShipToReachBoatExit()
        {
            yield return new EnterPlayMode();

            Transform boatExit = null;
            void StartAtPenultimateWave(Scene scene, LoadSceneMode mode)
            {
                var waves = Object.FindFirstObjectByType<WaveControllerBehaviour>();
                var catalog = (WaveCatalog)typeof(WaveControllerBehaviour).GetField("Catalog", PrivateInstance).GetValue(waves);
                var controller = (WaveController)Activator.CreateInstance(typeof(WaveController), PrivateInstance, null,
                    new object[] { catalog, WaveCatalog.RequiredWaveCount - 1 }, null);
                typeof(WaveControllerBehaviour).GetProperty(nameof(WaveControllerBehaviour.Controller)).SetValue(waves, controller);

                var arrivals = Object.FindFirstObjectByType<CustomerArrivalBehaviour>();
                var dock = (Transform)typeof(CustomerArrivalBehaviour).GetField("Dock", PrivateInstance).GetValue(arrivals);
                boatExit = (Transform)typeof(CustomerArrivalBehaviour).GetField("BoatExit", PrivateInstance).GetValue(arrivals);
                if (boatExit == null)
                    boatExit = arrivals.transform.Find("BoatExit");

                if (boatExit == null)
                {
                    boatExit = new GameObject("BoatExit").transform;
                    boatExit.SetParent(arrivals.transform);
                }

                boatExit.SetPositionAndRotation(dock.position + new Vector3(9f, 0f, -9f), Quaternion.Euler(0f, 135f, 0f));
            }

            SceneManager.sceneLoaded += StartAtPenultimateWave;
            yield return SceneManager.LoadSceneAsync("Game");
            SceneManager.sceneLoaded -= StartAtPenultimateWave;
            yield return null;

            float previousCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.02f;
            try
            {
                var controller = Object.FindFirstObjectByType<WaveControllerBehaviour>().Controller;
                var arrivals = Object.FindFirstObjectByType<CustomerArrivalBehaviour>();
                var requests = Object.FindFirstObjectByType<RequestArrivalsBehaviour>();
                var results = Object.FindFirstObjectByType<WaveResultsBehaviour>();
                var ship = (Transform)typeof(CustomerArrivalBehaviour).GetField("Ship", PrivateInstance).GetValue(arrivals);
                var dock = (Transform)typeof(CustomerArrivalBehaviour).GetField("Dock", PrivateInstance).GetValue(arrivals);
                var shipSpeed = (float)typeof(CustomerArrivalBehaviour).GetField("ShipSpeed", PrivateInstance).GetValue(arrivals);
                var staged = typeof(CustomerArrivalBehaviour).GetField("_stagedGuests", PrivateInstance);
                var direct = typeof(CustomerArrivalBehaviour).GetField("_directBoardingGuests", PrivateInstance);
                var returning = typeof(CustomerArrivalBehaviour).GetField("_returningGuests", PrivateInstance);
                var beachQueue = (LinkedList<(CustomerWalk Guest, Vector3 Entrance)>)
                    typeof(CustomerArrivalBehaviour).GetField("_beachQueue", PrivateInstance).GetValue(arrivals);
                var capacity = typeof(CustomerArrivalBehaviour).GetField("_boardingCapacity", PrivateInstance);
                var boarded = typeof(CustomerArrivalBehaviour).GetField("_boarded", PrivateInstance);
                var customers = typeof(CustomerArrivalBehaviour).GetField("_customers", PrivateInstance);
                var beachGuests = (Queue<(CustomerWalk Guest, int Spot, double ReadyAt)>)
                    typeof(CustomerArrivalBehaviour).GetField("_boardingGuests", PrivateInstance).GetValue(arrivals);
                var boardingSpots = ((Vector3 Aisle, Vector3 Position)[])
                    typeof(CustomerArrivalBehaviour).GetField("_boardingSpots", PrivateInstance).GetValue(arrivals);
                CheckBoardingSpots(boardingSpots);
                CheckGuestSeatAvailability();
                var servingGuests = (IDictionary)typeof(CustomerArrivalBehaviour).GetField("_servingGuests", PrivateInstance).GetValue(arrivals);
                var isSeated = typeof(CustomerWalk).GetField("_seated", PrivateInstance);
                var guestSeat = typeof(CustomerWalk).GetField("_guestSeat", PrivateInstance);
                var guestPose = typeof(BuildingGuestSeats.Seat).GetProperty("Type", PrivateInstance);
                var seatedPoses = new HashSet<BuildingGuestSeats.GuestPose>();
                var isReturning = typeof(CustomerWalk).GetProperty("IsReturning", PrivateInstance);
                var isAtBuilding = typeof(CustomerWalk).GetProperty("IsAtBuilding", PrivateInstance);
                var requestId = typeof(CustomerWalk).GetProperty("RequestId", PrivateInstance);
                Camera camera = Camera.main;

                foreach (var building in Object.FindObjectsByType<ServiceBuildingBehaviour>(FindObjectsSortMode.None))
                {
                    building.Building.Unlock();
                    building.HasWorker = true;
                }

                HashSet<int> boardingCapacities = new();
                HashSet<Vector3> visitedSpots = new();
                bool sawDirectDuringService = false;
                bool sawCrowdedGuestSkipEntrance = false;
                for (int wave = WaveCatalog.RequiredWaveCount - 1; wave <= WaveCatalog.RequiredWaveCount; wave++)
                {
                    Assert.That(controller.CurrentWaveNumber, Is.EqualTo(wave));
                    Assert.That(controller.TryStartWave(), Is.True);
                    Assert.That(controller.SpeedMultiplier, Is.EqualTo(1));
                    int speed = wave == WaveCatalog.RequiredWaveCount ? 5 : 2;
                    Assert.That(controller.TrySetSpeed(speed), Is.True);
                    long total = controller.CurrentWave.TotalRequestCount;
                    camera.aspect = wave == WaveCatalog.RequiredWaveCount ? 4f / 3f : 16f / 9f;
                    bool sawBoardingDuringService = false;
                    bool sawDirectAfterService = false;
                    bool sawAllServedAtDock = false;
                    bool pausedOnStairs = false;
                    bool pausedDuringDeparture = false;
                    bool sawAllBoarded = false;
                    (CustomerWalk Guest, Vector3 Entrance)? previousCrowdedHead = null;
                    int previousDirectCount = 0;

                    for (int frame = 0; frame < 18000 && controller.State != WaveState.WaveComplete; frame++)
                    {
                        if (seatedPoses.Count < 3)
                        {
                            foreach (CustomerWalk guest in servingGuests.Values)
                            {
                                if (!(bool)isSeated.GetValue(guest))
                                    continue;

                                var seat = (BuildingGuestSeats.Seat)guestSeat.GetValue(guest);
                                var pose = (BuildingGuestSeats.GuestPose)guestPose.GetValue(seat);
                                Assert.That(guest.transform.parent, Is.SameAs(customers.GetValue(arrivals)),
                                    "Seating must preserve the customer's original parent.");
                                Assert.That(Vector3.Distance(guest.transform.lossyScale, Vector3.one), Is.LessThan(0.0001f));
                                var animator = guest.GetComponentInChildren<Animator>();
                                Assert.That(animator.GetInteger("ServicePose"), Is.EqualTo((int)pose));
                                if (animator.GetCurrentAnimatorStateInfo(0).IsName(pose.ToString()))
                                    seatedPoses.Add(pose);
                            }
                        }

                        bool atDock = (ship.position - dock.position).sqrMagnitude < 0.0001f;
                        int boardedCount = (int)boarded.GetValue(arrivals);
                        int stagedCount = (int)staged.GetValue(arrivals);
                        int directCount = (int)direct.GetValue(arrivals);
                        int returningCount = (int)returning.GetValue(arrivals);
                        int boardingCapacity = (int)capacity.GetValue(arrivals);
                        Assert.That(boardingCapacity, Is.InRange(1, 4));
                        Assert.That(stagedCount, Is.LessThanOrEqualTo(boardingCapacity));
                        Assert.That((long)boardedCount + stagedCount + directCount + beachQueue.Count + returningCount,
                            Is.EqualTo(requests.Queues.TotalCompleted), "Every served guest should immediately join the return flow.");
                        var head = beachQueue.First?.Value;
                        if (directCount > previousDirectCount && previousCrowdedHead is { } previous
                            && head?.Guest != previous.Guest && (previous.Guest.transform.position - previous.Entrance).sqrMagnitude > 0.01f)
                            sawCrowdedGuestSkipEntrance = true;

                        previousCrowdedHead = returningCount + beachQueue.Count > 4 ? head : null;
                        previousDirectCount = directCount;
                        if (directCount > 0)
                        {
                            sawDirectAfterService |= requests.Queues.TotalCompleted == total;
                            sawDirectDuringService |= requests.Queues.TotalCompleted < total;
                        }
                        boardingCapacities.Add(boardingCapacity);
                        foreach (var guest in beachGuests)
                        {
                            Vector3 position = boardingSpots[guest.Spot].Position;
                            if (visitedSpots.Add(position))
                                CheckGround(position);
                        }

                        if (atDock && boardedCount > 0 && requests.Queues.TotalCompleted < total)
                            sawBoardingDuringService = true;

                        if (requests.Queues.TotalCompleted == total && atDock && boardedCount < total)
                        {
                            sawAllServedAtDock = true;
                            Assert.That(results.Result?.WaveNumber, Is.Not.EqualTo(wave));
                        }

                        if (!pausedOnStairs && requests.Queues.GetCompletedCount(ServiceType.OceanView) > 0)
                        {
                            foreach (CustomerWalk guest in Object.FindObjectsByType<CustomerWalk>(FindObjectsSortMode.None))
                            {
                                if (!(bool)isReturning.GetValue(guest) || (bool)isAtBuilding.GetValue(guest)
                                    || !requests.Queues.TryGetServiceRecord((long)requestId.GetValue(guest), out RequestServiceRecord record)
                                    || record.Queued.Request.Service != ServiceType.OceanView)
                                    continue;

                                Animator guestAnimator = guest.GetComponentInChildren<Animator>();
                                yield return null;
                                Assert.That(guestAnimator.speed, Is.EqualTo(speed));
                                Assert.That(controller.TryPause(), Is.True);
                                Vector3 position = guest.transform.position;
                                yield return null;
                                yield return null;
                                Assert.That(guest.transform.position, Is.EqualTo(position));
                                Assert.That(guestAnimator.speed, Is.Zero);
                                Assert.That(controller.TryResume(), Is.True);
                                pausedOnStairs = true;
                                break;
                            }
                        }

                        if (boardedCount == total && atDock)
                            sawAllBoarded = true;

                        if (sawAllBoarded && !atDock && !pausedDuringDeparture)
                        {
                            Vector3 position = ship.position;
                            yield return null;
                            Assert.That(Vector3.Distance(position, ship.position),
                                Is.EqualTo(shipSpeed * Time.captureDeltaTime * speed).Within(0.01f));
                            Assert.That(controller.TryPause(), Is.True);
                            position = ship.position;
                            yield return null;
                            yield return null;
                            Assert.That(ship.position, Is.EqualTo(position));
                            Assert.That(results.Result?.WaveNumber, Is.Not.EqualTo(wave));
                            Assert.That(controller.TryResume(), Is.True);
                            Assert.That(controller.SpeedMultiplier, Is.EqualTo(speed));
                            pausedDuringDeparture = true;
                        }

                        yield return null;
                    }

                    Assert.That(controller.State, Is.EqualTo(WaveState.WaveComplete),
                        $"Wave {wave}: served {requests.Queues.TotalCompleted}, staged {staged.GetValue(arrivals)}, boarded {boarded.GetValue(arrivals)} of {total}.");
                    Assert.That(sawBoardingDuringService, Is.True, "At least one group should board while others are still being served.");
                    Assert.That(sawDirectAfterService, Is.True, "Guests returning at the end should skip the beach waiting area.");
                    Assert.That(pausedOnStairs, Is.True, "A served bungalow guest must walk back out.");
                    Assert.That(sawAllServedAtDock && sawAllBoarded && pausedDuringDeparture, Is.True,
                        $"Wave {wave}: served at dock {sawAllServedAtDock}, boarded {sawAllBoarded}, paused {pausedDuringDeparture}.");
                    Assert.That(ship.position, Is.EqualTo(boatExit.position), "The wave must end at BoatExit.");
                    Assert.That(Quaternion.Angle(ship.rotation, boatExit.rotation), Is.LessThan(0.01f));
                    var guests = ((Transform)customers.GetValue(arrivals)).GetComponentsInChildren<CustomerWalk>(true);
                    Assert.That(guests.Length, Is.EqualTo(total));
                    Assert.That(Array.TrueForAll(guests, guest => !guest.gameObject.activeSelf), Is.True,
                        "Every boarded guest should have an inactive root until wave cleanup.");
                    Assert.That(ship.gameObject.activeSelf, Is.False);
                    Assert.That(controller.SpeedMultiplier, Is.EqualTo(1));
                    Assert.That(results.Result?.WaveNumber, Is.EqualTo(wave));
                    Assert.That(controller.TryConfirmResult(), Is.True);
                }

                Assert.That(seatedPoses, Is.EquivalentTo(new[]
                {
                    BuildingGuestSeats.GuestPose.Table,
                    BuildingGuestSeats.GuestPose.Lounger,
                    BuildingGuestSeats.GuestPose.Floatie,
                }));
                Assert.That(boardingCapacities.Count, Is.GreaterThan(1));
                Assert.That(sawDirectDuringService, Is.True, "Arriving guests should be able to join an active boarding group directly.");
                Assert.That(sawCrowdedGuestSkipEntrance, Is.True, "A crowded return should send guests to the boat before they stop at the beach entrance.");
                Assert.That(visitedSpots.Count, Is.GreaterThan(boardingSpots.Length));
            }
            finally
            {
                Time.captureDeltaTime = previousCaptureDelta;
            }

            yield return new ExitPlayMode();
        }



        private static void CheckGuestSeatAvailability()
        {
            var buildings = Object.FindObjectsByType<BuildingGuestSeats>(FindObjectsSortMode.None);
            Assert.That(buildings, Has.Length.EqualTo(3));
            var applyLevel = typeof(BuildingGuestSeats).GetMethod("ApplyLevel", PrivateInstance);
            var reserve = typeof(BuildingGuestSeats).GetMethod("ReserveFreeSeat", PrivateInstance);
            var release = typeof(BuildingGuestSeats.Seat).GetMethod("Release", PrivateInstance);
            var catalogField = typeof(ServiceBuildingBehaviour).GetField("Catalog", PrivateInstance);
            var randomState = UnityEngine.Random.state;
            try
            {
                foreach (var building in buildings)
                {
                    var serviceBuilding = building.GetComponent<ServiceBuildingBehaviour>();
                    var catalog = (BuildingCatalog)catalogField.GetValue(serviceBuilding);
                    var definition = catalog.GetBuilding(building.GetComponent<ServiceDestination>().Service);
                    for (int level = 1; level <= definition.MaxLevel; level++)
                    {
                        applyLevel.Invoke(building, new object[] { level });
                        var held = new HashSet<BuildingGuestSeats.Seat>();
                        int capacity = definition.GetSeatsForLevel(level);
                        for (int i = 0; i < capacity; i++)
                        {
                            var seat = (BuildingGuestSeats.Seat)reserve.Invoke(building, null);
                            Assert.That(seat, Is.Not.Null);
                            Assert.That(held.Add(seat), Is.True, "An approaching guest already owns this seat.");
                        }

                        Assert.That(reserve.Invoke(building, null), Is.Null);
                        foreach (var seat in held)
                            release.Invoke(seat, null);
                    }

                    applyLevel.Invoke(building, new object[] { serviceBuilding.Building.CurrentLevel });
                }
            }
            finally
            {
                UnityEngine.Random.state = randomState;
            }
        }


        private static void CheckBoardingSpots((Vector3 Aisle, Vector3 Position)[] spots)
        {
            var scenery = new List<Renderer>(GameObject.Find("Environment").GetComponentsInChildren<Renderer>());
            scenery.AddRange(GameObject.Find("Buildings").GetComponentsInChildren<Renderer>());
            Assert.That(spots, Has.Length.EqualTo(6));

            foreach (var entry in spots)
            {
                Vector3 spot = entry.Position;
                CheckGround(spot);
                CheckGround(entry.Aisle);

                foreach (Renderer renderer in scenery)
                {
                    Bounds bounds = renderer.bounds;
                    bounds.Expand(new Vector3(0.34f, 0f, 0.34f));
                    Assert.That(renderer.enabled && bounds.Contains(spot + Vector3.up * 0.20f), Is.False,
                        $"Boarding spot {spot} intersects {renderer.name}.");
                }
            }
        }


        private static void CheckGround(Vector3 point)
        {
            Assert.That(Physics.Raycast(point + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 0.65f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True, $"No ground at {point}.");
            Assert.That(hit.collider.name, Is.EqualTo("Island").Or.EqualTo("Grass"), $"Unexpected ground at {point}.");
            Assert.That(point.y, Is.EqualTo(hit.point.y).Within(0.01f));
        }

    }
}
