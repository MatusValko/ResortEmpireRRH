using System;

using ResortEmpire.Services;
using UnityEngine;

namespace ResortEmpire.Vip
{
    [CreateAssetMenu(fileName = "VipVisitSettings", menuName = "Resort Empire/VIP Visit Settings")]
    public sealed class VipVisitSettings : ScriptableObject
    {
        [SerializeField, Min(1)] private int SuccessfulWavesRequired = 3;

        [SerializeField] private VipCatalog Catalog;

        [SerializeField, Min(1)] private int SuccessfulWavesBetweenVisits = 1;

        [SerializeField] private VipStaffPrices StaffPrices = new();

        [SerializeField, Min(1f)] private float DurationSeconds = 90f;

        [SerializeField, Min(0)] private int BaseCoins = 2500;

        [SerializeField, Min(0)] private int StartingMaterials = 1;

        [SerializeField, Min(1)] private int MaterialRefillCoins = 30;

        [SerializeField, Min(0)] private int BonusCoins = 150;

        [SerializeField, Min(0)] private int PerfectStayBonusCoins;

        [Tooltip("Trial roster used until the MVP staff hiring system is available.")]
        [SerializeField] private bool ChefAvailable = true;

        [SerializeField] private VipRequestTuning RequestTuning = new();


        internal VipVisit CreateVisit(VipServiceRegistry registry = null)
        {
            if (Catalog != null && Catalog.GuestCount > 0)
                return new VipVisit(Mathf.Max(1, SuccessfulWavesRequired), Mathf.Max(1, SuccessfulWavesBetweenVisits),
                    Mathf.Max(0, StartingMaterials), Mathf.Max(1, MaterialRefillCoins),
                    RequestTuning ?? new VipRequestTuning(), Catalog, registry, StaffPrices ?? new VipStaffPrices());

            float duration = float.IsFinite(DurationSeconds) ? Mathf.Max(1f, DurationSeconds) : 1f;
            return new VipVisit(Mathf.Max(1, SuccessfulWavesRequired), duration, Mathf.Max(0, BaseCoins),
                Mathf.Max(0, StartingMaterials), Mathf.Max(1, MaterialRefillCoins), Mathf.Max(0, BonusCoins), ChefAvailable,
                Mathf.Max(0, PerfectStayBonusCoins), RequestTuning ?? new VipRequestTuning());
        }
    }

    [Serializable]
    internal sealed class VipRequestTuning
    {
        [SerializeField, Min(0.1f)] private float RestaurantDurationSeconds = 14f;

        [SerializeField, Min(0.1f)] private float BeachBarDurationSeconds = 12f;

        [SerializeField, Min(0.1f)] private float PoolBonusDurationSeconds = 16f;

        [SerializeField, Range(0, 99)] private int MissingReadinessQualityCap = 60;

        [SerializeField, Range(1, 99)] private int QualityBoostPoints = 20;

        [SerializeField, Range(1, 99)] private int SpeedUpReductionPercent = 50;

        [SerializeField, Min(1)] private int BoostEnergyCost = 3;


        internal int QualityCap => Mathf.Clamp(MissingReadinessQualityCap, 0, 99);
        internal int QualityIncrease => Mathf.Clamp(QualityBoostPoints, 1, 99);
        internal float SpeedMultiplier => (100 - Mathf.Clamp(SpeedUpReductionPercent, 1, 99)) / 100f;
        internal int EnergyCost => Mathf.Max(1, BoostEnergyCost);


        internal VipRequest[] CreateRequests()
        {
            return new VipRequest[]
            {
                new("Degustácia v reštaurácii", ServiceType.Food, ValidDuration(RestaurantDurationSeconds),
                    usesMaterials: true, staffRole: VipStaffRole.Chef),
                new("Nápoje v Beach Bare", ServiceType.Drinks, ValidDuration(BeachBarDurationSeconds)),
                new("Fotografie pri bazéne", ServiceType.Relax, ValidDuration(PoolBonusDurationSeconds),
                    usesMaterials: true, isBonus: true)
            };
        }


        private static float ValidDuration(float seconds)
        {
            return float.IsFinite(seconds) ? Mathf.Max(0.1f, seconds) : 0.1f;
        }
    }

    [Serializable]
    internal sealed class VipStaffPrices
    {
        [SerializeField, Min(1)] private int ChefCoins = 150;
        [SerializeField, Min(1)] private int ButlerCoins = 600;
        [SerializeField, Min(1)] private int CaptainCoins = 800;


        internal int GetCost(VipStaffRole role)
        {
            return role switch
            {
                VipStaffRole.Chef => Mathf.Max(1, ChefCoins),
                VipStaffRole.Butler => Mathf.Max(1, ButlerCoins),
                VipStaffRole.Captain => Mathf.Max(1, CaptainCoins),
                _ => 0
            };
        }
    }
}
