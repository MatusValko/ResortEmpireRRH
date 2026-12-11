using System;
using System.Collections;
using System.Collections.Generic;

using ResortEmpire.Appearance;
using ResortEmpire.Buildings;
using ResortEmpire.Requests;
using UnityEngine;

namespace ResortEmpire.Waves
{
    [DisallowMultipleComponent]
    public sealed class CustomerWalk : MonoBehaviour
    {
        internal enum JourneyPhase
        {
            Inbound, StagingApproach, StagingWait, StagingExit, ShoreAccess, Approach, Lane, ServiceApproach,
            Seat, AtService, ReturnSeat, ReturnExit, ReturnPath, BeachQueue, BoardingSpot, BoardingWait,
            Boarding, Boarded
        }


        [Serializable]
        internal sealed class Snapshot
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public long RequestId;
            public JourneyPhase Phase;
            public int Step;
            public int ShoreSpot;
            public int Seat;
            public int SeatWaypoints;
            public bool Seated;
            public bool IsAshore;
            public bool IsAtBuilding;
            public bool IsOnQueueLane;
            public bool HasWaitingTime;
            public double WaitingSince;
            public double WanderUntil;
            public bool HasWanderTarget;
            public Vector3 WanderTarget;
            public Vector3 BeachOrigin;
            public bool HasBeachOrigin;
            public AppearanceData Appearance;
        }


        [SerializeField] private Animator Animator;

        [SerializeField, Min(0.1f)] private float MoveSpeed = 2f;

        [SerializeField, Min(1f)] private float RotationSpeed = 720f;


        private static readonly int Idle = UnityEngine.Animator.StringToHash("Idle");
        private static readonly int Walk = UnityEngine.Animator.StringToHash("Walk");

        private static readonly int ServicePose = UnityEngine.Animator.StringToHash("ServicePose");

        private const float DirectBoardingSpeed = 1.25f;

        private IWaveContext _wave;

        private Transform[] _path;

        private Vector3[] _approach;

        private Vector3[] _serviceApproach;

        private BuildingQueue _queue;

        private Transform _queueSlot;

        private Transform _servicePoint;

        private BuildingGuestSeats.Seat _guestSeat;

        private int _guestSeatWaypointsReached;

        private bool _seated;

        private Coroutine _boardingWait;

        private Coroutine _arrivalWalk;

        private JourneyPhase _phase;

        private int _step;

        private ShoreWaitingArea.Spot _shoreSpot;

        private BuildingGuestSeats.Seat _returnSeat;

        private double _wanderUntil;

        private bool _hasWanderTarget;

        private Vector3 _wanderTarget;

        private Vector3 _beachOrigin;

        private bool _hasBeachOrigin;


        internal bool IsAshore { get; private set; }

        internal bool IsAtBuilding { get; private set; }
        internal bool IsReturning { get; private set; }

        internal long RequestId { get; private set; }

        internal bool IsOnQueueLane { get; private set; }

        internal double? WaitingSinceSeconds { get; private set; }

        internal bool IsAtQueueSlot => IsOnQueueLane && _queueSlot != null
            && (transform.position - _queueSlot.position).sqrMagnitude <= 0.0001f;

        internal JourneyPhase Phase => _phase;

        internal int Step => _step;


        internal Snapshot Capture(ShoreWaitingArea shore, BuildingGuestSeats seats) => new()
        {
            Position = transform.position,
            Rotation = transform.rotation,
            RequestId = RequestId,
            Phase = _phase,
            Step = _step,
            ShoreSpot = shore.IndexOf(_shoreSpot),
            Seat = seats != null ? seats.IndexOf(_guestSeat ?? _returnSeat) : -1,
            SeatWaypoints = _guestSeatWaypointsReached,
            Seated = _seated,
            IsAshore = IsAshore,
            IsAtBuilding = IsAtBuilding,
            IsOnQueueLane = IsOnQueueLane,
            HasWaitingTime = WaitingSinceSeconds.HasValue,
            WaitingSince = WaitingSinceSeconds.GetValueOrDefault(),
            WanderUntil = _wanderUntil,
            HasWanderTarget = _hasWanderTarget,
            WanderTarget = _wanderTarget,
            BeachOrigin = _beachOrigin,
            HasBeachOrigin = _hasBeachOrigin,
            Appearance = GetComponent<NpcAppearance>()?.Capture()
        };


        internal void Restore(Snapshot snapshot, IWaveContext wave, ShoreWaitingArea shore,
            BuildingGuestSeats.Seat seat, Transform servicePoint)
        {
            _wave = wave;
            _phase = snapshot.Phase;
            _step = snapshot.Step;
            _shoreSpot = shore.FindSpot(snapshot.ShoreSpot);
            _guestSeatWaypointsReached = snapshot.SeatWaypoints;
            _seated = snapshot.Seated;
            RequestId = snapshot.RequestId;
            IsAshore = snapshot.IsAshore;
            IsAtBuilding = snapshot.IsAtBuilding;
            IsOnQueueLane = snapshot.IsOnQueueLane;
            IsReturning = _phase >= JourneyPhase.ReturnSeat;
            WaitingSinceSeconds = snapshot.HasWaitingTime ? snapshot.WaitingSince : null;
            _wanderUntil = snapshot.WanderUntil;
            _hasWanderTarget = snapshot.HasWanderTarget;
            _wanderTarget = snapshot.WanderTarget;
            _beachOrigin = snapshot.BeachOrigin;
            _hasBeachOrigin = snapshot.HasBeachOrigin;
            GetComponent<NpcAppearance>()?.Apply(snapshot.Appearance);

            if (_phase >= JourneyPhase.ServiceApproach)
                _servicePoint = servicePoint;

            if (_phase is JourneyPhase.Seat or JourneyPhase.AtService)
            {
                _guestSeat = seat;
                _guestSeat?.Reserve();
                if (_seated && seat != null)
                    Animator.SetInteger(ServicePose, (int)seat.Type);
                else if (_phase == JourneyPhase.AtService && seat == null)
                    Animator.gameObject.SetActive(false);
            }
            else if (_phase == JourneyPhase.ReturnSeat)
            {
                _returnSeat = seat;
            }

            if (_phase == JourneyPhase.Boarded)
                gameObject.SetActive(false);
        }


        private void Update()
        {
            if (_wave != null && Animator != null && Animator.isActiveAndEnabled)
                Animator.speed = _wave.SimulationSpeed;
        }


        private void OnDisable()
        {
            ReleaseGuestSeat();
        }


        internal void Begin(IWaveContext wave, Vector3 shore, Vector3? shoreAccess, ShoreWaitingArea.Spot spot,
            Action<CustomerWalk> onAshore, Action<CustomerWalk> onReady)
        {
            _wave = wave;
            _shoreSpot = spot;
            ResumeInbound(shore, shoreAccess, onAshore, onReady);
        }


        internal void SendToBuilding(long requestId, Transform[] path, BuildingQueue queue,
            Vector3[] approach, Vector3[] serviceApproach)
        {
            RequestId = requestId;
            _path = path;
            _queue = queue;
            _approach = approach;
            _serviceApproach = serviceApproach;
        }


        internal void MoveToQueueSlot(Transform slot)
        {
            _queueSlot = slot;
        }


        internal void GoToServicePoint(Transform servicePoint)
        {
            _servicePoint = servicePoint;
            _queueSlot = null;
            WaitingSinceSeconds = null;
        }


        internal void ResumeInbound(Vector3 shore, Vector3? shoreAccess, Action<CustomerWalk> onAshore,
            Action<CustomerWalk> onReady)
        {
            _arrivalWalk = StartCoroutine(FollowRoute(shore, shoreAccess, onAshore, onReady));
        }


        private IEnumerator FollowRoute(Vector3 shore, Vector3? shoreAccess, Action<CustomerWalk> onAshore,
            Action<CustomerWalk> onReady)
        {
            if (_phase == JourneyPhase.Inbound)
            {
                SetWalking(true);
                yield return MoveTo(shore);
                IsAshore = true;
                onAshore(this);
                if (_queueSlot == null)
                    onReady(this);

                SetPhase(_shoreSpot != null && _queueSlot == null ? JourneyPhase.StagingApproach : JourneyPhase.ShoreAccess);
            }

            if (_phase == JourneyPhase.StagingApproach)
            {
                var points = new List<Vector3>(3);
                if (shoreAccess.HasValue)
                    points.Add(shoreAccess.Value + _shoreSpot.SideOffset);

                points.Add(_shoreSpot.Access);
                points.Add(_shoreSpot.Position);
                yield return WalkPoints(points);
                SetPhase(JourneyPhase.StagingWait);
            }

            if (_phase == JourneyPhase.StagingWait)
            {
                yield return WaitOnShore(_shoreSpot.Position, () => _queueSlot == null);
                SetPhase(JourneyPhase.StagingExit);
            }

            if (_phase == JourneyPhase.StagingExit)
            {
                var points = new List<Vector3>(2) { _shoreSpot.Access };
                if (shoreAccess.HasValue && _approach != null)
                {
                    Vector3 entry = _approach[0];
                    points.Add(new Vector3(_shoreSpot.Access.x, entry.y, _shoreSpot.Access.z)
                        - _shoreSpot.SideOffset + (entry - shoreAccess.Value));
                }

                yield return WalkPoints(points);
                ReleaseShoreSpot();
                SetPhase(JourneyPhase.Approach);
                if (_approach != null)
                    _step = 1;
            }

            if (_phase == JourneyPhase.ShoreAccess)
            {
                if (_approach == null && shoreAccess.HasValue)
                    yield return MoveTo(shoreAccess.Value);

                SetPhase(JourneyPhase.Approach);
            }

            if (_phase == JourneyPhase.Approach)
            {
                ReleaseShoreSpot();
                SetWalking(true);
                if (_approach != null)
                {
                    yield return WalkPoints(_approach);
                }
                else
                {
                    while (_step < _path.Length - 1)
                    {
                        yield return MoveTo(_path[_step].position);
                        _step++;
                    }
                }

                SetWalking(false);
                while (_wave.State == WaveState.WavePaused || !_queue.CanEnterLane(this))
                    yield return null;

                IsOnQueueLane = true;
                SetPhase(JourneyPhase.Lane);
            }

            if (_phase == JourneyPhase.Lane)
            {
                yield return FollowQueue();
                SetPhase(JourneyPhase.ServiceApproach);
            }

            if (_phase == JourneyPhase.ServiceApproach)
            {
                SetWalking(true);
                yield return WalkPoints(_serviceApproach ?? new[] { _path[^1].position, _servicePoint.position });

                IsAtBuilding = true;
                IsOnQueueLane = false;
                _queue.ReleaseEntrance(this);
                _guestSeat = _queue.ReserveGuestSeat();
                SetPhase(_guestSeat == null ? JourneyPhase.AtService : JourneyPhase.Seat);
                if (_guestSeat == null)
                {
                    Animator.gameObject.SetActive(false);
                    yield break;
                }
            }

            if (_phase == JourneyPhase.Seat)
            {
                BuildingGuestSeats.Seat seat = _guestSeat;
                while (_guestSeatWaypointsReached < seat.Path.Length)
                {
                    yield return MoveTo(seat.Path[_guestSeatWaypointsReached].position);
                    _guestSeatWaypointsReached++;
                }

                yield return MoveTo(seat.Approach.position);
                while (_wave.State == WaveState.WavePaused)
                    yield return null;

                Transform pose = seat.Pose;
                transform.SetPositionAndRotation(pose.position, pose.rotation);
                SetWalking(false);
                Animator.SetInteger(ServicePose, (int)seat.Type);
                _seated = true;
                SetPhase(JourneyPhase.AtService);
            }

            _arrivalWalk = null;
        }


        private void ReleaseShoreSpot()
        {
            if (_shoreSpot != null)
                _shoreSpot.InUse = false;

            _shoreSpot = null;
        }


        private IEnumerator WalkPoints(IReadOnlyList<Vector3> points, int first = 0, float speed = 1f)
        {
            if (_step < first)
                _step = first;

            while (_step < points.Count)
            {
                yield return MoveTo(points[_step], speed);
                _step++;
            }
        }


        private void SetPhase(JourneyPhase phase)
        {
            _phase = phase;
            _step = 0;
            _wanderUntil = 0d;
            _hasWanderTarget = false;
        }


        private void ReleaseGuestSeat()
        {
            _guestSeat?.Release();
            _guestSeat = null;
        }


        internal void BeginReturn(Vector3[] queueBypass, Vector3[] returnPath, Vector3? beachEntrance,
            Func<CustomerWalk, Vector3?, IEnumerator> waitForBoardingSpot)
        {
            if (_arrivalWalk != null)
            {
                StopCoroutine(_arrivalWalk);
                _arrivalWalk = null;
            }

            IsReturning = true;
            if (_seated)
            {
                Transform approach = _guestSeat.Approach;
                transform.SetPositionAndRotation(approach.position, approach.rotation);
                Animator.SetInteger(ServicePose, (int)BuildingGuestSeats.GuestPose.Standing);
                _seated = false;
            }

            _returnSeat = _guestSeat;
            ReleaseGuestSeat();
            SetPhase(JourneyPhase.ReturnSeat);
            ResumeReturn(queueBypass, returnPath, beachEntrance, waitForBoardingSpot);
        }


        internal void ResumeReturn(Vector3[] queueBypass, Vector3[] returnPath, Vector3? beachEntrance,
            Func<CustomerWalk, Vector3?, IEnumerator> waitForBoardingSpot)
        {
            StartCoroutine(FollowReturn(queueBypass, returnPath, beachEntrance, waitForBoardingSpot));
        }


        private IEnumerator FollowReturn(Vector3[] queueBypass, Vector3[] returnPath, Vector3? beachEntrance,
            Func<CustomerWalk, Vector3?, IEnumerator> waitForBoardingSpot)
        {
            if (_phase == JourneyPhase.ReturnSeat)
            {
                if (_returnSeat != null)
                {
                    SetWalking(true);
                    while (_step < _guestSeatWaypointsReached)
                    {
                        yield return MoveTo(_returnSeat.Path[_guestSeatWaypointsReached - 1 - _step].position);
                        _step++;
                    }

                    yield return MoveTo(_servicePoint.position);
                    SetWalking(false);
                }

                _returnSeat = null;
                _queue.EnqueueExit(this);
                SetPhase(JourneyPhase.ReturnExit);
            }

            if (_phase == JourneyPhase.ReturnExit)
            {
                while (_wave.State == WaveState.WavePaused || !_queue.TryEnterExit(this))
                    yield return null;

                IsAtBuilding = false;
                Animator.gameObject.SetActive(true);
                SetWalking(true);
                SetPhase(JourneyPhase.ReturnPath);
            }

            if (_phase == JourneyPhase.ReturnPath)
            {
                var points = new List<Vector3>();
                if (_serviceApproach != null)
                {
                    for (int i = _serviceApproach.Length - 2; i >= 0; i--)
                        points.Add(_serviceApproach[i]);
                }
                else
                {
                    points.Add(_path[^1].position);
                }

                points.AddRange(queueBypass);
                points.AddRange(returnPath);
                while (_step < points.Count)
                {
                    yield return MoveTo(points[_step]);
                    if (_step == points.Count - returnPath.Length - queueBypass.Length)
                        _queue.ReleaseEntrance(this);

                    _step++;
                }

                SetPhase(JourneyPhase.BeachQueue);
                yield return waitForBoardingSpot(this, beachEntrance);
            }
        }


        internal IEnumerator FollowBeachQueue(Vector3 entrance, Func<float> distanceFromEntrance)
        {
            if (!_hasBeachOrigin)
            {
                _beachOrigin = transform.position;
                _hasBeachOrigin = true;
            }

            bool walking = true;
            float distance;
            while ((distance = distanceFromEntrance()) >= 0f)
            {
                Vector3 destination = Vector3.MoveTowards(entrance, _beachOrigin, distance);
                bool moving = (destination - transform.position).sqrMagnitude > 0.0001f;
                if (moving != walking)
                {
                    SetWalking(moving);
                    walking = moving;
                }

                if (moving && _wave.State == WaveState.WaveActive)
                    StepTowards(destination);

                yield return null;
            }
        }


        internal void WalkToBoardingSpot(Vector3[] access, Vector3 aisle, Vector3 spot, Action onReady)
        {
            SetPhase(JourneyPhase.BoardingSpot);
            ResumeBoardingSpot(access, aisle, spot, onReady);
        }


        internal void ResumeBoardingSpot(Vector3[] access, Vector3 aisle, Vector3 spot, Action onReady)
        {
            _boardingWait = StartCoroutine(WalkToBoardingSpotRoutine(access, aisle, spot, onReady));
        }


        private IEnumerator WalkToBoardingSpotRoutine(Vector3[] access, Vector3 aisle, Vector3 spot, Action onReady)
        {
            if (_phase == JourneyPhase.BoardingSpot)
            {
                SetWalking(true);
                var points = new List<Vector3>(access) { aisle, spot };
                yield return WalkPoints(points);
                SetPhase(JourneyPhase.BoardingWait);
                onReady();
            }

            yield return WaitOnShore(spot, () => true, pauseRange: new Vector2(1f, 2.3f));
        }


        internal IEnumerator WalkAboard(Vector3? aisle, Vector3[] access, Vector3 shore, Vector3 deck, Action onRampEntry)
        {
            if (_phase == JourneyPhase.Boarded)
                yield break;

            PrepareBoarding();
            SetWalking(true);
            var points = new List<Vector3>();
            if (aisle.HasValue)
            {
                points.Add(aisle.Value);
                for (int i = access.Length - 1; i > 0; i--)
                    points.Add(access[i]);
            }

            points.Add(access[0]);
            int ramp = points.Count - 1;
            points.Add(shore);
            points.Add(deck);
            while (_step < points.Count)
            {
                yield return MoveTo(points[_step], _step == ramp && !aisle.HasValue ? DirectBoardingSpeed : 1f);
                if (_step == ramp)
                    onRampEntry?.Invoke();

                _step++;
            }

            IsAshore = false;
            SetPhase(JourneyPhase.Boarded);
        }


        internal void PrepareBoarding()
        {
            if (_phase is JourneyPhase.Boarding or JourneyPhase.Boarded)
                return;

            if (_boardingWait != null)
            {
                StopCoroutine(_boardingWait);
                _boardingWait = null;
            }

            SetPhase(JourneyPhase.Boarding);
        }


        private IEnumerator WaitOnShore(Vector3 home, Func<bool> isWaiting, Vector2? pauseRange = null)
        {
            Vector2 delay = pauseRange ?? new Vector2(1.5f, 4f);
            while (isWaiting())
            {
                if (!_hasWanderTarget)
                {
                    SetWalking(false);
                    if (_wanderUntil == 0d)
                        _wanderUntil = _wave.ElapsedSeconds + UnityEngine.Random.Range(delay.x, delay.y);

                    while (isWaiting() && _wave.ElapsedSeconds < _wanderUntil)
                        yield return null;

                    if (!isWaiting())
                        break;

                    Vector2 offset = UnityEngine.Random.insideUnitCircle * ShoreWaitingArea.WanderRadius;
                    _wanderTarget = home + new Vector3(offset.x, 0f, offset.y);
                    _hasWanderTarget = true;
                }

                SetWalking(true);
                yield return MoveTo(_wanderTarget, 0.38f);
                _hasWanderTarget = false;
                _wanderUntil = 0d;
            }

            SetWalking(true);
            yield return MoveTo(home, 0.65f);
        }


        private IEnumerator FollowQueue()
        {
            bool walking = false;
            while (_servicePoint == null)
            {
                bool paused = _wave.State == WaveState.WavePaused;
                if (!paused)
                {
                    bool moving = !IsAtQueueSlot;
                    if (moving != walking)
                    {
                        SetWalking(moving);
                        walking = moving;
                    }

                    if (moving)
                    {
                        StepTowards(_queueSlot.position);
                    }
                    else
                    {
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, _queueSlot.rotation,
                            RotationSpeed * _wave.SimulationDeltaSeconds);
                        WaitingSinceSeconds ??= _wave.ElapsedSeconds;
                    }
                }

                yield return null;
            }
        }


        private IEnumerator MoveTo(Vector3 destination, float speedMultiplier = 1f, bool stopOnReturn = false)
        {
            while ((destination - transform.position).sqrMagnitude > 0.0001f)
            {
                if (stopOnReturn && IsReturning)
                    yield break;

                bool paused = _wave.State == WaveState.WavePaused;
                if (!paused)
                    StepTowards(destination, speedMultiplier);

                yield return null;
            }

            if (!stopOnReturn || !IsReturning)
                transform.position = destination;
        }


        private void StepTowards(Vector3 destination, float speedMultiplier = 1f)
        {
            float deltaSeconds = _wave.SimulationDeltaSeconds;
            Vector3 direction = destination - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
            {
                Quaternion target = Quaternion.LookRotation(direction);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, RotationSpeed * deltaSeconds);
            }

            transform.position = Vector3.MoveTowards(transform.position, destination, MoveSpeed * speedMultiplier * deltaSeconds);
        }


        private void SetWalking(bool walking)
        {
            Animator.SetBool(Idle, !walking);
            Animator.SetBool(Walk, walking);
        }
    }
}
