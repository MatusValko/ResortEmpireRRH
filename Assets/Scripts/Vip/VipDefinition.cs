using System;
using System.Collections.Generic;

using ResortEmpire.Services;
using UnityEngine;

namespace ResortEmpire.Vip
{
    [CreateAssetMenu(fileName = "VipDefinition", menuName = "Resort Empire/VIP Guest")]
    public sealed class VipDefinition : ScriptableObject
    {
        [SerializeField, Tooltip("Unique permanent ID used by player saves. Keep it when renaming the asset.")]
        private string Id;

        [SerializeField, HideInInspector] private string LegacySaveName;

        [SerializeField] private string GuestName;

        [SerializeField] private string Difficulty;

        [SerializeField, Min(0)] private int MinimumReputation;

        [SerializeField, Min(1f)] private float VisitDuration = 90f;

        [SerializeField, Min(0)] private int BaseCoins = 2500;

        [SerializeField, Min(0)] private int BonusCoins;

        [SerializeField, Min(0)] private int PerfectStayBonusCoins;

        [SerializeField] private VipAdditionalRewards AdditionalRewards;

        [Tooltip("S7 has three authored request slots. Include at least one required request that uses an existing service.")]
        [SerializeField] private VipRequestDefinition[] Requests = Array.Empty<VipRequestDefinition>();


        internal string SaveId => Id;
        internal string PreviousSaveName => string.IsNullOrEmpty(LegacySaveName) ? name : LegacySaveName;
        internal string DisplayName => string.IsNullOrWhiteSpace(GuestName) ? name : GuestName;
        internal string DifficultyLabel => Difficulty;
        internal int ReputationRequired => Mathf.Max(0, MinimumReputation);
        internal float DurationSeconds => float.IsFinite(VisitDuration) ? Mathf.Max(1f, VisitDuration) : 90f;
        internal int Coins => Mathf.Max(0, BaseCoins);
        internal int OptionalCoins => Mathf.Max(0, BonusCoins);
        internal int PerfectCoins => Mathf.Max(0, PerfectStayBonusCoins);
        internal VipAdditionalRewards Rewards => AdditionalRewards;
        internal bool HasRequiredRequest => Requests != null && Requests.Length <= 3
            && Array.Exists(Requests, request => request != null && request.IsAlwaysRequired);


        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(Id))
                Id = Guid.NewGuid().ToString("N");
        }


        internal VipRequest[] CreateRequests(VipServiceRegistry registry)
        {
            var requests = new List<VipRequest>(Requests.Length);
            foreach (VipRequestDefinition definition in Requests)
            {
                VipRequest request = definition?.CreateRequest(registry);
                if (request != null)
                    requests.Add(request);
            }

            return requests.ToArray();
        }
    }

    [Serializable]
    internal sealed class VipRequestDefinition
    {
        [SerializeField] private string RequestName;

        [SerializeField] private ServiceType Service;

        [Tooltip("Optional ServiceType name for a separate VIP facility. This request is included when that facility is registered.")]
        [SerializeField] private string RegisteredFacility;

        [SerializeField, Min(0.1f)] private float DurationSeconds = 12f;

        [SerializeField] private VipStaffRole StaffRole;

        [SerializeField] private bool UsesMaterials;

        [SerializeField] private bool Bonus;


        internal bool IsAlwaysRequired => !Bonus && string.IsNullOrWhiteSpace(RegisteredFacility);


        internal VipRequest CreateRequest(VipServiceRegistry registry)
        {
            ServiceType service = Service;
            if (!string.IsNullOrWhiteSpace(RegisteredFacility)
                && (!Enum.TryParse(RegisteredFacility, out service) || !Enum.IsDefined(typeof(ServiceType), service)
                    || registry == null || !registry.IsRegistered(service)))
                return null;

            float duration = float.IsFinite(DurationSeconds) ? Mathf.Max(0.1f, DurationSeconds) : 12f;
            return new VipRequest(RequestName, service, duration, UsesMaterials, StaffRole, Bonus);
        }
    }

    [Serializable]
    public struct VipAdditionalRewards
    {
        [SerializeField, Min(0)] private int Reputation;
        [SerializeField, Min(0)] private int Energy;
        [SerializeField, Min(0)] private int Materials;
        [SerializeField, Min(0)] private int ResortValue;


        internal VipAdditionalRewards(int reputation, int energy, int materials, int resortValue)
        {
            Reputation = reputation;
            Energy = energy;
            Materials = materials;
            ResortValue = resortValue;
        }


        public int ReputationGain => Mathf.Max(0, Reputation);
        public int EnergyGain => Mathf.Max(0, Energy);
        public int MaterialsGain => Mathf.Max(0, Materials);
        public int ResortValueGain => Mathf.Max(0, ResortValue);
    }
}
