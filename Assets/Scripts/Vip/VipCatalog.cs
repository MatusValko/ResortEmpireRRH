using System;

using UnityEngine;

namespace ResortEmpire.Vip
{
    [CreateAssetMenu(fileName = "VipCatalog", menuName = "Resort Empire/VIP Catalog")]
    public sealed class VipCatalog : ScriptableObject
    {
        [SerializeField] private VipDefinition[] Guests = Array.Empty<VipDefinition>();


        internal int GuestCount => Guests?.Length ?? 0;


        internal VipDefinition SelectGuest(long reputation, ref int nextIndex)
        {
            for (int offset = 0; offset < GuestCount; offset++)
            {
                int index = (nextIndex + offset) % Guests.Length;
                VipDefinition guest = Guests[index];
                if (guest == null || !guest.HasRequiredRequest || guest.ReputationRequired > reputation)
                    continue;

                nextIndex = (index + 1) % Guests.Length;
                return guest;
            }

            return null;
        }


        internal int? NextReputationThreshold(long reputation)
        {
            int? threshold = null;
            foreach (VipDefinition guest in Guests)
            {
                if (guest != null && guest.HasRequiredRequest && guest.ReputationRequired > reputation
                    && (!threshold.HasValue || guest.ReputationRequired < threshold.Value))
                    threshold = guest.ReputationRequired;
            }

            return threshold;
        }
    }
}
