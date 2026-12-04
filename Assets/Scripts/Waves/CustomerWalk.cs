using System;
using System.Collections;

using ResortEmpire.Buildings;
using ResortEmpire.Requests;
using UnityEngine;

namespace ResortEmpire.Waves
{
    [DisallowMultipleComponent]
    public sealed class CustomerWalk : MonoBehaviour
    {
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


        internal bool IsAshore { get; private set; }

        internal bool IsAtBuilding { get; private set; }
        internal bool IsReturning { get; private set; }

        internal long RequestId { get; private set; }

        internal bool IsOnQueueLane { get; private set; }

        internal double? WaitingSinceSeconds { get; private set; }

        internal bool IsAtQueueSlot => IsOnQueueLane && _queueSlot != null
            && (transform.position - _queueSlot.position).sqrMagnitude <= 0.0001f;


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
            StartCoroutine(FollowRoute(shore, shoreAccess, spot, onAshore, onReady));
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


        private IEnumerator FollowRoute(Vector3 shore, Vector3? shoreAccess, ShoreWaitingArea.Spot spot,
            Action<CustomerWalk> onAshore, Action<CustomerWalk> onReady)
        {
            SetWalking(true);
            yield return MoveTo(shore);
            IsAshore = true;
            onAshore(this);
            if (_queueSlot == null)
                onReady(this);

            if (spot != null && _queueSlot == null)
            {
                Vector3 sideOffset = spot.SideOffset;
                if (shoreAccess.HasValue)
                    yield return MoveTo(shoreAccess.Value + sideOffset);

                yield return MoveTo(spot.Access);
                yield return MoveTo(spot.Position);
                yield return WaitOnShore(spot.Position, () => _queueSlot == null);
                yield return MoveTo(spot.Access);
                if (shoreAccess.HasValue && _approach != null)
                {
                    Vector3 entry = _approach[0];
                    yield return MoveTo(new Vector3(spot.Access.x, entry.y, spot.Access.z) - sideOffset
                        + (entry - shoreAccess.Value));
                }
            }
            else if (_approach != null)
            {
                yield return MoveTo(_approach[0]);
            }
            else if (shoreAccess.HasValue)
            {
                yield return MoveTo(shoreAccess.Value);
            }

            if (spot != null)
                spot.InUse = false;

            SetWalking(true);
            if (_approach != null)
            {
                for (int i = 1; i < _approach.Length; i++)
                    yield return MoveTo(_approach[i]);
            }
            else
            {
                for (int i = 0; i < _path.Length - 1; i++)
                    yield return MoveTo(_path[i].position);
            }

            SetWalking(false);
            while (_wave.State == WaveState.WavePaused || !_queue.CanEnterLane(this))
                yield return null;

            IsOnQueueLane = true;
            yield return FollowQueue();

            SetWalking(true);
            if (_serviceApproach != null)
            {
                foreach (Vector3 point in _serviceApproach)
                    yield return MoveTo(point);
            }
            else
            {
                yield return MoveTo(_path[^1].position);
                yield return MoveTo(_servicePoint.position);
            }

            IsAtBuilding = true;
            IsOnQueueLane = false;
            _queue.ReleaseEntrance(this);
            _guestSeat = _queue.ReserveGuestSeat();
            if (_guestSeat == null)
            {
                Animator.gameObject.SetActive(false);
                yield break;
            }

            BuildingGuestSeats.Seat seat = _guestSeat;
            foreach (Transform waypoint in seat.Path)
            {
                yield return MoveTo(waypoint.position, stopOnReturn: true);
                if (IsReturning)
                    yield break;

                _guestSeatWaypointsReached++;
            }

            yield return MoveTo(seat.Approach.position, stopOnReturn: true);
            while (!IsReturning && _wave.State == WaveState.WavePaused)
                yield return null;

            if (IsReturning)
                yield break;

            Transform pose = seat.Pose;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            SetWalking(false);
            Animator.SetInteger(ServicePose, (int)seat.Type);
            _seated = true;
        }


        private void ReleaseGuestSeat()
        {
            _guestSeat?.Release();
            _guestSeat = null;
        }


        internal void BeginReturn(Vector3[] queueBypass, Vector3[] returnPath, Vector3? beachEntrance,
            Func<CustomerWalk, Vector3?, IEnumerator> waitForBoardingSpot)
        {
            IsReturning = true;
            if (_seated)
            {
                Transform approach = _guestSeat.Approach;
                transform.SetPositionAndRotation(approach.position, approach.rotation);
                Animator.SetInteger(ServicePose, (int)BuildingGuestSeats.GuestPose.Standing);
                _seated = false;
            }

            BuildingGuestSeats.Seat seat = _guestSeat;
            ReleaseGuestSeat();
            StartCoroutine(FollowReturn(queueBypass, returnPath, beachEntrance, waitForBoardingSpot, seat));
        }


        private IEnumerator FollowReturn(Vector3[] queueBypass, Vector3[] returnPath, Vector3? beachEntrance,
            Func<CustomerWalk, Vector3?, IEnumerator> waitForBoardingSpot, BuildingGuestSeats.Seat seat)
        {
            if (seat != null)
            {
                SetWalking(true);
                for (int i = _guestSeatWaypointsReached - 1; i >= 0; i--)
                    yield return MoveTo(seat.Path[i].position);

                yield return MoveTo(_servicePoint.position);
                SetWalking(false);
            }

            _queue.EnqueueExit(this);
            while (_wave.State == WaveState.WavePaused || !_queue.TryEnterExit(this))
                yield return null;

            IsAtBuilding = false;
            Animator.gameObject.SetActive(true);
            SetWalking(true);

            if (_serviceApproach != null)
            {
                for (int i = _serviceApproach.Length - 2; i >= 0; i--)
                    yield return MoveTo(_serviceApproach[i]);
            }
            else
            {
                yield return MoveTo(_path[^1].position);
            }

            yield return MoveTo(queueBypass[0]);
            _queue.ReleaseEntrance(this);
            for (int i = 1; i < queueBypass.Length; i++)
                yield return MoveTo(queueBypass[i]);

            foreach (Vector3 point in returnPath)
                yield return MoveTo(point);

            yield return waitForBoardingSpot(this, beachEntrance);
        }


        internal IEnumerator FollowBeachQueue(Vector3 entrance, Func<float> distanceFromEntrance)
        {
            Vector3 start = transform.position;
            bool walking = true;
            float distance;
            while ((distance = distanceFromEntrance()) >= 0f)
            {
                Vector3 destination = Vector3.MoveTowards(entrance, start, distance);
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
            _boardingWait = StartCoroutine(WalkToBoardingSpotRoutine(access, aisle, spot, onReady));
        }


        private IEnumerator WalkToBoardingSpotRoutine(Vector3[] access, Vector3 aisle, Vector3 spot, Action onReady)
        {
            SetWalking(true);
            foreach (Vector3 point in access)
                yield return MoveTo(point);

            yield return MoveTo(aisle);
            yield return MoveTo(spot);
            onReady();

            yield return WaitOnShore(spot, () => true, pauseRange: new Vector2(1f, 2.3f));
        }


        internal IEnumerator WalkAboard(Vector3? aisle, Vector3[] access, Vector3 shore, Vector3 deck, Action onRampEntry)
        {
            SetWalking(true);
            if (aisle.HasValue)
            {
                StopCoroutine(_boardingWait);
                _boardingWait = null;
                yield return MoveTo(aisle.Value);
                for (int i = access.Length - 1; i > 0; i--)
                    yield return MoveTo(access[i]);
            }

            yield return MoveTo(access[0], aisle.HasValue ? 1f : DirectBoardingSpeed);
            onRampEntry?.Invoke();
            yield return MoveTo(shore);
            yield return MoveTo(deck);
            IsAshore = false;
        }


        private IEnumerator WaitOnShore(Vector3 home, Func<bool> isWaiting, Vector2? pauseRange = null)
        {
            Vector2 delay = pauseRange ?? new Vector2(1.5f, 4f);
            while (isWaiting())
            {
                SetWalking(false);
                double nextWalk = _wave.ElapsedSeconds + UnityEngine.Random.Range(delay.x, delay.y);
                while (isWaiting() && _wave.ElapsedSeconds < nextWalk)
                    yield return null;

                if (!isWaiting())
                    break;

                Vector2 offset = UnityEngine.Random.insideUnitCircle * ShoreWaitingArea.WanderRadius;
                SetWalking(true);
                yield return MoveTo(home + new Vector3(offset.x, 0f, offset.y), 0.38f);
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
