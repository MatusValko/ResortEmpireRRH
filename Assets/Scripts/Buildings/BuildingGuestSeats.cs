using System;

using UnityEngine;

namespace ResortEmpire.Buildings
{
    [DisallowMultipleComponent]
    public sealed class BuildingGuestSeats : MonoBehaviour
    {
        public enum GuestPose { Standing, Table, Lounger, Floatie }

        [Serializable]
        public sealed class Seat
        {
            [SerializeField] private Transform[] Waypoints = Array.Empty<Transform>();

            [SerializeField] private Transform ApproachPoint;

            [SerializeField] private Transform PosePoint;

            [SerializeField] private GuestPose PoseType;


            private bool _reserved;


            internal Transform[] Path => Waypoints;

            internal Transform Approach => ApproachPoint;

            internal Transform Pose => PosePoint;

            internal GuestPose Type => PoseType;

            internal bool Available => !_reserved && ApproachPoint != null && PosePoint != null
                && PosePoint.gameObject.activeInHierarchy;

            internal void Reserve() => _reserved = true;


            internal void Release() => _reserved = false;
        }

        [SerializeField] private Transform FurnitureRoot;

        [SerializeField] private GameObject[] LevelTwoFurniture = Array.Empty<GameObject>();

        [SerializeField] private GameObject[] LevelThreeFurniture = Array.Empty<GameObject>();

        [SerializeField] private Seat[] Seats = Array.Empty<Seat>();


        private int _visibleLevel;


        internal Transform Furniture => FurnitureRoot;


        internal int IndexOf(Seat seat) => seat != null ? Array.IndexOf(Seats, seat) : -1;


        internal Seat FindSeat(int index) => index >= 0 && index < Seats.Length ? Seats[index] : null;


        internal void ApplyLevel(int level)
        {
            if (_visibleLevel == level)
                return;

            _visibleLevel = level;
            SetFurnitureActive(LevelTwoFurniture, level >= 2);
            SetFurnitureActive(LevelThreeFurniture, level >= 3);
        }


        internal Seat ReserveFreeSeat()
        {
            Seat selected = null;
            int available = 0;
            foreach (Seat seat in Seats)
            {
                if (!seat.Available)
                    continue;

                available++;
                if (UnityEngine.Random.Range(0, available) == 0)
                    selected = seat;
            }

            selected?.Reserve();
            return selected;
        }


        private static void SetFurnitureActive(GameObject[] furniture, bool active)
        {
            foreach (GameObject item in furniture)
            {
                if (item != null)
                    item.SetActive(active);
            }
        }
    }
}
